using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace osu.Framework.Graphics.Video.Web
{
    /// <summary>Reads MP4 and QuickTime files, which have the same structure. See ISO/IEC 14496-12.</summary>
    internal static class Mp4
    {
        /// <summary>Boxes which a file may start with.</summary>
        public static readonly string[] TOP_LEVEL_BOXES = ["ftyp", "moov", "mdat", "free", "skip", "wide", "pnot"];

        public static VideoTrack Read(Stream stream)
        {
            var moov = readMoov(stream) ?? throw new InvalidDataException("The file has no moov box.");

            foreach (var trak in children(moov, "trak"))
            {
                var mdia = child(trak, "mdia");

                if (mdia == null || child(mdia.Value, "hdlr") is not { } hdlr || hdlr.Length < 12 || Encoding.ASCII.GetString(hdlr.Span.Slice(8, 4)) != "vide")
                    continue;

                return readTrack(mdia.Value);
            }

            throw new InvalidDataException("The file has no video track.");
        }

        private static ReadOnlyMemory<byte>? readMoov(Stream stream)
        {
            long position = 0;
            Span<byte> header = stackalloc byte[16];

            while (position + 8 <= stream.Length)
            {
                stream.Position = position;
                stream.ReadExactly(header[..8]);

                long size = BinaryPrimitives.ReadUInt32BigEndian(header);
                int headerSize = 8;

                if (size == 1)
                {
                    stream.ReadExactly(header[8..]);
                    size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
                    headerSize = 16;
                }
                else if (size == 0)
                    size = stream.Length - position;

                if (size < headerSize)
                    break;

                if (Encoding.ASCII.GetString(header.Slice(4, 4)) == "moov")
                {
                    byte[] moov = new byte[size - headerSize];
                    stream.ReadExactly(moov);
                    return moov;
                }

                position += size;
            }

            return null;
        }

        private static VideoTrack readTrack(ReadOnlyMemory<byte> mdia)
        {
            var mdhd = required(mdia, "mdhd").Span;
            bool longTimes = mdhd[0] == 1;
            uint timescale = BinaryPrimitives.ReadUInt32BigEndian(mdhd[(longTimes ? 20 : 12)..]);
            double duration = longTimes ? BinaryPrimitives.ReadUInt64BigEndian(mdhd[24..]) : BinaryPrimitives.ReadUInt32BigEndian(mdhd[16..]);

            if (timescale == 0)
                throw new InvalidDataException("The video track has no timescale.");

            var stbl = required(required(mdia, "minf"), "stbl");
            var (codec, description) = readSampleDescription(required(stbl, "stsd"));

            return new VideoTrack
            {
                Codec = codec,
                Description = description,
                Samples = readSamples(stbl, timescale),
                Duration = duration * 1000 / timescale,
            };
        }

        private static (string codec, byte[]? description) readSampleDescription(ReadOnlyMemory<byte> stsd)
        {
            // A full box with the number of entries, of which the first is used. Visual sample entries have 78 bytes before their own boxes.
            var entries = stsd[8..];
            var entry = children(entries).FirstOrDefault();

            if (entry.Type == null || entry.Body.Length < 78)
                throw new InvalidDataException("The video track has no sample description.");

            var boxes = entry.Body[78..];

            switch (entry.Type)
            {
                case "avc1":
                case "avc3":
                {
                    var avcC = required(boxes, "avcC");
                    return (VideoTrack.H264Codec(avcC.Span.Slice(1, 3)), avcC.ToArray());
                }

                case "hvc1":
                case "hev1":
                {
                    var hvcC = required(boxes, "hvcC");
                    return (hevcCodec(entry.Type, hvcC.Span), hvcC.ToArray());
                }

                case "vp09":
                {
                    var vpcC = required(boxes, "vpcC").Span;
                    return ($"vp09.{vpcC[4]:D2}.{vpcC[5]:D2}.{vpcC[6] >> 4:D2}", null);
                }

                case "av01":
                {
                    var av1C = required(boxes, "av1C");
                    var config = av1C.Span;
                    int bitDepth = (config[2] & 0x40) == 0 ? 8 : (config[2] & 0x20) == 0 ? 10 : 12;
                    return ($"av01.{config[1] >> 5}.{config[1] & 0x1f:D2}{((config[2] & 0x80) == 0 ? 'M' : 'H')}.{bitDepth:D2}", av1C.ToArray());
                }

                default:
                    throw new NotSupportedException($"Browsers can't decode {entry.Type.Trim()} video.");
            }
        }

        /// <summary>See ISO/IEC 14496-15, annex E.</summary>
        private static string hevcCodec(string type, ReadOnlySpan<byte> hvcC)
        {
            int profileSpace = hvcC[1] >> 6;
            bool highTier = (hvcC[1] & 0x20) != 0;
            int profile = hvcC[1] & 0x1f;
            uint compatibility = BinaryPrimitives.ReadUInt32BigEndian(hvcC[2..]);
            uint reversed = 0;

            for (int i = 0; i < 32; i++)
                reversed |= ((compatibility >> i) & 1) << (31 - i);

            var constraints = hvcC.Slice(6, 6).ToArray().AsEnumerable().Reverse().SkipWhile(b => b == 0).Reverse();

            string space = profileSpace == 0 ? string.Empty : ((char)('A' + profileSpace - 1)).ToString();
            return string.Join('.', new[] { type, $"{space}{profile}", $"{reversed:X}", $"{(highTier ? 'H' : 'L')}{hvcC[12]}" }.Concat(constraints.Select(b => $"{b:X2}")));
        }

        private static VideoSample[] readSamples(ReadOnlyMemory<byte> stbl, uint timescale)
        {
            var stsz = required(stbl, "stsz").Span;
            int uniformSize = (int)BinaryPrimitives.ReadUInt32BigEndian(stsz[4..]);
            int count = (int)BinaryPrimitives.ReadUInt32BigEndian(stsz[8..]);

            if (uniformSize == 0)
                count = Math.Min(count, (stsz.Length - 12) / 4);

            var offsets = readChunkOffsets(stbl);
            var timeToSample = entries(required(stbl, "stts").Span, 8);
            var compositionOffsets = child(stbl, "ctts") is { } ctts ? entries(ctts.Span, 8) : default;
            var syncSamples = child(stbl, "stss") is { } stss ? entries(stss.Span, 4) : default;
            var sampleToChunk = entries(required(stbl, "stsc").Span, 12);

            var samples = new VideoSample[count];

            int sample = 0;
            long decodeTime = 0;
            int timeEntry = 0, timeLeft = 0, compositionEntry = 0, compositionLeft = 0, syncEntry = 0, chunkEntry = -1;

            for (int chunk = 0; chunk < offsets.Length && sample < count; chunk++)
            {
                // Chunks are numbered from 1 here.
                while (chunkEntry + 1 < sampleToChunk.Count && BinaryPrimitives.ReadUInt32BigEndian(sampleToChunk[chunkEntry + 1]) <= chunk + 1)
                    chunkEntry++;

                int perChunk = chunkEntry < 0 ? 1 : (int)BinaryPrimitives.ReadUInt32BigEndian(sampleToChunk[chunkEntry][4..]);
                long offset = offsets[chunk];

                for (int i = 0; i < perChunk && sample < count; i++, sample++)
                {
                    while (timeLeft == 0 && timeEntry < timeToSample.Count)
                        timeLeft = (int)BinaryPrimitives.ReadUInt32BigEndian(timeToSample[timeEntry++]);

                    uint delta = timeEntry > 0 ? BinaryPrimitives.ReadUInt32BigEndian(timeToSample[timeEntry - 1][4..]) : 0;
                    timeLeft--;

                    int compositionOffset = 0;

                    if (compositionOffsets.Count > 0)
                    {
                        while (compositionLeft == 0 && compositionEntry < compositionOffsets.Count)
                            compositionLeft = (int)BinaryPrimitives.ReadUInt32BigEndian(compositionOffsets[compositionEntry++]);

                        compositionOffset = BinaryPrimitives.ReadInt32BigEndian(compositionOffsets[compositionEntry - 1][4..]);
                        compositionLeft--;
                    }

                    bool key = syncSamples.Count == 0;

                    if (!key && syncEntry < syncSamples.Count && BinaryPrimitives.ReadUInt32BigEndian(syncSamples[syncEntry]) == sample + 1)
                    {
                        key = true;
                        syncEntry++;
                    }

                    int size = uniformSize != 0 ? uniformSize : (int)BinaryPrimitives.ReadUInt32BigEndian(stsz[(12 + sample * 4)..]);
                    samples[sample] = new VideoSample(offset, size, (decodeTime + compositionOffset) * 1000.0 / timescale, key);

                    offset += size;
                    decodeTime += delta;
                }
            }

            return sample == count ? samples : samples[..sample];
        }

        private static long[] readChunkOffsets(ReadOnlyMemory<byte> stbl)
        {
            bool longOffsets = child(stbl, "co64") != null;
            var table = entries(required(stbl, longOffsets ? "co64" : "stco").Span, longOffsets ? 8 : 4);
            long[] offsets = new long[table.Count];

            for (int i = 0; i < offsets.Length; i++)
                offsets[i] = longOffsets ? (long)BinaryPrimitives.ReadUInt64BigEndian(table[i]) : BinaryPrimitives.ReadUInt32BigEndian(table[i]);

            return offsets;
        }

        /// <summary>The entries of a full box which starts with their number.</summary>
        private static Entries entries(ReadOnlySpan<byte> body, int size)
        {
            int count = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(body[4..]), (uint)((body.Length - 8) / size));
            return new Entries(body.Slice(8, count * size).ToArray(), size);
        }

        private readonly struct Entries(byte[] data, int size)
        {
            public int Count => data == null ? 0 : data.Length / size;

            public ReadOnlySpan<byte> this[int index] => data.AsSpan(index * size, size);
        }

        private static ReadOnlyMemory<byte> required(ReadOnlyMemory<byte> parent, string type)
            => child(parent, type) ?? throw new InvalidDataException($"The video track has no {type} box.");

        private static ReadOnlyMemory<byte>? child(ReadOnlyMemory<byte> parent, string type)
        {
            foreach (var (t, body) in children(parent))
            {
                if (t == type)
                    return body;
            }

            return null;
        }

        private static IEnumerable<ReadOnlyMemory<byte>> children(ReadOnlyMemory<byte> parent, string type)
            => children(parent).Where(b => b.Type == type).Select(b => b.Body);

        private static IEnumerable<(string Type, ReadOnlyMemory<byte> Body)> children(ReadOnlyMemory<byte> parent)
        {
            int position = 0;

            while (readHeader(parent.Span[position..], out string type, out long size, out int headerSize))
            {
                yield return (type, parent.Slice(position + headerSize, (int)size - headerSize));

                position += (int)size;
            }
        }

        private static bool readHeader(ReadOnlySpan<byte> data, out string type, out long size, out int headerSize)
        {
            type = string.Empty;
            size = 0;
            headerSize = 8;

            if (data.Length < 8)
                return false;

            size = BinaryPrimitives.ReadUInt32BigEndian(data);
            type = Encoding.ASCII.GetString(data.Slice(4, 4));

            if (size == 1)
            {
                if (data.Length < 16)
                    return false;

                size = (long)BinaryPrimitives.ReadUInt64BigEndian(data[8..]);
                headerSize = 16;
            }
            else if (size == 0)
                size = data.Length;

            return size >= headerSize && size <= data.Length;
        }
    }
}

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace osu.Framework.Graphics.Video.Web
{
    /// <summary>Reads AVI files with H.264 video, which is in Annex B format there.</summary>
    internal static class Avi
    {
        private const uint key_frame_flag = 0x10;

        private static readonly string[] h264_handlers = ["H264", "X264", "AVC1", "DAVC", "VSSH"];

        public static VideoTrack Read(Stream stream)
        {
            long? streamHeader = null, movi = null, index = null;
            int streamNumber = 0, videoStream = -1;
            string? compression = null;

            // RIFF 'AVI ' contains LIST 'hdrl' (with a LIST 'strl' for each stream), LIST 'movi' with frames, and optionally an index.
            foreach (var (id, offset, size) in chunks(stream, 12, stream.Length))
            {
                if (id == "LIST hdrl")
                {
                    foreach (var (listId, listOffset, listSize) in chunks(stream, offset + 4, offset + size))
                    {
                        if (listId != "LIST strl")
                            continue;

                        foreach (var (headerId, headerOffset, _) in chunks(stream, listOffset + 4, listOffset + listSize))
                        {
                            if (headerId == "strh" && videoStream < 0 && fourCC(stream, headerOffset) == "vids")
                            {
                                videoStream = streamNumber;
                                streamHeader = headerOffset;
                            }
                            else if (headerId == "strf" && videoStream == streamNumber && compression == null)
                                compression = fourCC(stream, headerOffset + 16);
                        }

                        streamNumber++;
                    }
                }
                else if (id == "LIST movi")
                    movi = offset;
                else if (id == "idx1")
                    index = offset;
            }

            if (streamHeader == null || movi == null)
                throw new InvalidDataException("The file has no video.");

            if (compression == null || !h264_handlers.Contains(compression.ToUpperInvariant()))
                throw new NotSupportedException($"Browsers can't decode {compression?.Trim()} video in AVI files.");

            Span<byte> header = stackalloc byte[36];
            stream.Position = streamHeader.Value;
            stream.ReadExactly(header);

            uint scale = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
            uint rate = BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(header[28..]);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(header[32..]);

            if (scale == 0 || rate == 0)
                throw new InvalidDataException("The video has no frame rate.");

            double frameDuration = 1000.0 * scale / rate;

            string frameId = $"{videoStream:D2}d";
            var frames = (index != null ? fromIndex(stream, index.Value, movi.Value, frameId) : null) ?? fromChunks(stream, movi.Value, frameId);

            // Empty chunks are frames which were dropped, but still take up time.
            var samples = new List<VideoSample>();

            for (int i = 0; i < frames.Count; i++)
            {
                if (frames[i].Size > 0)
                    samples.Add(frames[i] with { Time = (start + i) * frameDuration });
            }

            return new VideoTrack
            {
                Codec = codec(stream, samples),
                Samples = samples,
                Duration = (length > 0 ? length : frames.Count) * frameDuration,
                FrameDuration = frameDuration,
            };
        }

        private static List<VideoSample>? fromIndex(Stream stream, long index, long movi, string frameId)
        {
            stream.Position = index - 4;
            Span<byte> entry = stackalloc byte[16];
            stream.ReadExactly(entry[..4]);
            int count = (int)(BinaryPrimitives.ReadUInt32LittleEndian(entry) / 16);

            var frames = new List<VideoSample>();
            long? baseOffset = null;

            for (int i = 0; i < count; i++)
            {
                stream.Position = index + i * 16;
                stream.ReadExactly(entry);

                string id = Encoding.ASCII.GetString(entry[..4]);

                if (!id.StartsWith(frameId, StringComparison.Ordinal))
                    continue;

                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
                long offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
                int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);

                // Offsets are usually from the start of the 'movi' list, but sometimes from the start of the file.
                baseOffset ??= fourCC(stream, movi + offset) == id ? movi : fourCC(stream, offset) == id ? 0 : (long?)null;

                if (baseOffset == null)
                    return null;

                frames.Add(new VideoSample(baseOffset.Value + offset + 8, size, 0, (flags & key_frame_flag) != 0));
            }

            return frames;
        }

        /// <summary>Finds frames without an index, which is slower as each has to be read to know whether it's a key frame.</summary>
        private static List<VideoSample> fromChunks(Stream stream, long movi, string frameId)
        {
            var frames = new List<VideoSample>();

            stream.Position = movi - 4;
            Span<byte> size = stackalloc byte[4];
            stream.ReadExactly(size);

            void visit(long from, long to)
            {
                foreach (var (id, offset, length) in chunks(stream, from, to))
                {
                    if (id == "LIST rec ")
                        visit(offset + 4, offset + length);
                    else if (id.StartsWith(frameId, StringComparison.Ordinal))
                        frames.Add(new VideoSample(offset, (int)length, 0, length > 0 && AnnexB.IsKeyFrame(readAt(stream, offset, (int)length))));
                }
            }

            visit(movi + 4, movi + BinaryPrimitives.ReadUInt32LittleEndian(size));
            return frames;
        }

        private static string codec(Stream stream, List<VideoSample> samples)
        {
            foreach (var sample in samples.Where(s => s.IsKey).Take(3))
            {
                if (AnnexB.FindSps(readAt(stream, sample.Offset, sample.Size)) is { } sps)
                    return VideoTrack.H264Codec(sps);
            }

            throw new InvalidDataException("The video has no sequence parameter set.");
        }

        /// <returns>The chunks between two positions, as their identifier (with the type of lists), and where their contents are.</returns>
        private static IEnumerable<(string Id, long Offset, long Size)> chunks(Stream stream, long from, long to)
        {
            byte[] header = new byte[12];
            long position = from;

            while (position + 8 <= Math.Min(to, stream.Length))
            {
                stream.Position = position;
                stream.ReadExactly(header, 0, 8);

                string id = Encoding.ASCII.GetString(header, 0, 4);
                long size = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));

                if (id == "LIST" && size >= 4)
                {
                    stream.ReadExactly(header, 8, 4);
                    id += " " + Encoding.ASCII.GetString(header, 8, 4);
                }

                yield return (id, position + 8, size);

                // Chunks are padded to an even size.
                position += 8 + size + (size & 1);
            }
        }

        private static string fourCC(Stream stream, long offset)
        {
            if (offset < 0 || offset + 4 > stream.Length)
                return string.Empty;

            return Encoding.ASCII.GetString(readAt(stream, offset, 4));
        }

        private static byte[] readAt(Stream stream, long offset, int length)
        {
            byte[] data = new byte[length];
            stream.Position = offset;
            stream.ReadExactly(data);
            return data;
        }
    }

    /// <summary>H.264 as a stream of units that each begin with 0x000001.</summary>
    internal static class AnnexB
    {
        private const int idr = 5;
        private const int sps = 7;

        public static bool IsKeyFrame(byte[] data) => units(data).Any(u => (data[u] & 0x1f) == idr);

        /// <returns>The profile, compatibility flags and level from the first sequence parameter set.</returns>
        public static byte[]? FindSps(byte[] data)
        {
            foreach (int unit in units(data))
            {
                if ((data[unit] & 0x1f) == sps && unit + 4 <= data.Length)
                    return data[(unit + 1)..(unit + 4)];
            }

            return null;
        }

        /// <returns>Where each unit starts, after its start code.</returns>
        private static IEnumerable<int> units(byte[] data)
        {
            for (int i = 0; i + 3 < data.Length; i++)
            {
                if (data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1)
                    yield return i += 3;
            }
        }
    }
}

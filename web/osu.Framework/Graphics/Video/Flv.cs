using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;

namespace osu.Framework.Graphics.Video.Web
{
    /// <summary>Reads Flash Video files, as described in the FLV specification version 10.1, annex E.</summary>
    internal static class Flv
    {
        private const int video_tag = 9;
        private const int avc_codec = 7;

        public static VideoTrack Read(Stream stream)
        {
            Span<byte> header = stackalloc byte[11];
            Span<byte> video = stackalloc byte[5];

            stream.Position = 5;
            stream.ReadExactly(header[..4]);

            // Each tag is preceded by the size of the previous one.
            long position = BinaryPrimitives.ReadUInt32BigEndian(header) + 4;

            var samples = new List<VideoSample>();
            byte[]? description = null;

            while (position + header.Length <= stream.Length)
            {
                stream.Position = position;
                stream.ReadExactly(header);

                int type = header[0] & 0x1f;
                int size = header[1] << 16 | header[2] << 8 | header[3];
                long timestamp = (uint)(header[7] << 24 | header[4] << 16 | header[5] << 8 | header[6]);
                long data = position + header.Length;

                position = data + size + 4;

                if (type != video_tag || size < 5 || data + size > stream.Length)
                    continue;

                stream.ReadExactly(video);

                int frameType = video[0] >> 4;
                int codec = video[0] & 0xf;

                if ((video[0] & 0x80) != 0 || codec != avc_codec)
                    throw new NotSupportedException("Browsers can only decode FLV files with H.264 video.");

                int compositionTime = (video[2] << 24 | video[3] << 16 | video[4] << 8) >> 8;

                switch (video[1])
                {
                    case 0 when description == null:
                        description = new byte[size - 5];
                        stream.ReadExactly(description);
                        break;

                    case 1:
                        samples.Add(new VideoSample(data + 5, size - 5, timestamp + compositionTime, frameType == 1));
                        break;
                }
            }

            if (description == null || description.Length < 4)
                throw new InvalidDataException("The video has no decoder configuration.");

            return new VideoTrack
            {
                Codec = VideoTrack.H264Codec(description.AsSpan(1, 3)),
                Description = description,
                Samples = samples,
            };
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace osu.Framework.Graphics.Video.Web
{
    /// <summary>A compressed frame within a file.</summary>
    /// <param name="Time">When the frame is shown, in milliseconds.</param>
    public readonly record struct VideoSample(long Offset, int Size, double Time, bool IsKey);

    /// <summary>
    /// What the browser needs to decode the video in a file. Browsers can decode, but don't read containers, so that is done here.
    /// </summary>
    public class VideoTrack
    {
        /// <summary>The codec, as WebCodecs names it (such as <c>avc1.64001f</c>).</summary>
        public required string Codec { get; init; }

        /// <summary>The codec's configuration, such as an <c>avcC</c> box. H.264 without one is in Annex B format.</summary>
        public byte[]? Description { get; init; }

        /// <summary>All frames, in the order they have to be decoded in. Times start at 0.</summary>
        public required IReadOnlyList<VideoSample> Samples { get; init; }

        /// <summary>In milliseconds.</summary>
        public double Duration { get; init; }

        /// <summary>
        /// For containers without presentation times, the time each frame is shown for. Frames then get their times in the order the decoder
        /// returns them, as <see cref="VideoSample.Time"/> only follows the order they're decoded in.
        /// </summary>
        public double FrameDuration { get; init; }

        private int[]? keyFrames;

        /// <returns>The index of the last key frame shown no later than <paramref name="time"/>, from which decoding can start.</returns>
        public int KeyFrameBefore(double time)
        {
            keyFrames ??= Enumerable.Range(0, Samples.Count).Where(i => Samples[i].IsKey).DefaultIfEmpty(0).ToArray();

            int found = keyFrames[0];

            foreach (int i in keyFrames)
            {
                if (Samples[i].Time <= time)
                    found = i;
            }

            return found;
        }

        /// <summary>Finds the video in a file.</summary>
        /// <exception cref="NotSupportedException">The file's format isn't one this can read, or its video can't be decoded by browsers.</exception>
        /// <exception cref="InvalidDataException">The file is broken.</exception>
        public static VideoTrack Read(Stream stream)
        {
            Span<byte> header = stackalloc byte[12];
            stream.Position = 0;
            header = header[..stream.ReadAtLeast(header, header.Length, false)];
            stream.Position = 0;

            string start = Encoding.ASCII.GetString(header);

            VideoTrack track;

            if (start.StartsWith("FLV", StringComparison.Ordinal))
                track = Flv.Read(stream);
            else if (start.StartsWith("RIFF", StringComparison.Ordinal) && start.Length == 12 && start[8..] == "AVI ")
                track = Avi.Read(stream);
            else if (start.Length >= 8 && Mp4.TOP_LEVEL_BOXES.Contains(start[4..8]))
                track = Mp4.Read(stream);
            else
                throw new NotSupportedException("Only MP4, MOV, FLV and AVI files can be played.");

            if (track.Samples.Count == 0)
                throw new InvalidDataException("The video has no frames.");

            return track.normalised();
        }

        /// <summary>Moves times to start at the first frame shown, as FFmpeg does.</summary>
        private VideoTrack normalised()
        {
            double first = Samples.Min(s => s.Time);
            double duration = Duration;

            if (duration <= 0)
            {
                double last = Samples.Max(s => s.Time) - first;
                duration = last + (FrameDuration > 0 ? FrameDuration : last / Math.Max(1, Samples.Count - 1));
            }

            return new VideoTrack
            {
                Codec = Codec,
                Description = Description,
                Samples = first == 0 ? Samples : Samples.Select(s => s with { Time = s.Time - first }).ToArray(),
                Duration = duration,
                FrameDuration = FrameDuration,
            };
        }

        /// <summary>The codec string for H.264 with a given profile, its compatibility flags and level, as found in both an SPS and avcC.</summary>
        internal static string H264Codec(ReadOnlySpan<byte> profileCompatibilityLevel)
            => $"avc1.{profileCompatibilityLevel[0]:x2}{profileCompatibilityLevel[1]:x2}{profileCompatibilityLevel[2]:x2}";
    }
}

// Upstream's takes frames from FFmpeg. Here, VideoDecoder fills in an AVFrame of its own, as that's what the textures read from.

using System;
using FFmpeg.AutoGen;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Textures;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Framework.Graphics.Video
{
    public sealed unsafe class VideoTextureUpload : ITextureUpload
    {
        public AVFrame* Frame { get; }

        public int GetPlaneWidth(uint plane)
        {
            return (plane == 0) ? Frame->width : (Frame->width + 1) / 2;
        }

        public int GetPlaneHeight(uint plane)
        {
            return (plane == 0) ? Frame->height : (Frame->height + 1) / 2;
        }

        public ReadOnlySpan<Rgba32> Data => ReadOnlySpan<Rgba32>.Empty;

        public int Level => 0;

        public RectangleI Bounds { get; set; }

        private Action? onDispose;

        /// <param name="frame">A frame in <see cref="AVPixelFormat.AV_PIX_FMT_YUV420P"/>, which has to stay valid until this is disposed.</param>
        /// <param name="onDispose">Called once the frame isn't needed any more.</param>
        internal VideoTextureUpload(AVFrame* frame, Action onDispose)
        {
            Frame = frame;
            this.onDispose = onDispose;
        }

        public void Dispose()
        {
            onDispose?.Invoke();
            onDispose = null;
        }
    }
}

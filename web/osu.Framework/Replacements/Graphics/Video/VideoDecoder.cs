// Upstream's decodes with FFmpeg on a thread of its own. Here, files are read by VideoTrack, and frames are decoded by the browser
// (src/OsuEditorWeb/wwwroot/js/video.js). What would be the decoding thread is background work in between frames, as with everything else.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using FFmpeg.AutoGen;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.Video.Web;
using osu.Framework.Logging;
using osu.Framework.Platform.Web;
using osu.Framework.Threading;
using osuTK;

namespace osu.Framework.Graphics.Video
{
    /// <summary>
    /// Represents a video decoder that can be used convert video streams and files into textures.
    /// </summary>
    public unsafe class VideoDecoder : IDisposable
    {
        /// <summary>Decoded frames to keep ready, as upstream.</summary>
        private const int max_pending_frames = 3;

        /// <summary>Frames to have the browser work on at once, counting those it has finished but which haven't been taken yet.</summary>
        private const int max_frames_in_browser = 4;

        // As in video.js.
        private const int browser_pending = 0;
        private const int browser_failed = 2;
        private const int browser_drained = 3;

        /// <summary>
        /// The duration of the video that is being decoded. Can only be queried after the decoder has started decoding has loaded.
        /// </summary>
        public double Duration { get; private set; }

        /// <summary>
        /// True if the decoder currently does not decode any more frames, false otherwise.
        /// </summary>
        public bool IsRunning => State == DecoderState.Running;

        /// <summary>
        /// True if the decoder has faulted after starting to decode. You can try to restart a failed decoder by invoking <see cref="StartDecoding"/> again.
        /// </summary>
        public bool IsFaulted => State == DecoderState.Faulted;

        /// <summary>
        /// The timestamp of the last frame that was decoded by this video decoder, or 0 if no frames have been decoded.
        /// </summary>
        public float LastDecodedFrameTime { get; private set; }

        /// <summary>
        /// The frame rate of the video stream this decoder is decoding.
        /// </summary>
        public double FrameRate => track == null || Duration <= 0 ? 0 : track.Samples.Count / (Duration / 1000);

        /// <summary>
        /// True if the decoder can seek, false otherwise. Streams which can't seek are read into memory, so this is always the case here.
        /// </summary>
        public bool CanSeek => videoStream != null;

        /// <summary>
        /// The current state of the decoding process.
        /// </summary>
        public DecoderState State { get; private set; }

        /// <summary>
        /// Determines which hardware acceleration device(s) should be used. The browser decides by itself, unless this is <see cref="HardwareVideoDecoder.None"/>.
        /// </summary>
        public readonly Bindable<HardwareVideoDecoder> TargetHardwareVideoDecoders = new Bindable<HardwareVideoDecoder>();

        internal bool Looping;

        private static int lastId;

        private readonly int id = ++lastId;
        private readonly IRenderer renderer;
        private readonly Func<bool> pump;

        private Stream? videoStream;
        private VideoTrack? track;
        private bool opened;
        private bool running;
        private bool draining;
        private int nextSample;
        private bool isDisposed;

        private int lastWidth, lastHeight, lastMatrix;
        private byte[] sampleBuffer = Array.Empty<byte>();

        private readonly Queue<DecodedFrame> decodedFrames = new Queue<DecodedFrame>();
        private readonly Queue<Texture> availableTextures = new Queue<Texture>();
        private readonly Stack<FrameBuffer> availableBuffers = new Stack<FrameBuffer>();

        /// <summary>
        /// Creates a new video decoder that decodes the given video file.
        /// </summary>
        /// <param name="renderer">The renderer to display the video.</param>
        /// <param name="filename">The path to the file that should be decoded.</param>
        public VideoDecoder(IRenderer renderer, string filename)
            : this(renderer, File.OpenRead(filename))
        {
        }

        /// <summary>
        /// Creates a new video decoder that decodes the given video stream.
        /// </summary>
        /// <param name="renderer">The renderer to display the video.</param>
        /// <param name="videoStream">The stream that should be decoded.</param>
        public VideoDecoder(IRenderer renderer, Stream videoStream)
        {
            this.renderer = renderer;
            this.videoStream = videoStream;

            if (!videoStream.CanRead)
                throw new InvalidOperationException($"The given stream does not support reading. A stream used for a {nameof(VideoDecoder)} must support reading.");

            State = DecoderState.Ready;
            pump = this.pumpOnce;
        }

        /// <summary>
        /// Seek the decoder to the given timestamp. This will fail if <see cref="CanSeek"/> is false.
        /// </summary>
        /// <param name="targetTimestamp">The timestamp to seek to.</param>
        public void Seek(double targetTimestamp)
        {
            if (!CanSeek)
                throw new InvalidOperationException("This decoder cannot seek because the underlying stream used to decode the video does not support seeking.");

            if (!opened || track == null || State == DecoderState.Faulted)
                return;

            nextSample = track.KeyFrameBefore(targetTimestamp);
            draining = false;
            Js.ResetVideo(id, microseconds(track.Samples[nextSample].Time), microseconds(targetTimestamp));

            ReturnFrames(decodedFrames);
            decodedFrames.Clear();

            State = DecoderState.Ready;
        }

        /// <summary>
        /// Returns the given frames back to the decoder, allowing the decoder to reuse the textures contained in the frames to draw new frames.
        /// </summary>
        /// <param name="frames">The frames that should be returned to the decoder.</param>
        public void ReturnFrames(IEnumerable<DecodedFrame> frames)
        {
            foreach (var f in frames)
            {
                f.Texture.FlushUploads();
                availableTextures.Enqueue(f.Texture);
            }
        }

        /// <summary>
        /// Starts the decoding process. The decoded frames can be retrieved by using <see cref="GetDecodedFrames"/>.
        /// </summary>
        public void StartDecoding()
        {
            if (running)
                throw new InvalidOperationException($"Cannot start decoding once already started. Call {nameof(StopDecodingAsync)} first.");

            if (videoStream == null)
                return;

            if (!opened)
            {
                try
                {
                    open(videoStream);
                }
                catch (Exception e)
                {
                    Logger.Log($"VideoDecoder faulted: {e.Message}");
                    State = DecoderState.Faulted;
                    return;
                }
            }

            running = true;
            BackgroundWork.AddSource(pump);
        }

        /// <summary>
        /// Stops the decoding process.
        /// </summary>
        public Task StopDecodingAsync()
        {
            if (running)
            {
                running = false;
                BackgroundWork.RemoveSource(pump);

                if (State != DecoderState.Faulted)
                    State = DecoderState.Ready;
            }

            return Task.CompletedTask;
        }

        /// <summary>
        /// Gets all frames that have been decoded by the decoder up until the point in time when this method was called.
        /// Retrieving decoded frames using this method consumes them, ie calling this method again will never retrieve the same frame twice.
        /// </summary>
        /// <returns>The frames that have been decoded up until the point in time this method was called.</returns>
        public IEnumerable<DecodedFrame> GetDecodedFrames()
        {
            var frames = new List<DecodedFrame>(decodedFrames);
            decodedFrames.Clear();
            return frames;
        }

        // https://en.wikipedia.org/wiki/YCbCr
        public Matrix3 GetConversionMatrix()
        {
            if (lastWidth == 0)
                return Matrix3.Zero;

            // As upstream, unspecified colour spaces are chosen as QuickTime Player does, by size.
            bool hdtv = lastMatrix == 1 || (lastMatrix == 0 && (lastWidth >= 704 || lastHeight >= 576));

            if (hdtv)
            {
                // matrix coefficients for HDTV / Rec. 709 colorspace.
                return new Matrix3(1.164f, 1.164f, 1.164f,
                    0.000f, -0.213f, 2.112f,
                    1.793f, -0.533f, 0.000f);
            }

            // matrix coefficients for SDTV / Rec. 601 colorspace.
            return new Matrix3(1.164f, 1.164f, 1.164f,
                0.000f, -0.392f, 2.017f,
                1.596f, -0.813f, 0.000f);
        }

        private void open(Stream stream)
        {
            if (!stream.CanSeek)
            {
                var copy = new MemoryStream();
                stream.CopyTo(copy);
                stream.Dispose();
                videoStream = stream = copy;
            }

            track = VideoTrack.Read(stream);
            Duration = track.Duration;
            nextSample = track.KeyFrameBefore(0);

            fixed (byte* description = track.Description)
            {
                Js.OpenVideo(id, track.Codec, (int)description, track.Description?.Length ?? 0, TargetHardwareVideoDecoders.Value == HardwareVideoDecoder.None,
                    microseconds(track.Samples[nextSample].Time), microseconds(track.FrameDuration));
            }

            opened = true;
        }

        /// <returns>Whether there was anything to do.</returns>
        private bool pumpOnce()
        {
            if (track == null || isDisposed)
                return false;

            int browserState = Js.VideoState(id);

            if (browserState == browser_failed)
            {
                Logger.Log("VideoDecoder faulted: the browser couldn't decode the video.");
                State = DecoderState.Faulted;
                StopDecodingAsync();
                return false;
            }

            if (browserState == browser_pending)
                return false;

            bool worked = false;

            while (decodedFrames.Count < max_pending_frames && takeFrame())
                worked = true;

            if (State == DecoderState.EndOfStream)
                return worked;

            if (!draining)
            {
                while (nextSample < track.Samples.Count && Js.PendingVideoFrames(id) < max_frames_in_browser)
                {
                    send(track.Samples[nextSample++]);
                    State = DecoderState.Running;
                    worked = true;
                }

                if (nextSample == track.Samples.Count)
                {
                    // Gets the decoder to give out the frames it holds on to.
                    Js.DrainVideo(id);
                    draining = true;
                    worked = true;
                }
            }
            else if (browserState == browser_drained && Js.PendingVideoFrames(id) == 0)
            {
                draining = false;
                worked = true;

                if (Looping)
                {
                    nextSample = track.KeyFrameBefore(0);
                    Js.ResetVideo(id, microseconds(track.Samples[nextSample].Time), double.NegativeInfinity);
                }
                else
                    State = DecoderState.EndOfStream;
            }

            return worked;
        }

        private void send(VideoSample sample)
        {
            if (sampleBuffer.Length < sample.Size)
                sampleBuffer = new byte[Math.Max(sample.Size, sampleBuffer.Length * 2)];

            videoStream!.Position = sample.Offset;
            videoStream.ReadExactly(sampleBuffer, 0, sample.Size);

            fixed (byte* data = sampleBuffer)
                Js.DecodeVideo(id, (int)data, sample.Size, microseconds(sample.Time), sample.IsKey);
        }

        private bool takeFrame()
        {
            double[] next = Js.NextVideoFrame(id);

            if (next.Length == 0)
                return false;

            double time = next[0] / 1000;
            int width = (int)next[1];
            int height = (int)next[2];

            var buffer = rentBuffer(width, height);
            Js.TakeVideoFrame(id, (int)buffer.Data);

            lastWidth = width;
            lastHeight = height;
            lastMatrix = (int)next[3];
            LastDecodedFrameTime = (float)time;

            Texture? texture = null;

            while (texture == null && availableTextures.TryDequeue(out var available))
            {
                if (available.Width == width && available.Height == height)
                    texture = available;
                else
                    available.Dispose();
            }

            texture ??= renderer.CreateVideoTexture(width, height);
            texture.SetData(new VideoTextureUpload(buffer.Frame, () => returnBuffer(buffer)), Opacity.Opaque);

            decodedFrames.Enqueue(new DecodedFrame { Time = time, Texture = texture });
            return true;
        }

        private FrameBuffer rentBuffer(int width, int height)
        {
            if (!availableBuffers.TryPop(out var buffer))
                buffer = new FrameBuffer();

            buffer.SetSize(width, height);
            return buffer;
        }

        private void returnBuffer(FrameBuffer buffer)
        {
            if (isDisposed)
                buffer.Dispose();
            else
                availableBuffers.Push(buffer);
        }

        private static double microseconds(double milliseconds) => Math.Round(milliseconds * 1000);

        /// <summary>A frame in <see cref="AVPixelFormat.AV_PIX_FMT_YUV420P"/>, with each plane right after the previous one.</summary>
        private sealed class FrameBuffer : IDisposable
        {
            public readonly AVFrame* Frame = (AVFrame*)NativeMemory.AllocZeroed((nuint)sizeof(AVFrame));
            public byte* Data { get; private set; }

            private int capacity;

            public void SetSize(int width, int height)
            {
                int lumaSize = width * height;
                int chromaWidth = (width + 1) / 2;
                int chromaSize = chromaWidth * ((height + 1) / 2);
                int size = lumaSize + 2 * chromaSize;

                if (capacity < size)
                {
                    NativeMemory.Free(Data);
                    Data = (byte*)NativeMemory.Alloc((nuint)size);
                    capacity = size;
                }

                Frame->format = (int)AVPixelFormat.AV_PIX_FMT_YUV420P;
                Frame->width = width;
                Frame->height = height;
                Frame->data[0u] = Data;
                Frame->data[1u] = Data + lumaSize;
                Frame->data[2u] = Data + lumaSize + chromaSize;
                Frame->linesize[0u] = width;
                Frame->linesize[1u] = chromaWidth;
                Frame->linesize[2u] = chromaWidth;
            }

            public void Dispose()
            {
                NativeMemory.Free(Data);
                NativeMemory.Free(Frame);
            }
        }

        #region Disposal

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (isDisposed)
                return;

            isDisposed = true;

            StopDecodingAsync();

            if (opened)
                Js.CloseVideo(id);

            videoStream?.Dispose();
            videoStream = null;

            while (decodedFrames.TryDequeue(out var f))
            {
                f.Texture.FlushUploads();
                f.Texture.Dispose();
            }

            while (availableTextures.TryDequeue(out var t))
                t.Dispose();

            while (availableBuffers.TryPop(out var b))
                b.Dispose();
        }

        #endregion

        /// <summary>
        /// Represents the possible states the decoder can be in.
        /// </summary>
        public enum DecoderState
        {
            /// <summary>
            /// The decoder is ready to begin decoding. This is the default state before the decoder starts operations.
            /// </summary>
            Ready = 0,

            /// <summary>
            /// The decoder is currently running and decoding frames.
            /// </summary>
            Running = 1,

            /// <summary>
            /// The decoder has faulted with an exception.
            /// </summary>
            Faulted = 2,

            /// <summary>
            /// The decoder has reached the end of the video data.
            /// </summary>
            EndOfStream = 3,

            /// <summary>
            /// The decoder has been completely stopped and cannot be resumed.
            /// </summary>
            Stopped = 4,
        }
    }
}

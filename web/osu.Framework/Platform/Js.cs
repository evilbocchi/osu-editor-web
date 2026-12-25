using System.Runtime.InteropServices.JavaScript;

namespace osu.Framework.Platform.Web
{
    /// <summary>Everything the framework needs from the page. Implemented by <c>src/OsuEditorWeb/wwwroot/js/host.js</c>.</summary>
    internal static partial class Js
    {
        private const string module = "osu-web";

        /// <summary>Drains pending events, as a flat list of <see cref="WebEvent"/>s with <see cref="WebEvent.FIELDS"/> numbers each.</summary>
        [JSImport("window.takeEvents", module)]
        public static partial double[] TakeEvents();

        /// <summary>Drains strings belonging to the events of the last <see cref="TakeEvents"/> call.</summary>
        [JSImport("window.takeStrings", module)]
        public static partial string[] TakeStrings();

        [JSImport("window.createContext", module)]
        public static partial int CreateContext();

        [JSImport("window.resizeCanvas", module)]
        public static partial void ResizeCanvas(int width, int height);

        [JSImport("window.setTitle", module)]
        public static partial void SetTitle(string title);

        [JSImport("window.setCursorVisible", module)]
        public static partial void SetCursorVisible(bool visible);

        [JSImport("window.setFullscreen", module)]
        public static partial void SetFullscreen(bool fullscreen);

        [JSImport("window.setWakeLock", module)]
        public static partial void SetWakeLock(bool enabled);

        [JSImport("window.startTextInput", module)]
        public static partial void StartTextInput(string mode, bool allowIme);

        [JSImport("window.stopTextInput", module)]
        public static partial void StopTextInput();

        [JSImport("window.setTextInputRect", module)]
        public static partial void SetTextInputRect(double x, double y, double width, double height);

        [JSImport("window.resetIme", module)]
        public static partial void ResetIme();

        [JSImport("window.openUrl", module)]
        public static partial void OpenUrl(string url);

        [JSImport("window.now", module)]
        public static partial double Now();

        [JSImport("clipboard.setText", module)]
        public static partial void SetClipboardText(string text);

        [JSImport("clipboard.setImage", module)]
        public static partial void SetClipboardImage(byte[] png);

        /// <summary>Offers a file from the virtual filesystem to the user as a download.</summary>
        [JSImport("files.download", module)]
        public static partial void DownloadFile(string path);

        /// <summary>Shows the browser's file picker. Selected files arrive as <see cref="WebEventType.FilePicked"/>.</summary>
        [JSImport("files.pick", module)]
        public static partial void PickFiles(int request, string extensions);

        // Videos are decoded by src/OsuEditorWeb/wwwroot/js/video.js. Times are in microseconds, and pointers into the heap.

        /// <param name="software">Whether to avoid hardware decoding.</param>
        /// <param name="start">The time of the first frame. Only needed with <paramref name="frameDuration"/>.</param>
        /// <param name="frameDuration">If not 0, frames get their times by the order they're decoded in, from <paramref name="start"/> onwards.</param>
        [JSImport("video.open", module)]
        public static partial void OpenVideo(int id, string codec, int description, int descriptionLength, bool software, double start, double frameDuration);

        /// <returns>0 while starting, 1 once frames can be decoded, 2 if they can't, or 3 when all frames have been decoded after <see cref="DrainVideo"/>.</returns>
        [JSImport("video.state", module)]
        public static partial int VideoState(int id);

        /// <returns>How many frames are being decoded, or have been and are waiting for <see cref="TakeVideoFrame"/>.</returns>
        [JSImport("video.pending", module)]
        public static partial int PendingVideoFrames(int id);

        [JSImport("video.decode", module)]
        public static partial void DecodeVideo(int id, int data, int length, double timestamp, bool key);

        /// <summary>Decodes all frames held back by the decoder. Decoding then continues with a key frame.</summary>
        [JSImport("video.drain", module)]
        public static partial void DrainVideo(int id);

        /// <summary>Throws away all frames, so as to continue at a key frame shown at <paramref name="start"/>.</summary>
        /// <param name="skipUntil">Frames before this time aren't returned.</param>
        [JSImport("video.reset", module)]
        public static partial void ResetVideo(int id, double start, double skipUntil);

        /// <returns>The time, width, height, and colour matrix (0 unknown, 1 BT.709, 2 BT.601) of the next decoded frame, or nothing if there is none yet.</returns>
        [JSImport("video.nextFrame", module)]
        public static partial double[] NextVideoFrame(int id);

        /// <summary>Copies the next decoded frame to the heap, in YUV 4:2:0 with each plane right after the previous one.</summary>
        [JSImport("video.takeFrame", module)]
        public static partial void TakeVideoFrame(int id, int destination);

        [JSImport("video.close", module)]
        public static partial void CloseVideo(int id);
    }

    internal enum WebEventType
    {
        Resize = 1,
        Focus,
        CursorInWindow,
        MouseMove,
        MouseDown,
        MouseUp,
        MouseWheel,
        KeyDown,
        KeyUp,
        TouchDown,
        TouchUp,
        Text,
        TextEditing,
        Fullscreen,
        FileDropped,
        FilePicked,
        ClipboardText,
        JoystickAxis,
        JoystickButton,
        Visibility,
        ClipboardImage,
    }

    internal readonly record struct WebEvent(WebEventType Type, double A, double B, double C, double D, double E, double F)
    {
        public const int FIELDS = 7;
    }
}

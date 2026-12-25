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

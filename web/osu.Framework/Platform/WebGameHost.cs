using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ManagedBass;
using osu.Framework.Configuration;
using osu.Framework.Graphics.OpenGL;
using osu.Framework.Graphics.Web;
using osu.Framework.Input;
using osu.Framework.Input.Handlers;
using osu.Framework.Input.Handlers.Joystick;
using osu.Framework.Input.Handlers.Keyboard;
using osu.Framework.Input.Handlers.Mouse;
using osu.Framework.Input.Handlers.Touch;
using osu.Framework.Threading;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Framework.Platform.Web
{
    /// <summary>
    /// Runs a game inside a dedicated worker, driven by the browser's animation frames.
    /// </summary>
    public class WebGameHost : GameHost
    {
        /// <summary>Time to leave for the browser at the end of each frame, in milliseconds.</summary>
        private const double frame_reserve = 2;

        /// <summary>Minimum time for background work per frame, so that things still load if frames take too long.</summary>
        private const double minimum_background_time = 3;

        private WebWindow? webWindow;
        private int lastFileRequest;

        public WebGameHost(string gameName, HostOptions? options = null)
            : base(gameName, options)
        {
        }

        // Makes Run() return without tearing everything down, as on iOS. There's no such thing as exiting a tab.
        public override bool CanExit => false;

        public override bool CapsLockEnabled => webWindow?.CapsLockPressed == true;

        public override IEnumerable<string> UserStoragePaths => ["/osu"];

        public override string InitialFileSelectorPath => "/osu";

        /// <summary>
        /// Process a single frame, followed by background work for as long as there is time.
        /// </summary>
        public void RunFrame()
        {
            double start = Js.Now();
            FrameTime.Advance(start);

            Bass.Pump();
            webWindow?.RunFrame();

            double interval = 1000 / Math.Clamp(webWindow?.CurrentDisplayMode.Value.RefreshRate ?? 60, 30, 240);
            double remaining = interval - frame_reserve - (Js.Now() - start);
            BackgroundWork.Run(Math.Max(minimum_background_time, remaining));
        }

        protected override void SetupForRun()
        {
            base.SetupForRun();
            CacheStorage = new WebCacheStorage(CacheStorage.GetFullPath(string.Empty));
        }

        protected override IWindow CreateWindow(GraphicsSurfaceType preferredSurface) => webWindow = new WebWindow();

        protected override void ChooseAndSetupRenderer() => SetupRendererAndWindow(new GLRenderer(), GraphicsSurfaceType.OpenGL);

        protected override void SetupConfig(IDictionary<FrameworkSetting, object> defaultOverrides)
        {
            defaultOverrides[FrameworkSetting.ExecutionMode] = ExecutionMode.SingleThread;
            defaultOverrides[FrameworkSetting.WindowMode] = Configuration.WindowMode.Windowed;

            base.SetupConfig(defaultOverrides);

            // There are no threads to switch to, and frames always follow the display.
            fix(FrameworkSetting.ExecutionMode, ExecutionMode.SingleThread);
            fix(FrameworkSetting.FrameSync, FrameSync.Unlimited);

            void fix<T>(FrameworkSetting setting, T value) where T : struct, Enum
            {
                var bindable = Config.GetBindable<T>(setting);
                bindable.Value = value;
                bindable.Disabled = true;
                fixedSettings.Add(bindable);
            }
        }

        private readonly List<object> fixedSettings = new List<object>();

        protected override IEnumerable<InputHandler> CreateAvailableInputHandlers()
        {
            yield return new KeyboardHandler();
            yield return new MouseHandler { UseRelativeMode = { Value = false } };
            yield return new TouchHandler();
            yield return new JoystickHandler();
        }

        protected override TextInputSource CreateTextInput() => new SDLWindowTextInput(webWindow!);

        protected override Clipboard CreateClipboard() => new WebClipboard(webWindow!);

        public override Storage GetStorage(string path) => new NativeStorage(path, this);

        // The closest there is to showing a file to the user is to give it to them.
        public override bool OpenFileExternally(string filename) => download(filename);
        public override bool PresentFileExternally(string filename) => download(filename);

        private static bool download(string filename)
        {
            if (!File.Exists(filename))
                return false;

            Js.DownloadFile(filename);
            return true;
        }

        public override void OpenUrlExternally(string url) => Js.OpenUrl(url);

        public override ISystemFileSelector CreateSystemFileSelector(string[] allowedExtensions) => new WebFileSelector(webWindow!, ++lastFileRequest, allowedExtensions);

        private class WebFileSelector : ISystemFileSelector
        {
            private readonly WebWindow window;
            private readonly int request;
            private readonly string extensions;

            public event Action<FileInfo>? Selected;

            public WebFileSelector(WebWindow window, int request, string[] allowedExtensions)
            {
                this.window = window;
                this.request = request;
                extensions = string.Join(',', allowedExtensions.Select(e => e.StartsWith('.') ? e : $".{e}"));

                window.FilePicked += handlePicked;
            }

            public void Present() => Js.PickFiles(request, extensions);

            private void handlePicked(int target, string path)
            {
                if (target == request)
                    Selected?.Invoke(new FileInfo(path));
            }

            public void Dispose() => window.FilePicked -= handlePicked;
        }

        private class WebClipboard : Clipboard
        {
            private readonly WebWindow window;
            private string? ownText;
            private string? lastSystemText;

            public WebClipboard(WebWindow window)
            {
                this.window = window;
            }

            // Reading is only possible while the user is pasting, for which the page updates the window's copy just before the key press arrives.
            // For the "paste" button of context menus, the last text copied in here is the best guess.
            public override string? GetText()
            {
                if (window.ClipboardText != lastSystemText)
                {
                    lastSystemText = window.ClipboardText;
                    ownText = null;
                }

                return ownText ?? lastSystemText;
            }

            public override void SetText(string text)
            {
                lastSystemText = window.ClipboardText;
                ownText = text;
                Js.SetClipboardText(text);
            }

            public override Image<TPixel>? GetImage<TPixel>()
                => window.ClipboardImage is string path && File.Exists(path) ? Image.Load<TPixel>(path) : null;

            public override bool SetImage(Image image)
            {
                using var stream = new MemoryStream();
                image.SaveAsPng(stream);
                Js.SetClipboardImage(stream.ToArray());
                return true;
            }
        }
    }
}

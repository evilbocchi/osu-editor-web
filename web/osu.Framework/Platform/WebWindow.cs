using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.IO;
using osu.Framework.Bindables;
using osu.Framework.Configuration;
using osu.Framework.Graphics;
using osu.Framework.Input;
using osuTK;
using osuTK.Input;
using RectangleF = osu.Framework.Graphics.Primitives.RectangleF;

namespace osu.Framework.Platform.Web
{
    /// <summary>
    /// The browser tab.
    /// </summary>
    /// <remarks>
    /// Implementing the interface of upstream's SDL windows means that all of upstream's input handlers can be used as they are.
    /// </remarks>
    internal class WebWindow : ISDLWindow
    {
        private readonly WebGraphicsSurface graphicsSurface;
        private readonly Dictionary<int, TouchSource> touches = new Dictionary<int, TouchSource>();

        public WebWindow()
        {
            graphicsSurface = new WebGraphicsSurface(this);
            CursorStateBindable.BindValueChanged(e => Js.SetCursorVisible((e.NewValue & CursorState.Hidden) == 0));
        }

        IGraphicsSurface IWindow.GraphicsSurface => graphicsSurface;

        /// <summary>The text most recently seen in the system clipboard.</summary>
        public string? ClipboardText { get; private set; }

        /// <summary>A path to the image most recently seen in the system clipboard.</summary>
        public string? ClipboardImage { get; private set; }

        /// <summary>Invoked with a request ID and path once the user has chosen a file.</summary>
        public event Action<int, string>? FilePicked;

        #region Lifetime

        public event Action? Update;
        public event Action? ExitRequested;
        public event Action? Exited;
        public event Action? Suspended { add { } remove { } }
        public event Action? Resumed { add { } remove { } }
        public event Action? LowOnMemory { add { } remove { } }
        public event Action? Resized;
        public event Action? KeymapChanged { add { } remove { } }
        public event Action<string>? DragDrop;
        public event Action<WindowState>? WindowStateChanged;

        public void SetupWindow(FrameworkConfigManager config)
        {
            config.BindWith(FrameworkSetting.WindowMode, WindowMode);

            // Browsers only allow entering fullscreen in response to user interaction, so this can't be restored from the last session.
            WindowMode.Value = Configuration.WindowMode.Windowed;
            WindowMode.BindValueChanged(e =>
            {
                bool fullscreen = e.NewValue != Configuration.WindowMode.Windowed;
                if (fullscreen != isFullscreen)
                    Js.SetFullscreen(fullscreen);
            });
        }

        public void Create()
        {
            processEvents();
            graphicsSurface.Initialise();
        }

        /// <summary>
        /// Does not block, as a browser needs control returned to it. Each frame is started by <see cref="RunFrame"/> instead.
        /// </summary>
        public void Run() => isRunning = true;

        private bool isRunning;

        public void RunFrame()
        {
            if (!isRunning)
                return;

            processEvents();
            Update?.Invoke();
        }

        public void OnDraw()
        {
        }

        public void Close()
        {
            isRunning = false;
            Exited?.Invoke();
        }

        public void RequestExit() => ExitRequested?.Invoke();

        public void Dispose()
        {
        }

        #endregion

        #region Events

        public event Action<JoystickButton>? JoystickButtonDown;
        public event Action<JoystickButton>? JoystickButtonUp;
        public event Action<JoystickAxisSource, float>? JoystickAxisChanged;
        public event Action<Touch>? TouchDown;
        public event Action<Touch>? TouchUp;
        public event Action<Vector2>? MouseMove;
        public event Action<Vector2>? MouseMoveRelative { add { } remove { } }
        public event Action<MouseButton>? MouseDown;
        public event Action<MouseButton>? MouseUp;
        public event Action<Vector2, bool>? MouseWheel;
        public event Action<Key>? KeyDown;
        public event Action<Key>? KeyUp;
        public event Action<string>? TextInput;
        public event TextEditingDelegate? TextEditing;

        private void processEvents()
        {
            double[] events = Js.TakeEvents();
            if (events.Length == 0)
                return;

            string[] strings = Js.TakeStrings();

            for (int i = 0; i < events.Length; i += WebEvent.FIELDS)
            {
                handleEvent(new WebEvent((WebEventType)(int)events[i], events[i + 1], events[i + 2], events[i + 3], events[i + 4], events[i + 5], events[i + 6]), strings);
            }
        }

        private void handleEvent(WebEvent e, string[] strings)
        {
            switch (e.Type)
            {
                case WebEventType.Resize:
                    handleResize(e);
                    break;

                case WebEventType.Focus:
                    isActive.Value = e.A != 0;
                    break;

                case WebEventType.CursorInWindow:
                    cursorInWindow.Value = e.A != 0;
                    break;

                case WebEventType.MouseMove:
                    MouseMove?.Invoke(new Vector2((float)e.A, (float)e.B) * Scale);
                    break;

                case WebEventType.MouseDown:
                    MouseDown?.Invoke(toMouseButton(e.A));
                    break;

                case WebEventType.MouseUp:
                    MouseUp?.Invoke(toMouseButton(e.A));
                    break;

                case WebEventType.MouseWheel:
                    MouseWheel?.Invoke(new Vector2((float)e.A, (float)e.B), e.C != 0);
                    break;

                case WebEventType.KeyDown:
                    CapsLockPressed = e.B != 0;
                    if (WebKeyMap.TryGet(strings[(int)e.A], out var down))
                        KeyDown?.Invoke(down);
                    break;

                case WebEventType.KeyUp:
                    CapsLockPressed = e.B != 0;
                    if (WebKeyMap.TryGet(strings[(int)e.A], out var up))
                        KeyUp?.Invoke(up);
                    break;

                case WebEventType.TouchDown:
                    if (getTouchSource((int)e.A) is TouchSource downSource)
                        TouchDown?.Invoke(new Touch(downSource, new Vector2((float)e.B, (float)e.C) * Scale));
                    break;

                case WebEventType.TouchUp:
                    if (touches.Remove((int)e.A, out var upSource))
                        TouchUp?.Invoke(new Touch(upSource, new Vector2((float)e.B, (float)e.C) * Scale));
                    break;

                case WebEventType.Text:
                    TextInput?.Invoke(strings[(int)e.A]);
                    break;

                case WebEventType.TextEditing:
                    TextEditing?.Invoke(strings[(int)e.A], (int)e.B, (int)e.C);
                    break;

                case WebEventType.Fullscreen:
                    isFullscreen = e.A != 0;
                    WindowMode.Value = isFullscreen ? Configuration.WindowMode.Fullscreen : Configuration.WindowMode.Windowed;
                    WindowStateChanged?.Invoke(WindowState);
                    break;

                case WebEventType.FileDropped:
                    DragDrop?.Invoke(strings[(int)e.A]);
                    break;

                case WebEventType.FilePicked:
                    FilePicked?.Invoke((int)e.B, strings[(int)e.A]);
                    break;

                case WebEventType.ClipboardText:
                    ClipboardText = strings[(int)e.A];
                    ClipboardImage = null;
                    break;

                case WebEventType.ClipboardImage:
                    ClipboardImage = strings[(int)e.A];
                    ClipboardText = null;
                    break;

                case WebEventType.JoystickAxis:
                    JoystickAxisChanged?.Invoke(JoystickAxisSource.Axis1 + (int)e.A, (float)e.B);
                    break;

                case WebEventType.JoystickButton:
                    if (e.B != 0)
                        JoystickButtonDown?.Invoke(JoystickButton.FirstButton + (int)e.A);
                    else
                        JoystickButtonUp?.Invoke(JoystickButton.FirstButton + (int)e.A);
                    break;
            }
        }

        private static MouseButton toMouseButton(double button) => (int)button switch
        {
            0 => MouseButton.Left,
            1 => MouseButton.Middle,
            2 => MouseButton.Right,
            3 => MouseButton.Button1,
            _ => MouseButton.Button2,
        };

        private TouchSource? getTouchSource(int id)
        {
            if (touches.TryGetValue(id, out var existing))
                return existing;

            for (var source = TouchSource.Touch1; source <= TouchSource.Touch10; source++)
            {
                if (touches.ContainsValue(source))
                    continue;

                return touches[id] = source;
            }

            return null;
        }

        #endregion

        #region Size and display

        private readonly Bindable<DisplayMode> currentDisplayMode = new Bindable<DisplayMode>();

        public Size Size { get; private set; } = new Size(1280, 720);
        public float Scale { get; private set; } = 1;
        public Size ClientSize { get; private set; } = new Size(1280, 720);
        public Size MinSize { get; set; }
        public Size MaxSize { get; set; }
        public bool Resizable { get; set; } = true;
        public Point Position => Point.Empty;
        public bool PositionAccurate => false;

        public ImmutableArray<Display> Displays { get; private set; } = ImmutableArray<Display>.Empty;
        public event Action<IEnumerable<Display>>? DisplaysChanged;
        public Display PrimaryDisplay => CurrentDisplayBindable.Value;
        public Bindable<Display> CurrentDisplayBindable { get; } = new Bindable<Display>();
        public IBindable<DisplayMode> CurrentDisplayMode => currentDisplayMode;

        public BindableSafeArea SafeAreaPadding { get; } = new BindableSafeArea();
        public IBindable<MarginPadding> BorderSize { get; } = new Bindable<MarginPadding>();

        private void handleResize(WebEvent e)
        {
            Size = new Size((int)e.A, (int)e.B);
            Scale = (float)e.C;

            // Not derived from the above, because rounding could leave it one pixel off the size at which the canvas is displayed, blurring everything.
            ClientSize = new Size(Math.Max(1, (int)Math.Round(e.A * e.C)), Math.Max(1, (int)Math.Round(e.B * e.C)));
            Js.ResizeCanvas(ClientSize.Width, ClientSize.Height);

            var mode = new DisplayMode(null, new Size((int)e.D, (int)e.E), 24, (float)e.F, 0);

            if (Displays.IsEmpty || mode != currentDisplayMode.Value)
            {
                var bounds = new Rectangle(Point.Empty, mode.Size);
                var display = new Display(0, "Browser", bounds, bounds, [mode]);
                Displays = [display];
                CurrentDisplayBindable.Value = display;
                currentDisplayMode.Value = mode;
                DisplaysChanged?.Invoke(Displays);
            }

            Resized?.Invoke();
        }

        #endregion

        #region State

        private bool isFullscreen;

        private readonly BindableBool isActive = new BindableBool(true);
        private readonly BindableBool cursorInWindow = new BindableBool();

        public IBindable<bool> IsActive => isActive;
        public IBindable<bool> CursorInWindow => cursorInWindow;
        public bool Focused => isActive.Value;

        public Bindable<CursorState> CursorStateBindable { get; } = new Bindable<CursorState>();

        public CursorState CursorState
        {
            get => CursorStateBindable.Value;
            set => CursorStateBindable.Value = value;
        }

        public RectangleF? CursorConfineRect { get; set; }

        public WindowMode DefaultWindowMode => Configuration.WindowMode.Windowed;
        public IEnumerable<WindowMode> SupportedWindowModes => [Configuration.WindowMode.Windowed, Configuration.WindowMode.Fullscreen];
        public Bindable<WindowMode> WindowMode { get; } = new Bindable<WindowMode>();

        public WindowState WindowState
        {
            get => isFullscreen ? WindowState.Fullscreen : WindowState.Normal;
            set => WindowMode.Value = value is WindowState.Fullscreen or WindowState.FullscreenBorderless
                ? Configuration.WindowMode.Fullscreen
                : Configuration.WindowMode.Windowed;
        }

        public void CycleMode() => WindowMode.Value = isFullscreen ? Configuration.WindowMode.Windowed : Configuration.WindowMode.Fullscreen;

        private string title = string.Empty;

        public string Title
        {
            get => title;
            set => Js.SetTitle(title = value);
        }

        public void EnableScreenSuspension() => Js.SetWakeLock(false);
        public void DisableScreenSuspension() => Js.SetWakeLock(true);

        #endregion

        #region Input state

        public bool CapsLockPressed { get; private set; }
        public bool KeyboardAttached => true;
        public bool MouseAutoCapture { set { } }

        // Would require pointer lock, which browsers accompany with a notification and take away on pressing escape.
        public bool RelativeMouseMode
        {
            get => false;
            set { }
        }

        public void UpdateMousePosition(Vector2 position)
        {
        }

        public void StartTextInput(TextInputProperties properties)
            => Js.StartTextInput(properties.Type.IsPassword() ? "password" : properties.Type.IsNumerical() ? "decimal" : "text", properties.AllowIme && properties.Type.SupportsIme());

        public void StopTextInput() => Js.StopTextInput();
        public void SetTextInputRect(RectangleF rectangle) => Js.SetTextInputRect(rectangle.X / Scale, rectangle.Y / Scale, rectangle.Width / Scale, rectangle.Height / Scale);
        public void ResetIme() => Js.ResetIme();

        #endregion

        #region Not applicable to browsers

        public void Raise()
        {
        }

        public void Hide()
        {
        }

        public void Show()
        {
        }

        public void Flash(bool flashUntilFocused = false)
        {
        }

        public void CancelFlash()
        {
        }

        public void SetIconFromStream(Stream imageStream)
        {
        }

        public Point PointToClient(Point point) => point;
        public Point PointToScreen(Point point) => point;

        #endregion
    }

    internal class WebGraphicsSurface : IGraphicsSurface, IOpenGLGraphicsSurface
    {
        private readonly WebWindow window;

        public WebGraphicsSurface(WebWindow window)
        {
            this.window = window;
        }

        public IntPtr WindowHandle => IntPtr.Zero;
        public GraphicsSurfaceType Type => GraphicsSurfaceType.OpenGL;
        public Size GetDrawableSize() => window.ClientSize;

        public void Initialise()
        {
            WindowContext = Js.CreateContext();
            if (WindowContext == IntPtr.Zero)
                throw new InvalidOperationException("WebGL 2 is not available.");
        }

        // Always synchronised by nature. Reporting so would however make the host wait for the GPU each frame, which is not needed here.
        public bool VerticalSync { get => false; set { } }

        public IntPtr WindowContext { get; private set; }
        public IntPtr CurrentContext => WindowContext;
        public int? BackbufferFramebuffer => null;

        // The canvas is presented on returning to the browser, and there's only ever one context.
        public void SwapBuffers() => osuTK.Graphics.ES30.GL.Submit();

        public void CreateContext()
        {
        }

        public void MakeCurrent(IntPtr context)
        {
        }

        public void ClearCurrent()
        {
        }

        public void DeleteContext(IntPtr context)
        {
        }

        public IntPtr GetProcAddress(string symbol) => IntPtr.Zero;
    }
}

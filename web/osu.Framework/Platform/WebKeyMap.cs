using System.Collections.Generic;
using osuTK.Input;

namespace osu.Framework.Platform.Web
{
    /// <summary>Physical keys, as named by <c>KeyboardEvent.code</c>.</summary>
    internal static class WebKeyMap
    {
        private static readonly Dictionary<string, Key> map = new Dictionary<string, Key>
        {
            ["ShiftLeft"] = Key.ShiftLeft,
            ["ShiftRight"] = Key.ShiftRight,
            ["ControlLeft"] = Key.ControlLeft,
            ["ControlRight"] = Key.ControlRight,
            ["AltLeft"] = Key.AltLeft,
            ["AltRight"] = Key.AltRight,
            ["MetaLeft"] = Key.WinLeft,
            ["MetaRight"] = Key.WinRight,
            ["OSLeft"] = Key.WinLeft,
            ["OSRight"] = Key.WinRight,
            ["ContextMenu"] = Key.Menu,
            ["ArrowUp"] = Key.Up,
            ["ArrowDown"] = Key.Down,
            ["ArrowLeft"] = Key.Left,
            ["ArrowRight"] = Key.Right,
            ["Enter"] = Key.Enter,
            ["Escape"] = Key.Escape,
            ["Space"] = Key.Space,
            ["Tab"] = Key.Tab,
            ["Backspace"] = Key.BackSpace,
            ["Insert"] = Key.Insert,
            ["Delete"] = Key.Delete,
            ["PageUp"] = Key.PageUp,
            ["PageDown"] = Key.PageDown,
            ["Home"] = Key.Home,
            ["End"] = Key.End,
            ["CapsLock"] = Key.CapsLock,
            ["ScrollLock"] = Key.ScrollLock,
            ["PrintScreen"] = Key.PrintScreen,
            ["Pause"] = Key.Pause,
            ["NumLock"] = Key.NumLock,
            ["NumpadDivide"] = Key.KeypadDivide,
            ["NumpadMultiply"] = Key.KeypadMultiply,
            ["NumpadSubtract"] = Key.KeypadSubtract,
            ["NumpadAdd"] = Key.KeypadAdd,
            ["NumpadDecimal"] = Key.KeypadDecimal,
            ["NumpadEnter"] = Key.KeypadEnter,
            ["Backquote"] = Key.Tilde,
            ["Minus"] = Key.Minus,
            ["Equal"] = Key.Plus,
            ["BracketLeft"] = Key.BracketLeft,
            ["BracketRight"] = Key.BracketRight,
            ["Semicolon"] = Key.Semicolon,
            ["Quote"] = Key.Quote,
            ["Comma"] = Key.Comma,
            ["Period"] = Key.Period,
            ["Slash"] = Key.Slash,
            ["Backslash"] = Key.BackSlash,
            ["IntlBackslash"] = Key.NonUSBackSlash,
            ["AudioVolumeMute"] = Key.Mute,
            ["AudioVolumeUp"] = Key.VolumeUp,
            ["AudioVolumeDown"] = Key.VolumeDown,
            ["MediaPlayPause"] = Key.PlayPause,
            ["MediaStop"] = Key.Stop,
            ["MediaTrackNext"] = Key.TrackNext,
            ["MediaTrackPrevious"] = Key.TrackPrevious,
        };

        static WebKeyMap()
        {
            for (int i = 0; i < 26; i++)
                map[$"Key{(char)('A' + i)}"] = Key.A + i;

            for (int i = 0; i < 10; i++)
            {
                map[$"Digit{i}"] = Key.Number0 + i;
                map[$"Numpad{i}"] = Key.Keypad0 + i;
            }

            for (int i = 1; i <= 24; i++)
                map[$"F{i}"] = Key.F1 + (i - 1);
        }

        public static bool TryGet(string code, out Key key) => map.TryGetValue(code, out key);
    }
}

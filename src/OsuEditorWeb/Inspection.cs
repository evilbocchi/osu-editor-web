using System;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Video;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Browser;
using osu.Game.Screens;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Play;

namespace OsuEditorWeb
{
    /// <summary>
    /// Lets tests/browser look at what's going on. Available as <c>exports.OsuEditorWeb.Inspection</c> in the worker when using <c>?debug</c>.
    /// </summary>
    internal static partial class Inspection
    {
        internal static WebOsuGame? Game;

        /// <returns>The current state of the game, as JSON.</returns>
        [JSExport]
        internal static string Describe()
        {
            if (Game?.IsLoaded != true)
                return "[]";

            var screen = Game.CurrentScreen as OsuScreen;
            var working = Game.CurrentBeatmap;
            var editor = screen as Editor;
            var player = screen as Player;
            var beatmap = editor?.ChildrenOfType<EditorBeatmap>().FirstOrDefault();
            var clock = editor?.ChildrenOfType<EditorClock>().FirstOrDefault();
            var gameplayClock = player?.ChildrenOfType<GameplayClockContainer>().FirstOrDefault();

            var values = new object?[]
            {
                screen?.IsLoaded == true ? screen.GetType().Name : string.Empty,
                working.Metadata.Title,
                working.BeatmapInfo.DifficultyName,
                working.BeatmapInfo.Ruleset.ShortName,
                Game.Dependencies.Get(typeof(BeatmapManager)) is BeatmapManager manager ? manager.GetAllUsableBeatmapSets().Count(s => !s.Protected) : 0,
                beatmap?.HitObjects.Count ?? 0,
                clock?.CurrentTime ?? gameplayClock?.CurrentTime ?? 0,
                clock?.IsRunning ?? gameplayClock?.IsRunning ?? false,
                clock?.TrackLength ?? 0,
                WebEditor.UnsavedChanges.Value,
                editor?.ChildrenOfType<EditorScreen>().FirstOrDefault(s => s.State.Value == Visibility.Visible)?.Type.ToString(),
                Game.ChildrenOfType<Video>().Sum(v => v.FramesProcessed),
                // Real time as of the same frame as the editor's, so that the two can be compared however long ago that frame was.
                Game.Clock.CurrentTime,
            };

            return $"[{string.Join(',', values.Select(toJson))}]";
        }

        /// <returns>The centre of the text shown, as "x,y" in pixels, or nothing if there is no such text in view.</returns>
        [JSExport]
        internal static string Find(string text)
        {
            var found = Game?.ChildrenOfType<SpriteText>().LastOrDefault(s => string.Equals(s.Current.Value, text, StringComparison.OrdinalIgnoreCase) && isVisible(s));
            var centre = found?.ScreenSpaceDrawQuad.Centre;
            return centre == null ? string.Empty : FormattableString.Invariant($"{centre.Value.X},{centre.Value.Y}");
        }

        private static bool isVisible(Drawable drawable)
        {
            var centre = drawable.ScreenSpaceDrawQuad.Centre;

            for (Drawable? d = drawable; d != null; d = d.Parent)
            {
                if (!d.IsLoaded || !d.IsPresent || d.Alpha < 0.3f || (d is CompositeDrawable { Masking: true } && !d.ScreenSpaceDrawQuad.Contains(centre)))
                    return false;
            }

            return true;
        }

        private static string toJson(object? value) => value switch
        {
            null => "null",
            string s => $"\"{JsonEncodedText.Encode(s)}\"",
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => throw new ArgumentException($"Unexpected type {value.GetType()}."),
        };
    }
}

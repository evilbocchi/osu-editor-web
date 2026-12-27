using System;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Screens;
using osu.Game.Screens.Edit;
using osu.Game.Screens.Menu;

namespace osu.Game.Browser
{
    /// <summary>
    /// What a mapper may want to do from anywhere.
    /// </summary>
    public partial class WebActions : Component
    {
        [Resolved]
        private OsuGame game { get; set; } = null!;

        [Resolved]
        private Bindable<WorkingBeatmap> beatmap { get; set; } = null!;

        private ISystemFileSelector? selector;

        [BackgroundDependencyLoader]
        private void load(GameHost host)
        {
            string[] extensions = game.HandledExtensions.Concat(["olz", "osr"]).Distinct().ToArray();
            selector = host.CreateSystemFileSelector(extensions);

            if (selector != null)
                selector.Selected += file => Task.Run(() => game.Import(file.FullName));
        }

        /// <summary>Lets the user choose files to import.</summary>
        public void Import() => selector?.Present();

        /// <summary>Shows beatmaps which can be downloaded.</summary>
        public void Browse() => game.SearchBeatmapSet(string.Empty);

        /// <summary>Opens the editor with a new beatmap.</summary>
        public void CreateBeatmap() => game.PerformFromScreen(screen =>
        {
            beatmap.SetDefault();
            screen.Push(new EditorLoader());
        }, [typeof(MainMenu), typeof(EditorSongSelect)]);

        internal static void AddGettingStarted(LinkFlowContainer text, WebActions? actions)
        {
            text.AddParagraph("Drop beatmaps (.osz) anywhere to add them, or ");
            text.AddLink("choose files", () => actions?.Import());
            text.AddText(".");
            text.AddParagraph(string.Empty);
            text.AddParagraph("To find some online, ");
            text.AddLink("browse beatmaps", () => actions?.Browse());
            text.AddText(".");
            text.AddParagraph(string.Empty);
            text.AddParagraph("To start from scratch, ");
            text.AddLink("create a new beatmap", () => actions?.CreateBeatmap());
            text.AddText(".");
        }

        protected override void Dispose(bool isDisposing)
        {
            selector?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}

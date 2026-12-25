using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Screens;
using osu.Game.Screens.Menu;

namespace osu.Game.Browser
{
    public partial class WebLoader : Loader
    {
        protected override OsuScreen CreateLoadableScreen() => new WebIntro();
    }

    /// <summary>
    /// Continues to the menu right away, as this is a tool more than it is a game. Can't be left out, as it's what the menu's
    /// music comes from, and as upstream doesn't allow for much to be done before there is one.
    /// </summary>
    public partial class WebIntro : IntroScreen
    {
        // Those of IntroCircles.
        protected override string BeatmapHash => "3c8b1fcc9434dbb29e2fb613d3b9eada9d7bb6c125ceb32396c3b53437280c83";
        protected override string BeatmapFile => "circles.osz";

        public WebIntro()
            : base(() => new WebMainMenu())
        {
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            if (resuming)
                return;

            PrepareMenuLoad();
            LoadMenu();
        }
    }

    public partial class WebMainMenu : MainMenu
    {
        [Resolved]
        private WebActions actions { get; set; } = null!;

        [Resolved]
        private BeatmapStore beatmapStore { get; set; } = null!;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            Buttons.OnEditBeatmap = () => this.Push(new EditorSongSelect());
            Buttons.OnBeatmapListing = () => actions.Import();
        }

        protected override void LogoArriving(OsuLogo logo, bool resuming)
        {
            base.LogoArriving(logo, resuming);

            // Mapping is what this is for, while everything else is still one step away.
            if (!resuming)
                pushSongSelect();
        }

        private void pushSongSelect() => Schedule(() =>
        {
            if (beatmapStore is RealmDetachedBeatmapStore { Populated: false })
                pushSongSelect();
            else if (this.IsCurrentScreen())
                this.Push(new EditorSongSelect());
        });
    }
}

using System.Runtime.InteropServices.JavaScript;
using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Game;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Online;
using osu.Game.Online.API;
using osu.Game.Screens;
using osu.Game.Browser;

namespace OsuEditorWeb
{
    public partial class WebOsuGame : OsuGame
    {
        private DependencyContainer dependencies = null!;

        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            => dependencies = new DependencyContainer(base.CreateChildDependencies(parent));

        public override EndpointConfiguration CreateEndpoints() => new OfflineEndpointConfiguration();

        public override void SetHost(GameHost host)
        {
            base.SetHost(host);
            API = new OfflineAPIAccess(LocalConfig);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            // These lead to what's only available online.
            LocalConfig.SetValue(OsuSetting.ShowFirstRunSetup, false);
            LocalConfig.SetValue(OsuSetting.ShowMobileDisclaimer, false);
            Dependencies.Get<SessionStatics>().SetValue(Static.LoginOverlayDisplayed, true);

            Add((OfflineAPIAccess)API);

            var actions = new WebActions();
            dependencies.Cache(actions);
            Add(actions);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            WebEditor.UnsavedChanges.BindValueChanged(unsaved => Js.SetUnsavedChanges(unsaved.NewValue), true);
        }

        internal IScreen? CurrentScreen => ScreenStack?.CurrentScreen;
        internal WorkingBeatmap CurrentBeatmap => Beatmap.Value;

        protected override Loader CreateLoader() => new WebLoader();

        protected override void ScreenChanged(IOsuScreen? current, IOsuScreen? newScreen)
        {
            base.ScreenChanged(current, newScreen);

            if (newScreen is EditorSongSelect)
                Js.Ready();
        }
    }

    internal static partial class Js
    {
        [JSImport("game.setUnsavedChanges", "osu-web")]
        public static partial void SetUnsavedChanges(bool unsaved);

        /// <summary>Called once there's something for the user to interact with.</summary>
        [JSImport("game.ready", "osu-web")]
        public static partial void Ready();
    }
}

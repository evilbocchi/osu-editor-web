using osu.Framework.Allocation;
using osu.Framework.Platform;
using osu.Game;
using osu.Game.Online.API;

namespace OsuEditorWeb
{
    public partial class WebOsuGame : OsuGame
    {
        public override void SetHost(GameHost host)
        {
            base.SetHost(host);
            API = new OfflineAPIAccess(LocalConfig);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Add((OfflineAPIAccess)API);
        }
    }
}

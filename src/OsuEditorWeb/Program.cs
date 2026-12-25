using System;
using System.Runtime.InteropServices.JavaScript;
using osu.Framework;
using osu.Framework.IO.Stores;
using osu.Framework.Platform.Web;
using osu.Game;
using osu.Game.Rulesets.Catch;
using osu.Game.Rulesets.Mania;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Taiko;

namespace OsuEditorWeb
{
    public static partial class Program
    {
        private static WebGameHost? host;

        public static void Main()
        {
            // Same as osu.Desktop.
            AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", TimeSpan.FromMilliseconds(1000));

            WebResources.RegisterSatelliteAssemblies();

            // Rulesets are discovered by looking at which assemblies are loaded.
            foreach (var ruleset in new[] { typeof(OsuRuleset), typeof(TaikoRuleset), typeof(CatchRuleset), typeof(ManiaRuleset) })
                GC.KeepAlive(ruleset.Assembly.GetName());

            host = new WebGameHost("osu", new HostOptions { FriendlyGameName = OsuGameBase.GAME_NAME });
            host.Run(new WebOsuGame());
        }

        /// <summary>Called for each frame of the display.</summary>
        [JSExport]
        internal static void RunFrame() => host!.RunFrame();
    }
}

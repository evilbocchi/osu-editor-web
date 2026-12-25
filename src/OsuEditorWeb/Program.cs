using System;
using System.IO;
using System.IO.Compression;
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

            // Errors here are most likely not upstream's fault, so must not be sent to them.
            Environment.SetEnvironmentVariable("OSU_DISABLE_ERROR_REPORTING", "1");

            WebResources.RegisterSatelliteAssemblies();

            // Rulesets are discovered by looking at which assemblies are loaded.
            foreach (var ruleset in new[] { typeof(OsuRuleset), typeof(TaikoRuleset), typeof(CatchRuleset), typeof(ManiaRuleset) })
                GC.KeepAlive(ruleset.Assembly.GetName());

            host = new WebGameHost("osu", new HostOptions { FriendlyGameName = OsuGameBase.GAME_NAME });
            host.Run(Inspection.Game = new WebOsuGame());
        }

        /// <summary>Called for each frame of the display.</summary>
        [JSExport]
        internal static void RunFrame() => host!.RunFrame();

        /// <summary>Decompresses a gzip-encoded resource part when fetched synchronously on demand.</summary>
        [JSExport]
        internal static byte[] Decompress(byte[] compressed)
        {
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress))
                gzip.CopyTo(output);
            return output.ToArray();
        }
    }
}

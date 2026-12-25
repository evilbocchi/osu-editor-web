using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.IEnumerableExtensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics.Sprites;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Localisation;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Select;

namespace osu.Game.Browser
{
    /// <summary>
    /// The usual song select, except that selecting a beatmap opens it in the editor.
    /// </summary>
    public partial class EditorSongSelect : SoloSongSelect
    {
        [Resolved]
        private WebActions actions { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        protected override void OnStart() => Edit(Beatmap.Value.BeatmapInfo);

        public override IEnumerable<OsuMenuItem> GetForwardActions(BeatmapInfo beatmap)
        {
            var items = base.GetForwardActions(beatmap).ToList();

            // Upstream begins with playing, followed by editing.
            var play = new OsuMenuItem(ButtonSystemStrings.Play.ToSentence(), MenuItemType.Standard, () => SelectAndRun(beatmap, base.OnStart)) { Icon = FontAwesome.Solid.Play };
            var edit = new OsuMenuItem(ButtonSystemStrings.Edit.ToSentence(), MenuItemType.Highlighted, () => Edit(beatmap)) { Icon = FontAwesome.Solid.PencilAlt };
            return items.Skip(2).Prepend(play).Prepend(edit);
        }

        public override IReadOnlyList<ScreenFooterButton> CreateFooterButtons() => base.CreateFooterButtons().Where(button => button is not FooterButtonMods).Concat(
        [
            new ScreenFooterButton
            {
                Text = "New",
                Icon = FontAwesome.Solid.Plus,
                AccentColour = colours.Lime1,
                Action = () => actions.CreateBeatmap(),
            },
            new ScreenFooterButton
            {
                Text = "Import",
                Icon = FontAwesome.Solid.FileImport,
                AccentColour = colours.Orange1,
                Action = () => actions.Import(),
            },
        ]).ToArray();
    }
}

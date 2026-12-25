// Replaces upstream's file browser, which could only show the storage of the game, with the browser's own.
// This is used for choosing the song, background and video of a beatmap, as well as for its hitsounds.

using System.IO;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Platform;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osuTK;

namespace osu.Game.Graphics.UserInterfaceV2
{
    public partial class OsuFileSelector : CompositeDrawable
    {
        public readonly Bindable<FileInfo?> CurrentFile = new Bindable<FileInfo?>();
        public readonly Bindable<DirectoryInfo?> CurrentPath = new Bindable<DirectoryInfo?>();

        private readonly string[]? validFileExtensions;
        private ISystemFileSelector? selector;

        public OsuFileSelector(string? initialPath = null, string[]? validFileExtensions = null)
        {
            this.validFileExtensions = validFileExtensions;
        }

        [BackgroundDependencyLoader]
        private void load(GameHost host, OverlayColourProvider colourProvider)
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = colourProvider.Background5,
                },
                new FillFlowContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(20),
                    Children = new Drawable[]
                    {
                        new SpriteIcon
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Icon = FontAwesome.Solid.FolderOpen,
                            Size = new Vector2(40),
                            Colour = colourProvider.Light1,
                        },
                        new RoundedButton
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Width = 200,
                            Text = "Choose a file",
                            Action = () => selector?.Present(),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            Text = validFileExtensions == null ? string.Empty : string.Join(", ", validFileExtensions),
                            Colour = colourProvider.Foreground1,
                        },
                    },
                },
            };

            selector = host.CreateSystemFileSelector(validFileExtensions ?? []);

            if (selector != null)
                selector.Selected += file => Schedule(() => CurrentFile.Value = file);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            // Saves a click. The button is there for browsers which don't allow this, and for changing one's mind.
            selector?.Present();
        }

        protected override void Dispose(bool isDisposing)
        {
            selector?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}

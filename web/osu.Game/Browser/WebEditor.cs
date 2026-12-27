using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Screens.Edit;

namespace osu.Game.Browser
{
    /// <summary>
    /// Keeps track of unsaved changes, for the page to ask before being closed, and lets beatmaps be synced with a folder.
    /// </summary>
    public partial class WebEditor : Editor
    {
        /// <summary>Whether something would be lost if the page was closed.</summary>
        public static readonly BindableBool UnsavedChanges = new BindableBool();

        private const double check_interval = 1000;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        private readonly FolderSync folder;

        public WebEditor(EditorLoader loader)
            : base(loader)
        {
            folder = new FolderSync(this);
        }

        internal bool HasChanges => HasUnsavedChanges;

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Scheduler.AddDelayed(() => UnsavedChanges.Value = HasUnsavedChanges || folder.IsBehind, check_interval, true);

            AddInternal(folder);
            folder.Description.BindValueChanged(description => ExternalEditMenuItem.Text.Value = description.NewValue, true);
            Saved += folder.Saved;
        }

        // Others can't get to the browser's storage, so this is how to use another editor.
        protected override void EditExternally() => folder.Toggle();

        internal bool TrySave()
        {
            if (MutationTracker.InProgress.Value)
                return false;

            using (MutationTracker.BeginOperation())
                return Save();
        }

        /// <summary>Shows what is stored, after it has been changed by something else than this editor.</summary>
        internal void Reload(BeatmapInfo info)
        {
            // This is what leaving the editor continues with, and the difficulty from before may not exist any more.
            Beatmap.Value = beatmapManager.GetWorkingBeatmap(info, true);
            SwitchToDifficulty(info);
        }

        protected override void Dispose(bool isDisposing)
        {
            UnsavedChanges.Value = false;
            base.Dispose(isDisposing);
        }
    }
}

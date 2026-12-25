using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Game.Screens.Edit;

namespace osu.Game.Browser
{
    /// <summary>
    /// Keeps track of unsaved changes, for the page to ask before being closed.
    /// </summary>
    public partial class WebEditor : Editor
    {
        /// <summary>Whether something would be lost if the page was closed.</summary>
        public static readonly BindableBool UnsavedChanges = new BindableBool();

        private const double check_interval = 1000;

        public WebEditor(EditorLoader loader)
            : base(loader)
        {
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Scheduler.AddDelayed(() => UnsavedChanges.Value = HasUnsavedChanges, check_interval, true);
        }

        protected override void Dispose(bool isDisposing)
        {
            UnsavedChanges.Value = false;
            base.Dispose(isDisposing);
        }
    }
}

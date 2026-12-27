using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.OSD;
using osu.Game.Screens.Edit;

namespace osu.Game.Browser
{
    /// <summary>
    /// Keeps the files of the beatmap being edited the same as those in a folder on the user's computer, in both directions.
    /// What has changed where is found out by <c>src/OsuEditorWeb/wwwroot/js/folder.js</c>.
    /// </summary>
    /// <remarks>
    /// Changes only go either way while there's nothing unsaved, so there is always a file for everything which could get lost.
    /// </remarks>
    public partial class FolderSync : Component
    {
        private const string backups = "osu-editor-web backups";

        private const double interval = 1000;
        private const double interval_waiting = 250;

        /// <summary>What the user has been told about already, as this is recreated each time the editor changes to another difficulty.</summary>
        private static readonly HashSet<string> notified = new HashSet<string>();

        /// <summary>What to show in the menu.</summary>
        public readonly Bindable<string> Description = new Bindable<string>("Sync with folder...");

        /// <summary>Whether what was saved last still has to be written to the folder.</summary>
        public bool IsBehind { get; private set; }

        private readonly WebEditor editor;

        [Resolved]
        private EditorBeatmap editorBeatmap { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmaps { get; set; } = null!;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved]
        private INotificationOverlay? notifications { get; set; }

        [Resolved]
        private IDialogOverlay? dialogs { get; set; }

        [Resolved]
        private OnScreenDisplay? display { get; set; }

        private State state;
        private string folder = string.Empty;

        private bool isBusy;

        /// <summary>Whether something has happened since the last time that both sides were compared.</summary>
        private bool isOutdated;

        private bool isPostponed;
        private bool isResolving;

        /// <summary>What couldn't be loaded last, although nothing was wrong with any file by itself.</summary>
        private string? failedChanges;

        private ScheduledDelegate? next;

        public FolderSync(WebEditor editor)
        {
            this.editor = editor;
        }

        private Guid set => editorBeatmap.BeatmapInfo.BeatmapSet!.ID;

        private string setId => set.ToString();

        private bool canApply => !editor.HasChanges && !editorBeatmap.TransactionActive;

        protected override void LoadComplete()
        {
            base.LoadComplete();

            run(Js.Open(setId), answer =>
            {
                change(answer);
                if (state == State.Locked)
                    askToUnlock($"Click here to keep syncing this beatmap with the folder \"{folder}\".");
            });
        }

        /// <summary>Starts, continues or stops, depending on what is the case now.</summary>
        public void Toggle()
        {
            switch (state)
            {
                case State.None when !Js.IsSupported():
                    notify("This browser can't give websites access to a folder. To sync with one, use Chrome, Edge or Opera on a computer.", true);
                    break;

                case State.None when editor.HasChanges || getFiles().Count == 0:
                    dialogs?.Push(new SaveRequiredPopupDialog(() =>
                    {
                        if (editor.TrySave())
                            choose();
                    }));
                    break;

                case State.None:
                    choose();
                    break;

                case State.Locked:
                    unlock();
                    break;

                default:
                    stop();
                    break;
            }
        }

        /// <summary>To be called after saving, for it to arrive in the folder right away.</summary>
        public void Saved()
        {
            isPostponed = false;
            failedChanges = null;

            switch (state)
            {
                case State.Ready:
                    IsBehind = true;
                    sync();
                    break;

                case State.Locked:
                    IsBehind = true;
                    askToUnlock($"This was saved in the browser, but not to the folder \"{folder}\". Click here to allow access to it again.", true);
                    break;
            }
        }

        private void choose() => run(Js.Choose(setId, serialise(getFiles())), answer =>
        {
            switch (answer.State)
            {
                case "cancelled":
                    return;

                case "other":
                    notify($"There's another beatmap in \"{answer.Folder}\". Choose an empty folder, or the one which this beatmap is in.", true);
                    return;
            }

            notified.RemoveWhere(n => n.StartsWith(setId, StringComparison.Ordinal));
            change(answer);
            notify($"Syncing with \"{folder}\". Saving writes to it, and changes to the files in it show up here."
                   + (answer.Ignored > 0 ? " What was in there before is left alone." : string.Empty), false);
        });

        private void unlock() => run(Js.Unlock(setId), answer =>
        {
            change(answer);

            if (state == State.Locked)
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = $"There's no access to the folder \"{folder}\". Click here to stop syncing with it for good.",
                    Icon = FontAwesome.Solid.FolderOpen,
                    Activated = () =>
                    {
                        if (state == State.Locked)
                            stop();
                        return true;
                    },
                });
            }
        });

        private void stop() => run(Js.Stop(setId), _ =>
        {
            show("Stopped syncing", folder);
            change(new Answer { State = "none" });
        });

        private void change(Answer answer)
        {
            state = answer.State switch
            {
                "none" => State.None,
                "locked" => State.Locked,
                _ => State.Ready,
            };
            folder = answer.Folder ?? folder;
            Description.Value = state switch
            {
                State.None => "Sync with folder...",
                State.Locked => $"Continue syncing with \"{folder}\"",
                _ => $"Stop syncing with \"{folder}\"",
            };

            if (state == State.Ready)
                sync();
            else if (state == State.None)
                IsBehind = false;
        }

        private void sync()
        {
            next?.Cancel();

            if (state != State.Ready)
                return;

            if (isBusy)
            {
                isOutdated = true;
                return;
            }

            var files = getFiles();

            if (files.Count == 0 || !editor.IsCurrentScreen())
            {
                next = Scheduler.AddDelayed(sync, interval);
                return;
            }

            isBusy = true;
            isOutdated = false;
            run(Js.Sync(setId, serialise(files), canApply), result =>
            {
                isBusy = false;
                handle(result);

                foreach (var change in result.Incoming.Where(c => c.Path != null))
                    File.Delete(change.Path!);

                if (state == State.Ready)
                    next = Scheduler.AddDelayed(sync, isOutdated ? 0 : result.IsWaiting || IsBehind ? interval_waiting : interval);
            }, () =>
            {
                isBusy = false;
                next = Scheduler.AddDelayed(sync, interval);
            });
        }

        private void handle(Answer result)
        {
            if (state != State.Ready)
                return;

            // Once something was written, there may be more by now. What doesn't work is told about instead.
            if (result.State != "locked")
                IsBehind &= isOutdated || result.IsWaiting || result.Written.Length > 0;

            switch (result.State)
            {
                case "none":
                    change(result);
                    return;

                case "locked":
                    change(result);
                    askToUnlock($"The browser no longer allows access to the folder \"{folder}\". Click here to continue syncing with it.", true);
                    return;

                case "missing":
                    notifyOnce("missing", $"The folder \"{folder}\" can't be found any more. Nothing gets synced until it's back. If it was moved, stop syncing with it in the file menu and choose it again.");
                    return;

                case "empty":
                    notifyOnce("empty", $"There are no difficulties left in the folder \"{folder}\". They're still here, and nothing gets synced until they're back. To write them again, stop syncing in the file menu and choose the folder again.");
                    return;

                case "large":
                    notifyOnce("large", $"There are too many files in the folder \"{folder}\" to sync with it.");
                    return;
            }

            notified.Remove($"{setId} missing");
            notified.Remove($"{setId} empty");

            foreach (var failure in result.Failed)
            {
                notifyOnce($"{failure.Name} {failure.Reason}", failure.Reason switch
                {
                    "name" => $"The browser doesn't allow for a file named \"{failure.Name}\", so it's missing in the folder.",
                    "space" => $"There isn't enough space left to write \"{failure.Name}\" to the folder.",
                    _ => $"\"{failure.Name}\" couldn't be written to the folder. This is tried again until it works.",
                });
            }

            if (result.Written.Length > 0)
                show("Written to folder", folder);

            if (result.Conflicts.Length > 0)
                ask(result.Conflicts);
            else if (result.Incoming.Length > 0)
            {
                string? current = realm.Run(r => r.Find<BeatmapInfo>(editorBeatmap.BeatmapInfo.ID)?.Path);

                if (canApply)
                    apply(result.Incoming);
                else if (result.Incoming.FirstOrDefault(c => c.Hash != null && string.Equals(c.Name, current, StringComparison.OrdinalIgnoreCase)) is Change change)
                    ask([change.Name]);
                else if (!editorBeatmap.TransactionActive)
                    notifyOnce($"later {string.Join(' ', result.Incoming.Select(c => c.Hash))}", "There are changes in the folder. They will show up here once you save.");
            }
        }

        private void apply(IReadOnlyCollection<Change> changes)
        {
            // Not while something is about to happen with what is there now.
            if (!editor.IsCurrentScreen() || editor.MutationTracker.InProgress.Value || dialogs?.CurrentDialog != null)
                return;

            // Files read for when this could have been applied, but which it now can't.
            if (changes.Any(c => c.Hash != null && c.Path == null))
                return;

            // There's no use in trying again until something is different.
            string signature = serialise(changes.Select(c => new { c.Name, c.Hash }));
            if (signature == failedChanges)
                return;

            List<string> unreadable;

            try
            {
                unreadable = beatmaps.ApplyChanges(set, storage, changes.Select(c => (c.Name, c.Path)).ToArray());
            }
            catch (Exception e)
            {
                Logger.Log($"Could not apply changes from the folder: {e}", LoggingTarget.Database);
                failedChanges = signature;
                notifyOnce($"failed {signature}", "The changes in the folder couldn't be loaded. Everything here is still as it was.");
                return;
            }

            foreach (string name in unreadable)
            {
                run(Js.Reject(setId, name, changes.First(c => c.Name == name).Hash!), _ => { });
                notifyOnce($"unreadable {name} {changes.First(c => c.Name == name).Hash}", $"\"{name}\" in the folder can't be read as a beatmap. What you have here is still as it was.");
            }

            if (unreadable.Count == changes.Count)
                return;

            var loaded = changes.Where(c => !unreadable.Contains(c.Name)).ToArray();
            run(Js.Accept(setId, serialise(loaded.Select(c => new { name = c.Name, hash = c.Hash }))), _ => { });
            show("Loaded from folder", loaded.Length == 1 ? loaded[0].Name : $"{loaded.Length} files");

            // The editor doesn't notice by itself, and the difficulty may not exist any more.
            var id = editorBeatmap.BeatmapInfo.ID;
            var current = beatmaps.QueryBeatmap(b => b.ID == id) ?? beatmaps.QueryBeatmapSet(s => s.ID == set)!.Value.Beatmaps.First().Detach();
            editor.Reload(current);
        }

        private void ask(string[] names)
        {
            if (isPostponed || isResolving || dialogs == null || dialogs.CurrentDialog != null || !editor.IsCurrentScreen())
                return;

            dialogs.Push(new FolderConflictDialog(names, editor.HasChanges, folder, resolve, () => isPostponed = true));

            void resolve(bool keepFolder)
            {
                // Only what is in a file can be backed up.
                isResolving = true;

                if (editor.HasChanges && !editor.TrySave())
                {
                    isResolving = false;
                    return;
                }

                run(Js.Resolve(setId, serialise(getFiles()), names, keepFolder), _ =>
                {
                    isResolving = false;
                    sync();
                }, () => isResolving = false);
            }
        }

        private List<object> getFiles() => realm.Run(r => r.Find<BeatmapSetInfo>(set)?.Files
                                                           .Select(f => (object)new { name = f.Filename, hash = f.File.Hash, path = storage.GetFullPath(Path.Combine("files", f.File.GetStoragePath())) })
                                                           .ToList()) ?? [];

        private static string serialise(object value) => JsonConvert.SerializeObject(value);

        /// <summary>Continues on the update thread once there's an answer.</summary>
        private void run(Task<string> task, Action<Answer> handle, Action? fail = null) => task.ContinueWith(t => Schedule(() =>
        {
            if (t.IsCompletedSuccessfully)
            {
                handle(JsonConvert.DeserializeObject<Answer>(t.Result)!);
                return;
            }

            string message = t.Exception?.InnerException?.Message ?? string.Empty;
            Logger.Log($"Could not sync with the folder: {message}");
            notifyOnce(message, $"Something went wrong while syncing with the folder. {message}");
            fail?.Invoke();
        }));

        private void show(string description, string value) => display?.Display(new FolderToast(description, value));

        private void askToUnlock(string text, bool isAgain = false)
        {
            if (!notified.Add($"{setId} locked") && !isAgain)
                return;

            notifications?.Post(new SimpleNotification
            {
                Text = text,
                Icon = FontAwesome.Solid.FolderOpen,
                Activated = () =>
                {
                    if (state == State.Locked)
                        unlock();
                    return true;
                },
            });
        }

        private void notifyOnce(string key, string text)
        {
            if (notified.Add($"{setId} {key}"))
                notify(text, true);
        }

        private void notify(string text, bool isError) => notifications?.Post(isError
            ? new SimpleErrorNotification { Text = text }
            : new SimpleNotification { Text = text, Icon = FontAwesome.Solid.FolderOpen });

        private enum State
        {
            None,

            /// <summary>There is a folder, but the user has to allow access to it again.</summary>
            Locked,
            Ready,
        }

        private class Answer
        {
            public string State { get; set; } = string.Empty;
            public string? Folder { get; set; }
            public int Ignored { get; set; }
            public bool IsWaiting { get; set; }
            public string[] Written { get; set; } = [];
            public string[] Conflicts { get; set; } = [];
            public Change[] Incoming { get; set; } = [];
            public Failure[] Failed { get; set; } = [];
        }

        private class Change
        {
            public string Name { get; set; } = string.Empty;

            /// <summary>Null if the file has been removed.</summary>
            public string? Hash { get; set; }

            /// <summary>Where to read the file from.</summary>
            public string? Path { get; set; }
        }

        private class Failure
        {
            public string Name { get; set; } = string.Empty;
            public string Reason { get; set; } = string.Empty;
        }

        private partial class FolderToast : Toast
        {
            public FolderToast(LocalisableString description, LocalisableString value)
                : base(description, value)
            {
            }
        }

        private partial class FolderConflictDialog : PopupDialog
        {
            public FolderConflictDialog(string[] names, bool isUnsaved, string folder, Action<bool> resolve, Action postpone)
            {
                HeaderText = names.Length == 1 ? $"\"{names[0]}\" was changed both here and in the folder" : $"{names.Length} files were changed both here and in the folder";
                BodyText = (names.Length == 1 ? string.Empty : $"{string.Join(", ", names.Take(3))}{(names.Length > 3 ? $" and {names.Length - 3} more" : string.Empty)}. ")
                           + (isUnsaved ? "What you have here isn't saved yet. " : string.Empty)
                           + $"The version you don't keep is put into \"{backups}\" inside of \"{folder}\".";
                Icon = FontAwesome.Solid.FolderOpen;

                Buttons =
                [
                    new PopupDialogOkButton { Text = "Load what's in the folder", Action = () => resolve(true) },
                    new PopupDialogOkButton { Text = "Keep what's here", Action = () => resolve(false) },
                    new PopupDialogCancelButton { Text = "Decide when I save next", Action = postpone },
                ];
            }
        }

        private static partial class Js
        {
            private const string module = "osu-web";

            [JSImport("folders.isSupported", module)]
            public static partial bool IsSupported();

            [JSImport("folders.open", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Open(string set);

            [JSImport("folders.choose", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Choose(string set, string files);

            [JSImport("folders.unlock", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Unlock(string set);

            [JSImport("folders.stop", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Stop(string set);

            [JSImport("folders.sync", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Sync(string set, string files, bool canApply);

            [JSImport("folders.resolve", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Resolve(string set, string files, string[] names, bool keepFolder);

            [JSImport("folders.accept", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Accept(string set, string changes);

            [JSImport("folders.reject", module)]
            [return: JSMarshalAs<JSType.Promise<JSType.String>>]
            public static partial Task<string> Reject(string set, string name, string hash);
        }
    }
}

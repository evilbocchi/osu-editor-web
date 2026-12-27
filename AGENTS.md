# osu! editor for the web

[osu!lazer](https://github.com/ppy/osu)'s beatmap editor, running in a browser. It isn't a rewrite: upstream's own C# code is compiled to
WebAssembly, so it has the same features, shortcuts and file format, including skins, all four rulesets and testing by playing.

Everything happens on your own computer. Beatmaps are kept in the browser's storage and there is no account and no server. The only thing
online is the beatmap listing, which gets what it shows and downloads from mirrors of osu!'s beatmaps.

## Mapping

- **Adding beatmaps**: drop an `.osz` (or `.osk` for a skin) anywhere, or use _Import_. _New_ starts from scratch: open the _setup_ tab
  to choose a song.
- **Downloading beatmaps**: open the beatmap listing with <kbd>Ctrl</kbd>+<kbd>B</kbd>, its button in the toolbar or _browse_ in the main menu.
- **Switching**: song select is where you start, and choosing a beatmap opens it in the editor. Right click one for more, such as playing it.
- **Saving**: <kbd>Ctrl</kbd>+<kbd>S</kbd>, as always. It's still there once you come back. The browser asks before closing the tab with unsaved changes.
- **Taking it elsewhere**: _File → Export_ downloads an `.osz`, which can be opened by osu! on desktop.
- **Using other programs**: _File → Sync with folder..._ (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>O</kbd>) writes the beatmap's files to a folder
  of your choice, and again with every save. Changes made to the files in there show up in the editor.

Browser storage is lost when clearing site data, so export what matters to you every now and then. Private windows don't keep anything.

Differences to desktop: background videos have to be MP4, MOV, FLV or AVI with a codec the browser can decode (H.264 works everywhere),
and there's no uploading. The beatmap listing has no scores or comments, and only the filters and sorting which mirrors support. The browser
keeps some shortcuts for itself (such as <kbd>Ctrl</kbd>+<kbd>W</kbd>) unless in fullscreen (<kbd>F11</kbd>) using Chrome or Edge.

A recent version of Chrome, Edge, Firefox or Safari is needed, and only one tab can have it open at a time.

### Syncing with a folder

Needs Chrome, Edge or Opera on a computer, as others don't let websites access a folder. Chrome doesn't allow for some folders, including
everything in `AppData`, where osu!(stable) is by default. After closing the page, it may ask whether to allow access again: choose to allow it on
every visit to not be asked any more.

- Only what's saved is written, and changes in the folder are only loaded while there's nothing unsaved. Loading them can't be undone with
  <kbd>Ctrl</kbd>+<kbd>Z</kbd>.
- If a file has changed on both sides, you're asked which version to keep. The other one goes into `osu-editor-web backups` inside of the folder,
  and so does whatever the editor removes from it.
- If a file was removed on one side and changed on the other, it stays.
- Files which were in the folder before and aren't part of the beatmap are left alone. A folder with another beatmap in it can't be chosen.
- If the folder can't be found, or has no difficulties left, nothing happens to the beatmap in the editor.
- Beatmaps are only synced while they're open in the editor. What has changed in the meantime is found the next time.

## Building

Needs [.NET 10](https://dotnet.microsoft.com/download) with the WebAssembly tools, and [Node.js](https://nodejs.org) 22 or later.

```bash
dotnet workload install wasm-tools
```

```bash
npm run build
```

This checks out upstream, applies the patches, and places a static website in `dist/`. Any web server can host it (no special headers are
needed, but it has to be HTTPS or `localhost`). To try it at <http://localhost:8080>:

```bash
npm run serve
```

`npm run build` compiles ahead of time, which takes a while. While working on the port, `npm run build:dev` is a lot faster but leads to
slower code. `npm test` runs all tests against whatever was built last.

## Following upstream

`upstream.json` pins a release of osu!. To move to the latest one:

```bash
node scripts/upstream.mjs update
```

The matching version of osu!framework is found by itself. The command then applies the patches, tells which don't fit any more (these are
left with conflict markers in `upstream/`), and lists changes to files which are replaced as a whole. After resolving those by editing
`upstream/` directly, write them back:

```bash
node scripts/upstream.mjs save
```

Then build and test. Dependencies, projects and compiler settings come from upstream's own project files, so usually need nothing done.

### How it fits together

Upstream is never forked. In order of preference, what doesn't work in a browser is dealt with by:

1. **Substituting a library.** `shims/ManagedBass` plays audio through an AudioWorklet and `shims/Realm` is a database in plain C#, both
   with the same API as the real ones. `web/Shared` and `web/osu.Framework` do the same for parts of .NET, such as threads.
2. **Substituting a file.** `web/<project>/Replacements/<path>` is compiled instead of `upstream/.../<project>/<path>`.
3. **Patching a few lines.** `patches/` holds one patch per file. Edit the file in `upstream/`, then `node scripts/upstream.mjs save`.

| Path                      |                                                                                                                             |
| ------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| `Directory.Build.targets` | Picked up by upstream's project files, to add and remove what is described above                                            |
| `web/osu.Framework`       | The browser as a platform: window, input, clipboard, storage, OpenGL, and running "threads" between frames                  |
| `web/osu.Game`            | Starting in song select, and what replaces online functionality                                                             |
| `src/OsuEditorWeb`        | Entry point and page. `js/worker.js` runs the game, `js/main.js` is what surrounds it, `js/filesystem.js` keeps files       |
|                           | `js/mirrors.js` finds and downloads beatmaps, trying the next mirror if one doesn't answer                                  |
|                           | `js/folder.js` compares a beatmap to a folder on the user's computer, and writes to it                                      |
| `native`                  | Decoding of audio and images, and OpenGL functions .NET can't call directly                                                 |
| `tools/Packager`          | Takes resources out of `osu.Game.Resources` so they can be downloaded in the background, and compiles shaders ahead of time |
| `tools/RealmWeaver`       | Does to osu!'s database models what Realm's own build step would                                                            |

The game runs in a single thread, inside a worker so that the page stays responsive. Code must not block on another task: whatever is
queued can only run in between frames, and waiting for something which can't happen throws an exception which says so.

Add `?debug` to the address to have `FS`, `runtime` and `resources` available in the worker's console.

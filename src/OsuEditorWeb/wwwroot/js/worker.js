// Runs the game. Everything here is kept off the page's main thread, as only workers get synchronous access to stored files.

import { dotnet } from '../_framework/dotnet.js';
import { FILES, ImportedFiles, PersistentFileSystem } from './filesystem.js';
import { EventType } from './events.js';
import { Folders, FolderStore } from './folder.js';
import { Audio, Host } from './host.js';
import { Mirrors } from './mirrors.js';
import { Resources } from './resources.js';
import { AlreadyOpenError, openFiles } from './storage.js';
import { Videos } from './video.js';

let host, audio, videos, filesystem, importedFiles, resources, runFrame;

const progress = { code: 0, resources: 0 };

function reportProgress() {
    postMessage({ type: 'progress', value: progress.code * 0.7 + progress.resources * 0.3 });
}

self.onmessage = async ({ data }) => {
    switch (data.type) {
        case 'start':
            try {
                await start(data);
            } catch (error) {
                fail(error);
            }
            break;

        case 'event':
            host.push(data.event, data.values, data.text);
            break;

        case 'audioTime':
            audio.synchronise(data);
            break;

        case 'file': {
            const path = importedFiles.add(data.file, data.name);
            host.push(data.request ? EventType.FilePicked : EventType.FileDropped, [data.request], path);
            break;
        }

        case 'pastedImage':
            host.push(EventType.ClipboardImage, [], importedFiles.add(data.blob, 'pasted.png'));
            break;

        case 'answer': {
            const { resolve, reject } = questions.get(data.request);
            questions.delete(data.request);
            if (data.error === undefined)
                resolve(data.value);
            else
                reject(new Error(data.error));
            break;
        }

        case 'hidden':
            filesystem?.flush();
            break;
    }
};

const questions = new Map();
let lastQuestion = 0;

/** Has the page do something, and waits for its answer. */
function ask(message) {
    return new Promise((resolve, reject) => {
        questions.set(++lastQuestion, { resolve, reject });
        postMessage({ ...message, request: lastQuestion });
    });
}

function fail(error) {
    console.error(error);
    postMessage(error instanceof AlreadyOpenError
        ? { type: 'alreadyOpen' }
        : { type: 'crash', message: `${error?.message ?? error}`, stack: `${error?.stack ?? ''}` });
}

async function start({ canvas, audioPort, folders, debug }) {
    host = new Host(canvas);
    audio = new Audio(audioPort);
    videos = new Videos();

    // Fails if another tab has the game open, so there's no point in loading anything before.
    const { persistent, handles } = await openFiles('game', FILES);
    filesystem = new PersistentFileSystem(handles);
    postMessage({ type: 'storage', persistent });

    const loadResources = async () => {
        resources = await Resources.open(new URL('../resources/', import.meta.url).href);
        await resources.downloadEssential(value => {
            progress.resources = value;
            reportProgress();
        });
    };

    const [runtime] = await Promise.all([
        dotnet.withConfig({
            // Only used by builds with the AOT profiler. See scripts/record-aot-profile.mjs.
            aotProfilerOptions: { writeAt: 'OsuEditorWeb.Program::StopAotProfile', sendTo: 'OsuEditorWeb.Program::receiveAotProfile' },
        }).withModuleConfig({
            onDownloadResourceProgress: (loaded, total) => {
                progress.code = total > 0 ? loaded / total : 0;
                reportProgress();
            },
        }).create(),
        loadResources(),
    ]);

    host.module = runtime.Module;
    audio.module = runtime;
    videos.module = runtime;

    runtime.setModuleImports('osu-web', {
        window: host.window,
        clipboard: host.clipboard,
        files: host.files,
        audio: audio.imports,
        video: videos.imports,
        resources: resources.imports,
        mirrors: new Mirrors((file, name) => importedFiles.add(file, name)).imports,
        folders: new Folders({
            store: new FolderStore(),
            page: { supported: folders, choose: () => ask({ type: 'chooseFolder' }), unlock: handle => ask({ type: 'unlockFolder', handle }) },
            read: path => runtime.Module.FS.readFile(path),
            add: (file, name) => importedFiles.add(file, name),
            discard: path => runtime.Module.FS.unlink(path),
        }).imports,
        game: {
            setUnsavedChanges: unsaved => postMessage({ type: 'unsavedChanges', unsaved }),
            ready: () => ready = true,
        },
    });

    const FS = runtime.Module.FS;
    filesystem.mount(FS, '/osu');
    importedFiles = new ImportedFiles(FS, '/imported');

    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    runFrame = exports.OsuEditorWeb.Program.RunFrame;
    resources.decompress = exports.OsuEditorWeb.Program.Decompress;

    if (debug)
        Object.assign(self, { FS, runtime, filesystem, resources, host, inspect: exports.OsuEditorWeb.Inspection, program: exports.OsuEditorWeb.Program });

    await runtime.runMain();
    filesystem.commit();

    postMessage({ type: 'started' });
    scheduleFrame();

    setInterval(() => filesystem.flush(), 5000);
    resources.downloadRemaining().catch(error => console.warn(error));
}

let frameRequest = 0, frameTimeout = 0, ready = false, visible = false;

function scheduleFrame() {
    // Animation frames stop while the tab is in the background, but ongoing work such as imports should still complete.
    frameRequest = requestAnimationFrame(frame);
    frameTimeout = setTimeout(frame, 500);
}

function frame() {
    cancelAnimationFrame(frameRequest);
    clearTimeout(frameTimeout);

    try {
        runFrame();
        filesystem.commit();
    } catch (error) {
        fail(error);
        return;
    }

    if (ready && !visible) {
        visible = true;
        postMessage({ type: 'visible' });
    }

    scheduleFrame();
}

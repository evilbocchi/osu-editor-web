// The page around the game: shows progress and errors, and does what only a page is allowed to.

import { Input } from './input.js';

const $ = id => document.getElementById(id);
const canvas = $('game'), splash = $('splash'), status = $('status'), action = $('action'), details = $('details'), notice = $('notice');
const parameters = new URLSearchParams(location.search);

const unsupported = [
    ['WebAssembly', typeof WebAssembly === 'object'],
    ['OffscreenCanvas', 'transferControlToOffscreen' in HTMLCanvasElement.prototype],
    ['Web Audio worklets', 'AudioWorkletNode' in window],
].filter(([, supported]) => !supported).map(([name]) => name);

if (unsupported.length > 0) {
    status.textContent = isSecureContext
        ? `Your browser is missing features which the editor needs (${unsupported.join(', ')}). Please update it, or try a recent version of Chrome, Edge, Firefox or Safari.`
        : 'The editor can only be used over HTTPS.';
} else
    await start();

async function start() {
    const worker = new Worker(new URL('worker.js', import.meta.url), { type: 'module' });
    const input = new Input(canvas, $('text'), worker);
    const audio = new AudioContext({ latencyHint: 'interactive', sampleRate: 44100 });

    let unsavedChanges = false, wakeLock = null, wakeLockWanted = false, pickRequest = 0, noticeTimeout = 0, crashed = false;

    function showNotice(text, duration = 10000) {
        notice.textContent = text;
        notice.hidden = false;
        clearTimeout(noticeTimeout);
        noticeTimeout = setTimeout(() => notice.hidden = true, duration);
    }

    function showMessage(text, button, onclick) {
        splash.className = '';
        status.textContent = text;
        action.hidden = !button;
        action.textContent = button ?? '';
        action.onclick = onclick;
    }

    async function answer(request, action) {
        try {
            worker.postMessage({ type: 'answer', request, value: await action() });
        } catch (error) {
            worker.postMessage({ type: 'answer', request, error: error.message });
        }
    }

    async function updateWakeLock() {
        if (!('wakeLock' in navigator))
            return;
        try {
            if (wakeLockWanted && !document.hidden)
                wakeLock ??= await navigator.wakeLock.request('screen');
            else {
                await wakeLock?.release();
                wakeLock = null;
            }
        } catch {
            wakeLock = null;
        }
    }

    // Browsers release it when switching to another tab.
    document.addEventListener('visibilitychange', () => {
        if (document.hidden)
            wakeLock = null;
        else
            updateWakeLock();
    });

    addEventListener('beforeunload', event => {
        if (unsavedChanges && !crashed)
            event.preventDefault();
    });

    $('files').addEventListener('change', event => {
        for (const file of event.target.files)
            worker.postMessage({ type: 'file', file, request: pickRequest });
        event.target.value = '';
    });

    const handlers = {
        progress: ({ value }) => splash.querySelector('.progress').style.strokeDashoffset = 1 - value,
        started: () => status.textContent = 'Starting',

        visible: async () => {
            // Sound is only allowed once the page has been interacted with.
            if (audio.state !== 'running' && !navigator.userActivation?.hasBeenActive) {
                splash.className = 'transparent';
                status.textContent = 'Click or press any key to begin';
                await new Promise(resolve => {
                    addEventListener('pointerdown', resolve, { once: true });
                    addEventListener('keydown', resolve, { once: true });
                });
            }

            audio.resume();
            splash.className = 'done';
            // Asks for data to not be discarded once disk space runs low.
            navigator.storage?.persist?.();
        },

        storage: ({ persistent }) => {
            if (!persistent)
                showNotice('Your browser does not allow storing files (is this a private window?). Everything will be lost once you close this tab.', 60000);
        },
        storageFull: () => showNotice('Your browser is out of storage space. Changes can no longer be saved. Delete beatmaps you do not need, or free up disk space.', 60000),
        alreadyOpen: () => showMessage('The editor is already open in another tab.', 'Try again', () => location.reload()),
        crash: ({ message, stack }) => {
            crashed = true;
            showMessage(`Something went wrong. ${message}`, 'Reload', () => location.reload());
            details.textContent = stack;
            details.hidden = !stack;
            audio.suspend();
        },

        title: ({ title }) => document.title = title,
        cursor: ({ visible }) => canvas.style.cursor = visible ? '' : 'none',
        unsavedChanges: ({ unsaved }) => unsavedChanges = unsaved,
        wakeLock: ({ enabled }) => {
            wakeLockWanted = enabled;
            updateWakeLock();
        },

        fullscreen: async ({ fullscreen }) => {
            try {
                if (fullscreen) {
                    await document.documentElement.requestFullscreen({ navigationUI: 'hide' });
                    // Allows for shortcuts which would otherwise belong to the browser, and escape to be used as normal.
                    await navigator.keyboard?.lock?.();
                } else if (document.fullscreenElement)
                    await document.exitFullscreen();
            } catch (error) {
                console.warn(error);
                document.dispatchEvent(new Event('fullscreenchange'));
            }
        },

        startTextInput: ({ mode, ime }) => input.startText(mode, ime),
        stopTextInput: () => input.stopText(),
        textInputRect: message => input.moveText(message),
        resetIme: () => input.resetIme(),

        openUrl: ({ url }) => {
            if (/^(https?|mailto):/.test(url))
                window.open(url, '_blank', 'noopener');
        },
        copyText: ({ text }) => navigator.clipboard.writeText(text).catch(error => console.warn(error)),
        copyImage: ({ blob }) => navigator.clipboard.write([new ClipboardItem({ [blob.type]: blob })]).catch(error => console.warn(error)),

        download: ({ blob, name }) => {
            const link = document.createElement('a');
            link.href = URL.createObjectURL(blob);
            link.download = name;
            link.click();
            setTimeout(() => URL.revokeObjectURL(link.href), 60000);
        },
        // Browsers only show these from the page, and in response to a click or key.
        chooseFolder: ({ request }) => answer(request, async () => {
            try {
                return await showDirectoryPicker({ id: 'beatmap', mode: 'readwrite' });
            } catch (error) {
                if (error.name !== 'AbortError')
                    throw error;
                return null;
            }
        }),
        unlockFolder: ({ request, handle }) => answer(request, async () => await handle.requestPermission({ mode: 'readwrite' }) === 'granted'),

        pickFiles: ({ request, extensions }) => {
            pickRequest = request;
            $('files').accept = extensions;
            $('files').click();
        },
    };

    worker.onmessage = ({ data }) => handlers[data.type](data);
    worker.onerror = event => handlers.crash({ message: event.message || 'The game could not be loaded.', stack: '' });

    const channel = new MessageChannel();
    const offscreen = canvas.transferControlToOffscreen();
    worker.postMessage({ type: 'start', canvas: offscreen, audioPort: channel.port1, folders: 'showDirectoryPicker' in window, debug: parameters.has('debug') }, [offscreen, channel.port1]);

    await audio.audioWorklet.addModule(new URL('audio-worklet.js', import.meta.url));
    const node = new AudioWorkletNode(audio, 'osu-audio', { numberOfInputs: 0, numberOfOutputs: 1, outputChannelCount: [2] });
    node.onprocessorerror = () => showNotice('Audio playback has failed. Reload the page to restore it.', 60000);
    node.port.postMessage({ port: channel.port2 }, [channel.port2]);
    node.connect(audio.destination);

    const synchroniseAudio = () => {
        const { contextTime, performanceTime } = audio.getOutputTimestamp?.() ?? {};
        const valid = contextTime > 0 && performanceTime > 0;
        const now = performance.now();
        worker.postMessage({
            type: 'audioTime',
            running: audio.state === 'running',
            contextTime: valid ? contextTime : Math.max(0, audio.currentTime - (audio.outputLatency || audio.baseLatency || 0)),
            time: (performance.timeOrigin + (valid ? performanceTime : now)) / 1000,
        });
    };
    setInterval(synchroniseAudio, 250);
    audio.addEventListener('statechange', synchroniseAudio);

    // Some browsers stop audio when the output device changes, or after calls.
    addEventListener('pointerdown', () => {
        if (audio.state !== 'running' && !crashed)
            audio.resume();
    });
}

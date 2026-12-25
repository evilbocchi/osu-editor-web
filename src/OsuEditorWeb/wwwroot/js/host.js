// What the game calls into, running alongside it in the worker. Counterpart of web/osu.Framework/Platform/Js.cs and shims/ManagedBass/Engine/Native.cs.

const FIELDS = 7;

export class Host {
    #canvas;
    #events = [];
    #strings = [];
    #deliveredStrings = [];

    module = null;

    constructor(canvas) {
        this.#canvas = canvas;
    }

    /** Queues an event. If there's text, its index becomes the first value. */
    push(type, values = [], text) {
        if (text !== undefined)
            values = [this.#strings.push(text) - 1, ...values];
        for (let i = 0; i < FIELDS; i++)
            this.#events.push(i === 0 ? type : Number(values[i - 1] ?? 0));
    }

    window = {
        takeEvents: () => {
            const events = this.#events;
            this.#deliveredStrings = this.#strings;
            this.#events = [];
            this.#strings = [];
            return events;
        },
        takeStrings: () => this.#deliveredStrings,

        createContext: () => {
            const GL = this.module.GL;
            const handle = GL.createContext(this.#canvas, {
                majorVersion: 2, minorVersion: 0, alpha: false, depth: true, stencil: true, antialias: false, premultipliedAlpha: true,
                preserveDrawingBuffer: false, powerPreference: 'high-performance', enableExtensionsByDefault: true,
            });
            if (handle)
                GL.makeContextCurrent(handle);
            return handle;
        },
        resizeCanvas: (width, height) => {
            if (this.#canvas.width !== width)
                this.#canvas.width = width;
            if (this.#canvas.height !== height)
                this.#canvas.height = height;
        },

        setTitle: title => postMessage({ type: 'title', title }),
        setCursorVisible: visible => postMessage({ type: 'cursor', visible }),
        setFullscreen: fullscreen => postMessage({ type: 'fullscreen', fullscreen }),
        setWakeLock: enabled => postMessage({ type: 'wakeLock', enabled }),
        startTextInput: (mode, ime) => postMessage({ type: 'startTextInput', mode, ime }),
        stopTextInput: () => postMessage({ type: 'stopTextInput' }),
        setTextInputRect: (x, y, width, height) => postMessage({ type: 'textInputRect', x, y, width, height }),
        resetIme: () => postMessage({ type: 'resetIme' }),
        openUrl: url => postMessage({ type: 'openUrl', url }),
        now: () => performance.now(),
    };

    clipboard = {
        setText: text => postMessage({ type: 'copyText', text }),
        setImage: png => postMessage({ type: 'copyImage', blob: new Blob([png], { type: 'image/png' }) }),
    };

    files = {
        download: path => {
            const blob = new Blob([this.module.FS.readFile(path)], { type: 'application/octet-stream' });
            postMessage({ type: 'download', blob, name: path.slice(path.lastIndexOf('/') + 1) });
        },
        pick: (request, extensions) => postMessage({ type: 'pickFiles', request, extensions }),
    };
}

export class Audio {
    #port;
    #events = [];
    #offset = null;
    #running = false;
    #stoppedAt = 0;
    #last = 0;

    module = null;

    constructor(port) {
        this.#port = port;
        port.onmessage = ({ data }) => {
            for (const value of data)
                this.#events.push(value);
        };
    }

    get #now() {
        return (performance.timeOrigin + performance.now()) / 1000;
    }

    /** Takes note of which part of the audio is leaving the speakers at some point in time, both in seconds. */
    synchronise({ running, contextTime, time }) {
        const offset = contextTime - time;

        // Measurements are noisy, but audio has to move smoothly.
        if (this.#offset === null || !this.#running || Math.abs(offset - this.#offset) > 0.03) {
            this.#offset = offset;
            this.#last = 0;
        } else
            this.#offset += (offset - this.#offset) * 0.1;

        this.#running = running;
        this.#stoppedAt = contextTime;
    }

    imports = {
        createSound: (id, channels, frames, pointer) => {
            const start = pointer >>> 1;
            const data = this.module.localHeapViewI16().slice(start, start + frames * channels);
            this.#port.postMessage({ sound: id, channels, frames, data }, [data.buffer]);
        },
        send: (...command) => this.#port.postMessage(command),
        heardTime: () => this.#running ? this.#last = Math.max(this.#last, this.#now + this.#offset) : this.#stoppedAt,
        eventCount: () => this.#events.length,
        takeEvents: () => {
            const events = this.#events;
            this.#events = [];
            return events;
        },
    };
}

// Turns browser events into those which the game expects from a window (see WebWindow.cs).

import { EventType } from './events.js';

const isMac = /Mac|iPhone|iPad/.test(navigator.platform);

// How long to wait for the contents of the clipboard after the paste shortcut was pressed.
const PASTE_TIMEOUT = 150;

export class Input {
    #canvas;
    #text;
    #send;
    #held = [];
    #holding = false;
    #holdTimeout = 0;
    #keys = new Set();
    #buttons = new Set();
    #touches = new Map();
    #textActive = false;
    #composing = false;
    #gamepads = new Map();

    constructor(canvas, text, worker) {
        this.#canvas = canvas;
        this.#text = text;
        this.#send = message => worker.postMessage(message);

        this.#listenWindow();
        this.#listenMouse();
        this.#listenTouch();
        this.#listenKeyboard();
        this.#listenText();
        this.#listenClipboard();
        this.#listenFiles();
        this.#listenGamepads();
    }

    #push(event, values = [], text) {
        const message = { type: 'event', event, values, text };
        if (this.#holding)
            this.#held.push(message);
        else
            this.#send(message);
    }

    #hold() {
        this.#holding = true;
        clearTimeout(this.#holdTimeout);
        this.#holdTimeout = setTimeout(() => this.#release(), PASTE_TIMEOUT);
    }

    #release() {
        clearTimeout(this.#holdTimeout);
        this.#holding = false;
        for (const message of this.#held.splice(0))
            this.#send(message);
    }

    // Window

    #listenWindow() {
        let size = null, refreshRate = 60;

        const sendSize = () => {
            if (!size)
                return;
            const ratio = devicePixelRatio;
            this.#push(EventType.Resize, [size.width / ratio, size.height / ratio, ratio, Math.round(screen.width * ratio), Math.round(screen.height * ratio), refreshRate]);
        };

        const observer = new ResizeObserver(([entry]) => {
            const exact = entry.devicePixelContentBoxSize?.[0];
            size = exact
                ? { width: exact.inlineSize, height: exact.blockSize }
                : { width: Math.round(entry.contentRect.width * devicePixelRatio), height: Math.round(entry.contentRect.height * devicePixelRatio) };
            sendSize();
        });

        try {
            observer.observe(this.#canvas, { box: 'device-pixel-content-box' });
        } catch {
            observer.observe(this.#canvas);
        }

        // There's no way to ask for the refresh rate.
        const times = [];
        const measure = time => {
            times.push(time);
            if (times.length < 90) {
                requestAnimationFrame(measure);
                return;
            }

            const intervals = times.slice(1).map((t, i) => t - times[i]).sort((a, b) => a - b);
            const measured = 1000 / intervals[Math.floor(intervals.length / 2)];
            const common = [30, 50, 60, 72, 75, 90, 100, 120, 144, 165, 175, 180, 200, 240, 300, 360];
            refreshRate = common.reduce((best, rate) => Math.abs(rate - measured) < Math.abs(best - measured) ? rate : best);
            sendSize();
        };
        requestAnimationFrame(measure);

        addEventListener('focus', () => this.#push(EventType.Focus, [1]));
        addEventListener('blur', () => {
            // Whatever is released while something else has focus goes unnoticed.
            this.#releaseAll();
            this.#push(EventType.Focus, [0]);
        });

        document.addEventListener('visibilitychange', () => {
            this.#push(EventType.Visibility, [!document.hidden]);
            if (document.hidden)
                this.#send({ type: 'hidden' });
        });

        document.addEventListener('fullscreenchange', () => this.#push(EventType.Fullscreen, [document.fullscreenElement !== null]));
    }

    #releaseAll() {
        this.#release();
        for (const code of this.#keys)
            this.#push(EventType.KeyUp, [], code);
        this.#keys.clear();
        for (const button of this.#buttons)
            this.#push(EventType.MouseUp, [button]);
        this.#buttons.clear();
    }

    // Mouse

    #listenMouse() {
        const canvas = this.#canvas;
        const move = event => this.#push(EventType.MouseMove, [event.clientX, event.clientY]);

        // The former isn't delayed until the next frame.
        addEventListener('onpointerrawupdate' in window ? 'pointerrawupdate' : 'pointermove', event => {
            if (event.pointerType !== 'touch')
                move(event);
        });

        canvas.addEventListener('mousedown', event => {
            if (event.button >= 3 || event.button === 1)
                event.preventDefault();
            else if (this.#textActive)
                // Would take focus away from the text input.
                event.preventDefault();

            move(event);
            this.#buttons.add(event.button);
            this.#push(EventType.MouseDown, [event.button]);
        });

        addEventListener('mouseup', event => {
            if (event.button >= 3)
                event.preventDefault();
            if (!this.#buttons.delete(event.button))
                return;
            move(event);
            this.#push(EventType.MouseUp, [event.button]);
        });

        canvas.addEventListener('contextmenu', event => event.preventDefault());
        canvas.addEventListener('mouseenter', () => this.#push(EventType.CursorInWindow, [1]));
        canvas.addEventListener('mouseleave', () => this.#push(EventType.CursorInWindow, [0]));

        canvas.addEventListener('wheel', event => {
            event.preventDefault();

            let { deltaX, deltaY } = event;
            const unit = event.deltaMode === WheelEvent.DOM_DELTA_LINE ? 3 : event.deltaMode === WheelEvent.DOM_DELTA_PAGE ? 1 : 100;
            // Wheels move in steps of 120 legacy units, while touchpads report arbitrary amounts.
            const precise = event.deltaMode === WheelEvent.DOM_DELTA_PIXEL && ((event.wheelDeltaY ?? 0) % 120 !== 0 || (event.wheelDeltaX ?? 0) % 120 !== 0);

            // Browsers scroll horizontally while shift is held, whereas the game does so by itself.
            if (event.shiftKey && deltaY === 0 && !precise)
                [deltaX, deltaY] = [0, deltaX];

            const convert = delta => precise || event.deltaMode !== WheelEvent.DOM_DELTA_PIXEL ? delta / unit : Math.sign(delta) * Math.max(1, Math.round(Math.abs(delta) / 120));
            // Positive means up or left here.
            this.#push(EventType.MouseWheel, [-convert(deltaX), -convert(deltaY), precise]);
        }, { passive: false });
    }

    // Touch

    #listenTouch() {
        const canvas = this.#canvas;
        const handle = end => event => {
            if (event.cancelable)
                event.preventDefault();

            for (const touch of event.changedTouches) {
                if (end)
                    this.#touches.delete(touch.identifier);
                else
                    this.#touches.set(touch.identifier, touch);
                this.#push(end ? EventType.TouchUp : EventType.TouchDown, [touch.identifier, touch.clientX, touch.clientY]);
            }
        };

        canvas.addEventListener('touchstart', handle(false), { passive: false });
        canvas.addEventListener('touchmove', handle(false), { passive: false });
        canvas.addEventListener('touchend', handle(true), { passive: false });
        canvas.addEventListener('touchcancel', handle(true), { passive: false });
    }

    // Keyboard

    #listenKeyboard() {
        addEventListener('keydown', event => {
            // Reloading and closing remain possible by the browser's own buttons. Developer tools are left accessible by one shortcut.
            const primary = isMac ? event.metaKey : event.ctrlKey;
            if (primary && event.shiftKey && event.code === 'KeyI')
                return;

            const typed = event.key.length === 1 && !event.ctrlKey && !event.metaKey;
            const pasting = primary && !event.altKey && event.code === 'KeyV';
            const composing = event.isComposing || event.keyCode === 229;

            if (!pasting && !composing && !(this.#textActive && (typed || event.key === 'Dead')))
                event.preventDefault();

            if (event.repeat || !event.code || composing)
                return;

            // The game reads from the clipboard as soon as it learns about the key, but browsers only reveal its contents after.
            if (pasting)
                this.#hold();

            this.#keys.add(event.code);
            this.#push(EventType.KeyDown, [event.getModifierState('CapsLock')], event.code);
        });

        addEventListener('keyup', event => {
            if (event.code.startsWith('Alt') || event.code.startsWith('F'))
                event.preventDefault();

            const up = code => {
                if (this.#keys.delete(code))
                    this.#push(EventType.KeyUp, [event.getModifierState('CapsLock')], code);
            };

            up(event.code);

            // macOS never reports the release of other keys while command is held.
            if (isMac && event.key === 'Meta') {
                for (const code of [...this.#keys]) {
                    if (!/^(Shift|Control|Alt|Meta)/.test(code))
                        up(code);
                }
            }
        });
    }

    // Text

    #listenText() {
        const text = this.#text;
        // There always has to be something to delete for on-screen keyboards to report that backspace was pressed.
        const reset = () => {
            text.value = ' ';
            text.setSelectionRange(1, 1);
        };
        this.#resetText = reset;

        text.addEventListener('compositionstart', () => {
            this.#composing = true;
            text.value = '';
        });

        text.addEventListener('compositionupdate', event => this.#push(EventType.TextEditing, [event.data.length, 0], event.data));

        text.addEventListener('compositionend', event => {
            this.#composing = false;
            this.#push(EventType.TextEditing, [0, 0], '');
            if (event.data)
                this.#push(EventType.Text, [], event.data);
            reset();
        });

        text.addEventListener('input', event => {
            if (this.#composing || event.isComposing)
                return;

            if (event.inputType === 'deleteContentBackward') {
                this.#push(EventType.KeyDown, [0], 'Backspace');
                this.#push(EventType.KeyUp, [0], 'Backspace');
            } else if (event.data && event.inputType !== 'insertFromPaste' && event.inputType !== 'insertFromComposition')
                this.#push(EventType.Text, [], event.data);

            reset();
        });

        text.addEventListener('blur', () => {
            if (this.#textActive && document.hasFocus())
                setTimeout(() => this.#textActive && text.focus({ preventScroll: true }));
        });
    }

    #resetText;

    startText(mode, ime) {
        const text = this.#text;
        this.#textActive = true;
        // Password fields keep input methods from being used, which is what is asked for.
        text.type = ime || mode !== 'password' ? 'text' : 'password';
        text.inputMode = mode === 'decimal' ? 'decimal' : 'text';
        this.#resetText();
        text.focus({ preventScroll: true });
    }

    stopText() {
        this.#textActive = false;
        this.#text.blur();
    }

    resetIme() {
        if (!this.#composing)
            return;
        this.#text.blur();
        this.#text.focus({ preventScroll: true });
    }

    moveText({ x, y, width, height }) {
        Object.assign(this.#text.style, { left: `${x}px`, top: `${y}px`, width: `${Math.max(1, width)}px`, height: `${Math.max(1, height)}px` });
    }

    // Clipboard

    #listenClipboard() {
        document.addEventListener('paste', event => {
            event.preventDefault();

            const image = [...event.clipboardData.files].find(file => file.type.startsWith('image/'));
            if (image)
                this.#send({ type: 'pastedImage', blob: image });
            else
                this.#send({ type: 'event', event: EventType.ClipboardText, text: event.clipboardData.getData('text/plain') });

            this.#release();
        });
    }

    // Files

    #listenFiles() {
        addEventListener('dragover', event => {
            event.preventDefault();
            event.dataTransfer.dropEffect = 'copy';
        });

        addEventListener('drop', async event => {
            event.preventDefault();

            const entries = [...event.dataTransfer.items].map(item => item.webkitGetAsEntry?.()).filter(Boolean);
            const fallback = [...event.dataTransfer.files];

            for (const file of entries.length > 0 ? await collect(entries) : fallback)
                this.#send({ type: 'file', file });
        });

        async function collect(entries) {
            const files = [];
            for (const entry of entries) {
                if (entry.isFile)
                    files.push(await new Promise((resolve, reject) => entry.file(resolve, reject)));
                else {
                    const reader = entry.createReader();
                    // Returned in batches, the end of which is marked by an empty one.
                    for (let batch; (batch = await new Promise((resolve, reject) => reader.readEntries(resolve, reject))).length > 0;)
                        files.push(...await collect(batch));
                }
            }
            return files;
        }
    }

    // Controllers

    #listenGamepads() {
        let polling = false;

        const poll = () => {
            const gamepads = navigator.getGamepads().filter(Boolean);
            const gamepad = gamepads[0];
            if (!gamepad) {
                polling = false;
                return;
            }

            const previous = this.#gamepads.get(gamepad.index) ?? { axes: [], buttons: [] };
            gamepad.axes.forEach((value, i) => {
                if (Math.abs(value - (previous.axes[i] ?? 0)) > 0.001)
                    this.#push(EventType.JoystickAxis, [i, value]);
            });
            gamepad.buttons.forEach(({ pressed }, i) => {
                if (pressed !== (previous.buttons[i] ?? false))
                    this.#push(EventType.JoystickButton, [i, pressed]);
            });
            this.#gamepads.set(gamepad.index, { axes: [...gamepad.axes], buttons: gamepad.buttons.map(b => b.pressed) });
            requestAnimationFrame(poll);
        };

        addEventListener('gamepadconnected', () => {
            if (!polling) {
                polling = true;
                poll();
            }
        });
    }
}

// Plays all audio, controlled by shims/ManagedBass (whose Command enum describes the messages taken here).
//
// After each command which affects the position of a voice, an event of [voice, epoch, time, position, speed, flags] is sent back, meaning
// that from the given context time on, the voice is at the given frame and moves by the given amount of frames per second.

const SCALE = 1 / 32768;
const ENDED = 1, LOOPED = 2;

// Time stretching, in seconds. Similar to what osu! configures BASS to use.
const SEQUENCE = 0.030, OVERLAP = 0.004, SEARCH = 0.010;

class Voice {
    constructor(id, sound, frequency) {
        this.id = id;
        this.sound = sound;
        this.epoch = 0;
        this.playing = false;
        this.position = 0;
        this.frequency = frequency;
        this.tempo = 1;
        this.loop = false;
        this.mixer = 0;
        this.volume = 1;
        this.pan = 0;
        this.left = this.right = 0;
        this.updateGain(true);
        this.stretch = null;
    }

    get step() { return this.frequency / sampleRate; }
    get speed() { return this.playing ? this.frequency * this.tempo : 0; }

    updateGain(immediate) {
        this.targetLeft = this.volume * Math.min(1, 1 - this.pan);
        this.targetRight = this.volume * Math.min(1, 1 + this.pan);
        if (immediate) {
            this.left = this.targetLeft;
            this.right = this.targetRight;
        }
    }

    /** Reads one frame at a fractional position, interpolating with a cubic hermite spline. */
    sample(position, channel) {
        const { data, channels, frames } = this.sound;
        const index = Math.floor(position);
        const t = position - index;
        const at = i => i >= 0 && i < frames ? data[i * channels + channel] : this.loop && frames > 0 ? data[((i % frames + frames) % frames) * channels + channel] : 0;

        if (t === 0)
            return at(index) * SCALE;

        const a = at(index - 1), b = at(index), c = at(index + 1), d = at(index + 2);
        const slope1 = (c - a) * 0.5, slope2 = (d - b) * 0.5;
        const c2 = 3 * (c - b) - 2 * slope1 - slope2, c3 = 2 * (b - c) + slope1 + slope2;
        return (((c3 * t + c2) * t + slope1) * t + b) * SCALE;
    }

    /** Writes `count` frames from the current position, without regard for the end of the sound. */
    render(left, right, start, count) {
        const { data, channels, frames } = this.sound;
        const second = channels > 1 ? 1 : 0;
        const step = this.step;
        const position = this.position;

        if (this.tempo !== 1) {
            this.#renderStretched(left, right, start, count, second);
            return;
        }

        this.stretch = null;

        // By far the most common case is a sound being played as it is.
        if (step === 1 && Number.isInteger(position) && position >= 0 && position + count <= frames) {
            for (let i = 0, j = position * channels; i < count; i++, j += channels) {
                left[start + i] = data[j] * SCALE;
                right[start + i] = data[j + second] * SCALE;
            }
            return;
        }

        const first = Math.min(position, position + step * count), last = Math.max(position, position + step * count);

        if (first >= 1 && last + 3 < frames) {
            for (let i = 0; i < count; i++) {
                const p = position + i * step;
                const index = Math.floor(p), t = p - index;

                for (let channel = 0; channel <= second; channel++) {
                    const j = index * channels + channel;
                    const a = data[j - channels], b = data[j], c = data[j + channels], d = data[j + 2 * channels];
                    const slope1 = (c - a) * 0.5, slope2 = (d - b) * 0.5;
                    const c2 = 3 * (c - b) - 2 * slope1 - slope2, c3 = 2 * (b - c) + slope1 + slope2;
                    (channel === 0 ? left : right)[start + i] = (((c3 * t + c2) * t + slope1) * t + b) * SCALE;
                }

                if (second === 0)
                    right[start + i] = left[start + i];
            }
            return;
        }

        for (let i = 0; i < count; i++) {
            left[start + i] = this.sample(position + i * step, 0);
            right[start + i] = second ? this.sample(position + i * step, 1) : left[start + i];
        }
    }

    // Changes tempo but not pitch by overlapping short segments (WSOLA). Each is placed according to the position which would be playing if
    // there was no such processing, then shifted by as little as it takes to line up with the previous one.
    //
    // Mappers slow songs down to hear whether objects are on time, so where segments are placed matters: when slowed down, they overlap in
    // what they play, meaning that a beat is first heard in the earliest one to reach it, at its very end. The placement is
    // such that beats are heard exactly on time on average (and never off by more than segment length * (1 - tempo) / 2, plus the shift).
    #renderStretched(left, right, start, count, second) {
        const step = this.step, tempo = this.tempo;
        const length = Math.round(SEQUENCE * sampleRate), overlap = Math.round(OVERLAP * sampleRate);
        const lead = tempo < 1 ? (length * (1 - tempo / 2) + overlap / 2) * (tempo - 1) : length / 2 * (tempo - 1);
        let state = this.stretch;

        if (!state) {
            // Begins exactly at the position requested, so that nothing is missing at the start.
            state = this.stretch = { read: this.position, offset: overlap, previous: null };
        }

        for (let i = 0; i < count; i++) {
            if (state.offset >= length) {
                const continued = state.read + state.offset * step;
                const nominal = this.position + (i * tempo + lead) * step;
                state.previous = continued;
                state.read = this.#findMatch(continued, nominal, overlap);
                state.offset = 0;
            }

            const p = state.read + state.offset * step;
            let l = this.sample(p, 0), r = second ? this.sample(p, 1) : l;

            if (state.offset < overlap && state.previous !== null) {
                const q = state.previous + state.offset * step;
                const mix = (state.offset + 0.5) / overlap;
                const previousLeft = this.sample(q, 0), previousRight = second ? this.sample(q, 1) : previousLeft;
                l = l * mix + previousLeft * (1 - mix);
                r = r * mix + previousRight * (1 - mix);
            }

            left[start + i] = l;
            right[start + i] = r;
            state.offset++;
        }
    }

    #findMatch(continued, nominal, overlap) {
        const { data, channels, frames } = this.sound;
        const step = this.step;
        const range = Math.round(SEARCH * Math.abs(this.frequency));
        const base = Math.round(nominal), reference = Math.round(continued);
        const direction = step < 0 ? -1 : 1;
        const size = Math.max(8, Math.round(overlap * Math.abs(step)));

        const correlate = (offset, stride) => {
            let sum = 0, energy = 1;
            for (let i = 0; i < size; i += stride) {
                const a = (reference + i * direction), b = (base + offset + i * direction);
                if (a < 0 || b < 0 || a >= frames || b >= frames)
                    continue;
                const x = data[a * channels], y = data[b * channels];
                sum += x * y;
                energy += y * y;
            }
            // Slightly prefer staying close to the nominal position, as anything else is heard as uneven timing.
            const distance = offset / range;
            return sum / Math.sqrt(energy) * (1 - 0.2 * distance * distance * Math.sign(sum));
        };

        // Starts from the nominal position, so that it is kept to unless there is something better (in silence, everything matches equally).
        let best = 0, bestScore = correlate(0, 3);
        for (let distance = 6; distance <= range; distance += 6) {
            for (const offset of [distance, -distance]) {
                const score = correlate(offset, 3);
                if (score > bestScore) {
                    bestScore = score;
                    best = offset;
                }
            }
        }

        const coarse = best;
        bestScore = correlate(coarse, 1);
        for (let offset = coarse - 5; offset <= coarse + 5; offset++) {
            const score = correlate(offset, 1);
            if (score > bestScore) {
                bestScore = score;
                best = offset;
            }
        }

        return base + best;
    }
}

class Mixer {
    gain = 1;
    appliedGain = 1;
    filters = new Map();
    left = new Float32Array(128);
    right = new Float32Array(128);

    process(frames) {
        const { left, right } = this;

        for (const f of this.filters.values()) {
            for (const [buffer, state] of [[left, f.left], [right, f.right]]) {
                let [x1, x2, y1, y2] = state;
                for (let i = 0; i < frames; i++) {
                    const x = buffer[i];
                    const y = f.b0 * x + f.b1 * x1 + f.b2 * x2 - f.a1 * y1 - f.a2 * y2;
                    x2 = x1; x1 = x;
                    y2 = y1; y1 = Math.abs(y) < 1e-20 ? 0 : y;
                    buffer[i] = y;
                }
                state[0] = x1; state[1] = x2; state[2] = y1; state[3] = y2;
            }
        }
    }
}

class OsuAudioProcessor extends AudioWorkletProcessor {
    sounds = new Map();
    voices = new Map();
    playing = new Set();
    mixers = new Map([[0, new Mixer()]]);
    fading = [];
    events = [];
    left = new Float32Array(128);
    right = new Float32Array(128);

    constructor() {
        super();
        this.port.onmessage = ({ data }) => {
            data.port.onmessage = message => this.receive(message.data);
            this.output = data.port;
        };
    }

    mixer(id) {
        let mixer = this.mixers.get(id);
        if (!mixer)
            this.mixers.set(id, mixer = new Mixer());
        return mixer;
    }

    receive(message) {
        if (message.sound !== undefined) {
            this.sounds.set(message.sound, message);
            return;
        }

        const [command, a, b, c, d, e, f, g] = message;
        const voice = this.voices.get(a);

        switch (command) {
            case 1:
                this.voices.set(a, new Voice(a, this.sounds.get(b), c));
                break;

            case 2:
                voice.epoch = b;
                voice.playing = true;
                voice.stretch = null;
                voice.updateGain(true);
                this.playing.add(voice);
                this.report(voice);
                break;

            case 3:
                this.fadeOut(voice);
                voice.epoch = b;
                voice.playing = false;
                voice.position = c;
                this.playing.delete(voice);
                this.report(voice);
                break;

            case 4:
                this.fadeOut(voice);
                voice.epoch = b;
                voice.position = c;
                voice.stretch = null;
                this.report(voice);
                break;

            case 5:
                voice.frequency = b;
                voice.tempo = c;
                if (voice.playing)
                    this.report(voice);
                break;

            case 6:
                voice.volume = b;
                voice.pan = c;
                voice.updateGain(!voice.playing);
                break;

            case 7:
                voice.loop = b !== 0;
                break;

            case 8:
                this.fadeOut(voice);
                this.playing.delete(voice);
                this.voices.delete(a);
                break;

            case 9:
                voice.mixer = b;
                break;

            case 10:
                this.mixer(a).gain = b;
                break;

            case 11: {
                const filters = this.mixer(a).filters;
                const state = filters.get(b) ?? { left: [0, 0, 0, 0], right: [0, 0, 0, 0] };
                filters.set(b, Object.assign(state, { b0: c, b1: d, b2: e, a1: f, a2: g }));
                break;
            }

            case 12:
                this.mixer(a).filters.delete(b);
                break;

            case 13:
                this.sounds.delete(a);
                break;
        }
    }

    report(voice, flags = 0, frameOffset = 0) {
        this.events.push(voice.id, voice.epoch, currentTime + frameOffset / sampleRate, voice.position, voice.speed, flags);
    }

    /** Stopping abruptly would be heard as a click. */
    fadeOut(voice) {
        if (!voice.playing || (voice.left === 0 && voice.right === 0))
            return;

        const copy = Object.assign(Object.create(Voice.prototype), voice);
        copy.stretch = null;
        copy.tempo = 1;
        // Renders with whatever was read last when stretching, as that may be elsewhere than the nominal position.
        if (voice.stretch)
            copy.position = voice.stretch.read + voice.stretch.offset * voice.step;
        copy.targetLeft = copy.targetRight = 0;
        this.fading.push(copy);
    }

    mix(voice, start, count) {
        const { left, right } = this;
        const mixer = this.mixer(voice.mixer);
        const leftStep = (voice.targetLeft - voice.left) / 128, rightStep = (voice.targetRight - voice.right) / 128;

        for (let i = start; i < start + count; i++) {
            mixer.left[i] += left[i] * (voice.left += leftStep);
            mixer.right[i] += right[i] * (voice.right += rightStep);
        }
    }

    advance(voice, frames) {
        const { left, right } = this;
        let start = 0;

        while (start < frames) {
            const speed = voice.step * voice.tempo;
            const end = voice.sound.frames;
            const remaining = speed > 0 ? Math.ceil((end - voice.position) / speed) : speed < 0 ? Math.ceil(voice.position / -speed) : Infinity;
            const count = Math.max(0, Math.min(frames - start, remaining));

            if (count > 0) {
                voice.render(left, right, start, count);
                this.mix(voice, start, count);
                voice.position += speed * count;
                start += count;
            }

            if (count === remaining) {
                if (voice.loop && end > 0) {
                    // Retains the fraction of a frame by which the end was exceeded.
                    voice.position = speed > 0 ? (voice.position - end) % end : end + voice.position % end;
                    this.report(voice, LOOPED, start);
                } else {
                    voice.playing = false;
                    voice.position = speed > 0 ? end : 0;
                    this.playing.delete(voice);
                    this.report(voice, ENDED, start);
                    return;
                }
            }
        }

        voice.left = voice.targetLeft;
        voice.right = voice.targetRight;
    }

    process(_, [[left, right]]) {
        const frames = left.length;

        for (const mixer of this.mixers.values()) {
            mixer.left.fill(0);
            mixer.right.fill(0);
        }

        for (const voice of this.playing)
            this.advance(voice, frames);

        for (const voice of this.fading) {
            voice.render(this.left, this.right, 0, frames);
            this.mix(voice, 0, frames);
        }
        this.fading.length = 0;

        for (const mixer of this.mixers.values()) {
            mixer.process(frames);
            const step = (mixer.gain - mixer.appliedGain) / frames;
            for (let i = 0; i < frames; i++) {
                const gain = mixer.appliedGain += step;
                left[i] += mixer.left[i] * gain;
                right[i] += mixer.right[i] * gain;
            }
            mixer.appliedGain = mixer.gain;
        }

        if (this.events.length > 0) {
            this.output.postMessage(this.events);
            this.events = [];
        }

        return true;
    }
}

registerProcessor('osu-audio', OsuAudioProcessor);

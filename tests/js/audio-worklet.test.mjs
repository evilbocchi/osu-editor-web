import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const RATE = 44100, BLOCK = 128;
const source = readFileSync(new URL('../../src/OsuEditorWeb/wwwroot/js/audio-worklet.js', import.meta.url), 'utf8');

/** Runs the actual worklet outside of a browser. */
class Harness {
    blocks = 0;
    events = [];

    constructor() {
        const scope = { AudioWorkletProcessor: class { port = {}; }, sampleRate: RATE };
        Object.defineProperty(scope, 'currentTime', { get: () => this.blocks * BLOCK / RATE });
        let Processor;
        new Function('scope', 'registerProcessor', `with (scope) { ${source} }`)(scope, (_, type) => Processor = type);
        this.processor = new Processor();
        this.port = { postMessage: events => { for (let i = 0; i < events.length; i += 6) this.events.push(events.slice(i, i + 6)); } };
        this.processor.port.onmessage({ data: { port: this.port } });
    }

    send(...command) { this.port.onmessage({ data: command }); }

    sound(id, samples, channels = 1) {
        const data = samples instanceof Int16Array ? samples : Int16Array.from(samples);
        this.port.onmessage({ data: { sound: id, channels, frames: data.length / channels, data } });
    }

    play(voice, sound, frequency = RATE) {
        this.send(1, voice, sound, frequency);
        this.send(2, voice, 1);
    }

    /** Renders at least the given amount of frames, returning the left and right channels. */
    run(frames) {
        const count = Math.ceil(frames / BLOCK), left = new Float32Array(count * BLOCK), right = new Float32Array(count * BLOCK);
        for (let i = 0; i < count; i++) {
            this.processor.process([], [[left.subarray(i * BLOCK, (i + 1) * BLOCK), right.subarray(i * BLOCK, (i + 1) * BLOCK)]]);
            this.blocks++;
        }
        return [left, right];
    }
}

const sine = (frequency, seconds, amplitude = 10000) => Int16Array.from({ length: Math.round(seconds * RATE) }, (_, i) => Math.round(amplitude * Math.sin(2 * Math.PI * frequency * i / RATE)));
const ramp = length => Int16Array.from({ length }, (_, i) => i % 30000);
const rms = data => Math.sqrt(data.reduce((sum, x) => sum + x * x, 0) / data.length);

function dominantFrequency(data, from, to) {
    let best = 0, bestPower = 0;
    for (let f = from; f <= to; f += 2) {
        let re = 0, im = 0;
        for (let i = 0; i < data.length; i++) {
            const window = 0.5 - 0.5 * Math.cos(2 * Math.PI * i / data.length);
            re += data[i] * window * Math.cos(2 * Math.PI * f * i / RATE);
            im += data[i] * window * Math.sin(2 * Math.PI * f * i / RATE);
        }
        if (re * re + im * im > bestPower)
            [best, bestPower] = [f, re * re + im * im];
    }
    return best;
}

test('plays samples unchanged, from exactly where it was asked to', () => {
    const h = new Harness();
    const samples = ramp(20000);
    h.sound(1, samples);
    h.send(1, 7, 1, RATE);
    h.send(4, 7, 1, 5000);
    h.send(2, 7, 2);
    const [left, right] = h.run(1024);
    for (let i = 0; i < 1024; i++) {
        assert.equal(left[i], samples[5000 + i] / 32768);
        assert.equal(right[i], left[i]);
    }
    assert.deepEqual(h.events.at(-1), [7, 2, 0, 5000, RATE, 0]);
});

test('keeps stereo channels apart', () => {
    const h = new Harness();
    h.sound(1, Int16Array.from({ length: 2000 }, (_, i) => i % 2 ? -8192 : 16384), 2);
    h.play(1, 1);
    const [left, right] = h.run(128);
    assert.equal(left[50], 0.5);
    assert.equal(right[50], -0.25);
});

test('reports the time at which a sound ends', () => {
    const h = new Harness();
    h.sound(1, ramp(1000));
    h.play(1, 1);
    const [left] = h.run(2048);
    assert.ok(left[999] !== 0 && left[1000] === 0);
    const [voice, epoch, time, position, speed, flags] = h.events.at(-1);
    assert.deepEqual([voice, epoch, position, speed, flags], [1, 1, 1000, 0, 1]);
    assert.ok(Math.abs(time - 1000 / RATE) < 1e-9);
});

test('loops without a gap', () => {
    const h = new Harness();
    h.sound(1, ramp(1000));
    h.send(1, 1, 1, RATE);
    h.send(7, 1, 1);
    h.send(2, 1, 1);
    const [left] = h.run(2560);
    for (let i = 0; i < 2560; i++)
        assert.equal(left[i], (i % 1000) / 32768);
    assert.deepEqual(h.events.filter(e => e[5] === 2).map(e => Math.round(e[2] * RATE)), [1000, 2000]);
});

test('resamples to other rates, changing pitch', () => {
    const h = new Harness();
    h.sound(1, sine(1000, 1));
    h.play(1, 1, RATE / 2);
    const [left] = h.run(8192);
    assert.equal(dominantFrequency(left, 300, 1200), 500);
});

test('plays backwards', () => {
    const h = new Harness();
    const samples = ramp(5000);
    h.sound(1, samples);
    h.send(1, 1, 1, -RATE);
    h.send(4, 1, 1, 4000);
    h.send(2, 1, 2);
    const [left] = h.run(512);
    assert.equal(left[100], samples[3900] / 32768);
});

for (const tempo of [0.25, 0.5, 0.75, 1.5, 2]) {
    test(`changes tempo to ${tempo}x without changing pitch or volume`, () => {
        const h = new Harness();
        h.sound(1, sine(800, 6));
        h.send(1, 1, 1, RATE);
        h.send(5, 1, RATE, tempo);
        h.send(2, 1, 1);
        h.run(4096);
        const [left] = h.run(RATE / 2);
        assert.ok(Math.abs(dominantFrequency(left.subarray(0, 8192), 500, 1100) - 800) <= 4);
        const level = rms(left) / (10000 / 32768 / Math.SQRT2);
        assert.ok(level > 0.93 && level < 1.05, `level is ${level}`);
        assert.equal(h.events.at(-1)[4], RATE * tempo);
    });

    test(`keeps beats where they are reported to be at ${tempo}x`, () => {
        const h = new Harness();
        const samples = new Int16Array(RATE * 5), interval = 9371;
        const beatAt = beat => beat * interval + beat * 137 % 400;
        for (let beat = 1; beat < 23; beat++)
            for (let i = 0; i < 4000; i++)
                samples[beatAt(beat) + i] = 20000 * Math.exp(-i / 800) * Math.sin(2 * Math.PI * 180 * i / RATE);

        h.sound(1, samples);
        h.send(1, 1, 1, RATE);
        h.send(5, 1, RATE, tempo);
        h.send(2, 1, 1);
        const [left] = h.run((samples.length - interval) / tempo);

        const errors = [];
        for (let beat = 1; beat * interval / tempo < left.length - 4000; beat++) {
            const expected = beatAt(beat) / tempo;
            const from = Math.round(expected - interval / tempo / 2);
            let at = from;
            while (at < left.length && Math.abs(left[at]) < 0.1)
                at++;
            errors.push((at - expected) / RATE * 1000);
        }

        assert.ok(errors.length >= 10);
        const mean = errors.reduce((a, b) => a + b, 0) / errors.length;
        assert.ok(Math.abs(mean) < 5, `beats are off by ${mean.toFixed(1)} ms on average, (${errors.map(e => e.toFixed(1))})`);
        assert.ok(errors.every(e => Math.abs(e) < 16), `${errors.map(e => e.toFixed(1))}`);
    });
}

test('continues from the position given when paused', () => {
    const h = new Harness();
    h.sound(1, ramp(20000));
    h.play(1, 1);
    h.run(1024);
    h.send(3, 1, 2, 700);
    h.run(256);
    h.send(2, 1, 3);
    const [left] = h.run(128);
    assert.equal(left[0], 700 / 32768);
});

test('fades out rather than clicking when stopped', () => {
    const h = new Harness();
    h.sound(1, new Int16Array(20000).fill(20000));
    h.play(1, 1);
    h.run(512);
    h.send(3, 1, 2, 500);
    const [left] = h.run(256);
    assert.ok(left[0] > 0.5 && left[127] < 0.02 && left[128] === 0);
    for (let i = 1; i < 256; i++)
        assert.ok(Math.abs(left[i] - left[i - 1]) < 0.01);
});

test('applies volume, balance and mixer gain', () => {
    const h = new Harness();
    h.sound(1, new Int16Array(20000).fill(16384));
    h.send(1, 1, 1, RATE);
    h.send(9, 1, 5);
    h.send(10, 5, 0.5);
    h.send(6, 1, 0.5, 1);
    h.send(2, 1, 1);
    h.run(256);
    const [left, right] = h.run(128);
    assert.equal(left[0], 0);
    assert.ok(Math.abs(right[0] - 0.125) < 1e-6);
});

test('survives sounds of no length', () => {
    const h = new Harness();
    h.sound(1, []);
    h.play(1, 1);
    h.send(7, 1, 1);
    h.run(128);
    h.sound(2, []);
    h.play(2, 2);
    h.run(128);
    assert.equal(h.events.at(-1)[5], 1);
});

#!/usr/bin/env node
// Measures how long frames take while a beatmap plays in the editor, using whatever was last built into dist/.
//
//   node scripts/benchmark.mjs [--profile] [--gl] [--headed] [--software] [--difficulty=Insane] [--seconds=10]
//                              [--hz=240] [--beatmap=path] [--v8=flags]
//
// "Work" is the time spent by the game itself, which decides the highest frame rate possible. How often frames are actually shown is
// decided by the display (60 times per second without one). --profile additionally lists the functions taking the most time, and --gl
// how often each function of WebGL is called. --hz stands in for a faster display, which matters as less is done per frame then: some parts
// of the interface don't update more than about 60 times per second. --v8 passes flags to the JavaScript engine. DIST can be set to measure another build.
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { Session, archives, root } from '../tests/browser/session.mjs';

const option = (name, fallback) => process.argv.find(a => a.startsWith(`--${name}=`))?.slice(name.length + 3) ?? fallback;
const flag = name => process.argv.includes(`--${name}`);

const difficulty = option('difficulty', 'Insane');
const seconds = Number(option('seconds', 10));

const session = await Session.create({
    headless: !flag('headed'),
    viewport: { width: 1920, height: 1080 },
    args: [
        ...(flag('software') ? ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] : ['--use-angle=gl', '--enable-gpu']),
        '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required',
        // Playback follows the audio device, which can stop for seconds at a time in a virtual machine.
        '--disable-audio-output',
        ...(option('v8') ? [`--js-flags=${option('v8')}`] : []),
    ],
});

/** Starts a CPU profile of the worker. Playwright only gives access to the page, which can however talk to its workers. */
async function profileWorker() {
    const cdp = await session.context.newCDPSession(session.page);
    const pending = new Map();
    let id = 0, target;
    const attached = new Promise(resolve => cdp.on('Target.attachedToTarget', e => e.targetInfo.type === 'worker' && resolve(e.sessionId)));
    cdp.on('Target.receivedMessageFromTarget', e => {
        const message = JSON.parse(e.message);
        pending.get(message.id)?.(message.result ?? message);
        pending.delete(message.id);
    });
    await cdp.send('Target.setAutoAttach', { autoAttach: true, waitForDebuggerOnStart: false, flatten: false });
    target = await attached;
    const send = (method, params = {}) => new Promise(resolve => {
        pending.set(++id, resolve);
        cdp.send('Target.sendMessageToTarget', { sessionId: target, message: JSON.stringify({ id, method, params }) });
    });
    await send('Profiler.enable');
    await send('Profiler.setSamplingInterval', { interval: 200 });
    await send('Profiler.start');
    return async () => (await send('Profiler.stop')).profile;
}

function report(profile, frames) {
    const file = join(root, 'src/OsuEditorWeb/obj/aot/Release/net10.0/wasm/for-publish/dotnet.native.js.symbols');
    const symbols = new Map(readFileSync(file, 'utf8').split('\n').map(l => [Number(l.slice(0, l.indexOf(':'))), l.slice(l.indexOf(':') + 1)]));
    const nameOf = ({ functionName, url }) => {
        const index = functionName.match(/^wasm-function\[(\d+)\]$/)?.[1];
        return index ? symbols.get(Number(index)) ?? functionName : functionName || `(anonymous ${url.split('/').pop()})`;
    };

    const nodes = new Map(profile.nodes.map(n => [n.id, n]));
    const self = new Map();
    profile.samples.forEach((s, i) => self.set(s, (self.get(s) ?? 0) + (profile.timeDeltas[i] ?? 0) / 1000));

    const selfByName = new Map(), totalByName = new Map();
    const add = (map, name, value) => map.set(name, (map.get(name) ?? 0) + value);
    const visit = (node, stack) => {
        const name = nameOf(node.callFrame);
        const isNew = !stack.has(name);
        if (isNew) stack.add(name);
        let total = self.get(node.id) ?? 0;
        add(selfByName, name, total);
        for (const child of node.children ?? [])
            total += visit(nodes.get(child), stack);
        if (isNew) {
            stack.delete(name);
            add(totalByName, name, total);
        }
        return total;
    };
    visit(profile.nodes[0], new Set());

    const list = (title, map, count) => {
        console.log(`\n${title} (ms per frame)`);
        for (const [name, time] of [...map].sort((a, b) => b[1] - a[1]).slice(0, count))
            console.log(`  ${(time / frames).toFixed(3).padStart(8)}  ${name.slice(0, 170)}`);
    };
    list('Self time', selfByName, 70);
    list('Total time', totalByName, 160);
}

try {
    await session.open();
    const worker = () => session.page.workers()[0];
    console.log(await worker().evaluate(() => {
        const gl = new OffscreenCanvas(1, 1).getContext('webgl2');
        return gl.getParameter(gl.getExtension('WEBGL_debug_renderer_info')?.UNMASKED_RENDERER_WEBGL ?? gl.RENDERER);
    }));

    const files = option('beatmap', join(archives, '241526 Soleily - Renatus.osz'));
    await session.chooseFile(() => session.click('Import'), files);
    await session.waitFor(s => s.beatmapSets === 1);
    await session.page.waitForTimeout(3000);
    await session.click(difficulty);
    await session.waitFor(s => s.difficulty === difficulty);
    await session.press('Enter');
    await session.waitFor(s => s.screen === 'WebEditor' && s.objects > 0);
    await session.page.waitForTimeout(4000);

    await worker().evaluate(hz => {
        self.frames = [];
        let request = self.requestAnimationFrame.bind(self);

        if (hz) {
            // Stands in for a faster display, as the browser never goes above 60 Hz without a real one. Goes through messages for others to be received.
            const { port1, port2 } = new MessageChannel();
            let next = 0, pending = null, id = 0;
            port1.onmessage = () => {
                const now = performance.now();
                if (!pending)
                    return;
                if (now < next)
                    return port2.postMessage(0);
                next = Math.max(next + 1000 / hz, now);
                const callback = pending;
                pending = null;
                callback(now);
            };
            request = callback => {
                pending = callback;
                port2.postMessage(0);
                return ++id;
            };
            self.cancelAnimationFrame = () => pending = null;
        }

        self.requestAnimationFrame = callback => request(time => {
            const start = performance.now();
            callback(time);
            self.frames.push([start, performance.now() - start]);
        });
    }, Number(option('hz', 0)));

    const measure = async name => {
        await worker().evaluate(() => self.frames.length = 0);
        await session.page.waitForTimeout(seconds * 1000);
        const frames = await worker().evaluate(() => self.frames.slice());
        const work = frames.map(f => f[1]).sort((a, b) => a - b);
        const at = p => work[Math.min(work.length - 1, Math.floor(work.length * p))].toFixed(2);
        const span = frames.at(-1)[0] - frames[0][0];
        const mean = work.reduce((a, b) => a + b, 0) / work.length;
        console.log(`${name.padEnd(10)} ${((frames.length - 1) / span * 1000).toFixed(0).padStart(4)} fps   work: mean ${mean.toFixed(2)}  median ${at(0.5)}  95% ${at(0.95)}  99% ${at(0.99)}  max ${at(1)} ms`);
        return frames.length;
    };

    await measure('paused');
    // Past the introduction, where there's more going on.
    await session.page.mouse.move(960, 500);
    await session.press('Space');
    await session.waitFor(s => s.time > 25000);
    await measure('playing');

    if (flag('gl')) {
        const [calls, frames] = await worker().evaluate(async () => {
            const calls = {}, prototype = WebGL2RenderingContext.prototype, originals = {};
            for (const name of Object.getOwnPropertyNames(prototype)) {
                const { value } = Object.getOwnPropertyDescriptor(prototype, name);
                if (typeof value !== 'function' || name === 'constructor')
                    continue;
                originals[name] = value;
                prototype[name] = function (...args) {
                    calls[name] = (calls[name] ?? 0) + 1;
                    return value.apply(this, args);
                };
            }
            const start = self.frames.length;
            await new Promise(resolve => setTimeout(resolve, 5000));
            Object.assign(prototype, originals);
            return [calls, self.frames.length - start];
        });
        console.log('\nGL calls per frame');
        for (const [name, count] of Object.entries(calls).sort((a, b) => b[1] - a[1]))
            console.log(`  ${(count / frames).toFixed(1).padStart(8)}  ${name}`);
    }

    if (flag('profile')) {
        const stop = await profileWorker();
        const frames = await measure('profiled');
        const profile = await stop();
        mkdirSync(join(root, 'build'), { recursive: true });
        writeFileSync(join(root, 'build/benchmark.cpuprofile'), JSON.stringify(profile));
        report(profile, frames);
    }

    await session.screenshot('benchmark');
    if (session.errors.length)
        console.log(session.errors.join('\n'));
} catch (error) {
    await session.screenshot('benchmark');
    console.error(error, session.errors.join('\n'));
} finally {
    await session.close();
}

process.exit(0);

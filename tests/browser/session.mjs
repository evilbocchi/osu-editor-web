// Runs the game in a browser, for tests to use as a person would.
import { mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join } from 'node:path';
import { serve } from '../../scripts/serve.mjs';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

export const root = join(import.meta.dirname, '../..');
export const archives = join(root, 'upstream/osu/osu.Game.Tests/Resources/Archives');
const screenshots = join(root, 'build/screenshots');

// Not using a graphics card makes everything slow, even more so where there are few cores.
const TIMEOUT = 60000;

export class Session {
    errors = [];
    requests = new Set();

    static async create({ viewport = { width: 1280, height: 720 }, args = [], ...launch } = {}) {
        const session = new Session();
        session.server = await serve();
        session.origin = `http://localhost:${session.server.address().port}`;
        session.browser = await chromium.launch({
            args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--autoplay-policy=no-user-gesture-required', ...args],
            ...launch,
        });
        session.context = await session.browser.newContext({ viewport, acceptDownloads: true });
        await session.context.addInitScript(recordAudio);
        return session;
    }

    /** Opens the game in a new tab, closing the previous one. */
    async open() {
        await this.page?.close();
        const page = this.page = await this.context.newPage();
        page.on('pageerror', error => this.errors.push(`${error.stack}`));
        page.on('crash', () => this.errors.push('The page crashed.'));
        page.on('console', message => message.type() === 'error' && this.errors.push(message.text()));
        page.on('request', request => this.requests.add(new URL(request.url()).origin));
        await page.goto(`${this.origin}/?debug`);
        await this.waitFor(s => s.screen === 'EditorSongSelect');
        await page.waitForFunction(() => document.getElementById('splash').className === 'done');
        await page.mouse.move(640, 300);
        await page.waitForTimeout(500);
    }

    async close() {
        await this.browser.close();
        this.server.close();
    }

    get #worker() {
        return this.page.workers()[0];
    }

    async state() {
        const values = await this.#worker?.evaluate(() => self.inspect && [...JSON.parse(self.inspect.Describe()), performance.now()]);
        const [screen, title, difficulty, ruleset, beatmapSets, objects, time, running, length, unsaved, tab, videoFrames, frameTime, now] = values?.length > 1 ? values : [];
        return { screen, title, difficulty, ruleset, beatmapSets, objects, time, running, length, unsaved, tab, videoFrames, frameTime, now };
    }

    /** Waits for the state of the game to match. */
    async waitFor(condition, timeout = TIMEOUT) {
        const end = Date.now() + timeout;
        let state;
        while (Date.now() < end) {
            state = await this.state();
            if (condition(state))
                return state;
            const crash = await this.page.evaluate(() => !document.getElementById('details').hidden && document.getElementById('splash').innerText);
            if (crash)
                throw new Error(crash);
            await this.page.waitForTimeout(100);
        }
        await this.screenshot('timeout');
        throw new Error(`Waited too long for ${condition}, with ${JSON.stringify(state)}. ${this.errors.join('\n')}`);
    }

    /** Runs something where the game does. */
    evaluateInWorker(action, argument) {
        return this.#worker.evaluate(action, argument);
    }

    async has(text) {
        return await this.#worker.evaluate(text => self.inspect.Find(text), text) !== '';
    }

    /** Clicks some text once it can be seen (and isn't moving any more). */
    async click(text, options) {
        const end = Date.now() + TIMEOUT;
        let previous = '', since = 0;
        while (Date.now() < end) {
            // Positions only change with frames, which can be far apart without a graphics card, so a frame has to have passed without one.
            const [position, frame] = await this.#worker.evaluate(text => [self.inspect.Find(text), JSON.parse(self.inspect.Describe())[12] ?? 0], text);
            if (position !== '' && position === previous && frame > since) {
                await this.clickAt(...position.split(',').map(Number), options);
                return;
            }
            if (position !== previous) {
                previous = position;
                since = frame;
            }
            await this.page.waitForTimeout(150);
        }
        await this.screenshot('timeout');
        throw new Error(`There is no "${text}".`);
    }

    async clickAt(x, y, options) {
        const { mouse } = this.page;
        await mouse.move(x, y, { steps: 3 });
        await this.page.waitForTimeout(100);
        await mouse.down(options);
        await this.page.waitForTimeout(60);
        await mouse.up(options);
        await this.page.waitForTimeout(150);
    }

    async press(keys) {
        await this.page.keyboard.press(keys, { delay: 50 });
        await this.page.waitForTimeout(150);
    }

    async chooseFile(action, ...paths) {
        const [chooser] = await Promise.all([this.page.waitForEvent('filechooser', { timeout: TIMEOUT }), action()]);
        await chooser.setFiles(paths);
    }

    /** Has the page get a real folder from the browser's folder picker, which itself can't be shown to tests. */
    async provideFolder(path) {
        await this.page.evaluate(() => {
            const target = document.createElement('div');
            target.style = 'position: fixed; inset: 0; z-index: 1000';
            target.ondragover = event => event.preventDefault();
            document.body.append(target);
            self.showDirectoryPicker = new Promise(resolve => target.ondrop = event => {
                event.preventDefault();
                target.remove();
                const handle = event.dataTransfer.items[0].getAsFileSystemHandle();
                self.showDirectoryPicker = () => handle;
                resolve();
            });
        });
        const client = await this.context.newCDPSession(this.page);
        for (const type of ['dragEnter', 'dragOver', 'drop'])
            await client.send('Input.dispatchDragEvent', { type, x: 100, y: 100, data: { items: [], files: [path], dragOperationsMask: 1 } });
        await this.page.waitForFunction(() => typeof self.showDirectoryPicker === 'function');
    }

    async drop(name, bytes) {
        await this.page.evaluate(([data, name]) => {
            const transfer = new DataTransfer();
            transfer.items.add(new File([Uint8Array.from(atob(data), c => c.charCodeAt(0))], name));
            for (const type of ['dragenter', 'dragover', 'drop'])
                document.getElementById('game').dispatchEvent(new DragEvent(type, { dataTransfer: transfer, bubbles: true, cancelable: true }));
        }, [bytes.toString('base64'), name]);
    }

    async download(action) {
        const [download] = await Promise.all([this.page.waitForEvent('download', { timeout: TIMEOUT }), action()]);
        return { name: download.suggestedFilename(), path: await download.path() };
    }

    /** @returns {Promise<string[]>} the contents of all .osu files in the game's storage. */
    beatmapFiles() {
        return this.#worker.evaluate(() => {
            const result = [];
            const visit = path => {
                for (const name of self.FS.readdir(path).filter(n => n !== '.' && n !== '..')) {
                    const child = `${path}/${name}`, { mode, size } = self.FS.stat(child);
                    if (self.FS.isDir(mode))
                        visit(child);
                    else if (size < 1 << 20) {
                        const text = new TextDecoder().decode(self.FS.readFile(child));
                        if (text.startsWith('osu file format'))
                            result.push(text);
                    }
                }
            };
            visit('/osu/osu/files');
            return result;
        });
    }

    /** @returns {Promise<string[]>} everything the game has logged as an error since it was opened. */
    loggedErrors() {
        return this.#worker.evaluate(() => {
            const directory = '/osu/osu/logs';
            const names = self.FS.readdir(directory).filter(n => n.endsWith('.log'));
            const latest = Math.max(...names.map(n => parseInt(n)));
            return names.filter(n => parseInt(n) === latest)
                .flatMap(n => new TextDecoder().decode(self.FS.readFile(`${directory}/${n}`)).split('\n'))
                .filter(line => line.includes('[error]'));
        });
    }

    /** @returns {Promise<number>} how loud the page is during some time, in milliseconds. */
    loudness(duration) {
        return this.page.evaluate(async duration => {
            const { recorded } = self;
            recorded.length = 0;
            await new Promise(resolve => setTimeout(resolve, duration));
            const samples = recorded.flatMap(block => [...block]);
            return Math.sqrt(samples.reduce((sum, x) => sum + x * x, 0) / Math.max(1, samples.length));
        }, duration);
    }

    async screenshot(name) {
        mkdirSync(screenshots, { recursive: true });
        await this.page.screenshot({ path: join(screenshots, `${name}.png`) });
    }
}

function recordAudio() {
    const connect = AudioNode.prototype.connect;
    self.recorded = [];
    let recorder;
    AudioNode.prototype.connect = function (...args) {
        if (this instanceof AudioWorkletNode && !recorder) {
            recorder = this.context.createScriptProcessor(4096, 2, 1);
            recorder.onaudioprocess = event => self.recorded.push(event.inputBuffer.getChannelData(0).slice());
            connect.call(this, recorder);
            connect.call(recorder, this.context.destination);
        }
        return connect.apply(this, args);
    };
}

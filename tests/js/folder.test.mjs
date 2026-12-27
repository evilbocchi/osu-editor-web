import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { beforeEach, mock, test } from 'node:test';
import { BACKUPS, Folders } from '../../src/OsuEditorWeb/wwwroot/js/folder.js';

const hashOf = text => createHash('sha256').update(text).digest('hex');

/** A folder which works like the ones browsers give access to. */
class Directory {
    kind = 'directory';
    entriesByName = new Map();
    permission = 'granted';
    missing = false;

    constructor(name) {
        this.name = name;
    }

    #check() {
        if (this.permission !== 'granted')
            throw new DOMException('', 'NotAllowedError');
        if (this.missing)
            throw new DOMException('', 'NotFoundError');
    }

    async *entries() {
        this.#check();
        yield* [...this.entriesByName];
    }

    #get(name, kind, options, create) {
        this.#check();
        if (/[:?*]/.test(name))
            throw new TypeError('Name is not allowed.');
        if (!this.entriesByName.has(name)) {
            if (!options?.create)
                throw new DOMException('', 'NotFoundError');
            this.entriesByName.set(name, create());
        }
        return this.entriesByName.get(name);
    }

    getFileHandle = async (name, options) => this.#get(name, 'file', options, () => new FileEntry(name, ''));
    getDirectoryHandle = async (name, options) => this.#get(name, 'directory', options, () => new Directory(name));
    removeEntry = async name => {
        this.#check();
        assert.ok(this.entriesByName.delete(name));
    };
    queryPermission = async () => this.permission;
    isSameEntry = async other => this === other;

    /** What is in the folder as an object, leaving out backups. */
    get content() {
        return Object.fromEntries([...this.entriesByName].filter(([name]) => name !== BACKUPS)
            .map(([name, entry]) => [name, entry.kind === 'file' ? entry.text : entry.content]));
    }

    get backups() {
        return Object.values(this.entriesByName.get(BACKUPS)?.content ?? {});
    }

    put(name, text) {
        const [first, ...rest] = name.split('/');
        if (rest.length > 0) {
            if (!this.entriesByName.has(first))
                this.entriesByName.set(first, new Directory(first));
            this.entriesByName.get(first).put(rest.join('/'), text);
        } else if (this.entriesByName.has(first))
            this.entriesByName.get(first).change(text);
        else
            this.entriesByName.set(first, new FileEntry(first, text));
    }
}

class FileEntry {
    kind = 'file';
    problem = null;
    beforeClose = null;

    constructor(name, text) {
        this.name = name;
        this.change(text);
    }

    change(text) {
        this.text = text;
        this.lastModified = Date.now();
    }

    getFile = async () => {
        if (this.problem)
            throw new DOMException('', this.problem);
        const file = new File([this.text], this.name, { lastModified: this.lastModified });
        return file;
    };

    createWritable = async () => {
        if (this.problem)
            throw new DOMException('', this.problem);
        let text = '';
        return {
            write: async bytes => {
                text += Buffer.from(bytes).toString();
                await this.beforeClose?.();
            },
            abort: async () => {},
            close: async () => this.change(text),
        };
    };
}

let folder, folders, editor, contents, received, discarded, stored, chosen;

const files = () => Object.entries(editor).map(([name, text]) => {
    contents.set(hashOf(text), text);
    return { name, hash: hashOf(text), path: hashOf(text) };
});

function create() {
    folders = new Folders({
        store: { get: async id => stored.get(id), set: async (id, link) => stored.set(id, { ...link, base: new Map(link.base) }) },
        page: { supported: true, choose: async () => chosen, unlock: async handle => { handle.permission = 'granted'; return true; } },
        read: path => new Uint8Array(Buffer.from(contents.get(path))),
        add: (blob, name) => (received.push({ blob, name }), `/imported/${name}`),
        discard: path => discarded.push(path),
        observe: async () => null,
    });
}

/** Does what the game does: goes on until nothing is left to do, or something has to be decided. */
async function sync(canApply = true) {
    const all = { written: [], incoming: [], conflicts: [], failed: [] };
    for (let i = 0; i < 40; i++) {
        const result = await folders.sync('set', files(), canApply);
        if (result.state !== 'ready')
            return result;
        for (const name of Object.keys(all))
            all[name].push(...result[name] ?? []);

        for (const { name, path } of canApply ? result.incoming ?? [] : []) {
            if (path)
                editor[name] = await received.findLast(f => f.name === name).blob.text();
            else
                delete editor[name];
        }

        if (all.conflicts.length > 0 || (!canApply && all.incoming.length > 0))
            break;
        mock.timers.tick(1000);
    }
    return all;
}

const choose = () => folders.choose('set', files());

beforeEach(() => {
    mock.timers.reset();
    mock.timers.enable({ apis: ['Date'], now: 1e12 });
    folder = chosen = new Directory('map');
    editor = { 'a [Hard].osu': 'hard', 'a [Easy].osu': 'easy', 'song.mp3': 'music', 'sb/dot.png': 'dot' };
    contents = new Map();
    stored = new Map();
    received = [];
    discarded = [];
    create();
});

test('writes everything to an empty folder, and what is saved from then on', async () => {
    assert.deepEqual(await choose(), { state: 'ready', folder: 'map', ignored: 0 });
    await sync();
    assert.deepEqual(folder.content, { 'a [Hard].osu': 'hard', 'a [Easy].osu': 'easy', 'song.mp3': 'music', sb: { 'dot.png': 'dot' } });

    editor['a [Hard].osu'] = 'harder';
    const result = await sync();
    assert.deepEqual(result.written, ['a [Hard].osu']);
    assert.deepEqual(result.incoming, []);
    assert.equal(folder.content['a [Hard].osu'], 'harder');
    assert.deepEqual(folder.backups, []);
});

test('finds files which have been changed, added and removed', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'outside');
    folder.put('sb/new/line.png', 'line');
    folder.entriesByName.delete('song.mp3');

    const result = await sync();
    assert.deepEqual(result.incoming.map(f => f.name).sort(), ['a [Hard].osu', 'sb/new/line.png', 'song.mp3']);
    assert.deepEqual(editor, { 'a [Hard].osu': 'outside', 'a [Easy].osu': 'easy', 'sb/dot.png': 'dot', 'sb/new/line.png': 'line' });
    assert.deepEqual(result.written, []);
});

test('leaves alone what was there before, and what beatmaps do not consist of', async () => {
    folder.put('notes.txt', 'mine');
    folder.put('photo.jpg', 'mine');
    folder.put('taxes/2025.png', 'mine');
    folder.put('sb/draft.png', 'mine');
    assert.equal((await choose()).ignored, 4);
    await sync();

    folder.put('photo.jpg', 'edited');
    folder.put('taxes/2026.png', 'mine');
    folder.put('a [Hard].osu.tmp', 'temporary');
    folder.put('desktop.ini', 'windows');
    folder.put('.git/icon.png', 'hidden');
    assert.deepEqual((await sync()).incoming, []);
    assert.equal(folder.content['notes.txt'], 'mine');

    // Even if the beatmap gets one of the same name.
    editor['photo.jpg'] = 'background';
    assert.deepEqual((await sync()).conflicts, ['photo.jpg']);
    assert.equal(folder.content['photo.jpg'], 'edited');
});

test('keeps its own files in directories which it otherwise leaves alone', async () => {
    folder.put('storyboard/mine.png', 'mine');
    editor['.hidden/dot.png'] = 'dot';
    editor[`${BACKUPS}/old.osu`] = 'old';
    await choose();
    await sync();
    editor['storyboard/line.png'] = 'line';
    await sync();
    assert.deepEqual(folder.content.storyboard, { 'mine.png': 'mine', 'line.png': 'line' });
    assert.deepEqual(folder.content['.hidden'], { 'dot.png': 'dot' });
    assert.deepEqual(folder.backups, []);
    assert.deepEqual((await sync()).incoming, []);
    assert.equal(Object.keys(editor).length, 7);

    folder.put('storyboard/line.png', 'thicker line');
    await sync();
    assert.equal(editor['storyboard/line.png'], 'thicker line');
    assert.ok(!('storyboard/mine.png' in editor));
});

test('does not mix two beatmaps', async () => {
    folder.put('other [Normal].osu', 'other');
    folder.put('song.mp3', 'other music');
    assert.equal((await choose()).state, 'other');
    assert.deepEqual(await sync(), { state: 'none' });
    assert.deepEqual(folder.content, { 'other [Normal].osu': 'other', 'song.mp3': 'other music' });
});

test('takes everything from a folder which the beatmap is already in, and asks about differences', async () => {
    folder.put('a [Hard].osu', 'different');
    folder.put('a [Easy].osu', 'easy');
    folder.put('a [Extra].osu', 'extra');
    assert.equal((await choose()).state, 'ready');
    const result = await sync();
    assert.deepEqual(result.conflicts, ['a [Hard].osu']);
    assert.equal(folder.content['a [Hard].osu'], 'different');
    assert.equal(editor['a [Extra].osu'], 'extra');
});

for (const keepFolder of [true, false]) {
    test(`keeps the ${keepFolder ? 'folder' : 'editor'}'s version if both have changed, with a backup of the other`, async () => {
        await choose();
        await sync();
        folder.put('a [Hard].osu', 'outside');
        editor['a [Hard].osu'] = 'inside';
        editor['a [Easy].osu'] = 'easier';

        const { conflicts, written } = await sync();
        assert.deepEqual(conflicts, ['a [Hard].osu']);
        assert.ok(written.every(name => name === 'a [Easy].osu'));
        assert.equal(folder.content['a [Hard].osu'], 'outside');

        await folders.resolve('set', files(), conflicts, keepFolder);
        assert.deepEqual((await sync()).conflicts, []);
        assert.equal(folder.content['a [Hard].osu'], keepFolder ? 'outside' : 'inside');
        assert.equal(editor['a [Hard].osu'], keepFolder ? 'outside' : 'inside');
        assert.equal(folder.content['a [Easy].osu'], 'easier');
        assert.deepEqual(folder.backups, [keepFolder ? 'inside' : 'outside']);
    });
}

test('does not need to ask if both have changed to the same', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'same');
    editor['a [Hard].osu'] = 'same';
    const result = await sync();
    assert.deepEqual([result.conflicts, result.incoming, result.written], [[], [], []]);
    folder.put('a [Hard].osu', 'next');
    await sync();
    assert.equal(editor['a [Hard].osu'], 'next');
});

test('prefers a change over a removal', async () => {
    await choose();
    await sync();
    folder.entriesByName.delete('a [Hard].osu');
    editor['a [Hard].osu'] = 'inside';
    delete editor['a [Easy].osu'];
    folder.put('a [Easy].osu', 'outside');
    assert.deepEqual((await sync()).conflicts, []);
    assert.equal(folder.content['a [Hard].osu'], 'inside');
    assert.equal(editor['a [Easy].osu'], 'outside');
});

test('keeps a backup of what it removes from the folder', async () => {
    await choose();
    await sync();
    editor['a [Insane].osu'] = 'renamed';
    delete editor['a [Hard].osu'];
    await sync();
    assert.ok(!('a [Hard].osu' in folder.content));
    assert.equal(folder.content['a [Insane].osu'], 'renamed');
    assert.deepEqual(folder.backups, ['hard']);
});

test('only writes and reads while everything is saved', async () => {
    await choose();
    await sync();
    editor['song.mp3'] = 'other music';
    folder.put('a [Hard].osu', 'outside');
    const result = await sync(false);
    assert.deepEqual(result.incoming, [{ name: 'a [Hard].osu', hash: hashOf('outside'), path: null }]);
    assert.equal(folder.content['song.mp3'], 'music');
    assert.deepEqual(received, []);
});

test('waits until others are done writing', async () => {
    await choose();
    await sync();
    const poll = () => folders.sync('set', files(), true);

    for (const text of ['h', 'ha', 'har', 'hard but', 'hard but longer']) {
        folder.put('a [Hard].osu', text);
        assert.deepEqual((await poll()).incoming, []);
        mock.timers.tick(500);
    }
    assert.ok((await poll()).isWaiting);
    mock.timers.tick(1000);
    assert.equal((await poll()).incoming.length, 1);
    await sync();

    // Many programs remove the previous version first.
    folder.entriesByName.delete('song.mp3');
    assert.deepEqual((await poll()).incoming, []);
    mock.timers.tick(1500);
    assert.deepEqual((await poll()).incoming, []);
    folder.put('song.mp3', 'new music');
    const { incoming } = await sync();
    assert.deepEqual(incoming.map(f => f.hash), [hashOf('new music')]);
});

test('notices a change to a file of the same size and time', async () => {
    await choose();
    await sync();
    editor['a [Hard].osu'] = 'mine';
    await folders.sync('set', files(), true);
    folder.entriesByName.get('a [Hard].osu').text = 'your';
    await sync();
    assert.equal(editor['a [Hard].osu'], 'your');
});

test('does not replace a file which changes while writing to it', async () => {
    await choose();
    await sync();
    const file = folder.entriesByName.get('a [Hard].osu');
    file.beforeClose = async () => {
        mock.timers.tick(10);
        file.change('outside');
        file.beforeClose = null;
    };
    editor['a [Hard].osu'] = 'inside';
    const result = await sync();
    assert.deepEqual([result.conflicts, result.failed, result.written], [['a [Hard].osu'], [], []]);
    assert.equal(folder.content['a [Hard].osu'], 'outside');
});

test('tries again if a file is in use', async () => {
    await choose();
    await sync();
    const file = folder.entriesByName.get('a [Hard].osu');
    file.change('outside');
    file.problem = 'NotReadableError';
    assert.deepEqual((await sync()).incoming, []);
    file.problem = null;
    assert.equal((await sync()).incoming.length, 1);
});

test('stops if the folder is gone or has no difficulties left, and goes on once it is back', async () => {
    await choose();
    await sync();
    folder.missing = true;
    assert.deepEqual(await sync(), { state: 'missing' });
    folder.missing = false;

    const entries = folder.entriesByName;
    folder.entriesByName = new Map([['song.mp3', entries.get('song.mp3')]]);
    assert.deepEqual(await sync(), { state: 'empty' });
    assert.equal(Object.keys(editor).length, 4);

    folder.entriesByName = entries;
    folder.put('a [Hard].osu', 'outside');
    await sync();
    assert.equal(editor['a [Hard].osu'], 'outside');

    // Choosing it again has everything written.
    folder.entriesByName = new Map();
    await sync();
    await choose();
    await sync();
    assert.equal(Object.keys(folder.content).length, 4);
    assert.equal(Object.keys(editor).length, 4);
});

test('finds what changed on either side while the page was closed', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'outside');
    folder.permission = 'prompt';
    editor['a [Easy].osu'] = 'easier';

    create();
    assert.deepEqual(await folders.open('set'), { state: 'locked', folder: 'map' });
    assert.deepEqual(await sync(), { state: 'locked' });
    assert.deepEqual(await folders.unlock('set'), { state: 'ready', folder: 'map' });
    assert.deepEqual((await sync()).conflicts, []);
    assert.equal(editor['a [Hard].osu'], 'outside');
    assert.equal(folder.content['a [Easy].osu'], 'easier');
    assert.deepEqual(await folders.open('another set'), { state: 'none' });
});

test('does not ask if the page was closed right after loading a change', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'outside');
    let result;
    do {
        mock.timers.tick(1000);
        result = await folders.sync('set', files(), true);
    } while (!result.incoming?.length);
    editor['a [Hard].osu'] = 'outside';
    await folders.accept('set', result.incoming.map(({ name, hash }) => ({ name, hash })));

    create();
    folder.put('a [Hard].osu', 'outside again');
    assert.deepEqual((await sync()).conflicts, []);
    assert.equal(editor['a [Hard].osu'], 'outside again');
});

test('keeps what is in the editor if the folder has something unusable', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'garbage');
    let result;
    do {
        mock.timers.tick(1000);
        result = await folders.sync('set', files(), true);
    } while (!result.incoming?.length);
    await folders.reject('set', 'a [Hard].osu', hashOf('garbage'));
    assert.deepEqual((await sync()).incoming, []);

    editor['a [Hard].osu'] = 'saved';
    assert.deepEqual((await sync()).conflicts, []);
    assert.equal(folder.content['a [Hard].osu'], 'saved');
    assert.deepEqual(folder.backups, ['garbage']);
});

test('tells about files which cannot be written, and writes the others', async () => {
    editor['what?.png'] = 'question';
    await choose();
    assert.deepEqual((await sync()).failed, [{ name: 'what?.png', reason: 'name' }]);
    assert.equal(Object.keys(folder.content).length, 4);

    folder.entriesByName.get('a [Hard].osu').problem = 'NoModificationAllowedError';
    folder.entriesByName.get('a [Hard].osu').getFile = async () => new File(['hard'], '', { lastModified: 1e12 });
    editor['a [Hard].osu'] = 'inside';
    delete editor['song.mp3'];
    assert.ok((await sync()).failed.every(f => f.name === 'a [Hard].osu' && f.reason === 'other'));
    assert.equal(folder.content['song.mp3'], 'music');
});

test('has the same file in upper and lower case', async () => {
    folder.put('A [HARD].osu', 'hard');
    await choose();
    await sync();
    editor['a [Hard].osu'] = 'inside';
    await sync();
    assert.equal(folder.content['A [HARD].osu'], 'inside');
    assert.ok(!('a [Hard].osu' in folder.content));
});

test('does nothing if no folder is chosen, or once it is told to stop', async () => {
    chosen = null;
    assert.deepEqual(await choose(), { state: 'cancelled' });
    chosen = folder;
    await choose();
    await sync();
    await folders.stop('set');
    editor['a [Hard].osu'] = 'inside';
    assert.deepEqual(await sync(), { state: 'none' });
    assert.equal(folder.content['a [Hard].osu'], 'hard');
    create();
    assert.deepEqual(await folders.open('set'), { state: 'none' });
});

test('still knows what is not part of the beatmap when choosing the same folder again', async () => {
    folder.put('photo.jpg', 'mine');
    await choose();
    await sync();
    await folders.stop('set');
    editor['a [Hard].osu'] = 'inside';
    folder.put('a [Easy].osu', 'outside');
    assert.equal((await choose()).ignored, 1);
    assert.deepEqual((await sync()).conflicts, []);
    assert.equal(folder.content['a [Hard].osu'], 'inside');
    assert.equal(editor['a [Easy].osu'], 'outside');
    assert.ok(!('photo.jpg' in editor));
});

test('is not confused by names which objects have as well', async () => {
    folder.put('constructor', 'mine');
    editor['__proto__.png'] = 'image';
    await choose();
    await sync();
    assert.deepEqual((await sync()).incoming, []);
    assert.ok(!Object.hasOwn(editor, 'constructor'));
});

test('does not replace a file which has changed without its time or size telling', async () => {
    await choose();
    await sync();
    mock.timers.tick(10000);
    await sync();
    folder.entriesByName.get('a [Hard].osu').text = 'your';
    editor['a [Hard].osu'] = 'mine';
    assert.deepEqual((await sync()).conflicts, ['a [Hard].osu']);
    assert.equal(folder.content['a [Hard].osu'], 'your');
});

test('never replaces a backup', async () => {
    Object.assign(editor, { 'sb/line.png': 'one', 'sb_line.png': 'two' });
    await choose();
    await sync();
    delete editor['sb/line.png'];
    delete editor['sb_line.png'];
    await sync();
    assert.deepEqual(folder.backups.sort(), ['one', 'two']);
});

test('frees what it has read if not everything can be', async () => {
    await choose();
    await sync();
    folder.put('a [Hard].osu', 'outside');
    folder.put('song.mp3', 'new music');
    const song = folder.entriesByName.get('song.mp3');
    await folders.sync('set', files(), true);
    mock.timers.tick(5000);
    await folders.sync('set', files(), true);
    const count = received.length;
    song.problem = 'NotReadableError';
    song.getFile = async () => ({ size: 9, lastModified: song.lastModified, arrayBuffer: async () => { throw new DOMException('', 'NotReadableError'); } });
    assert.ok((await folders.sync('set', files(), true)).isWaiting);
    assert.equal(received.length, count + 1);
    assert.deepEqual(discarded, ['/imported/a [Hard].osu']);
});

// Keeps the files of a beatmap the same as those in a folder on the user's computer. Counterpart of web/osu.Game/Browser/FolderSync.cs.
//
// For each file, the hash it had when both sides were last the same is remembered. Whichever side differs from that has changed, and is what
// gets copied to the other. If both have, it's up to the user, and the version which isn't kept goes into a folder of backups.
//
// These are the user's own files, so nothing in the folder is ever replaced without having looked at what's there right before, nothing is
// removed without a backup, and whatever isn't part of the beatmap is left alone.

export const BACKUPS = 'osu-editor-web backups';

/** What is added to the beatmap when it shows up in the folder. Anything which already is in the beatmap is kept in sync regardless. */
const RECOGNISED = /\.(osu|osb|mp3|ogg|wav|jpe?g|png|mp4|mov|avi|flv|mpg|wmv|m4v)$|^skin\.ini$/i;

/** How long files have to stay the same in milliseconds, as others may write them in several steps, or replace them by removing them first. */
const SETTLED = 700, SETTLED_REMOVED = 2000;

/** How often to look for changes in milliseconds, depending on whether the browser tells about them. */
const INTERVAL = 900, INTERVAL_OBSERVED = 10000;

/** Files changed this recently may change again without their time or size being any different. */
const RECENT = 3000;

const MAX_FILES = 5000;

/** Names are compared the way that Windows, macOS and the game do. */
const keyOf = name => name.normalize('NFC').toLowerCase();
const isInside = (key, directory) => key.startsWith(`${directory}/`);
const isBeatmap = key => key.endsWith('.osu') && !key.includes('/');

async function sha256(bytes) {
    return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), b => b.toString(16).padStart(2, '0')).join('');
}

/** Gets the files of the editor by key. Backups may be among them if the folder was turned into a beatmap by hand. */
const byKey = files => new Map(files.map(f => [keyOf(f.name), f]).filter(([key]) => !isInside(key, BACKUPS)));

class TooManyFilesError extends Error {}

/**
 * Decides what has to be done for both sides to be the same.
 * @param {Map<string, { name: string, hash: string }>} editor
 * @param {Map<string, { name: string, hash: string, size: number }>} folder
 * @param {Map<string, string>} base the hash each file had when both sides were the same
 */
export function compare(editor, folder, base) {
    const same = [], outgoing = [], incoming = [], conflicts = [];

    for (const key of new Set([...base.keys(), ...editor.keys(), ...folder.keys()])) {
        const ours = editor.get(key)?.hash, theirs = folder.get(key)?.hash, before = base.get(key);

        if (ours === theirs)
            same.push(key);
        else if (theirs === undefined)
            (ours === before ? incoming : outgoing).push(key); // a change is worth more than it being removed
        else if (theirs === before)
            outgoing.push(key);
        else if (ours === undefined || ours === before)
            incoming.push(key);
        else if (before === undefined && folder.get(key).size === 0)
            outgoing.push(key); // left behind by a write which never got to finish
        else
            conflicts.push(key);
    }

    return { same, outgoing, incoming, conflicts };
}

export class Folders {
    #store;
    #page;
    #read;
    #add;
    #discard;
    #observe;

    #id = null;
    #link = null;
    /** Undefined until it's known whether the browser can tell about changes, and null if it can't. */
    #observer;
    #queue = Promise.resolve();

    /** Hashes of files in the folder, by key. */
    #hashes = new Map();
    /** Versions of files which the game couldn't make sense of, by key. */
    #rejected = new Map();
    /** Files which can't be written, by key. */
    #unwritable = new Map();
    /** Changes seen last time, and since when they have been the same. */
    #pending = { signature: '', since: 0 };
    /** When and what was compared last, if there was nothing to do. */
    #idle = null;

    /**
     * @param {{ get, set }} store remembers folders by the beatmap set they belong to.
     * @param {{ supported: boolean, choose: () => Promise, unlock: (handle) => Promise<boolean> }} page
     * @param {(path: string) => Uint8Array} read reads a file of the game.
     * @param {(blob: Blob, name: string) => string} add makes a file available to the game, returning its path.
     * @param {(path: string) => void} discard takes such a file away again.
     */
    constructor({ store, page, read, add, discard, observe = observeFolder }) {
        this.#store = store;
        this.#page = page;
        this.#read = read;
        this.#add = add;
        this.#discard = discard;
        this.#observe = observe;
    }

    /** Everything is done one after another. Takes and returns JSON. */
    #expose(action) {
        return (...parameters) => {
            const result = this.#queue.then(async () => JSON.stringify(await action.apply(this, parameters)));
            this.#queue = result.catch(() => {});
            return result;
        };
    }

    imports = {
        isSupported: () => this.#page.supported,
        open: this.#expose(this.open),
        choose: this.#expose((id, files) => this.choose(id, JSON.parse(files))),
        unlock: this.#expose(this.unlock),
        stop: this.#expose(this.stop),
        sync: this.#expose((id, files, canApply) => this.sync(id, JSON.parse(files), canApply)),
        resolve: this.#expose((id, files, names, keepFolder) => this.resolve(id, JSON.parse(files), names, keepFolder)),
        accept: this.#expose((id, changes) => this.accept(id, JSON.parse(changes))),
        reject: this.#expose(this.reject),
    };

    // Choosing a folder

    #use(id, link) {
        if (this.#id !== id || this.#link?.handle !== link?.handle) {
            this.#stopObserving();
            this.#hashes.clear();
            this.#rejected.clear();
            this.#unwritable.clear();
            this.#pending = { signature: '', since: 0 };
        }
        this.#id = id;
        this.#link = link;
        this.#idle = null;
    }

    #stopObserving() {
        this.#observer?.disconnect();
        this.#observer = undefined;
    }

    async #select(id) {
        if (this.#id !== id) {
            const link = await this.#store.get(id);
            this.#use(id, link && !link.isStopped ? link : null);
        }
        return this.#link;
    }

    /** Continues with the folder chosen before, if there is one. */
    async open(id) {
        const link = this.#page.supported ? await this.#select(id) : null;
        if (!link)
            return { state: 'none' };
        return { state: await link.handle.queryPermission({ mode: 'readwrite' }) === 'granted' ? 'ready' : 'locked', folder: link.handle.name };
    }

    /** Has the user choose a folder. */
    async choose(id, files) {
        const handle = await this.#page.choose();
        if (!handle)
            return { state: 'cancelled' };

        const editor = byKey(files);
        const beatmaps = [], others = [];

        for await (const [name, entry] of handle.entries()) {
            if (entry.kind === 'file' && isBeatmap(keyOf(name)))
                beatmaps.push({ name, entry });
        }

        let isOurs = beatmaps.some(({ name }) => editor.has(keyOf(name)));
        for (const { entry } of isOurs ? [] : beatmaps) {
            const hash = await sha256(await (await entry.getFile()).arrayBuffer());
            isOurs ||= files.some(f => f.hash === hash);
        }

        if (beatmaps.length > 0 && !isOurs)
            return { state: 'other', folder: handle.name };

        // If this is where the beatmap already is, everything in there belongs to it. Otherwise, it has nothing to do with what's there.
        if (!isOurs)
            await this.#findOthers(handle, '', editor, others);

        const previous = await this.#store.get(id);
        const isPrevious = isOurs && await previous?.handle.isSameEntry(handle);
        const link = { handle, base: isPrevious ? previous.base : new Map(), ignored: isPrevious ? previous.ignored : others };
        this.#use(id, link);
        await this.#store.set(id, link);
        return { state: 'ready', folder: handle.name, ignored: link.ignored.length };
    }

    async #findOthers(directory, prefix, editor, others) {
        for await (const [name, entry] of directory.entries()) {
            const key = keyOf(prefix + name);
            if (entry.kind === 'file') {
                if (!editor.has(key))
                    others.push(key);
            } else if ([...editor.keys()].some(k => isInside(k, key)))
                await this.#findOthers(entry, `${prefix}${name}/`, editor, others);
            else if (prefix + name !== BACKUPS)
                others.push(`${key}/`);
        }
    }

    /** Asks to be allowed to use the folder again, which browsers want for each visit. */
    async unlock(id) {
        const link = await this.#select(id);
        this.#idle = null;
        return { state: link && await this.#page.unlock(link.handle) ? 'ready' : 'locked', folder: link?.handle.name };
    }

    /** Stops until the user chooses a folder again. If it's the same one, what in there isn't part of the beatmap is still known. */
    async stop(id) {
        const link = await this.#select(id);
        if (link)
            await this.#store.set(id, { ...link, isStopped: true });
        this.#use(id, null);
        return {};
    }

    /** Takes note of the editor having made changes in the folder its own, which would otherwise be found out by the next sync. */
    async accept(id, changes) {
        if (this.#id !== id || !this.#link)
            return {};
        for (const { name, hash } of changes) {
            if (hash)
                this.#link.base.set(keyOf(name), hash);
            else
                this.#link.base.delete(keyOf(name));
        }
        await this.#save();
        return {};
    }

    /** Takes note of a version of a file which can't be used, so that it isn't tried again and again. */
    async reject(id, name, hash) {
        if (this.#id === id)
            this.#rejected.set(keyOf(name), hash);
        return {};
    }

    // Looking at the folder

    async #scan(editor) {
        const { handle: root, base, ignored } = this.#link;
        const found = new Map(), skipped = new Set(ignored);
        const ours = [...new Set([...editor.keys(), ...base.keys()])];

        // What isn't part of the beatmap yet is only looked for outside of what has nothing to do with it.
        const visit = async (directory, prefix, isForeign) => {
            for await (const [name, entry] of directory.entries()) {
                const key = keyOf(prefix + name);

                if (entry.kind === 'directory') {
                    const isSkipped = isForeign || name.startsWith('.') || skipped.has(`${key}/`);
                    if (prefix + name !== BACKUPS && (!isSkipped || ours.some(k => isInside(k, key))))
                        await visit(entry, `${prefix}${name}/`, isSkipped);
                    continue;
                }

                const expected = editor.get(key)?.name;
                if (expected === undefined && !base.has(key) && (isForeign || name.startsWith('.') || skipped.has(key) || !RECOGNISED.test(name)))
                    continue;

                // Only possible where there's a difference between upper and lower case.
                if (found.has(key) && prefix + name !== expected)
                    continue;

                found.set(key, { name: prefix + name, entry, directory });
                if (found.size > MAX_FILES)
                    throw new TooManyFilesError();
            }
        };

        await visit(root, '', false);
        await Promise.all([...found].map(async ([key, file]) => {
            try {
                Object.assign(file, await this.#hash(key, file.entry));
            } catch (error) {
                if (error.name !== 'NotFoundError')
                    throw error;
                found.delete(key);
            }
        }));
        return found;
    }

    /** Finds out what is in a file, unless it's known from before. */
    async #hash(key, entry, keep = false) {
        const file = await entry.getFile();
        const { size, lastModified } = file;
        const known = this.#hashes.get(key);
        if (!keep && known?.size === size && known.lastModified === lastModified)
            return known;

        const bytes = await file.arrayBuffer();
        const result = { size, lastModified, hash: await sha256(bytes) };
        const age = Date.now() - lastModified;
        if (age < 0 || age > RECENT)
            this.#hashes.set(key, result);
        else
            this.#hashes.delete(key);
        return keep ? { ...result, bytes } : result;
    }

    async #inspect(editor) {
        const folder = await this.#scan(editor);
        const { base } = this.#link;

        if ([...base.keys()].some(isBeatmap) && ![...folder.keys()].some(isBeatmap))
            return { state: 'empty' };

        const difference = compare(editor, folder, base);
        let changed = false;

        for (const key of difference.same) {
            const hash = folder.get(key)?.hash;
            changed ||= base.get(key) !== hash;
            if (hash)
                base.set(key, hash);
            else
                base.delete(key);
        }

        if (changed)
            await this.#save();

        return { state: 'ready', folder, ...difference };
    }

    #save = () => this.#store.set(this.#id, this.#link);

    /** Turns what can go wrong with the folder as a whole into a state. */
    async #guard(action) {
        try {
            return await action();
        } catch (error) {
            this.#idle = null;
            if (error instanceof TooManyFilesError)
                return { state: 'large' };
            switch (error.name) {
                case 'NotAllowedError':
                    return { state: 'locked' };
                case 'NotFoundError':
                    this.#stopObserving();
                    return { state: 'missing' };
                // The likes of a file being in use, or having changed since looking at it.
                case 'NotReadableError':
                case 'NoModificationAllowedError':
                case 'InvalidStateError':
                case 'InvalidModificationError':
                case 'AbortError':
                    return { state: 'ready', isWaiting: true };
                default:
                    throw error;
            }
        }
    }

    /** Whatever the browser tells about has to be read again, even if its time and size are still the same. */
    #noteChanges(records) {
        for (const { relativePathComponents, relativePathMovedFrom } of records) {
            for (const path of [relativePathComponents, relativePathMovedFrom].filter(Boolean))
                this.#hashes.delete(keyOf(path.join('/')));
        }
        this.#idle = null;
    }

    // Making both sides the same

    /**
     * Writes what has changed in the editor, and finds what has changed in the folder.
     * @param {boolean} canApply whether the editor has everything saved, and could deal with changes right now
     */
    async sync(id, files, canApply) {
        const link = await this.#select(id);
        if (!link)
            return { state: 'none' };

        const signature = JSON.stringify([files, canApply]);
        if (this.#idle?.signature === signature && Date.now() - this.#idle.time < (this.#observer ? INTERVAL_OBSERVED : INTERVAL))
            return { state: 'ready' };

        this.#idle = { signature, time: Date.now() };

        return await this.#guard(async () => {
            const editor = byKey(files);
            const { state, folder, outgoing, incoming, conflicts } = await this.#inspect(editor);
            if (state !== 'ready') {
                this.#idle = null;
                return { state };
            }

            if (this.#observer === undefined)
                this.#observer = await this.#observe(link.handle, records => this.#noteChanges(records));

            const result = { state, written: [], failed: [], incoming: [], conflicts: [] };

            if (canApply) {
                // There's nothing to choose from if what is in the folder can't be used.
                for (const key of conflicts.filter(key => this.#isRejected(key, folder))) {
                    await this.#keepOurs(key, folder.get(key));
                    outgoing.push(key);
                }

                // Removed last, so that being interrupted leaves too much rather than too little.
                for (const key of outgoing.sort((a, b) => editor.has(b) - editor.has(a))) {
                    if (!editor.has(key) && result.failed.length > 0)
                        break;
                    await this.#send(key, editor.get(key), folder.get(key), result);
                }
            }

            const changes = [...incoming, ...conflicts].filter(key => !this.#isRejected(key, folder));

            if (changes.length > 0) {
                const signature = JSON.stringify(changes.map(key => [key, folder.get(key)?.hash]));
                if (this.#pending.signature !== signature)
                    this.#pending = { signature, since: Date.now() };

                const isSettled = Date.now() - this.#pending.since >= (changes.every(key => folder.has(key)) ? SETTLED : SETTLED_REMOVED);
                result.isWaiting ||= !isSettled;
                this.#idle = null;

                if (isSettled) {
                    result.conflicts = conflicts.filter(key => changes.includes(key)).map(key => editor.get(key).name);
                    try {
                        for (const key of incoming.filter(key => changes.includes(key)))
                            result.incoming.push(await this.#receive(key, editor.get(key), folder.get(key), canApply));
                    } catch (error) {
                        for (const { path } of result.incoming.filter(change => change.path))
                            this.#discard(path);
                        throw error;
                    }
                }
            } else
                this.#pending = { signature: '', since: 0 };

            if (result.failed.length > 0 || result.isWaiting)
                this.#idle = null;
            return result;
        });
    }

    #isRejected = (key, folder) => folder.has(key) && this.#rejected.get(key) === folder.get(key).hash;

    /** Has what is in the folder replaced by the next sync. */
    async #keepOurs(key, theirs) {
        await this.#backUp(theirs.name, (await this.#hash(key, theirs.entry, true)).bytes);
        await this.#verify(key, theirs.entry, theirs);
        this.#link.base.set(key, theirs.hash);
        await this.#save();
    }

    async #send(key, file, existing, result) {
        const name = (file ?? existing).name;
        if (file && this.#unwritable.get(key) === file.name)
            return;

        try {
            if (file)
                await this.#write(key, file, existing);
            else
                await this.#remove(key, existing);
            result.written.push(name);
        } catch (error) {
            if (error.name === 'NotAllowedError')
                throw error;
            // Will be looked at again, as it was changed in the meantime.
            if (error.name === 'InvalidStateError')
                return;
            console.warn(`Could not write "${name}".`, error);
            // There's no use in trying again if it's for the name.
            if (error instanceof TypeError)
                this.#unwritable.set(key, file?.name);
            result.failed.push({ name, reason: error instanceof TypeError ? 'name' : error.name === 'QuotaExceededError' ? 'space' : 'other' });
        }
    }

    /** Throws if a file isn't the same as when looking at it before. Reads all of it, as time and size don't tell for certain. */
    async #verify(key, entry, existing) {
        const file = await entry.getFile();
        if (existing ? await sha256(await file.arrayBuffer()) === existing.hash : file.size === 0)
            return;
        this.#hashes.delete(key);
        throw new DOMException('The file has changed.', 'InvalidStateError');
    }

    async #create(name) {
        const parts = name.split('/');
        let directory = this.#link.handle;
        for (const part of parts.slice(0, -1))
            directory = await directory.getDirectoryHandle(part, { create: true });
        return { directory, entry: await directory.getFileHandle(parts.at(-1), { create: true }) };
    }

    /** Files are only replaced once everything has been written. */
    async #replace(entry, bytes, verify) {
        const stream = await entry.createWritable();
        try {
            await stream.write(bytes);
            await verify();
        } catch (error) {
            await stream.abort().catch(() => {});
            throw error;
        }
        await stream.close();
    }

    async #write(key, file, existing) {
        const bytes = this.#read(file.path);
        if (await sha256(bytes) !== file.hash)
            throw new Error('The stored file is damaged.');

        const { directory, entry } = existing ?? await this.#create(file.name);

        try {
            await this.#replace(entry, bytes, () => this.#verify(key, entry, existing));
        } catch (error) {
            if (!existing && (await entry.getFile().catch(() => null))?.size === 0)
                await directory.removeEntry(entry.name).catch(() => {});
            throw error;
        }

        this.#hashes.delete(key);
        this.#link.base.set(key, file.hash);
        await this.#save();
    }

    async #remove(key, existing) {
        await this.#backUp(existing.name, (await this.#hash(key, existing.entry, true)).bytes);
        await this.#verify(key, existing.entry, existing);
        await existing.directory.removeEntry(existing.entry.name);
        this.#hashes.delete(key);
        this.#link.base.delete(key);
        await this.#save();
    }

    async #backUp(name, bytes) {
        const now = new Date();
        const date = new Date(now - now.getTimezoneOffset() * 60000).toISOString().replace('T', ' ').replaceAll(':', '.').slice(0, 23);
        const directory = await this.#link.handle.getDirectoryHandle(BACKUPS, { create: true });
        const names = new Set();
        for await (const [existing] of directory.entries())
            names.add(keyOf(existing));

        let backup = `${date} ${name.replaceAll('/', '_')}`;
        for (let i = 2; names.has(keyOf(backup)); i++)
            backup = `${date} (${i}) ${name.replaceAll('/', '_')}`;

        const entry = await directory.getFileHandle(backup, { create: true });
        await this.#replace(entry, bytes, () => {});
    }

    /** Makes a changed file available to the game. */
    async #receive(key, file, existing, isNeeded) {
        const name = file?.name ?? existing?.name ?? key;
        if (!existing)
            return { name, hash: null, path: null };
        if (!isNeeded)
            return { name, hash: existing.hash, path: null };

        // What is handed over has to be what was looked at, even if the file changes again.
        const { bytes, hash } = await this.#hash(key, existing.entry, true);
        if (hash !== existing.hash)
            throw new DOMException('The file has changed.', 'InvalidStateError');
        return { name, hash, path: this.#add(new Blob([bytes]), name) };
    }

    /**
     * Settles which side to keep of files which have changed on both. The next sync then does the rest.
     * @param {string[]} names
     */
    async resolve(id, files, names, keepFolder) {
        if (!await this.#select(id))
            return { state: 'none' };
        this.#idle = null;

        return await this.#guard(async () => {
            const editor = byKey(files);
            const { state, folder } = await this.#inspect(editor);
            if (state !== 'ready')
                return { state };

            for (const key of names.map(keyOf)) {
                const ours = editor.get(key), theirs = folder.get(key);
                if (!ours || !theirs || ours.hash === theirs.hash)
                    continue;

                if (keepFolder) {
                    await this.#backUp(ours.name, this.#read(ours.path));
                    this.#link.base.set(key, ours.hash);
                    await this.#save();
                } else
                    await this.#keepOurs(key, theirs);
            }

            return { state };
        });
    }
}

/** Has the browser tell about changes, if it can. */
async function observeFolder(handle, callback) {
    if (!('FileSystemObserver' in self))
        return null;

    try {
        const observer = new FileSystemObserver(callback);
        await observer.observe(handle, { recursive: true });
        return observer;
    } catch (error) {
        console.warn(error);
        return null;
    }
}

/** Remembers folders between visits. */
export class FolderStore {
    #database = null;

    #open() {
        return this.#database ??= new Promise((resolve, reject) => {
            const request = indexedDB.open('folders', 1);
            request.onupgradeneeded = () => request.result.createObjectStore('folders');
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }

    async #run(mode, action) {
        const database = await this.#open();
        return await new Promise((resolve, reject) => {
            const transaction = database.transaction('folders', mode);
            const request = action(transaction.objectStore('folders'));
            transaction.oncomplete = () => resolve(request.result);
            transaction.onerror = transaction.onabort = () => reject(transaction.error);
        });
    }

    get = id => this.#run('readonly', folders => folders.get(id));
    set = (id, link) => this.#run('readwrite', folders => folders.put(link, id));
}

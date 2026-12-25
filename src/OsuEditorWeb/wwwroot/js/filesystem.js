// The filesystem which the game keeps its data in, implemented as a plugin for emscripten's virtual filesystem.
//
// Browsers only hand out synchronous access to files which have been opened asynchronously before, which the game can't wait for.
// Hence, everything is stored inside of a single file ("data"), divided into pages. What's where is described by a second one, which
// each change is appended to as a checksummed record ("meta0" or "meta1", alternating each time it gets rewritten to drop outdated records).
//
// Changes become permanent by commit(), which happens between frames. Until then, no page which the previous state consists of is
// reused, so if the tab is closed or crashes at any time, all files are as they were after some previous frame.

import { crc32 } from './storage.js';

const PAGE = 4096;
const DIRECTORY = 0o040000;
const TYPE_MASK = 0o170000;
const ENOENT = 44, ENOTEMPTY = 55, ENOSPC = 51, EINVAL = 28, EIO = 29, ENODEV = 43;

const encoder = new TextEncoder();
const decoder = new TextDecoder();

export const FILES = ['data', 'meta0', 'meta1'];

/** Keeps track of which pages are in use. */
class Allocator {
    /** Sorted, non-adjacent ranges of [first page, count]. Everything from `end` on is free as well. */
    free = [];
    end = 0;

    /** Allocates up to `count` consecutive pages, if possible directly following an existing range. */
    allocate(count, after) {
        let index = this.free.findIndex(range => range[0] === after);

        if (index < 0 && after !== this.end) {
            // Prefer keeping files in one piece.
            index = this.free.findIndex(range => range[1] >= count);
        }

        if (index >= 0) {
            const range = this.free[index];
            const taken = Math.min(count, range[1]);
            const result = [range[0], taken];
            range[0] += taken;
            range[1] -= taken;
            if (range[1] === 0)
                this.free.splice(index, 1);
            return result;
        }

        this.end += count;
        return [this.end - count, count];
    }

    release(start, count) {
        let low = 0, high = this.free.length;
        while (low < high) {
            const middle = (low + high) >> 1;
            if (this.free[middle][0] < start)
                low = middle + 1;
            else
                high = middle;
        }

        this.free.splice(low, 0, [start, count]);

        const next = this.free[low + 1];
        if (next && start + count === next[0]) {
            this.free[low][1] += next[1];
            this.free.splice(low + 1, 1);
        }

        const previous = this.free[low - 1];
        if (previous && previous[0] + previous[1] === start) {
            previous[1] += this.free[low][1];
            this.free.splice(low, 1);
        }

        const last = this.free.at(-1);
        if (last && last[0] + last[1] === this.end) {
            this.end = last[0];
            this.free.pop();
        }
    }
}

export class PersistentFileSystem {
    #FS;
    #handles;
    #allocator = new Allocator();
    #dirty = new Set();
    #deleted = new Set();
    #released = [];
    #nodes = new Map();
    #lastId = 1;
    #generation = 0;
    #meta;
    #metaSize = 0;
    #liveRecords = 0;
    #records = 0;
    #needsFlush = false;
    #entries;

    constructor(handles) {
        this.#handles = handles;
        this.#load();
    }

    // Persistence

    #readLog(handle) {
        const bytes = new Uint8Array(handle.getSize());
        handle.read(bytes, { at: 0 });
        const view = new DataView(bytes.buffer);
        const records = [];
        let position = 0;

        while (position + 8 <= bytes.length) {
            const length = view.getUint32(position, true);
            const content = bytes.subarray(position + 8, position + 8 + length);
            if (length === 0 || content.length !== length || crc32(content) !== view.getUint32(position + 4, true))
                break;
            records.push(JSON.parse(decoder.decode(content)));
            position += 8 + length;
        }

        return { records, position };
    }

    #load() {
        const logs = [this.#handles.meta0, this.#handles.meta1].map(handle => ({ handle, ...this.#readLog(handle) }));
        const log = (logs[1].records[0]?.generation ?? 0) > (logs[0].records[0]?.generation ?? 0) ? logs[1] : logs[0];

        this.#meta = log.handle;
        this.#metaSize = log.position;
        this.#generation = log.records[0]?.generation ?? 0;

        const entries = this.#entries = new Map();

        for (const record of log.records) {
            for (const [id, parent, name, mode, time, size, extents] of record.nodes ?? []) {
                entries.set(id, { id, parent, name, mode, time, size, extents });
                this.#records++;
            }
            for (const id of record.deleted ?? [])
                entries.delete(id);
        }

        for (const { id, extents } of entries.values()) {
            this.#lastId = Math.max(this.#lastId, id);
            for (const [start, count] of extents ?? [])
                this.#allocator.end = Math.max(this.#allocator.end, start + count);
        }

        // Derived rather than stored, so space can't leak.
        const used = [...entries.values()].flatMap(e => e.extents ?? []).sort((a, b) => a[0] - b[0]);
        let position = 0;
        for (const [start, count] of used) {
            if (start > position)
                this.#allocator.free.push([position, start - position]);
            position = Math.max(position, start + count);
        }

        this.#liveRecords = entries.size;
        const end = this.#allocator.end * PAGE;
        if (this.#handles.data.getSize() > end)
            this.#handles.data.truncate(end);

        if (this.#generation === 0 || this.#records > 1000 + this.#liveRecords * 2)
            this.#rewrite(entries.values());
    }

    #append(record) {
        const content = encoder.encode(JSON.stringify(record));
        const bytes = new Uint8Array(8 + content.length);
        const view = new DataView(bytes.buffer);
        view.setUint32(0, content.length, true);
        view.setUint32(4, crc32(content), true);
        bytes.set(content, 8);
        this.#meta.write(bytes, { at: this.#metaSize });
        this.#metaSize += bytes.length;
    }

    #rewrite(entries) {
        const previous = this.#meta;

        // The contents which are about to be referred to must be complete before what they replace is dropped.
        this.#handles.data.flush();
        this.#meta = previous === this.#handles.meta0 ? this.#handles.meta1 : this.#handles.meta0;
        this.#meta.truncate(0);
        this.#metaSize = 0;
        this.#generation++;
        const nodes = [...entries].map(e => [e.id, e.parent, e.name, e.mode, e.time, e.size, e.extents]);
        this.#append({ generation: this.#generation, nodes });
        this.#records = nodes.length;
        this.#meta.flush();
        previous.truncate(0);
    }

    /** Makes everything done since the last call permanent. */
    commit() {
        if (this.#dirty.size > 0 || this.#deleted.size > 0) {
            const nodes = [...this.#dirty].map(node => [node.fileId, node.parent.fileId, node.name, node.mode, node.timestamp, node.size, node.extents]);
            this.#append({ nodes, deleted: [...this.#deleted] });
            this.#records += nodes.length;
            this.#dirty.clear();
            this.#deleted.clear();
            this.#needsFlush = true;
        }

        for (const [start, count] of this.#released)
            this.#allocator.release(start, count);
        this.#released.length = 0;
    }

    /** Protects against the whole system failing, rather than just the tab. */
    flush() {
        if (!this.#needsFlush)
            return;
        this.#needsFlush = false;
        this.#handles.data.flush();
        this.#meta.flush();
    }

    get usedBytes() {
        return (this.#allocator.end - this.#allocator.free.reduce((sum, range) => sum + range[1], 0)) * PAGE;
    }

    // Nodes

    mount(FS, path) {
        this.#FS = FS;
        FS.mkdirTree(path);
        FS.mount({ mount: () => this.#createRoot() }, {}, path);
    }

    #createRoot() {
        const root = this.#createNode(null, '/', DIRECTORY | 0o777);
        root.fileId = 1;
        this.#nodes.set(1, root);

        const children = Map.groupBy(this.#entries.values(), e => e.parent);
        const pending = [root];

        while (pending.length > 0) {
            const parent = pending.pop();

            for (const entry of children.get(parent.fileId) ?? []) {
                const node = this.#createNode(parent, entry.name, entry.mode);
                node.fileId = entry.id;
                node.timestamp = entry.time;
                node.size = entry.size;
                node.extents = entry.extents;
                parent.contents.set(entry.name, node);
                if (node.contents)
                    pending.push(node);
            }
        }

        this.#entries = null;
        return root;
    }

    #createNode(parent, name, mode) {
        const node = this.#FS.createNode(parent, name, mode, 0);
        node.node_ops = this.#nodeOperations;
        node.stream_ops = this.#streamOperations;
        node.timestamp = Date.now();
        node.size = 0;

        if ((mode & TYPE_MASK) === DIRECTORY)
            node.contents = new Map();
        else {
            node.extents = [];
            node.opened = 0;
        }

        return node;
    }

    #error(code) {
        return new this.#FS.ErrnoError(code);
    }

    #changed(node) {
        if (node.fileId > 1 && !node.removed)
            this.#dirty.add(node);
    }

    #remove(node) {
        node.removed = true;
        node.parent.contents.delete(node.name);
        this.#dirty.delete(node);
        this.#deleted.add(node.fileId);
        if (node.extents && node.opened === 0)
            this.#resize(node, 0);
    }

    #nodeOperations = {
        getattr: node => ({
            dev: 1,
            ino: node.id,
            mode: node.mode,
            nlink: 1,
            uid: 0,
            gid: 0,
            rdev: 0,
            size: node.contents ? PAGE : node.size,
            atime: new Date(node.timestamp),
            mtime: new Date(node.timestamp),
            ctime: new Date(node.timestamp),
            blksize: PAGE,
            blocks: Math.ceil(node.size / 512),
        }),

        setattr: (node, attributes) => {
            if (attributes.mode !== undefined)
                node.mode = attributes.mode;
            if (attributes.timestamp !== undefined)
                node.timestamp = attributes.timestamp;
            if (attributes.size !== undefined) {
                if (attributes.size < node.size)
                    this.#shrink(node, attributes.size);
                else {
                    const previousSize = this.#resize(node, attributes.size);
                    // The space may have been used by something else before.
                    this.#zero(node, previousSize, attributes.size);
                }
            }
            this.#changed(node);
        },

        lookup: () => {
            throw this.#error(ENOENT);
        },

        mknod: (parent, name, mode) => {
            const node = this.#createNode(parent, name, mode);
            node.fileId = ++this.#lastId;
            parent.contents.set(name, node);
            this.#changed(node);
            return node;
        },

        rename: (node, directory, name) => {
            const existing = directory.contents.get(name);
            if (existing?.contents?.size > 0)
                throw this.#error(ENOTEMPTY);
            if (existing) {
                this.#remove(existing);
                // Emscripten leaves this to be found again once the file taking its place is removed.
                this.#FS.hashRemoveNode(existing);
            }

            node.parent.contents.delete(node.name);
            node.name = name;
            node.parent = directory;
            directory.contents.set(name, node);
            this.#changed(node);
        },

        unlink: (parent, name) => this.#remove(parent.contents.get(name)),

        rmdir: (parent, name) => {
            const node = parent.contents.get(name);
            if (node.contents.size > 0)
                throw this.#error(ENOTEMPTY);
            this.#remove(node);
        },

        readdir: node => ['.', '..', ...node.contents.keys()],
    };

    // Contents

    #resize(node, size) {
        const pages = Math.ceil(size / PAGE);
        let current = node.extents.reduce((sum, extent) => sum + extent[1], 0);
        const previousSize = node.size;

        while (current < pages) {
            const last = node.extents.at(-1);
            const after = last ? last[0] + last[1] : -1;
            const extent = this.#allocator.allocate(pages - current, after);
            current += extent[1];
            if (extent[0] === after)
                last[1] += extent[1];
            else
                node.extents.push(extent);
        }

        while (current > pages) {
            const last = node.extents.at(-1);
            const count = Math.min(last[1], current - pages);
            last[1] -= count;
            current -= count;
            this.#released.push([last[0] + last[1], count]);
            if (last[1] === 0)
                node.extents.pop();
        }

        node.size = size;
        return previousSize;
    }

    #shrink(node, size) {
        const kept = size % PAGE;

        if (kept === 0) {
            this.#resize(node, size);
            return;
        }

        // The end of the last remaining page may be written to next, but is still needed if this doesn't end up being committed.
        const data = new Uint8Array(kept);
        this.#locate(node, size - kept, kept, (at, done, length) => this.#handles.data.read(data.subarray(done, done + length), { at }));
        this.#resize(node, size - kept);
        this.#resize(node, size);
        this.#locate(node, size - kept, kept, (at, done, length) => this.#handles.data.write(data.subarray(done, done + length), { at }));
    }

    /** Invokes a callback with the location of each contiguous part of a range. */
    #locate(node, position, length, callback) {
        let skip = position, done = 0;

        for (const [start, count] of node.extents) {
            const bytes = count * PAGE;

            if (skip < bytes) {
                const part = Math.min(bytes - skip, length - done);
                callback(start * PAGE + skip, done, part);
                done += part;
                if (done === length)
                    return;
                skip = 0;
            } else
                skip -= bytes;
        }
    }

    #zero(node, start, end) {
        const zeros = new Uint8Array(Math.min(end - start, 1 << 20));
        for (let position = start; position < end; position += zeros.length) {
            this.#locate(node, position, Math.min(zeros.length, end - position), (at, _, size) =>
                this.#handles.data.write(zeros.subarray(0, size), { at }));
        }
    }

    #streamOperations = {
        open: stream => {
            if (stream.node.extents)
                stream.node.opened++;
        },

        close: stream => {
            const node = stream.node;
            // As usual, removed files can still be accessed by whoever has them open.
            if (node.extents && --node.opened === 0 && node.removed)
                this.#resize(node, 0);
        },

        read: (stream, buffer, offset, length, position) => {
            const node = stream.node;
            const available = Math.min(length, node.size - position);
            if (available <= 0)
                return 0;

            this.#locate(node, position, available, (at, done, size) => {
                const read = this.#handles.data.read(buffer.subarray(offset + done, offset + done + size), { at });
                // Files can be extended without ever writing to the end.
                if (read < size)
                    buffer.fill(0, offset + done + read, offset + done + size);
            });
            return available;
        },

        write: (stream, buffer, offset, length, position) => {
            const node = stream.node;
            if (length === 0)
                return 0;

            try {
                const previousSize = node.size;
                if (position + length > node.size)
                    this.#resize(node, position + length);
                if (position > previousSize)
                    this.#zero(node, previousSize, position);

                this.#locate(node, position, length, (at, done, size) => {
                    if (this.#handles.data.write(buffer.subarray(offset + done, offset + done + size), { at }) !== size)
                        throw this.#error(ENOSPC);
                });
            } catch (error) {
                if (error.name === 'QuotaExceededError') {
                    self.postMessage({ type: 'storageFull' });
                    throw this.#error(ENOSPC);
                }
                if (error instanceof this.#FS.ErrnoError)
                    throw error;
                console.error(error);
                throw this.#error(EIO);
            }

            node.timestamp = Date.now();
            this.#changed(node);
            return length;
        },

        llseek: (stream, offset, whence) => {
            const position = offset + (whence === 1 ? stream.position : whence === 2 ? stream.node.size : 0);
            if (position < 0)
                throw this.#error(EINVAL);
            return position;
        },

        mmap: () => {
            throw this.#error(ENODEV);
        },

        fsync: () => 0,
    };
}

/**
 * Makes files which the user has chosen accessible without copying them first.
 */
export class ImportedFiles {
    #FS;
    #path;
    #count = 0;
    #reader = new FileReaderSync();

    constructor(FS, path) {
        this.#FS = FS;
        this.#path = path;
        FS.mkdirTree(path);
    }

    /** @returns {string} the path at which the file can be read. */
    add(file, name = file.name) {
        const FS = this.#FS;
        const directory = `${this.#path}/${++this.#count}`;
        FS.mkdir(directory);
        const path = `${directory}/${name.replaceAll('/', '_')}`;
        FS.writeFile(path, new Uint8Array(0));

        const node = FS.lookupPath(path).node;
        const defaults = node.stream_ops, attributes = node.node_ops;
        node.usedBytes = file.size;
        node.node_ops = { ...attributes, setattr: (n, a) => { if (a.timestamp !== undefined) n.timestamp = a.timestamp; } };
        node.stream_ops = {
            ...defaults,
            llseek: (stream, offset, whence) => offset + (whence === 1 ? stream.position : whence === 2 ? file.size : 0),
            read: (stream, buffer, offset, length, position) => {
                const available = Math.min(length, file.size - position);
                if (available <= 0)
                    return 0;

                // Files are mostly read in small pieces, each of which would mean going through another process.
                const cache = stream.cache;
                if (!cache || position < cache.position || position + available > cache.position + cache.data.length)
                    stream.cache = { position, data: new Uint8Array(this.#reader.readAsArrayBuffer(file.slice(position, position + Math.max(available, 1 << 20)))) };

                const start = position - stream.cache.position;
                buffer.set(stream.cache.data.subarray(start, start + available), offset);
                return available;
            },
            write: () => {
                throw new FS.ErrnoError(63);
            },
        };

        return path;
    }
}

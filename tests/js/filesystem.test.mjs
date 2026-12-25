import assert from 'node:assert/strict';
import { test } from 'node:test';
import { PersistentFileSystem } from '../../src/OsuEditorWeb/wwwroot/js/filesystem.js';
import { MemoryHandle } from '../../src/OsuEditorWeb/wwwroot/js/storage.js';

const DIRECTORY = 0o040777, FILE = 0o100666;

/** The parts of emscripten's FS which the plugin relies on, along with what its callers do before invoking it. */
class FakeFS {
    ErrnoError = class ErrnoError extends Error {
        constructor(errno) {
            super(`errno ${errno}`);
            this.errno = errno;
        }
    };
    #id = 0;

    mkdirTree() {}
    mount(type) { this.root = type.mount(); }
    createNode(parent, name, mode) {
        const node = { id: ++this.#id, name, mode };
        node.parent = parent ?? node;
        return node;
    }
    hashRemoveNode() {}

    directory(path) {
        return path.split('/').slice(0, -1).reduce((node, name) => node.contents.get(name), this.root);
    }
    node(path) { return this.directory(path)?.contents.get(path.split('/').at(-1)); }
    mkdir(path) { this.directory(path).node_ops.mknod(this.directory(path), path.split('/').at(-1), DIRECTORY); }
    open(path, create) {
        const directory = this.directory(path);
        const node = this.node(path) ?? (create ? directory.node_ops.mknod(directory, path.split('/').at(-1), FILE) : null);
        const stream = { node, position: 0 };
        node.stream_ops.open(stream);
        return stream;
    }
    close(stream) { stream.node.stream_ops.close(stream); }
    write(stream, data, position) { return stream.node.stream_ops.write(stream, data, 0, data.length, position); }
    read(stream, position, length) {
        const buffer = new Uint8Array(length);
        const read = stream.node.stream_ops.read(stream, buffer, 0, length, position);
        return buffer.subarray(0, read);
    }
    truncate(path, size) { this.node(path).node_ops.setattr(this.node(path), { size }); }
    unlink(path) { this.directory(path).node_ops.unlink(this.directory(path), path.split('/').at(-1)); }
    rmdir(path) { this.directory(path).node_ops.rmdir(this.directory(path), path.split('/').at(-1)); }
    rename(from, to) { this.node(from).parent.node_ops.rename(this.node(from), this.directory(to), to.split('/').at(-1)); }

    writeFile(path, data) {
        const stream = this.open(path, true);
        stream.node.node_ops.setattr(stream.node, { size: 0 });
        this.write(stream, data, 0);
        this.close(stream);
    }
    readFile(path) {
        const stream = this.open(path);
        const data = this.read(stream, 0, stream.node.size);
        this.close(stream);
        return Buffer.from(data);
    }

    tree(node = this.root, path = '', result = new Map()) {
        for (const [name, child] of node.contents) {
            const childPath = path + name;
            result.set(childPath, child.contents ? null : this.readFile(childPath).toString('base64'));
            if (child.contents)
                this.tree(child, childPath + '/', result);
        }
        return result;
    }
}

const createHandles = () => ({ data: new MemoryHandle(), meta0: new MemoryHandle(), meta1: new MemoryHandle() });

function copyHandles(handles) {
    return Object.fromEntries(Object.entries(handles).map(([name, handle]) => {
        const copy = new MemoryHandle();
        copy.write(handle.data.subarray(0, handle.size), { at: 0 });
        return [name, copy];
    }));
}

function mount(handles) {
    const system = new PersistentFileSystem(handles);
    const FS = new FakeFS();
    system.mount(FS, '/');
    return { system, FS };
}

const sorted = map => [...map].sort(([a], [b]) => a < b ? -1 : 1);

function random(seed) {
    return max => {
        seed = Math.imul(seed ^ (seed >>> 15), 0x2C1B3C6D) + 0x9E3779B9 | 0;
        return ((seed ^ (seed >>> 13)) >>> 0) % max;
    };
}

test('contents survive remounting', () => {
    const handles = createHandles();
    const { system, FS } = mount(handles);
    FS.mkdir('a');
    FS.writeFile('a/b', Buffer.from('hello'));
    system.commit();

    const next = mount(copyHandles(handles)).FS;
    assert.equal(next.readFile('a/b').toString(), 'hello');
});

test('what was not committed is gone, without affecting anything else', () => {
    const handles = createHandles();
    const { system, FS } = mount(handles);
    FS.writeFile('a', Buffer.from('before'));
    system.commit();
    FS.writeFile('a', Buffer.from('after!'));
    FS.writeFile('b', Buffer.from('other'));

    const next = mount(copyHandles(handles)).FS;
    assert.deepEqual([...next.tree().keys()], ['a']);
    assert.equal(next.readFile('a').toString(), 'before');
});

test('gaps read as zeros even if the space was used before', () => {
    const { system, FS } = mount(createHandles());
    FS.writeFile('a', Buffer.alloc(20000, 1));
    FS.unlink('a');
    system.commit();
    const stream = FS.open('b', true);
    FS.write(stream, Buffer.from('x'), 10000);
    FS.close(stream);
    assert.deepEqual(FS.readFile('b'), Buffer.concat([Buffer.alloc(10000), Buffer.from('x')]));

    FS.truncate('b', 3);
    FS.truncate('b', 50);
    assert.deepEqual(FS.readFile('b'), Buffer.alloc(50));
});

test('removed files remain readable while open', () => {
    const { system, FS } = mount(createHandles());
    FS.writeFile('a', Buffer.from('content'));
    system.commit();
    const stream = FS.open('a');
    FS.unlink('a');
    system.commit();
    FS.writeFile('b', Buffer.alloc(10000, 1));
    assert.equal(Buffer.from(FS.read(stream, 0, 100)).toString(), 'content');
    FS.close(stream);
    system.commit();
    assert.equal(system.usedBytes, 12288);
});

test('space is reclaimed', () => {
    const handles = createHandles();
    const { system, FS } = mount(handles);
    for (let i = 0; i < 100; i++) {
        FS.writeFile('a', Buffer.alloc(100000, i));
        system.commit();
    }
    assert.ok(handles.data.getSize() < 400000);
    FS.unlink('a');
    system.commit();
    assert.equal(system.usedBytes, 0);
});

for (let seed = 1; seed <= 200; seed++) {
    test(`random operations with crashes (${seed})`, () => {
        const next = random(seed * 7919);
        const names = ['a', 'b', 'c', 'd/a', 'd/b', 'd/e/a', 'f'];
        let handles = createHandles();
        let { system, FS } = mount(handles);
        FS.mkdir('d');
        FS.mkdir('d/e');
        system.commit();

        let model = new Map([['d', null], ['d/e', null]]);
        let committed = new Map(model);

        for (let step = 0; step < 400; step++) {
            const name = names[next(names.length)], other = names[next(names.length)];
            const data = Buffer.from(Uint8Array.from({ length: next(4) === 0 ? next(30000) : next(200) }, () => next(256)));
            const existing = model.has(name) ? Buffer.from(model.get(name), 'base64') : null;

            switch (next(9)) {
                case 0: case 1:
                    FS.writeFile(name, data);
                    model.set(name, data.toString('base64'));
                    break;

                case 2: {
                    // Appending
                    const stream = FS.open(name, true);
                    FS.write(stream, data, stream.node.size);
                    FS.close(stream);
                    model.set(name, Buffer.concat([existing ?? Buffer.alloc(0), data]).toString('base64'));
                    break;
                }

                case 3: {
                    if (!existing) break;
                    const size = next(20000);
                    FS.truncate(name, size);
                    model.set(name, Buffer.concat([existing.subarray(0, size), Buffer.alloc(Math.max(0, size - existing.length))]).toString('base64'));
                    break;
                }

                case 4:
                    if (!existing) break;
                    FS.unlink(name);
                    model.delete(name);
                    break;

                case 5:
                    if (!existing || name === other) break;
                    FS.rename(name, other);
                    model.set(other, model.get(name));
                    model.delete(name);
                    break;

                case 6: case 7:
                    system.commit();
                    committed = new Map(model);
                    break;

                case 8: {
                    if (next(4) > 0) break;
                    handles = copyHandles(handles);
                    // A record which was only partially written.
                    const meta = handles.meta0.size > 0 ? handles.meta0 : handles.meta1;
                    if (next(2) === 0)
                        meta.write(Buffer.from([50, 0, 0, 0, 1, 2, 3, 4, 5, 6]), { at: meta.size });
                    ({ system, FS } = mount(handles));
                    model = new Map(committed);
                    break;
                }
            }

            assert.deepEqual(sorted(FS.tree()), sorted(model));
        }
    });
}

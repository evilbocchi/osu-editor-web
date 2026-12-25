// Access to files in the browser's origin private filesystem, with a fallback for when that's unavailable (ie. private browsing).

/** Mimics a FileSystemSyncAccessHandle. */
export class MemoryHandle {
    data = new Uint8Array(1 << 16);
    size = 0;

    getSize() { return this.size; }
    flush() {}
    close() {}

    #reserve(size) {
        if (size <= this.data.length)
            return;
        const grown = new Uint8Array(Math.max(size, Math.min(this.data.length * 2, this.data.length + (64 << 20))));
        grown.set(this.data.subarray(0, this.size));
        this.data = grown;
    }

    truncate(size) {
        this.#reserve(size);
        if (size < this.size)
            this.data.fill(0, size, this.size);
        this.size = size;
    }

    read(buffer, { at = 0 } = {}) {
        const available = Math.max(0, Math.min(buffer.byteLength, this.size - at));
        new Uint8Array(buffer.buffer, buffer.byteOffset, available).set(this.data.subarray(at, at + available));
        return available;
    }

    write(buffer, { at = 0 } = {}) {
        this.#reserve(at + buffer.byteLength);
        this.data.set(new Uint8Array(buffer.buffer, buffer.byteOffset, buffer.byteLength), at);
        this.size = Math.max(this.size, at + buffer.byteLength);
        return buffer.byteLength;
    }
}

export class AlreadyOpenError extends Error {}

async function openHandle(directory, name) {
    const file = await directory.getFileHandle(name, { create: true });

    // A tab which was just closed or reloaded may take a moment to release its files.
    for (let attempt = 0; ; attempt++) {
        try {
            return await file.createSyncAccessHandle();
        } catch (error) {
            if (error.name !== 'NoModificationAllowedError' && error.name !== 'InvalidStateError')
                throw error;
            if (attempt === 30)
                throw new AlreadyOpenError();
            await new Promise(resolve => setTimeout(resolve, 100));
        }
    }
}

/**
 * Opens files for synchronous access.
 * @returns {Promise<{ persistent: boolean, handles: Object }>}
 */
export async function openFiles(directoryName, names) {
    const handles = {};

    try {
        const root = await navigator.storage.getDirectory();
        const directory = await root.getDirectoryHandle(directoryName, { create: true });
        for (const name of names)
            handles[name] = await openHandle(directory, name);
        return { persistent: true, handles };
    } catch (error) {
        if (error instanceof AlreadyOpenError)
            throw error;

        console.warn('Persistent storage is unavailable.', error);
        for (const name of names) {
            handles[name]?.close();
            handles[name] = new MemoryHandle();
        }
        return { persistent: false, handles };
    }
}

const table = new Int32Array(256).map((_, n) => {
    for (let k = 0; k < 8; k++)
        n = n & 1 ? 0xEDB88320 ^ (n >>> 1) : n >>> 1;
    return n;
});

export function crc32(bytes) {
    let crc = -1;
    for (let i = 0; i < bytes.length; i++)
        crc = table[(crc ^ bytes[i]) & 0xFF] ^ (crc >>> 8);
    return (crc ^ -1) >>> 0;
}

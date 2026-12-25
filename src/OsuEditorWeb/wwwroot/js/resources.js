// Fonts, textures, samples and the like, which tools/Packager has taken out of the game's assemblies.
// They're kept in the browser's storage and downloaded in the background, beginning with those which are needed to start.

import { openFiles } from './storage.js';

export class Resources {
    #index;
    #base;
    #data;
    #state;
    #present;
    #requested;

    static async open(base) {
        const response = await fetch(`${base}index.json`, { cache: 'no-cache' });
        if (!response.ok)
            throw new Error(`Could not load the list of resources (${response.status}).`);

        const { handles } = await openFiles('resources', ['data', 'state']);
        const resources = new Resources();
        resources.#base = base;
        resources.#index = await response.json();
        resources.#data = handles.data;
        resources.#state = handles.state;
        resources.#restore();
        return resources;
    }

    get #partCount() {
        return Math.ceil(this.#index.size / this.#index.partSize);
    }

    #restore() {
        const { id, size } = this.#index;
        this.#present = new Uint8Array(this.#partCount);

        // Which parts have been downloaded, following the version they belong to.
        const expected = new TextEncoder().encode(id);
        const actual = new Uint8Array(expected.length);
        this.#state.read(actual, { at: 0 });

        if (expected.every((value, i) => actual[i] === value) && this.#data.getSize() === size)
            this.#state.read(this.#present, { at: expected.length });
        else {
            this.#state.truncate(0);
            this.#data.truncate(size);
            this.#state.write(expected, { at: 0 });
            this.#state.write(this.#present, { at: expected.length });
        }

        this.#requested = new Set();
    }

    #store(part, bytes) {
        if (this.#present[part])
            return;

        const { id, size, partSize } = this.#index;
        if (bytes.length !== Math.min(partSize, size - part * partSize))
            throw new Error('Downloaded resources are incomplete.');

        this.#data.write(bytes, { at: part * partSize });
        this.#data.flush();
        this.#present[part] = 1;
        this.#state.write(this.#present.subarray(part, part + 1), { at: id.length + part });
    }

    #url(part) {
        return `${this.#base}${this.#index.id}.${part}`;
    }

    async #download(part) {
        for (let attempt = 0; !this.#present[part]; attempt++) {
            try {
                const response = await fetch(this.#url(part));
                if (!response.ok)
                    throw new Error(`${response.status} ${response.statusText}`);
                const stream = response.body.pipeThrough(new DecompressionStream('gzip'));
                this.#store(part, new Uint8Array(await new Response(stream).arrayBuffer()));
            } catch (error) {
                if (attempt === 5)
                    throw new Error('Could not download resources.', { cause: error });
                await new Promise(resolve => setTimeout(resolve, 500 * 2 ** attempt));
            }
        }
    }

    async #downloadRange(first, last, progress) {
        let next = first, done = 0;
        await Promise.all(Array.from({ length: 4 }, async () => {
            while (next < last) {
                await this.#download(next++);
                progress?.(++done / (last - first));
            }
        }));
    }

    async downloadEssential(progress) {
        await this.#downloadRange(0, Math.ceil(this.#index.startupSize / this.#index.partSize), progress);
    }

    async downloadRemaining() {
        await this.#downloadRange(0, this.#partCount);
    }

    #ensure(part) {
        if (this.#present[part])
            return;

        // Something is needed before it was its turn.
        const request = new XMLHttpRequest();
        request.open('GET', this.#url(part), false);
        request.responseType = 'arraybuffer';
        request.send();
        if (request.status !== 200)
            throw new Error(`Could not download resources (${request.status}).`);
        this.#store(part, this.decompress(new Uint8Array(request.response)));
    }

    /** Names of everything accessed so far, from which tools/Packager/startup.txt is made. */
    get requested() {
        return [...this.#requested];
    }

    imports = {
        size: name => this.#index.files[name]?.[1] ?? -1,

        list: prefix => Object.keys(this.#index.files).filter(n => n.startsWith(prefix)).map(n => n.slice(prefix.length)),

        read: (name, destination) => {
            this.#requested.add(name);
            const [offset, length] = this.#index.files[name];
            const { partSize } = this.#index;
            for (let part = Math.floor(offset / partSize); part * partSize < offset + length; part++)
                this.#ensure(part);

            const bytes = new Uint8Array(length);
            this.#data.read(bytes, { at: offset });
            destination.set(bytes);
        },
    };
}

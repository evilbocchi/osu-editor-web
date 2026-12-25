// Decodes videos with WebCodecs, for web/osu.Framework/Replacements/Graphics/Video/VideoDecoder.cs, which splits files into frames.
// Decoded frames are converted to YUV 4:2:0 with tightly packed planes, which is what the game's textures take.

const PENDING = 0, READY = 1, FAILED = 2, DRAINED = 3;

const BT709 = 1, BT601 = 2;

class Video {
    state = PENDING;
    /** Decoded frames, waiting to be taken. */
    frames = [];
    /** Frames being converted. */
    converting = 0;
    /** Increases with each reset, so that results which arrive afterwards are known to be outdated. */
    epoch = 0;
    skipUntil = -Infinity;

    #config;
    #frameDuration;
    #nextTimestamp;
    #canvas;

    constructor(config, start, frameDuration) {
        this.#frameDuration = frameDuration;
        this.#nextTimestamp = start;

        if (typeof VideoDecoder === 'undefined') {
            this.#fail(new Error('This browser has no WebCodecs.'));
            return;
        }

        this.decoder = new VideoDecoder({ output: frame => this.#output(frame), error: error => this.#fail(error) });
        this.#configure(config);
    }

    async #configure(config) {
        try {
            // Hardware decoding may be all there is.
            const candidates = config.hardwareAcceleration === 'prefer-software' ? [config, { ...config, hardwareAcceleration: 'no-preference' }] : [config];
            for (const candidate of candidates) {
                if ((await VideoDecoder.isConfigSupported(candidate)).supported) {
                    if (this.state !== PENDING)
                        return;
                    this.#config = candidate;
                    this.decoder.configure(candidate);
                    this.state = READY;
                    return;
                }
            }
            throw new Error(`This browser can't decode ${config.codec}.`);
        } catch (error) {
            this.#fail(error);
        }
    }

    #fail(error) {
        if (this.state === FAILED)
            return;
        // Not an error, as the game carries on without the video.
        console.warn('A video can\'t be played:', error);
        this.close();
        this.state = FAILED;
    }

    get pending() {
        return (this.decoder?.decodeQueueSize ?? 0) + this.converting + this.frames.length;
    }

    decode(data, timestamp, key) {
        if (this.state !== READY && this.state !== DRAINED)
            return;
        this.state = READY;
        this.decoder.decode(new EncodedVideoChunk({ type: key ? 'key' : 'delta', timestamp, data }));
    }

    drain() {
        if (this.state !== READY)
            return;
        const epoch = this.epoch;
        this.decoder.flush().then(() => {
            if (epoch === this.epoch && this.state === READY)
                this.state = DRAINED;
        }, () => {
            // Cut short by a reset, or the decoder failing, which is reported by itself.
        });
    }

    reset(start, skipUntil) {
        if (this.state === FAILED)
            return;
        this.epoch++;
        this.frames = [];
        this.converting = 0;
        this.#nextTimestamp = start;
        this.skipUntil = skipUntil;
        if (this.state === PENDING)
            return;
        this.decoder.reset();
        this.decoder.configure(this.#config);
        this.state = READY;
    }

    close() {
        this.epoch++;
        this.frames = [];
        if (this.decoder?.state !== 'closed')
            this.decoder?.close();
    }

    #output(frame) {
        let timestamp = frame.timestamp;

        if (this.#frameDuration > 0) {
            timestamp = this.#nextTimestamp;
            this.#nextTimestamp += this.#frameDuration;
        }

        if (timestamp < this.skipUntil) {
            frame.close();
            return;
        }

        const epoch = this.epoch;
        this.converting++;

        this.#convert(frame).then(converted => {
            if (epoch === this.epoch)
                this.frames.push({ timestamp, ...converted });
        }, error => {
            console.warn('A video frame couldn\'t be read:', error);
        }).finally(() => {
            frame.close();
            if (epoch === this.epoch)
                this.converting--;
        });
    }

    async #convert(frame) {
        const { width, height } = frame.visibleRect;
        const chromaWidth = (width + 1) >> 1, chromaHeight = (height + 1) >> 1;
        const lumaSize = width * height, chromaSize = chromaWidth * chromaHeight;
        const data = new Uint8Array(lumaSize + 2 * chromaSize);

        const matrix = { bt709: BT709, smpte170m: BT601, bt470bg: BT601 }[frame.colorSpace?.matrix] ?? 0;

        switch (frame.format) {
            case 'I420':
                await frame.copyTo(data, { layout: [
                    { offset: 0, stride: width },
                    { offset: lumaSize, stride: chromaWidth },
                    { offset: lumaSize + chromaSize, stride: chromaWidth },
                ] });
                return { width, height, matrix, data };

            case 'I420A': {
                const withAlpha = new Uint8Array(data.length + lumaSize);
                await frame.copyTo(withAlpha, { layout: [
                    { offset: 0, stride: width },
                    { offset: lumaSize, stride: chromaWidth },
                    { offset: lumaSize + chromaSize, stride: chromaWidth },
                    { offset: data.length, stride: width },
                ] });
                return { width, height, matrix, data: withAlpha.subarray(0, data.length) };
            }

            case 'NV12': {
                await frame.copyTo(data, { layout: [{ offset: 0, stride: width }, { offset: lumaSize, stride: chromaWidth * 2 }] });
                const interleaved = data.slice(lumaSize);
                for (let i = 0; i < chromaSize; i++) {
                    data[lumaSize + i] = interleaved[2 * i];
                    data[lumaSize + chromaSize + i] = interleaved[2 * i + 1];
                }
                return { width, height, matrix, data };
            }

            default:
                this.#fromRgb(frame, width, height, data, lumaSize, chromaSize, chromaWidth);
                return { width, height, matrix: BT601, data };
        }
    }

    /** For anything else, such as frames which only exist on the graphics card. Slower, but rare. */
    #fromRgb(frame, width, height, data, lumaSize, chromaSize, chromaWidth) {
        if (this.#canvas?.width !== width || this.#canvas?.height !== height)
            this.#canvas = new OffscreenCanvas(width, height);

        const context = this.#canvas.getContext('2d', { willReadFrequently: true });
        context.drawImage(frame, 0, 0, width, height);
        const rgba = context.getImageData(0, 0, width, height).data;

        for (let y = 0; y < height; y++) {
            for (let x = 0; x < width; x++) {
                const i = (y * width + x) * 4, r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
                data[y * width + x] = 16 + ((66 * r + 129 * g + 25 * b + 128) >> 8);

                if ((x & 1) === 0 && (y & 1) === 0) {
                    const c = (y >> 1) * chromaWidth + (x >> 1);
                    data[lumaSize + c] = 128 + ((-38 * r - 74 * g + 112 * b + 128) >> 8);
                    data[lumaSize + chromaSize + c] = 128 + ((112 * r - 94 * g - 18 * b + 128) >> 8);
                }
            }
        }
    }
}

export class Videos {
    #videos = new Map();

    /** The .NET runtime, for access to its heap. */
    module = null;

    #heap(pointer, length) {
        return this.module.localHeapViewU8().subarray(pointer, pointer + length);
    }

    imports = {
        open: (id, codec, description, descriptionLength, software, start, frameDuration) => {
            const config = { codec, hardwareAcceleration: software ? 'prefer-software' : 'no-preference', optimizeForLatency: true };
            if (descriptionLength > 0)
                config.description = this.#heap(description, descriptionLength).slice();
            this.#videos.set(id, new Video(config, start, frameDuration));
        },
        state: id => this.#videos.get(id)?.state ?? FAILED,
        pending: id => this.#videos.get(id)?.pending ?? 0,
        decode: (id, data, length, timestamp, key) => this.#videos.get(id)?.decode(this.#heap(data, length).slice(), timestamp, key),
        drain: id => this.#videos.get(id)?.drain(),
        reset: (id, start, skipUntil) => this.#videos.get(id)?.reset(start, skipUntil),
        nextFrame: id => {
            const frame = this.#videos.get(id)?.frames[0];
            return frame ? [frame.timestamp, frame.width, frame.height, frame.matrix] : [];
        },
        takeFrame: (id, destination) => {
            const frame = this.#videos.get(id).frames.shift();
            this.module.localHeapViewU8().set(frame.data, destination);
        },
        close: id => {
            this.#videos.get(id)?.close();
            this.#videos.delete(id);
        },
    };
}

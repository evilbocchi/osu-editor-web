// Finds and downloads beatmaps using mirrors of osu!'s, as its own servers answer neither other websites nor those who aren't logged in.
// Counterpart of web/osu.Game/Browser/Mirrors.cs and web/osu.Framework/IO/Stores/OnlineContent.cs.
//
// Both mirrors return what osu!'s API would, and allow requests from any website:
//
//   hinai  https://mirror.hinamizawa.ai/docs   sorts and filters, but can only search for one status at a time
//   Mino   https://catboy.best/docs            searches for several, but neither sorts nor filters by genre or language
//
// Each is used for what it's best at, with the other standing in when it doesn't answer.

const HINAI = 'https://mirror.hinamizawa.ai', MINO = 'https://catboy.best';

const PAGE_SIZE = 50;

/** How many pages to go through for something that matches, before giving up. */
const MOST_PAGES = 20;

const RESPONSE_TIMEOUT = 20000, STALL_TIMEOUT = 30000;

/** How long to prefer the other mirror for after one didn't answer, unless it says so itself. */
const COOLDOWN = 60000, LONGEST_COOLDOWN = 600000;

/** How many files to keep around, for those which are shown again after scrolling back. */
const CACHED_FILES = 64;

const STATUSES = { graveyard: -2, wip: -1, pending: 0, ranked: 1, approved: 2, qualified: 3, loved: 4 };

// What osu! calls it, what hinai does, and where it's in a beatmap.
const FILTERS = {
    star: ['stars', 'difficulty_rating'], stars: ['stars', 'difficulty_rating'], sr: ['stars', 'difficulty_rating'],
    ar: ['ar', 'ar'], od: ['od', 'accuracy'], cs: ['cs', 'cs'], keys: ['cs', 'cs'], key: ['cs', 'cs'], dr: ['hp', 'drain'], hp: ['hp', 'drain'],
    bpm: ['bpm', 'bpm'], length: ['length', 'total_length'], circles: ['circles', 'count_circles'], sliders: ['sliders', 'count_sliders'],
};
const TEXT_FILTERS = ['artist', 'title', 'creator', 'author', 'mapper', 'source', 'tag', 'difficulty', 'diff'];

const SORTS = {
    title: ['title', set => set.title?.toLowerCase() ?? ''],
    artist: ['artist', set => set.artist?.toLowerCase() ?? ''],
    updated: ['updated', set => Date.parse(set.last_updated) || 0],
    ranked: ['ranked', set => Date.parse(set.ranked_date) || 0],
    plays: ['plays', set => set.play_count ?? 0],
    favourites: ['favourites', set => set.favourite_count ?? 0],
};

// Anything else would only take time to go through. Searching doesn't return the user, as with osu!'s API.
const SET_FIELDS = [
    'id', 'title', 'title_unicode', 'artist', 'artist_unicode', 'creator', 'user_id', 'source', 'tags', 'covers', 'status', 'preview_url', 'play_count',
    'favourite_count', 'bpm', 'nsfw', 'spotlight', 'video', 'storyboard', 'submitted_date', 'ranked_date', 'last_updated', 'track_id', 'hype',
    'nominations_summary', 'availability',
];
const BEATMAP_FIELDS = [
    'id', 'beatmapset_id', 'status', 'checksum', 'user_id', 'mode_int', 'difficulty_rating', 'drain', 'cs', 'ar', 'accuracy', 'bpm', 'total_length', 'hit_length',
    'count_circles', 'count_sliders', 'count_spinners', 'version', 'max_combo', 'last_updated', 'playcount', 'passcount',
];

const pick = (object, fields) => Object.fromEntries(fields.filter(f => object[f] !== undefined && object[f] !== null).map(f => [f, object[f]]));

function shorten(set) {
    return {
        ...pick(set, SET_FIELDS),
        beatmaps: (set.beatmaps ?? []).map(beatmap => ({ user_id: set.user_id, ...pick(beatmap, BEATMAP_FIELDS) })),
    };
}

/** Takes apart what can be typed into osu!'s search box, such as `camellia stars>6 creator=Sotarks`. */
export function parseQuery(query) {
    const filters = [];
    const text = query.replace(/(?<=^|\s)([a-z]+)(>=|<=|==|=|:|>|<)(?:"+([^"]*)"+|(\S+))/gi, (match, key, operator, quoted, word) => {
        const name = key.toLowerCase(), value = quoted ?? word;
        if (TEXT_FILTERS.includes(name))
            return value;

        const number = name === 'length' ? parseLength(value) : Number(value);
        if (!FILTERS[name] || value === '' || !Number.isFinite(number))
            return match;

        filters.push({ name, operator: { '==': '=', ':': '=' }[operator] ?? operator, value: number });
        return '';
    });
    return { text: text.replace(/\s+/g, ' ').trim(), filters };
}

/** @returns {number} the seconds in something like `90`, `90s`, `1m30s` or `1:30`. */
function parseLength(value) {
    const [, hours, minutes, seconds] = /^(?:(\d+)[h:](?=.*[m:]))?(?:(\d+)[m:])?(?:([\d.]+)s?)?$/.exec(value) ?? [];
    return (hours ?? minutes ?? seconds) === undefined ? NaN : Number(hours ?? 0) * 3600 + Number(minutes ?? 0) * 60 + Number(seconds ?? 0);
}

function matches(beatmap, { name, operator, value }) {
    const actual = beatmap[FILTERS[name][1]];
    switch (operator) {
        case '>': return actual > value;
        case '>=': return actual >= value;
        case '<': return actual < value;
        case '<=': return actual <= value;
        default: return Math.abs(actual - value) < 0.005;
    }
}

const isZip = bytes => bytes[0] === 0x50 && bytes[1] === 0x4B;

export class Mirrors {
    #fetch;
    #addFile;
    #avoidUntil = new Map();
    #downloads = new Map();
    #files = new Map();

    /**
     * @param addFile makes a downloaded file available to the game, and returns its path.
     */
    constructor(addFile, fetch = (...args) => self.fetch(...args)) {
        this.#addFile = addFile;
        this.#fetch = fetch;
    }

    imports = {
        search: async parameters => JSON.stringify(await this.search(JSON.parse(parameters))),
        beatmapSet: async (id, isBeatmap) => JSON.stringify(await this.beatmapSet(id, isBeatmap)),
        download: (request, id, noVideo, progress) => this.download(request, id, noVideo, progress),
        cancel: request => this.#downloads.get(request)?.abort(),

        load: url => this.load(url),
        size: url => this.#files.get(url)?.length ?? -1,
        read: (url, destination) => destination.set(this.#files.get(url)),
    };

    /**
     * @param {object} options
     * @param {string} options.query what was typed.
     * @param {string[]} options.statuses any if empty.
     * @param {number} options.mode any if negative. The same goes for `genre` and `language` if 0.
     * @param {string} options.sort one of `SORTS`, or `relevance`.
     * @param {object} options.cursor from the results to continue after.
     * @returns {Promise<{beatmapsets: object[], cursor: object | null}>}
     */
    async search(options) {
        const { text, filters } = parseQuery(options.query ?? '');
        const search = { ...options, text, filters };
        const isPlain = search.sort === 'relevance' && !filters.length && !search.genre && !search.language;

        const searchHinai = cursor => this.#searchHinai(search, cursor), searchMino = cursor => this.#searchMino(search, cursor);
        const mirrors = isPlain ? [[MINO, searchMino], [HINAI, searchHinai]] : [[HINAI, searchHinai], [MINO, searchMino]];

        return await this.#useFirst(mirrors, async (action, mirror) => {
            let cursor = search.cursor?.mirror === mirror ? search.cursor : null;

            // Pages can end up with nothing on them, which would be taken for the end.
            for (let i = 0; i < MOST_PAGES; i++) {
                const page = await action(cursor);
                const beatmapsets = page.sets.filter(set => !set.nsfw || search.explicit).map(shorten);
                if (beatmapsets.length || !page.cursor)
                    return { beatmapsets, cursor: page.cursor && { mirror, ...page.cursor } };
                cursor = page.cursor;
            }

            // There could still be some, so don't claim that there are none.
            throw new Error('Nothing matched in what it returned so far.');
        });
    }

    async #searchHinai({ text, filters, statuses, mode, genre, language, sort, descending, explicit }, cursor) {
        const [name, key] = SORTS[sort] ?? [];
        const conditions = filters.map(f => `${FILTERS[f.name][0]} ${f.operator} ${f.value}`).join(' AND ');
        const lists = statuses.length ? statuses : [null];
        const offsets = cursor?.offsets ?? lists.map(() => 0);

        const pages = await Promise.all(lists.map(async (status, i) => {
            // Has reached its end before.
            if (offsets[i] < 0)
                return [];

            return await this.#json(HINAI, '/api/v2/search', {
                q: `${text} ${conditions && `[${conditions}]`}`.trim(),
                status: status && STATUSES[status],
                mode: mode >= 0 ? mode : null,
                genre: genre || null,
                language: language || null,
                sort: name && `${name}:${descending ? 'desc' : 'asc'}`,
                explicit: explicit ? 'show' : 'hide',
                amount: PAGE_SIZE,
                offset: offsets[i],
            });
        }));

        // Go through all statuses at once, always continuing with whichever is next. There's no telling how relevant something is, so prefer what's new.
        const direction = key && !descending ? 1 : -1;
        const value = key ?? SORTS.ranked[1];
        const next = pages.map(() => 0), sets = new Map();

        while (sets.size < PAGE_SIZE) {
            let best = -1;
            for (let i = 0; i < pages.length; i++) {
                const candidate = pages[i][next[i]];
                if (candidate && (best < 0 || compare(value(candidate), value(pages[best][next[best]])) * direction < 0))
                    best = i;
            }
            if (best < 0)
                break;

            const set = pages[best][next[best]++];

            // Not everything has the status which was asked for.
            if (!statuses.length || statuses.includes(set.status))
                sets.set(set.id, set);

            // What comes after the end of a full page could still belong before what's next on the others.
            if (next[best] === PAGE_SIZE)
                break;
        }

        const remaining = pages.map((page, i) => page.length ? offsets[i] + next[i] : -1);
        return { sets: [...sets.values()], cursor: remaining.some(offset => offset >= 0) ? { offsets: remaining } : null };
    }

    async #searchMino({ text, filters, statuses, mode, genre, language, sort, descending }, cursor) {
        const offset = cursor?.offset ?? 0;
        const page = await this.#json(MINO, '/api/v2/search', {
            q: text,
            // Finds nothing if these are separated by an encoded comma.
            status: statuses.map(s => STATUSES[s]),
            mode: mode >= 0 ? mode : null,
            limit: PAGE_SIZE,
            offset,
        });

        const sets = page.filter(set => (!genre || set.genre_id === genre) && (!language || set.language_id === language)
            && set.beatmaps?.some(beatmap => (mode < 0 || beatmap.mode_int === mode) && filters.every(filter => matches(beatmap, filter))));

        const key = SORTS[sort]?.[1];
        if (key)
            sets.sort((a, b) => compare(key(a), key(b)) * (descending ? -1 : 1));

        return { sets, cursor: page.length ? { offset: offset + page.length } : null };
    }

    /** Finds everything about a beatmap set, by its own ID or that of a beatmap in it. */
    async beatmapSet(id, isBeatmap) {
        return await this.#useFirst([[HINAI], [MINO]], async (_, mirror) => {
            if (isBeatmap)
                id = (await this.#json(mirror, `/api/v2/b/${id}`)).beatmapset_id;
            isBeatmap = false;
            return await this.#json(mirror, `/api/v2/s/${id}`);
        });
    }

    /**
     * Downloads a beatmap set.
     * @param {number} request chosen by the caller, to cancel it with.
     * @param {(received: number, total: number) => void} progress
     * @returns {Promise<string>} the path at which the game finds the file.
     */
    async download(request, id, noVideo, progress) {
        const cancellation = new AbortController();
        this.#downloads.set(request, cancellation);

        try {
            const suffix = noVideo ? 'n' : '';
            const file = await this.#useFirst([[HINAI, `/api/v1/hinai/d/${id}${suffix}`], [MINO, `/d/${id}${suffix}`]], async (path, mirror) => {
                const parts = await this.#request(mirror, path, async (response, keepAlive) => {
                    const total = Number(response.headers.get('content-length')) || 0;
                    const parts = [];
                    let received = 0;

                    for (const reader = response.body.getReader(); ;) {
                        const { done, value } = await reader.read();
                        if (done)
                            break;
                        keepAlive();
                        parts.push(value);
                        received += value.length;
                        if (total)
                            progress(received, Math.max(total, received));
                    }

                    if (received < total)
                        throw new Error(`Only ${received} of ${total} bytes were received.`);
                    return parts;
                }, cancellation.signal);

                const file = new Blob(parts);
                if (!isZip(new Uint8Array(await file.slice(0, 2).arrayBuffer())))
                    throw new Error('This is not a beatmap.');
                return file;
            }, cancellation.signal);

            return this.#addFile(file, `${id}.osz`);
        } finally {
            this.#downloads.delete(request);
        }
    }

    /**
     * Downloads a file for the game to read, replacing addresses on osu!'s servers.
     * @returns {Promise<boolean>} whether there is one.
     */
    async load(url) {
        const cached = this.#files.get(url);
        if (cached) {
            this.#remember(url, cached);
            return true;
        }

        const { hostname, pathname } = new URL(url);
        const preview = hostname === 'b.ppy.sh' && /^\/preview\/(\d+)\.mp3$/.exec(pathname)?.[1];
        const sources = preview
            ? [[HINAI, `/v3/osu/music/preview/${preview}`], [MINO, `/preview/audio/${preview}?set=1`]]
            : ['a.ppy.sh', 'assets.ppy.sh'].includes(hostname) ? [[HINAI, `/v3/osu/beatmaps/proxy-image?url=${encodeURIComponent(url)}`]] : [];

        try {
            this.#remember(url, await this.#useFirst(sources, async (path, mirror) => {
                const bytes = await this.#request(mirror, path, response => response.arrayBuffer());
                return new Uint8Array(bytes);
            }));
            return true;
        } catch (error) {
            console.warn(`Could not load ${url}: ${error?.message}`);
            return false;
        }
    }

    #remember(url, data) {
        this.#files.delete(url);
        this.#files.set(url, data);
        if (this.#files.size > CACHED_FILES)
            this.#files.delete(this.#files.keys().next().value);
    }

    /** Tries mirrors one after another until one works, starting with those which did when last used. */
    async #useFirst(sources, action, signal) {
        const now = Date.now(), errors = [];
        const isAvoided = mirror => (this.#avoidUntil.get(mirror) ?? 0) > now;

        for (const [mirror, source] of sources.toSorted((a, b) => isAvoided(a[0]) - isAvoided(b[0]))) {
            try {
                return await action(source, mirror);
            } catch (error) {
                if (signal?.aborted)
                    throw new Error('Cancelled');
                errors.push(`${new URL(mirror).hostname}: ${error.message}`);
            }
        }

        throw new Error(errors.length ? `No beatmap mirror could help. ${errors.join(' ')}` : 'There is no mirror for this.');
    }

    async #json(mirror, path, parameters = {}) {
        const query = new URLSearchParams(Object.entries(parameters).flatMap(([name, value]) => [value].flat().map(v => [name, v]))
            .filter(([, value]) => (value ?? '') !== ''));
        return await this.#request(mirror, query.size ? `${path}?${query}` : path, response => response.json());
    }

    async #request(mirror, path, read, signal) {
        const controller = new AbortController();
        const abort = () => controller.abort();
        signal?.addEventListener('abort', abort);
        if (signal?.aborted)
            abort();

        let timeout;
        const wait = duration => {
            clearTimeout(timeout);
            timeout = setTimeout(() => controller.abort(new Error('It took too long to answer.')), duration);
        };
        let cooldown = COOLDOWN;

        try {
            wait(RESPONSE_TIMEOUT);
            // Anything more than a plain request has browsers ask for permission first.
            const response = await this.#fetch(mirror + path, { signal: controller.signal, credentials: 'omit', referrerPolicy: 'strict-origin-when-cross-origin' });

            if (!response.ok) {
                // Something about this very request, rather than the mirror.
                if (response.status !== 429 && response.status < 500)
                    cooldown = 0;
                cooldown = Math.min(Number(response.headers.get('retry-after')) * 1000 || cooldown, LONGEST_COOLDOWN);
                throw new Error(`It answered with ${response.status}.`);
            }

            wait(STALL_TIMEOUT);
            const result = await read(response, () => wait(STALL_TIMEOUT));
            this.#avoidUntil.delete(mirror);
            return result;
        } catch (error) {
            if (!signal?.aborted && cooldown)
                this.#avoidUntil.set(mirror, Date.now() + cooldown);
            throw error;
        } finally {
            clearTimeout(timeout);
            signal?.removeEventListener('abort', abort);
        }
    }
}

function compare(a, b) {
    return a < b ? -1 : a > b ? 1 : 0;
}

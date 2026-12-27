// Stands in for the mirrors, as tests shouldn't depend on (or bother) the real ones. Answers in the same way.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { archives } from './session.mjs';

const HOSTS = /^https:\/\/(mirror\.hinamizawa\.ai|catboy\.best)\//;

const difficulties = [
    [557810, 'e5d949c3608cad2264ec3fa9350b76fa', 'Platter', 3.56, 2], [557811, '5600c20fa651f491b80d00cc7fa7304c', 'Rain', 4.66, 2],
    [557812, '92bf2f23357a5db3c718a74d58f78ada', 'Salad', 2.64, 2], [557813, 'e883a693629c22034f682667b21fa695', '[7K] Hyper', 3.2, 3],
    [557814, 'cb52bcebcc680909f0c81257e2222540', 'Hard', 3.53, 0], [557815, 'ddc4df432aab8a93656a0e0f78ae8061', 'Normal', 2.22, 0],
    [557816, 'f4140e0c0e0ea5f3959b5c7a026d5fc1', 'Futsuu', 1.95, 1], [557817, '0b74d29136e3580a3722b3fd2c8519ab', 'Muzukashii', 2.87, 1],
    [557818, '7e31b0f267ca42036957bf74c2ca85f2', 'Oni', 5.78, 1], [557819, '2b9d1fa4ed119bfa49eba7c689cd640a', '[7K] Another', 4.73, 3],
    [557820, 'be5d7257b96165dc00b4e5072054cde1', '[7K] Normal', 1.94, 3], [557821, '44b53624b137cd7333ff612b5751a37f', 'Insane', 5.27, 0],
];

/** What mirrors say about a beatmap set. */
export function beatmapSet({ id, title, artist, creator, user_id = 2, status = 'ranked', bpm = 180, plays = 1000, favourites = 10, date = '2015-02-25T00:00:00Z', beatmaps, ...rest }) {
    const cover = name => `https://assets.ppy.sh/beatmaps/${id}/covers/${name}.jpg`;
    const modes = ['osu', 'taiko', 'fruits', 'mania'];
    return {
        id, title, title_unicode: title, artist, artist_unicode: artist, creator, user_id, status, ranked: { ranked: 1, loved: 4 }[status] ?? 0, bpm,
        source: '', tags: '', nsfw: false, video: false, storyboard: false, offset: 0, play_count: plays, favourite_count: favourites,
        preview_url: `//b.ppy.sh/preview/${id}.mp3`, submitted_date: date, last_updated: date, ranked_date: date,
        covers: Object.fromEntries(['cover', 'card', 'list', 'slimcover'].flatMap(name => [[name, cover(name)], [`${name}@2x`, cover(`${name}@2x`)]])),
        availability: { download_disabled: false, more_information: null }, genre: { id: 1, name: 'Unspecified' }, language: { id: 1, name: 'Unspecified' },
        ratings: Array(11).fill(0),
        beatmaps: beatmaps.map(([beatmapId, checksum, version, stars, mode, length = 207]) => ({
            id: beatmapId, beatmapset_id: id, checksum, version, difficulty_rating: stars, mode: modes[mode], mode_int: mode, status, bpm,
            total_length: length, hit_length: length, user_id, cs: 4, ar: 8, accuracy: 7, drain: 5, count_circles: 200, count_sliders: 100, count_spinners: 1,
            max_combo: 700, playcount: plays, passcount: Math.round(plays / 3), last_updated: date, deleted_at: null,
        })),
        ...rest,
    };
}

export const renatus = beatmapSet({
    id: 241526, title: 'Renatus', artist: 'Soleily', creator: 'Multiple Creators', user_id: 3, bpm: 182, plays: 30171851, favourites: 8315, beatmaps: difficulties,
});

/**
 * Answers requests made to mirrors.
 * @param {object} options
 * @param {object[]} options.sets what can be found, in order.
 * @param {(kind: 'archive'|'preview'|'image', id: string) => Promise<Buffer>|Buffer|undefined} options.file finds the contents of a file.
 * @returns {Promise<{ requests: string[], down: boolean }>} the addresses requested so far, and whether to answer none from now on.
 */
export async function answerAsMirrors(context, { sets = [renatus], file = defaultFile } = {}) {
    const mirror = { requests: [], down: false };

    await context.route(HOSTS, async route => {
        const { pathname, searchParams, href } = new URL(route.request().url());
        mirror.requests.push(href);
        if (mirror.down)
            return route.abort();

        const send = (body, contentType) => route.fulfill({ body, contentType, headers: { 'access-control-allow-origin': '*', 'access-control-expose-headers': '*' } });
        const json = value => send(JSON.stringify(value), 'application/json');

        if (pathname === '/api/v2/search') {
            const words = searchParams.get('q')?.toLowerCase().split(' ') ?? [], status = searchParams.get('status') ?? searchParams.get('s');
            const statuses = { 4: 'loved', 3: 'qualified', 2: 'approved', 1: 'ranked', 0: 'pending', '-2': 'graveyard' };
            const offset = Number(searchParams.get('offset') ?? 0), amount = Number(searchParams.get('amount') ?? searchParams.get('limit') ?? 50);
            const found = sets.filter(s => words.every(w => `${s.artist} ${s.title} ${s.creator}`.toLowerCase().includes(w))
                && (!status || status.split(',').some(x => (statuses[x] ?? x) === s.status)));
            return json(found.slice(offset, offset + amount));
        }

        const id = /(\d+)n?$/.exec(pathname)?.[1];
        const set = pathname.startsWith('/api/v2/s/') ? sets.find(s => s.id === Number(id))
            : pathname.startsWith('/api/v2/b/') ? sets.find(s => s.beatmaps.some(b => b.id === Number(id))) : undefined;
        if (set)
            return json(set);

        const [kind, name, type] = /\/d\/\d/.test(pathname) ? ['archive', id, 'application/x-osu-beatmap-archive']
            : pathname.includes('preview') ? ['preview', id, 'audio/mpeg']
                : pathname.includes('proxy-image') ? ['image', searchParams.get('url'), 'image/png'] : [];
        const contents = kind && await file(kind, name);
        return contents ? send(contents, type) : route.fulfill({ status: 503, headers: { 'access-control-allow-origin': '*' } });
    });

    return mirror;
}

function defaultFile(kind, id) {
    if (kind === 'archive' && id === '241526')
        return readFileSync(join(archives, '241526 Soleily - Renatus.osz'));
}

import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Mirrors, parseQuery } from '../../src/OsuEditorWeb/wwwroot/js/mirrors.js';

const HINAI = 'mirror.hinamizawa.ai', MINO = 'catboy.best';
const ZIP = new Uint8Array([0x50, 0x4B, 3, 4, 5, 6, 7, 8]);

const set = (id, properties = {}) => ({ id, title: `${id}`, status: 'ranked', user_id: 7, beatmaps: [{ id: id * 10, mode_int: 0, difficulty_rating: 5 }], ...properties });
const json = (value, options) => new Response(JSON.stringify(value), options);

/** Mirrors where requests are answered by a function for each host, with those not given being down. */
function create(hosts) {
    const requests = [], files = [];
    const fetch = async (address, { signal }) => {
        const url = new URL(address);
        requests.push(url);
        const response = await hosts[url.hostname]?.(url, signal);
        if (!response)
            throw new TypeError('Failed to fetch');
        return response;
    };
    const mirrors = new Mirrors((blob, name) => (files.push({ blob, name }), `/imported/${name}`), fetch);
    return { mirrors, requests, files };
}

const options = { query: '', statuses: [], mode: -1, genre: 0, language: 0, sort: 'ranked', descending: true, explicit: false, cursor: null };
const ids = result => result.beatmapsets.map(s => s.id);

test('takes filters out of what is typed', () => {
    assert.deepEqual(parseQuery('camellia'), { text: 'camellia', filters: [] });
    assert.deepEqual(parseQuery('camellia stars>=6 AR=9.5 length<1m30s'), {
        text: 'camellia',
        filters: [{ name: 'stars', operator: '>=', value: 6 }, { name: 'ar', operator: '=', value: 9.5 }, { name: 'length', operator: '<', value: 90 }],
    });
    // As linked to by the title and artist of a beatmap.
    assert.equal(parseQuery('title=""Freedom Dive""').text, 'Freedom Dive');
    assert.equal(parseQuery('creator=Sotarks harumachi').text, 'Sotarks harumachi');
    assert.deepEqual(parseQuery('Re:Zero stars>many bpm='), { text: 'Re:Zero stars>many bpm=', filters: [] });
    assert.deepEqual(['90', '90s', '2m', '1:30', '1:02:03'].map(l => parseQuery(`length>${l}`).filters[0].value), [90, 90, 120, 90, 3723]);
});

test('sorts using hinai, going through several statuses at once', async () => {
    const lists = {
        1: Array.from({ length: 80 }, (_, i) => set(1000 + i, { ranked_date: new Date(2e12 - i * 2e9).toISOString() })),
        4: Array.from({ length: 10 }, (_, i) => set(4000 + i, { status: 'loved', ranked_date: new Date(2e12 - 1e9 - i * 2e9).toISOString() })),
    };
    const { mirrors, requests } = create({
        [HINAI]: ({ searchParams: p }) => json(lists[p.get('status')].slice(+p.get('offset'), +p.get('offset') + +p.get('amount'))),
    });

    const found = [];
    let cursor = null;
    do {
        const page = await mirrors.search({ ...options, statuses: ['ranked', 'loved'], cursor });
        found.push(...ids(page));
        cursor = JSON.parse(JSON.stringify(page.cursor));
    } while (cursor);

    assert.deepEqual(found.slice(0, 5), [1000, 4000, 1001, 4001, 1002]);
    assert.equal(found.length, 90);
    assert.equal(new Set(found).size, 90);
    assert.equal(requests[0].searchParams.get('sort'), 'ranked:desc');
    assert.equal(requests[0].searchParams.get('explicit'), 'hide');
});

test('searches for text using Mino, unless there is something it cannot do', async () => {
    const { mirrors, requests } = create({ [HINAI]: () => json([set(1)]), [MINO]: () => json([set(2), set(3, { nsfw: true })]) });
    const search = { ...options, query: 'xi', sort: 'relevance', statuses: ['ranked', 'loved'] };

    assert.deepEqual(ids(await mirrors.search(search)), [2]);
    assert.deepEqual(requests.at(-1).searchParams.getAll('status'), ['1', '4']);
    assert.deepEqual(ids(await mirrors.search({ ...search, explicit: true })), [2, 3]);

    assert.deepEqual(ids(await mirrors.search({ ...search, statuses: [], genre: 10 })), [1]);
    assert.deepEqual(ids(await mirrors.search({ ...search, statuses: [], query: 'xi stars>4 bpm>=200' })), [1]);
    assert.equal(requests.at(-1).searchParams.get('q'), 'xi [stars > 4 AND bpm >= 200]');
});

test('makes up for what Mino cannot do when hinai is down', async () => {
    const sets = [set(1, { play_count: 5, genre_id: 10 }), set(2, { play_count: 9, genre_id: 10 }), set(3, { genre_id: 3 }), set(4, { genre_id: 10, beatmaps: [{ mode_int: 0, difficulty_rating: 2 }] })];
    const { mirrors, requests } = create({ [HINAI]: () => json({}, { status: 503 }), [MINO]: ({ searchParams: p }) => json(p.get('offset') === '0' ? sets : []) });
    const search = { ...options, query: 'stars>4', sort: 'plays', genre: 10 };

    const page = await mirrors.search(search);
    assert.deepEqual(ids(page), [2, 1]);
    assert.deepEqual(await mirrors.search({ ...search, cursor: page.cursor }), { beatmapsets: [], cursor: null });

    // Once is enough to know that hinai is down.
    assert.equal(requests.filter(r => r.hostname === HINAI).length, 1);
});

test('goes through pages without anything that matches, but only claims that there is nothing after the last one', async () => {
    const easy = Array.from({ length: 50 }, (_, i) => set(i + 1, { beatmaps: [{ mode_int: 0, difficulty_rating: 2 }] }));
    const search = { ...options, query: 'stars>9' };
    const mino = pages => create({ [MINO]: ({ searchParams: p }) => json(pages(+p.get('offset') / 50)) }).mirrors;

    const hard = set(999, { beatmaps: [{ mode_int: 0, difficulty_rating: 9.5 }] });
    assert.deepEqual(ids(await mino(page => page < 8 ? easy : [hard]).search(search)), [999]);
    assert.deepEqual(await mino(page => page < 8 ? easy : []).search(search), { beatmapsets: [], cursor: null });
    await assert.rejects(mino(() => easy).search(search), /Nothing matched/);
});

test('keeps what is needed to show a result', async () => {
    const { mirrors } = create({ [HINAI]: () => json([set(1, { user: {}, creator: 'someone', description: 'long' })]) });
    const [result] = (await mirrors.search(options)).beatmapsets;
    assert.equal(result.creator, 'someone');
    assert.equal(result.beatmaps[0].user_id, 7);
    assert.ok(!('user' in result) && !('description' in result));
});

test('says so when no mirror answers', async () => {
    await assert.rejects(create({}).mirrors.search(options), /No beatmap mirror could help/);
});

test('finds the set of a beatmap', async () => {
    const { mirrors } = create({ [HINAI]: ({ pathname }) => json(pathname === '/api/v2/b/10' ? { beatmapset_id: 1 } : pathname === '/api/v2/s/1' ? set(1) : null) });
    assert.equal((await mirrors.beatmapSet(10, true)).id, 1);
    assert.equal((await mirrors.beatmapSet(1, false)).id, 1);
});

test('downloads a beatmap', async () => {
    const { mirrors, files, requests } = create({ [HINAI]: () => new Response(ZIP, { headers: { 'content-length': ZIP.length } }) });
    const progress = [];
    assert.equal(await mirrors.download(1, 5, true, (...values) => progress.push(values)), '/imported/5.osz');
    assert.equal(requests[0].pathname, '/api/v1/hinai/d/5n');
    assert.deepEqual(progress.at(-1), [8, 8]);
    assert.deepEqual(new Uint8Array(await files[0].blob.arrayBuffer()), ZIP);
});

test('downloads from the other mirror if one does not have it, breaks off or returns something else', async () => {
    for (const broken of [
        () => json({}, { status: 503 }),
        () => new Response(ZIP, { headers: { 'content-length': 100 } }),
        () => new Response('<html>'),
        () => new Response(new ReadableStream({ start: c => { c.enqueue(ZIP); c.error(new Error('gone')); } })),
    ]) {
        const { mirrors, files, requests } = create({ [HINAI]: broken, [MINO]: () => new Response(ZIP) });
        await mirrors.download(1, 5, false, () => {});
        assert.deepEqual(requests.map(r => r.hostname), [HINAI, MINO]);
        assert.equal(files.length, 1);
    }
});

test('downloads what arrives in tiny parts and without a known size', async () => {
    const { mirrors, files } = create({ [HINAI]: () => new Response(new ReadableStream({ start: c => { ZIP.forEach(byte => c.enqueue(Uint8Array.of(byte))); c.close(); } })) });
    const progress = [];
    await mirrors.download(1, 5, false, (...values) => progress.push(values));
    assert.deepEqual(new Uint8Array(await files[0].blob.arrayBuffer()), ZIP);
    assert.deepEqual(progress, []);
});

test('cancels a download without trying the other mirror', async () => {
    const { mirrors, files, requests } = create({
        [HINAI]: (_, signal) => new Response(new ReadableStream({ start: c => signal.addEventListener('abort', () => c.error(new Error('aborted'))) })),
    });
    const download = mirrors.download(1, 5, false, () => {});
    await new Promise(resolve => setTimeout(resolve, 10));
    mirrors.imports.cancel(1);
    await assert.rejects(download, /Cancelled/);
    assert.equal(requests.length, 1);
    assert.equal(files.length, 0);
});

test('loads covers and previews from mirrors, and nothing from anywhere else', async () => {
    const { mirrors, requests } = create({ [HINAI]: ({ pathname }) => pathname.includes('preview') ? null : new Response(ZIP), [MINO]: () => new Response(ZIP) });
    const cover = 'https://assets.ppy.sh/beatmaps/1/covers/card.jpg?2', preview = 'https://b.ppy.sh/preview/1.mp3';

    assert.ok(await mirrors.load(cover));
    assert.equal(requests.at(-1).searchParams.get('url'), cover);
    const destination = { set: bytes => assert.deepEqual(bytes, ZIP) };
    assert.equal(mirrors.imports.size(cover), 8);
    mirrors.imports.read(cover, destination);

    assert.ok(await mirrors.load(preview));
    assert.equal(requests.at(-1).pathname, '/preview/audio/1');

    const before = requests.length;
    assert.ok(await mirrors.load(cover));
    assert.ok(!await mirrors.load('https://example.com/image.png'));
    assert.equal(mirrors.imports.size('https://example.com/image.png'), -1);
    assert.equal(requests.length, before);
});

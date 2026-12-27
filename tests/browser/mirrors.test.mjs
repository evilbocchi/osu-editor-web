// Finds a beatmap online, downloads it and opens it in the editor. Each test continues where the previous one left off.
import assert from 'node:assert/strict';
import { after, before, test } from 'node:test';
import { answerAsMirrors, beatmapSet, renatus } from './mirror.mjs';
import { Session } from './session.mjs';

const other = beatmapSet({ id: 1, title: 'DISCO PRINCE', artist: 'Kenji Ninuma', creator: 'peppy', beatmaps: [[75, 'a5b99395a42bd55bc5eb1d2411cbdf8b', 'Normal', 2.55, 0]] });
let game, mirror, failed = false;

const step = (name, action) => test(name, { timeout: 180000 }, async context => {
    if (failed)
        return context.skip('an earlier step failed');
    try {
        await action();
        assert.deepEqual(await game.loggedErrors(), []);
        assert.deepEqual(game.errors, []);
    } catch (error) {
        failed = true;
        await game?.screenshot('failed-mirrors').catch(() => {});
        throw error;
    }
});

const until = async condition => {
    for (let i = 0; i < 300 && !await condition(); i++)
        await game.page.waitForTimeout(100);
    assert.ok(await condition());
};

before(async () => {
    game = await Session.create();
    mirror = await answerAsMirrors(game.context, { sets: [other, renatus] });
    await game.open();
}, { timeout: 180000 });

after(() => game?.close());

step('shows the latest beatmaps', async () => {
    assert.deepEqual(mirror.requests, []);
    await game.press('Control+b');
    await until(() => game.has('DISCO PRINCE'));
    assert.ok(await game.has('Renatus'));
});

step('searches for a beatmap', async () => {
    await game.page.keyboard.type('soleily', { delay: 50 });
    await until(async () => await game.has('Renatus') && !await game.has('DISCO PRINCE'));
});

step('shows a beatmap set', async () => {
    await game.click('Renatus');
    await until(() => game.has('Download'));
    assert.ok(await game.has('30,171,851'));
});

step('downloads and imports it', async () => {
    await game.click('Download');
    await game.waitFor(s => s.beatmapSets === 1);
    assert.equal(mirror.requests.filter(url => url.includes('/d/241526')).length, 1);
    await until(async () => !await game.has('Download'));
});

step('says so when no mirror answers', async () => {
    mirror.down = true;
    await game.press('Escape');
    await game.click('Loved');
    await until(() => game.has('None of the beatmap mirrors could be reached. Try again in a moment!'));
});

step('opens it in the editor', async () => {
    await game.press('Control+b');
    await game.waitFor(s => s.title === 'Renatus');
    await game.click('Hard');
    await game.waitFor(s => s.difficulty === 'Hard' && s.ruleset === 'osu');
    await game.press('Enter');
    await game.waitFor(s => s.screen === 'WebEditor' && s.objects > 0);
});

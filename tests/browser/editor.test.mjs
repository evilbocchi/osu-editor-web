// Goes through what a mapper would do, in order. Each test continues where the previous one left off.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { after, before, test } from 'node:test';
import { Session, archives, root } from './session.mjs';

const song = join(archives, '241526 Soleily - Renatus.osz');
let game, failed = false;

const step = (name, action) => test(name, { timeout: 180000 }, async context => {
    if (failed)
        return context.skip('an earlier step failed');
    try {
        await action();
        assert.deepEqual(await game.loggedErrors(), []);
        assert.deepEqual(game.errors, []);
    } catch (error) {
        failed = true;
        await game?.screenshot('failed').catch(() => {});
        throw error;
    }
});

const section = (osu, name) => osu.split(/\r?\n(?=\[)/).find(s => s.startsWith(`[${name}]`))?.split(/\r?\n/).slice(1).filter(Boolean) ?? [];
const field = (osu, name) => new RegExp(`^${name}: ?(.*)$`, 'm').exec(osu)?.[1].trim();
const inArchive = (path, name) => execFileSync('unzip', ['-p', path, name.replaceAll('[', '[[]')], { maxBuffer: 1 << 28 });
const archiveNames = path => execFileSync('unzip', ['-Z1', path], { encoding: 'utf8' }).trim().split('\n');

before(async () => {
    game = await Session.create();
    await game.open();
}, { timeout: 180000 });

after(() => game?.close());

step('starts in song select, with nothing in it', async () => {
    assert.equal((await game.state()).beatmapSets, 0);
    assert.ok(await game.has('Import'));
});

step('imports a beatmap', async () => {
    await game.chooseFile(() => game.click('Import'), song);
    await game.waitFor(s => s.beatmapSets === 1 && s.title === 'Renatus');
});

step('plays music in song select', async () => {
    assert.ok(await game.loudness(1500) > 0.01);
});

step('opens a beatmap in the editor', async () => {
    await game.click('Normal');
    await game.waitFor(s => s.difficulty === 'Normal' && s.ruleset === 'osu');
    await game.press('Enter');
    const state = await game.waitFor(s => s.screen === 'WebEditor' && s.objects > 0);
    assert.equal(state.objects, 278);
    assert.equal(Math.round(state.length / 1000), 238);
});

step('plays the song in time', async () => {
    assert.ok(await game.loudness(800) < 0.001);
    await game.press('Space');
    const first = await game.waitFor(s => s.running && s.time > 2000);
    assert.ok(await game.loudness(2000) > 0.01);
    const second = await game.state();
    // Both are as of the last frame, which can be long ago without a graphics card.
    const drift = second.time - first.time - (second.frameTime - first.frameTime);
    assert.ok(Math.abs(drift) < 250, `time is off by ${drift} ms`);
    await game.press('Space');
    const stopped = await game.waitFor(s => !s.running);
    await game.page.waitForTimeout(300);
    assert.equal((await game.state()).time, stopped.time);
});

step('places a hit circle, and undoes and redoes it', async () => {
    await game.press('z');
    await game.waitFor(s => Math.round(s.time) === 956); // where the first object is
    await game.press('ArrowRight');
    await game.press('ArrowRight');
    await game.waitFor(s => Math.round(s.time) === 1121);
    await game.press('2');
    await game.clickAt(900, 250);
    await game.waitFor(s => s.objects === 279 && s.unsaved);
    await game.press('Control+z');
    await game.waitFor(s => s.objects === 278);
    await game.press('Control+Shift+z');
    await game.waitFor(s => s.objects === 279);
});

step('saves', async () => {
    const before = (await game.beatmapFiles()).length;
    await game.press('Control+s');
    await game.waitFor(s => !s.unsaved);
    const files = await game.beatmapFiles();
    assert.ok(files.length >= before);
    assert.ok(files.some(osu => field(osu, 'Version') === 'Normal' && section(osu, 'HitObjects').length === 279));
});

step('asks before leaving with unsaved changes', async () => {
    await game.press('ArrowRight');
    await game.press('ArrowRight');
    await game.clickAt(700, 200);
    await game.waitFor(s => s.unsaved);
    await game.page.waitForTimeout(1500);
    const [dialog] = await Promise.all([game.page.waitForEvent('dialog', { timeout: 10000 }), game.page.close({ runBeforeUnload: true })]);
    assert.equal(dialog.type(), 'beforeunload');
    await dialog.dismiss();
    await game.press('Control+z');
    await game.waitFor(s => s.objects === 279);
    await game.press('Control+s');
    await game.waitFor(s => !s.unsaved);
});

step('tests a beatmap by playing it', async () => {
    await game.press('F5');
    await game.waitFor(s => s.screen === 'EditorPlayer' && s.running && s.time > 1500);
    await game.press('F1');
    await game.page.waitForTimeout(500);
    if ((await game.state()).screen === 'EditorPlayer') {
        await game.press('Escape');
        await game.click('Quit');
    }
    await game.waitFor(s => s.screen === 'WebEditor' && s.objects === 279);
});

for (const [key, tab] of [['F4', 'SongSetup'], ['F2', 'Design'], ['F3', 'Timing'], ['F1', 'Compose']]) {
    step(`shows the ${tab} tab`, async () => {
        await game.press(key);
        await game.waitFor(s => s.tab === tab);
        await game.page.waitForTimeout(500);
    });
}

step('checks for issues', async () => {
    await game.click('Verify');
    await game.waitFor(s => s.tab === 'Verify');
    await game.page.waitForTimeout(1000);
});

step('exports what was saved', async () => {
    await game.click('File');
    await game.click('Export');
    const { name, path } = await game.download(() => game.click('For compatibility (.osz)'));
    assert.match(name, /Renatus.*\.osz$/);

    const names = archiveNames(path);
    assert.ok(names.some(n => n.endsWith('.mp3')));
    const beatmaps = names.filter(n => n.endsWith('.osu')).map(n => inArchive(path, n).toString());
    const edited = beatmaps.find(osu => field(osu, 'Version') === 'Normal' && field(osu, 'Mode') === '0');
    assert.equal(section(edited, 'HitObjects').length, 279);
});

step('still has everything after reloading the page', async () => {
    await game.open();
    const { beatmapSets } = await game.state();
    assert.equal(beatmapSets, 1);
    await game.click('Normal');
    await game.waitFor(s => s.difficulty === 'Normal' && s.ruleset === 'osu');
    await game.press('Enter');
    await game.waitFor(s => s.screen === 'WebEditor' && s.objects === 279);
});

step('returns to song select', async () => {
    await game.press('Escape');
    await game.waitFor(s => s.screen === 'EditorSongSelect');
});

step('imports a skin by dropping it', async () => {
    await game.drop('modified-default-20220723.osk', readFileSync(join(archives, 'modified-default-20220723.osk')));
    await game.page.waitForTimeout(3000);
});

step('makes a beatmap from scratch', async () => {
    await game.click('New');
    await game.waitFor(s => s.screen === 'WebEditor' && s.tab === 'SongSetup');
    await game.page.mouse.move(400, 400);
    await game.page.mouse.wheel(0, 1500);
    await game.chooseFile(() => game.click('Click to select a track'), join(archives, '../Samples/test-sample.mp3'));
    await game.waitFor(s => Math.round(s.length / 100) === 29);
    assert.ok((await game.beatmapFiles()).some(osu => field(osu, 'AudioFilename') === 'audio.mp3' && section(osu, 'HitObjects').length === 0));
});

step('plays a background video', async () => {
    await game.chooseFile(() => game.click('Click to select a video'), join(root, 'upstream/osu-framework/osu.Framework.Tests/Resources/Videos/h264.mp4'));
    const first = await game.waitFor(s => s.videoFrames > 10);
    await game.page.waitForTimeout(1500);
    assert.ok((await game.state()).videoFrames > first.videoFrames + 10);
});

step('has not contacted any server but its own', () => {
    assert.deepEqual([...game.requests].filter(origin => origin !== game.origin && !origin.startsWith('blob:') && origin !== 'null'), []);
});

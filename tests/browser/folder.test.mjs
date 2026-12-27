// Syncs a beatmap with a folder on the disk. Each test continues where the previous one left off.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, before, test } from 'node:test';
import { Session, archives } from './session.mjs';

const song = join(archives, '241526 Soleily - Renatus.osz');
const temporary = mkdtempSync(join(tmpdir(), 'folder-'));
const folder = join(temporary, 'Renatus'), backups = join(folder, 'osu-editor-web backups');
const normal = 'Soleily - Renatus (Gamu) [Normal].osu', hard = 'Soleily - Renatus (Gamu) [Hard].osu';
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
        await game?.screenshot('failed-folder').catch(() => {});
        throw error;
    }
});

const until = async condition => {
    for (let i = 0; i < 600 && !await condition(); i++)
        await game.page.waitForTimeout(100);
    assert.ok(await condition());
};

const read = name => readFileSync(join(folder, name), 'utf8');
const objects = osu => osu.split('[HitObjects]')[1]?.trim().split(/\r?\n/).length;
const editing = count => game.waitFor(s => s.screen === 'WebEditor' && s.objects === count && !s.unsaved);
const listBackups = () => existsSync(backups) ? readdirSync(backups).sort().map(name => readFileSync(join(backups, name), 'utf8')) : [];

/** Adds a circle to the end of the difficulty, as somebody would using another program. */
const addOutside = (name, time) => appendFileSync(join(folder, name), `256,192,${time},1,0,0:0:0:0:\r\n`);

/** Adds a circle in the editor, a number of ticks after the first object. */
const place = async ticks => {
    // After loading changes, the editor takes a moment to go back to where it was.
    await game.page.waitForTimeout(2000);
    await game.press('z');
    await game.waitFor(s => Math.round(s.time) === 956);
    for (let i = 0; i < ticks; i++)
        await game.press('ArrowRight');
    await game.waitFor(s => Math.abs(s.time - 956 - ticks * 82.4) < 2);
    await game.press('2');
    await game.clickAt(900, 250);
    await game.waitFor(s => s.unsaved);
};

before(async () => {
    mkdirSync(folder);
    // Writing to folders is otherwise not allowed where there is nobody to ask.
    game = await Session.create({ args: ['--enable-experimental-web-platform-features'] });
    await game.open();
}, { timeout: 180000 });

after(async () => {
    await game?.close();
    rmSync(temporary, { recursive: true, force: true });
});

step('writes a beatmap to a folder', async () => {
    await game.chooseFile(() => game.click('Import'), song);
    await game.waitFor(s => s.beatmapSets === 1 && s.title === 'Renatus');
    await game.click('Normal');
    await game.waitFor(s => s.difficulty === 'Normal' && s.ruleset === 'osu');
    await game.press('Enter');
    await editing(278);

    writeFileSync(join(folder, 'notes.txt'), 'mine');
    await game.provideFolder(folder);
    await game.click('File');
    await game.click('Sync with folder...');

    const names = execFileSync('unzip', ['-Z1', song], { encoding: 'utf8' }).trim().split('\n');
    await until(() => names.every(name => existsSync(join(folder, name)) && statSync(join(folder, name)).size > 0));
    for (const name of names)
        assert.ok(readFileSync(join(folder, name)).equals(execFileSync('unzip', ['-p', song, name.replaceAll('[', '[[]')], { maxBuffer: 1 << 28 })), name);
    assert.equal(read('notes.txt'), 'mine');
});

step('writes to it when saving', async () => {
    await place(2);
    assert.equal(objects(read(normal)), 278);
    const unchanged = statSync(join(folder, hard)).mtimeMs;
    await game.press('Control+s');
    await until(() => objects(read(normal)) === 279);
    await editing(279);
    assert.equal(statSync(join(folder, hard)).mtimeMs, unchanged);
    assert.deepEqual(listBackups(), []);
});

step('shows changes made to the file', async () => {
    const { time } = await game.state();
    addOutside(normal, 230000);
    await editing(280);
    assert.equal(Math.round((await game.state()).time), Math.round(time));
    await game.page.waitForTimeout(3000);
    assert.equal(objects(read(normal)), 280);
});

step('waits for a file to be complete', async () => {
    const osu = read(normal);
    for (let i = 1; i <= 4; i++) {
        writeFileSync(join(folder, normal), osu.slice(0, osu.length * i / 5));
        await game.page.waitForTimeout(300);
    }
    writeFileSync(join(folder, normal), `${osu}256,192,231000,1,0,0:0:0:0:\r\n`);
    await editing(281);
});

step('asks if both have changed, keeping what is in the editor', async () => {
    await place(3);
    addOutside(normal, 232000);
    const theirs = read(normal);
    await game.click("Keep what's here");
    await until(() => read(normal) !== theirs);
    await editing(282);
    assert.equal(objects(read(normal)), 282);
    assert.ok(!read(normal).includes('232000'));
    assert.deepEqual(listBackups(), [theirs]);
});

step('asks if both have changed, loading what is in the folder', async () => {
    await place(4);
    addOutside(normal, 233000);
    addOutside(normal, 234000);
    const theirs = read(normal);
    await game.click("Load what's in the folder");
    await editing(284);
    assert.equal(read(normal), theirs);
    const mine = listBackups().at(-1);
    assert.equal(objects(mine), 283);
    assert.ok(!mine.includes('234000'));
});

step('leaves it for later if told to', async () => {
    await place(5);
    addOutside(normal, 235000);
    const theirs = read(normal);
    await game.click('Decide when I save next');
    await game.page.waitForTimeout(3000);
    assert.equal(read(normal), theirs);
    assert.ok((await game.state()).unsaved);
    await game.press('Control+s');
    await game.click("Keep what's here");
    await until(() => objects(read(normal)) === 285 && !read(normal).includes('235000'));
    await editing(285);
});

step('follows files being renamed, removed and added', async () => {
    renameSync(join(folder, hard), join(folder, 'renamed.osu'));
    writeFileSync(join(folder, 'renamed.osu'), read('renamed.osu').replace('Version:Hard', 'Version:Harder'));
    const files = readdirSync(folder).filter(n => n.endsWith('.osu'));
    const removed = files.find(n => n.includes('Muzukashii'));
    rmSync(join(folder, removed));
    writeFileSync(join(folder, 'normal-hitclap9.wav'), readFileSync(join(folder, readdirSync(folder).find(n => n.endsWith('.jpg')))).subarray(0, 100));

    // Shown by the editor's list of difficulties.
    await until(async () => {
        const osu = await game.beatmapFiles();
        return osu.some(text => text.includes('Version:Harder'));
    });
    await editing(285);
    await game.click('File');
    await game.click('Change difficulty');
    await until(() => game.has('Harder'));
    assert.ok(!await game.has('Hard'));
    assert.ok(await game.has('Futsuu') && !await game.has('Muzukashii'));
    await game.press('Escape');
    await game.press('Escape');
    assert.ok(!existsSync(join(folder, removed)));
});

step('keeps what it has if the folder disappears, or has something unusable in it', async () => {
    renameSync(folder, `${folder} moved`);
    await game.page.waitForTimeout(4000);
    assert.equal((await game.state()).objects, 285);
    renameSync(`${folder} moved`, folder);

    const osu = read(normal);
    for (const unusable of ['not a beatmap', '', osu.slice(0, osu.indexOf('[HitObjects]'))]) {
        writeFileSync(join(folder, normal), unusable);
        await game.page.waitForTimeout(3000);
        await editing(285);
        assert.equal(read(normal), unusable);
    }
    writeFileSync(join(folder, normal), osu);
    addOutside(normal, 236000);
    await editing(286);
});

step('goes on after reloading the page, with what has changed since', async () => {
    await game.page.close();
    addOutside(normal, 237000);
    await game.open();
    // Browsers usually want to be asked for each visit, but there's no way to answer them here.
    await game.evaluateInWorker(() => FileSystemHandle.prototype.queryPermission = async () => 'prompt');
    await game.click('Normal');
    await game.waitFor(s => s.difficulty === 'Normal' && s.ruleset === 'osu');
    await game.press('Enter');
    await editing(286);
    await game.page.waitForTimeout(3000);
    await editing(286);
    await game.evaluateInWorker(() => FileSystemHandle.prototype.queryPermission = async () => 'granted');
    await game.click('File');
    await game.click('Continue syncing with "Renatus"');
    await editing(287);
    await place(1);
    await game.press('Control+s');
    await until(() => objects(read(normal)) === 288);
});

step('stops when told to, and goes on once the folder is chosen again', async () => {
    await game.click('File');
    await game.click('Stop syncing with "Renatus"');
    await game.page.waitForTimeout(1000);
    addOutside(normal, 238000);
    await game.page.waitForTimeout(3000);
    assert.equal((await game.state()).objects, 288);

    await game.provideFolder(folder);
    await game.click('File');
    await game.click('Sync with folder...');
    await editing(289);
});

step('refuses the folder of another beatmap', async () => {
    const other = join(temporary, 'other');
    mkdirSync(other);
    writeFileSync(join(other, 'other.osu'), 'osu file format v14\n');
    await game.click('File');
    await game.click('Stop syncing with "Renatus"');
    await game.page.waitForTimeout(1000);

    await game.provideFolder(other);
    await game.click('File');
    await game.click('Sync with folder...');
    await game.page.waitForTimeout(3000);
    assert.deepEqual(readdirSync(other), ['other.osu']);
    assert.equal(read('notes.txt'), 'mine');
});

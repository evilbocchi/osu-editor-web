#!/usr/bin/env node
// Records which methods run while mapping, so that `npm run build` can compile the generic ones it wouldn't find by itself (see
// src/OsuEditorWeb/OsuEditorWeb.csproj). Needs `node scripts/build.mjs --profile-aot` first. Worth repeating (followed by another build)
// after moving to a new version of osu!, but nothing breaks without: what's missing is interpreted, which is only slower.
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { Session, archives, root } from '../tests/browser/session.mjs';

const session = await Session.create();
session.context.on('console', message => /aot-profiler|AOT profiler|Cannot find method|should have signature/.test(message.text()) && console.log(message.text()));
const worker = () => session.page.workers()[0];

const play = async (milliseconds) => {
    await session.press('Space');
    await session.page.waitForTimeout(milliseconds);
    await session.press('Space');
};

try {
    await session.open();
    await session.chooseFile(() => session.click('Import'), join(archives, '241526 Soleily - Renatus.osz'));
    await session.waitFor(s => s.beatmapSets === 1);
    await session.page.waitForTimeout(3000);

    await session.click('Normal');
    await session.waitFor(s => s.difficulty === 'Normal');
    await session.press('Enter');
    await session.waitFor(s => s.screen === 'WebEditor' && s.objects > 0);
    await play(8000);

    // Placing objects of each kind.
    for (const key of ['2', '3', '4']) {
        await session.press(key);
        await session.clickAt(600, 300);
        await session.clickAt(800, 400);
        await session.press('Escape');
    }
    await session.press('Control+a');
    await session.page.mouse.move(640, 360);
    await session.page.waitForTimeout(1000);
    await session.press('Control+z');

    for (const key of ['F4', 'F2', 'F3', 'F1']) {
        await session.press(key);
        await session.page.waitForTimeout(1500);
        await play(3000);
    }
    await session.click('Verify');
    await session.page.waitForTimeout(1500);
    await session.press('F1');

    // Test play asks to save first otherwise.
    await session.press('Control+s');
    await session.waitFor(s => !s.unsaved);
    await session.press('F5');
    await session.waitFor(s => s.screen === 'EditorPlayer' && s.running);
    await session.page.waitForTimeout(15000);
    await session.press('Escape');
    await session.click('Quit');
    await session.waitFor(s => s.screen === 'WebEditor');

    // The first presses may only clear a selection.
    for (let i = 0; i < 5 && (await session.state()).screen !== 'EditorSongSelect'; i++) {
        await session.press('Escape');
        await session.page.waitForTimeout(1000);
    }
    await session.waitFor(s => s.screen === 'EditorSongSelect');
    await session.page.waitForTimeout(2000);

    await session.click('New');
    await session.waitFor(s => s.screen === 'WebEditor' && s.tab === 'SongSetup');
    await session.page.mouse.move(400, 400);
    await session.page.mouse.wheel(0, 1500);
    await session.chooseFile(() => session.click('Click to select a track'), join(archives, '../Samples/test-sample.mp3'));
    await session.chooseFile(() => session.click('Click to select a video'), join(root, 'upstream/osu-framework/osu.Framework.Tests/Resources/Videos/h264.mp4'));
    await session.page.waitForTimeout(3000);

    await worker().evaluate(() => self.program.StopAotProfile());
    const length = await worker().evaluate(() => (self.profileData = self.program.TakeAotProfile()).length);

    if (!length)
        throw new Error('Nothing was recorded. Build with `node scripts/build.mjs --profile-aot` first.');

    const chunks = [];
    for (let offset = 0; offset < length; offset += 1 << 20) {
        chunks.push(Buffer.from(await worker().evaluate(offset => {
            let text = '';
            for (const byte of self.profileData.subarray(offset, offset + (1 << 20)))
                text += String.fromCharCode(byte);
            return btoa(text);
        }, offset), 'base64'));
    }
    const data = Buffer.concat(chunks);

    writeFileSync(join(root, 'tools/aot.profile'), data);
    console.log(`Recorded ${data.length} bytes.`);
} finally {
    await session.close();
}

process.exit(0);

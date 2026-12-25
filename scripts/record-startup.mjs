#!/usr/bin/env node
// Finds out which resources are needed to get to the editor, so that tools/Packager can put them first. Everything else is downloaded
// later. Worth repeating (followed by another build) after moving to a new version of osu!, but nothing breaks without.
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { Session } from '../tests/browser/session.mjs';

const session = await Session.create();
const names = new Set();

const collect = async () => {
    for (const name of await session.page.workers()[0].evaluate(() => self.resources.requested))
        names.add(name);
};

try {
    await session.open();
    await session.page.waitForTimeout(3000);
    await collect();
    await session.click('New');
    await session.waitFor(s => s.screen === 'WebEditor');
    await session.page.waitForTimeout(3000);
    await collect();
} finally {
    await session.close();
}

const filtered = [...names].filter(name => !name.startsWith('osu.Game.Resources.Textures.Menu.menu-background-'));
writeFileSync(join(import.meta.dirname, '../tools/Packager/startup.txt'), filtered.map(name => `${name}\n`).join(''));
console.log(`${filtered.length} files are needed to get to the editor.`);
process.exit(0);

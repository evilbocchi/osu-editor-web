#!/usr/bin/env node
// Builds everything into dist/, which can then be hosted by any static web server.
//
//   node scripts/build.mjs          fast to build, slow to run
//   node scripts/build.mjs --aot    slow to build, fast to run (what should be deployed)
//   node scripts/build.mjs --profile-aot    for scripts/record-aot-profile.mjs
import { execFileSync } from 'node:child_process';
import { cpSync, existsSync, readFileSync, rmSync, statSync, writeFileSync, mkdirSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';

const root = join(import.meta.dirname, '..');
const aot = process.argv.includes('--aot');
const profilers = process.argv.includes('--profile-aot') && !aot ? ['-p:WasmProfilers=aot'] : [];
const app = join(root, 'src/OsuEditorWeb');
const assets = join(root, 'build/assets');
const dist = join(root, 'dist');

function dotnet(...args) {
    execFileSync('dotnet', args, { cwd: root, stdio: 'inherit', env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1', DOTNET_NOLOGO: '1' } });
}

function step(name, action) {
    const start = Date.now();
    console.log(`\n> ${name}`);
    action();
    console.log(`  took ${((Date.now() - start) / 1000).toFixed(1)}s`);
}

if (!existsSync(join(root, 'upstream/osu/osu.Game')))
    execFileSync(process.execPath, [join(root, 'scripts/upstream.mjs'), 'sync'], { stdio: 'inherit' });

step('Building tools', () => dotnet('build', 'tools/Packager', '-c', 'Release', '-v', 'q'));

const csproj = readFileSync(join(root, 'upstream/osu/osu.Game/osu.Game.csproj'), 'utf8');
const version = csproj.match(/"ppy\.osu\.Game\.Resources" Version="([^"]+)"/)[1];
const packages = process.env.NUGET_PACKAGES ?? join(homedir(), '.nuget/packages');
const resources = join(packages, 'ppy.osu.game.resources', version, 'lib');

step('Restoring packages', () => dotnet('restore', 'src/OsuEditorWeb', `-p:RunAOTCompilation=${aot}`, ...profilers, '-v', 'q'));

step('Packaging resources', () => {
    const packager = join(root, 'tools/Packager/bin/Release/net10.0/Packager.dll');
    const order = join(root, 'tools/Packager/startup.txt');
    const stamp = join(assets, 'stamp');
    const inputs = [version, statSync(packager).mtimeMs, readFileSync(order, 'utf8'), statSync(join(packager, '../osu.Framework.dll')).mtimeMs].join('\n');

    if (existsSync(stamp) && readFileSync(stamp, 'utf8') === inputs) {
        console.log('  up to date');
        return;
    }

    const framework = existsSync(join(resources, 'net10.0')) ? 'net10.0' : 'net8.0';
    mkdirSync(assets, { recursive: true });
    dotnet(packager, join(resources, framework), order, assets);
    writeFileSync(stamp, inputs);
});

const output = join(root, 'build', aot ? 'publish-aot' : 'publish');

step(`Compiling${aot ? ' ahead of time (this takes a while)' : ''}`, () => {
    rmSync(output, { recursive: true, force: true });
    // The SDK only converts assemblies newer than the last result, but libraries keep the date at which they were published, so it would
    // use the wrong one after changing their version or what gets trimmed.
    rmSync(join(app, aot ? 'obj/aot/Release/net10.0/webcil' : 'obj/Release/net10.0/webcil'), { recursive: true, force: true });
    dotnet('publish', app, '-c', 'Release', '-o', output, `-p:RunAOTCompilation=${aot}`, ...profilers, '-v', 'q');
});

step('Assembling dist/', () => {
    rmSync(dist, { recursive: true, force: true });
    cpSync(join(output, 'wwwroot'), dist, { recursive: true });
    cpSync(join(assets, 'resources'), join(dist, 'resources'), { recursive: true });
});

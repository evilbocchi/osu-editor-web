#!/usr/bin/env node
// Manages the pinned checkouts of ppy/osu and ppy/osu-framework under upstream/.
//
//   node scripts/upstream.mjs sync           clone the pinned tags and apply patches/
//   node scripts/upstream.mjs save           write local edits in upstream/ back to patches/
//   node scripts/upstream.mjs update [tag]   move to a newer osu! release (default: latest -lazer)
//   node scripts/upstream.mjs status         show pins and patched files
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const pinsPath = join(root, 'upstream.json');
const pins = JSON.parse(readFileSync(pinsPath, 'utf8'));

const repoDir = name => join(root, 'upstream', name);
const patchDir = name => join(root, 'patches', name);

function git(cwd, args, options = {}) {
    return execFileSync('git', args, {
        cwd,
        encoding: 'utf8',
        maxBuffer: 1 << 28,
        env: { ...process.env, GIT_LFS_SKIP_SMUDGE: '1' },
        stdio: ['ignore', 'pipe', options.quiet ? 'ignore' : 'inherit'],
    });
}

const listPatches = name => existsSync(patchDir(name))
    ? readdirSync(patchDir(name)).filter(f => f.endsWith('.patch')).sort()
    : [];

function checkout(name, { discard = false } = {}) {
    const { url, tag } = pins[name];
    const dir = repoDir(name);

    if (!existsSync(join(dir, '.git'))) {
        console.log(`cloning ${name} @ ${tag}`);
        mkdirSync(dirname(dir), { recursive: true });
        git(root, ['-c', 'advice.detachedHead=false', 'clone', '-q', '--depth', '1', '--branch', tag, url, dir]);
        return;
    }

    if (!discard && !isPristineOrPatched(name)) {
        console.error(`upstream/${name} has edits which are not in patches/${name}. Run "save" first, or "sync --discard" to drop them.`);
        process.exit(1);
    }

    console.log(`checking out ${name} @ ${tag}`);
    git(dir, ['fetch', '-q', '--depth', '1', 'origin', `refs/tags/${tag}:refs/tags/${tag}`, '--force']);
    git(dir, ['reset', '-q', '--hard']);
    git(dir, ['-c', 'advice.detachedHead=false', 'checkout', '-q', tag]);
}

function currentPatches(name) {
    const dir = repoDir(name);
    git(dir, ['reset', '-q']);
    const files = git(dir, ['diff', '--name-only']).split('\n').filter(Boolean);
    return new Map(files.map(file => [
        file.replaceAll('/', '__') + '.patch',
        git(dir, ['diff', '--no-color', '--no-ext-diff', '--abbrev=12', '--', file]),
    ]));
}

function isPristineOrPatched(name) {
    const current = currentPatches(name);
    if (current.size === 0)
        return true;
    const saved = listPatches(name);
    return saved.length === current.size
        && saved.every(f => current.get(f) === readFileSync(join(patchDir(name), f), 'utf8'));
}

function applyPatches(name) {
    const failed = [];

    for (const file of listPatches(name)) {
        const result = spawnSync('git', ['apply', '--3way', '--whitespace=nowarn', join(patchDir(name), file)], { cwd: repoDir(name), encoding: 'utf8' });
        const conflicted = result.status !== 0 || /with conflicts/.test(result.stderr);
        console.log(`  ${conflicted ? 'CONFLICT' : 'applied '} ${name}/${file}`);
        if (conflicted) {
            failed.push(`${name}/${file}`);
            console.log(result.stderr.trim().replace(/^/gm, '           '));
        }
    }

    git(repoDir(name), ['reset', '-q']);
    return failed;
}

function sync(options) {
    const failed = Object.keys(pins).flatMap(name => {
        checkout(name, options);
        return applyPatches(name);
    });

    if (failed.length) {
        console.error(`\n${failed.length} patch(es) need attention. Resolve the conflict markers under upstream/, then run: node scripts/upstream.mjs save`);
        process.exit(1);
    }
}

function save() {
    for (const name of Object.keys(pins)) {
        const patches = currentPatches(name);
        const conflicted = [...patches].filter(([, text]) => /^\+(<{7} |>{7} )/m.test(text)).map(([file]) => file);
        if (conflicted.length) {
            console.error(`unresolved conflict markers in ${name}: ${conflicted.join(', ')}`);
            process.exit(1);
        }

        rmSync(patchDir(name), { recursive: true, force: true });
        if (patches.size)
            mkdirSync(patchDir(name), { recursive: true });
        for (const [file, text] of patches)
            writeFileSync(join(patchDir(name), file), text);
        console.log(`${name}: ${patches.size} patch(es) saved`);
    }
}

const projects = { osu: 'osu.Game', 'osu-framework': 'osu.Framework' };

// Files in web/<project>/Replacements stand in for upstream's, so nothing would otherwise tell that the original has changed.
function reportReplaced(name, oldTag) {
    const project = projects[name], directory = join(root, 'web', project, 'Replacements');
    const files = existsSync(directory) ? readdirSync(directory, { recursive: true }).filter(f => f.endsWith('.cs')).map(f => `${project}/${f.replaceAll('\\', '/')}`) : [];
    const changed = [];

    for (const file of files) {
        if (!existsSync(join(repoDir(name), file)))
            changed.push(`  REMOVED  ${name}/${file}: its replacement in web/ is now an additional file. Find out where upstream moved it.`);
        else if (oldTag !== pins[name].tag && git(repoDir(name), ['diff', '--name-only', oldTag, pins[name].tag, '--', file]).trim())
            changed.push(`  changed  ${name}/${file}: git -C upstream/${name} diff ${oldTag} ${pins[name].tag} -- ${file}`);
    }

    return changed;
}

function update(requested) {
    const previous = Object.fromEntries(Object.entries(pins).map(([name, { tag }]) => [name, tag]));

    for (const name of Object.keys(pins)) {
        if (!existsSync(join(repoDir(name), '.git')))
            checkout(name);
        else if (!isPristineOrPatched(name)) {
            console.error(`upstream/${name} has unsaved edits. Run "save" first.`);
            process.exit(1);
        }
    }

    const tag = requested ?? git(root, ['ls-remote', '--tags', '--refs', pins.osu.url])
        .split('\n')
        .map(line => line.split('refs/tags/')[1])
        .filter(t => /^20\d\d\.\d+\.\d+-lazer$/.test(t ?? ''))
        .sort((a, b) => a.localeCompare(b, 'en', { numeric: true }))
        .at(-1);

    console.log(`osu: ${pins.osu.tag} -> ${tag}`);
    pins.osu.tag = tag;
    checkout('osu', { discard: true });

    // The framework version is dictated by the game, so there is only ever one version to choose.
    const csproj = readFileSync(join(repoDir('osu'), 'osu.Game/osu.Game.csproj'), 'utf8');
    const frameworkTag = csproj.match(/"ppy\.osu\.Framework" Version="([^"]+)"/)[1];
    console.log(`osu-framework: ${pins['osu-framework'].tag} -> ${frameworkTag}`);
    pins['osu-framework'].tag = frameworkTag;

    writeFileSync(pinsPath, JSON.stringify(pins, null, 2) + '\n');
    git(repoDir('osu-framework'), ['fetch', '-q', '--depth', '1', 'origin', `refs/tags/${frameworkTag}:refs/tags/${frameworkTag}`, '--force']);

    const changed = Object.entries(previous).flatMap(([name, oldTag]) => {
        checkout(name, { discard: true });
        return reportReplaced(name, oldTag);
    });
    if (changed.length)
        console.log(`\nUpstream has changed files which are replaced as a whole in web/. See whether the replacements should follow:\n${changed.join('\n')}\n`);

    sync({ discard: true });
    console.log('\nAll patches applied. Next: npm run build && npm test');
}

const [command, ...args] = process.argv.slice(2);

switch (command) {
    case 'sync': sync({ discard: args.includes('--discard') }); break;
    case 'save': save(); break;
    case 'update': update(args[0]); break;
    case 'status':
        for (const [name, pin] of Object.entries(pins))
            console.log(`${name} @ ${pin.tag}\n${listPatches(name).map(p => `  ${p}`).join('\n') || '  (no patches)'}`);
        break;
    default:
        console.error('usage: upstream.mjs sync [--discard] | save | update [tag] | status');
        process.exit(1);
}

#!/usr/bin/env node
// Runs all tests. Those in tests/browser use what was last built into dist/.
//
//   node scripts/test.mjs [unit|browser]
import { spawn } from 'node:child_process';
import { globSync } from 'node:fs';
import { join } from 'node:path';

const root = join(import.meta.dirname, '..');
const chosen = process.argv[2];

const run = (command, ...args) => new Promise(resolve => {
    const output = [];
    const child = spawn(command, args, { cwd: root, env: { ...process.env, DOTNET_NOLOGO: '1', DOTNET_CLI_TELEMETRY_OPTOUT: '1' } });
    child.stdout.on('data', data => output.push(data));
    child.stderr.on('data', data => output.push(data));
    child.on('close', code => {
        process.stdout.write(`\n> ${command} ${args.join(' ')}\n${Buffer.concat(output)}`);
        resolve(code === 0);
    });
});

const node = (pattern, ...options) => run(process.execPath, '--test', ...options, ...globSync(pattern, { cwd: root }));
const results = [];

if (chosen !== 'browser') {
    results.push(...await Promise.all([node('tests/js/*.test.mjs'), run('dotnet', 'test', 'tests/Realm.Tests', '-c', 'Release', '-v', 'q')]));
    results.push(await run('dotnet', 'test', 'tests/Web.Tests', '-c', 'Release', '-v', 'q'));
}

// Has to be on its own, as measuring time while there are other tests to compete with would be unreliable.
if (chosen !== 'unit')
    results.push(await node('tests/browser/*.test.mjs', '--test-concurrency=1'));

process.exit(results.every(Boolean) ? 0 : 1);

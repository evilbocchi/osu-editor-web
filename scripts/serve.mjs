#!/usr/bin/env node
// Serves dist/ for trying things out locally.
//
//   node scripts/serve.mjs [port]
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join, normalize } from 'node:path';
import { pathToFileURL } from 'node:url';

const types = {
    '.html': 'text/html; charset=utf-8',
    '.js': 'text/javascript; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
    '.json': 'application/json',
    '.svg': 'image/svg+xml',
    '.wasm': 'application/wasm',
};

export function serve(port = 0) {
    const root = process.env.DIST ?? join(import.meta.dirname, '../dist');

    const server = createServer((request, response) => {
        let path = join(root, normalize(decodeURIComponent(new URL(request.url, 'http://localhost').pathname)));
        if (path.endsWith('/'))
            path += 'index.html';

        if (!path.startsWith(root) || !existsSync(path) || !statSync(path).isFile()) {
            response.writeHead(404).end();
            return;
        }

        const { size, mtimeMs } = statSync(path);
        const tag = `"${size}-${mtimeMs}"`;
        const headers = { 'Content-Type': types[extname(path)] ?? 'application/octet-stream', 'Cache-Control': 'no-cache', ETag: tag };

        if (request.headers['if-none-match'] === tag) {
            response.writeHead(304, headers).end();
            return;
        }

        response.writeHead(200, { ...headers, 'Content-Length': size });
        createReadStream(path).pipe(response);
    });

    return new Promise(resolve => server.listen(port, '127.0.0.1', () => resolve(server)));
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
    const server = await serve(Number(process.argv[2] ?? 8080));
    console.log(`http://localhost:${server.address().port}`);
}

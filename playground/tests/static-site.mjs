import { readFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import { extname, resolve, sep } from 'node:path';

export async function serve(assets, { compress = false } = {}) {
    const root = resolve(assets);
    const repositoryPath = '/DRNumber.NET/';
    const mime = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.mjs': 'text/javascript',
        '.json': 'application/json', '.wasm': 'application/wasm', '.csv': 'text/csv' };
    let injectedWorker;
    let bytes = 0;
    const server = createServer(async (request, response) => {
        try {
            const path = new URL(request.url, 'http://localhost').pathname;
            if (!path.startsWith(repositoryPath)) throw new Error('Expected the repository subpath.');
            const relative = decodeURIComponent(path.slice(repositoryPath.length)) || 'index.html';
            const file = resolve(root, relative);
            if (!file.startsWith(root + sep)) throw new Error('Invalid asset.');
            const headers = { 'Content-Type': mime[extname(file)] ?? 'application/octet-stream',
                'Cache-Control': 'no-cache', 'Vary': 'Accept-Encoding' };
            let body;
            if (relative === 'worker.js' && injectedWorker !== undefined) {
                body = Buffer.from(injectedWorker);
                injectedWorker = undefined;
            } else {
                if (compress && /\bgzip\b/.test(request.headers['accept-encoding'] ?? '')) {
                    try {
                        body = await readFile(file + '.gz');
                        headers['Content-Encoding'] = 'gzip';
                    } catch { /* The uncompressed file remains available. */ }
                }
                body ??= await readFile(file);
            }
            bytes += body.length;
            response.writeHead(200, headers).end(body);
        } catch { response.writeHead(404).end(); }
    });
    await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
    return {
        url: 'http://127.0.0.1:' + server.address().port + repositoryPath,
        bytes: () => bytes,
        injectWorker: source => { injectedWorker = source; },
        close: () => new Promise(resolve => server.close(resolve))
    };
}

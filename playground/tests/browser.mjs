import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { extname, join, resolve, sep } from 'node:path';
import { setTimeout as sleep } from 'node:timers/promises';

const assets = resolve(process.argv[2] ?? '.artifacts/playground-publish/wwwroot');
const repositoryPath = '/DRNumber.NET/';
const mime = { '.html': 'text/html', '.css': 'text/css', '.js': 'text/javascript', '.json': 'application/json',
    '.wasm': 'application/wasm', '.csv': 'text/csv' };
const server = createServer(async (request, response) => {
    try {
        const path = new URL(request.url, 'http://localhost').pathname;
        if (!path.startsWith(repositoryPath)) throw new Error('Expected the repository subpath.');
        const relative = decodeURIComponent(path.slice(repositoryPath.length)) || 'index.html';
        const file = resolve(assets, relative);
        if (!file.startsWith(assets + sep)) throw new Error('Invalid asset.');
        const body = await readFile(file);
        response.writeHead(200, { 'Content-Type': mime[extname(file)] ?? 'application/octet-stream',
            'Cache-Control': 'no-cache' });
        response.end(body);
    } catch { response.writeHead(404).end(); }
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const url = 'http://127.0.0.1:' + server.address().port + repositoryPath;
const profile = await mkdtemp(join(tmpdir(), 'drnumber-chrome-'));
const chrome = spawn(process.env.CHROME_BIN || 'google-chrome', [
    '--headless', '--disable-gpu', '--disable-dev-shm-usage', '--no-first-run', '--disable-background-networking',
    '--remote-debugging-port=0', '--user-data-dir=' + profile,
    ...(process.env.CHROME_NO_SANDBOX === '1' ? ['--no-sandbox'] : []), 'about:blank'
], { stdio: ['ignore', 'ignore', 'pipe'] });

let socket;
let messages = '';
const pending = new Map();
const pageExceptions = [];
const failedResponses = [];
let nextId = 0;
async function until(fn, timeout = 25000) {
    const end = Date.now() + timeout;
    while (Date.now() < end) {
        const result = await fn();
        if (result) return result;
        if (chrome.exitCode !== null) throw new Error(messages);
        await sleep(50);
    }
    throw new Error('Timed out waiting for browser state.');
}
function send(method, params = {}) {
    const id = ++nextId;
    return new Promise((resolve, reject) => {
        pending.set(id, { resolve, reject });
        socket.send(JSON.stringify({ id, method, params }));
    });
}
async function evaluate(expression) {
    const result = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
    return result.result.value;
}
async function go(hash, title) {
    await evaluate('location.hash = ' + JSON.stringify(hash));
    await until(() => evaluate(`[...document.querySelectorAll('section:not([hidden]) h2')].some(h => h.textContent === ${JSON.stringify(title)})`));
}
async function run(values = {}) {
    const result = await evaluate(`(() => {
        const fields = document.querySelectorAll('.page:not([hidden]) form input, .page:not([hidden]) form textarea');
        const selects = [...document.querySelectorAll('.page:not([hidden]) form select')];
        const values = ${JSON.stringify(values)};
        if (values.first !== undefined) fields[0].value = values.first;
        if (values.second !== undefined) fields[1].value = values.second;
        if (values.width !== undefined) selects[0].value = values.width;
        if (values.operation !== undefined) selects[2].value = values.operation;
        document.querySelector('.page:not([hidden]) form').requestSubmit();
        return true;
    })()`);
    assert(result);
    await until(() => evaluate(`document.querySelector('.page:not([hidden]) .result-area [role=status]').textContent !== 'Calculating…'`));
    return evaluate(`Object.fromEntries([...document.querySelectorAll('.page:not([hidden]) .result-table tr')].map(tr =>
        [tr.children[0].textContent, tr.children[1].textContent]))`);
}
async function error(pattern, values) {
    await run(values);
    const status = await evaluate(`document.querySelector('.page:not([hidden]) .result-area [role=status]').textContent`);
    assert.match(status, pattern);
}
try {
    chrome.stderr.on('data', chunk => { messages += chunk; });
    const port = await until(async () => {
        try { return (await readFile(join(profile, 'DevToolsActivePort'), 'utf8')).split('\n')[0]; }
        catch { return undefined; }
    });
    const [page] = await (await fetch('http://127.0.0.1:' + port + '/json/list')).json();
    socket = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise((resolve, reject) => {
        socket.addEventListener('open', resolve, { once: true });
        socket.addEventListener('error', reject, { once: true });
    });
    socket.addEventListener('message', ({ data }) => {
        const message = JSON.parse(data);
        if (message.method === 'Runtime.exceptionThrown') pageExceptions.push(message.params.exceptionDetails.text);
        if (message.method === 'Network.responseReceived' && message.params.response.status >= 400)
            failedResponses.push(message.params.response.url);
        if (!message.id) return;
        const request = pending.get(message.id);
        pending.delete(message.id);
        if (message.error) request.reject(new Error(message.error.message));
        else request.resolve(message.result);
    });
    await send('Runtime.enable');
    await send('Page.enable');
    await send('Network.enable');
    await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
    await send('Page.navigate', { url: url + '#playground/number' });
    await until(() => evaluate(`document.querySelector('#play-tool form') !== null`));

    const start = performance.now();
    const number = await run();
    console.log(`Cold first calculation: ${Math.round(performance.now() - start)} ms, including browser polling.`);
    assert.equal(number['Stored fraction'], '1/3');
    assert.equal(number['Operand size'], '16 bytes');
    assert.match(await evaluate(`document.querySelector('#engine-status').textContent`), /DRNumber.NET 0\.9\.0-beta\.1/);
    const decimal = await run({ first: '0.1', operation: 'decimal', width: '64' });
    const binary = await run({ first: '0.1', operation: 'binary64', width: '128' });
    assert.equal(decimal['Exact source'], '1/10');
    assert.equal(binary['Stored fraction'], '3602879701896397/36028797018963968');
    assert.equal((await run({ first: '2^-1074', operation: 'exact', width: '64' }))['Conversion status'], 'Rounded to zero (underflow)');
    await error(/overflow|range|large|finite/i, { first: '2^1100', width: '64' });
    await error(/exponent/i, { first: '1@100000' });
    await error(/80 digits/i, { first: '2'.repeat(81) });
    await error(/denominator/i, { first: '1/0' });

    await go('playground/bits', 'Bit explorer');
    assert.equal((await run({ first: '0x4000000000000000' }))['Input encoding'], 'Noncanonical zero normalized by the library');
    assert.equal((await run({ first: '0x8000000020000006' }))['Input encoding'], 'Valid noncanonical alias');
    assert.equal(await evaluate(`document.querySelectorAll('#play-tool .bit').length`), 64);
    await evaluate(`document.querySelector('[aria-label="Sign bit 62"]').click()`);
    await until(() => evaluate(`document.querySelector('#play-tool .result-table').textContent.includes('-1/3')`));
    assert.equal((await run({ first: '0x00000000000000000000000000000001', width: '128' }))['Representation'], 'Binary subnormal');
    assert.equal(await evaluate(`document.querySelectorAll('#play-tool .bit').length`), 128);
    await error(/invalid|bits/i, { first: '0x3FFF8000000000000000000000000000' });
    await error(/invalid|bits/i, { first: '0x80000000000000000000000000000000' });

    await go('playground/arithmetic', 'Arithmetic comparison');
    assert.equal((await run())['DRNumber128 result'], '10/21');
    const remainder = await run({ first: '-7/3', second: '1/2', operation: 'remainder' });
    assert.equal(remainder['Exact source result'], '-1/3');
    assert.equal(remainder['DRNumber64 total error'], '0');
    await error(/zero/i, { operation: 'divide', second: '0' });
    await go('playground/rounding', 'Rounding explorer');
    const midpoint = await run({ first: '3@-1074', width: '64' });
    assert.equal(midpoint['BestFraction word'], '0x0000000000000002');
    assert.equal(midpoint['Binary word'], midpoint['BestFraction word']);
    const closer = await run({ first: '1000000000000000000000000000007/7000000000000000000000000000000', width: '64' });
    assert.notEqual(closer['BestFraction word'], closer['Binary word']);
    await go('playground/reduction', 'Exact accumulation');
    const reduction = await run();
    assert.equal(reduction['Sequential rounded arithmetic'], '0');
    assert.equal(reduction['Exact-intermediate result after encoding'], '1/3');
    assert.equal((await run({ first: '1, 2^-900' }))['Exact-or-fail succeeds'], 'No');
    await error(/16 comma-separated/i, { first: Array(17).fill('1').join(',') });
    await error(/bit budget/i, { first: '2^16400, 2^16400' });
    assert.equal((await run({ first: '1/3, 2/3', second: '3, 6', operation: 'dot' }))
        ['Exact-intermediate result after encoding'], '5');

    await go('applications/finance', 'Finance');
    const invoice = await run();
    assert.equal(invoice['Rounded individual cents × 3'], '6');
    assert.equal(invoice['DRNumber128 invoice cents'], '5');
    await send('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2,
        mobile: true, screenWidth: 390, screenHeight: 844 });
    for (const [hash, name] of [['overview', 'DRNumber64'], ['playground', 'Number explorer'],
        ['benchmarks', 'Published measurements'], ['applications', 'Engineering']]) {
        await go(hash, name);
        assert.equal(await evaluate('document.documentElement.scrollWidth <= innerWidth'), true, hash + ' overflows');
    }
    await go('benchmarks', 'Published measurements');
    await until(() => evaluate(`document.querySelector('#benchmark-panel table tbody tr') !== null`));
    await evaluate(`const datasets = document.querySelector('#benchmark-panel select');
        datasets.value = '1'; datasets.dispatchEvent(new Event('change'));`);
    await until(() => evaluate(`document.querySelector('#benchmark-panel table')?.textContent.includes('PeterO ERational')`));
    await evaluate(`const chart = document.querySelectorAll('#benchmark-panel select')[4];
        chart.value = 'scaling'; chart.dispatchEvent(new Event('change'));`);
    assert.equal(await evaluate(`document.querySelector('#benchmark-panel canvas')?.width`), 700);
    assert.equal(await evaluate('document.documentElement.scrollWidth <= innerWidth'), true);
    await evaluate(`document.querySelector('#theme').click()`);
    assert.equal(await evaluate('document.documentElement.dataset.theme'), 'light');
    await send('Page.reload', { ignoreCache: true });
    await until(() => evaluate(`document.querySelector('#benchmark-panel table tbody tr') !== null`));
    assert.equal(await evaluate('document.documentElement.dataset.theme'), 'light');
    assert.deepEqual(failedResponses, []);
    assert.deepEqual(pageExceptions, []);
    console.log((await send('Browser.getVersion')).product + ' · desktop 1440×900 and mobile 390×844 · all checks passed');
} finally {
    socket?.close();
    chrome.kill();
    await new Promise(resolve => server.close(resolve));
    await Promise.race([new Promise(resolve => chrome.once('exit', resolve)), sleep(1000)]);
    await rm(profile, { recursive: true, force: true, maxRetries: 3 });
}

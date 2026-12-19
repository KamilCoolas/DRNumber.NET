import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { serve } from './static-site.mjs';

const require = createRequire(import.meta.url);
const playwright = require(process.env.PLAYWRIGHT_MODULE || 'playwright');
const assets = process.argv[2] ?? '.artifacts/playground-publish/wwwroot';
const engines = process.argv.slice(3);
const requested = engines.length ? engines : ['chromium', 'firefox', 'webkit'];
const project = await readFile(new URL('../../src/DRNumber/DRNumber.csproj', import.meta.url), 'utf8');
const candidate = project.match(/<Version>([^<]+)<\/Version>/)[1];
const site = await serve(assets, { compress: true });

async function calculate(page, expected) {
    await page.getByRole('button', { name: 'Calculate', exact: true }).click();
    await page.getByRole('table', { name: 'Calculation results' }).getByText(expected, { exact: true }).first()
        .waitFor({ timeout: 25000 });
}

async function exercise(browser, engine) {
    const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    try {
        const page = await context.newPage();
        const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        const start = performance.now(), before = site.bytes();
        await page.goto(site.url + '#playground/number');
        await page.keyboard.press('Tab');
        assert.equal(await page.evaluate(() => document.activeElement.textContent), 'Skip to content');
        await page.getByLabel('Source type').selectOption('binary64');
        await page.getByLabel('Value', { exact: true }).fill('0.1');
        await calculate(page, '3602879701896397/36028797018963968');
        assert.match(await page.locator('#engine-status').innerText(), new RegExp(candidate.replaceAll('.', '\\.')));
        console.log(`${engine} ${browser.version()} cold navigation & first result: ${Math.round(performance.now() - start)} ms, ${site.bytes() - before} HTTP response body bytes`);
        await page.getByLabel('Source type').selectOption('decimal');
        await calculate(page, '1/10');
        await page.getByRole('link', { name: 'Arithmetic comparison', exact: true }).click();
        await calculate(page, '10/21');
        await page.getByRole('link', { name: 'Rounding explorer', exact: true }).click();
        await page.getByRole('button', { name: 'Even midpoint · 64' }).click();
        await page.getByRole('table', { name: 'Calculation results' }).getByText('0x0000000000000002').first().waitFor();
        await page.getByRole('link', { name: 'Bit explorer', exact: true }).click();
        await page.getByRole('button', { name: 'Alias 2/6' }).click();
        await page.getByRole('button', { name: 'Sign bit 62' }).press('Space');
        await page.getByRole('table', { name: 'Calculation results' }).getByText('-1/3', { exact: true }).first().waitFor();
        await page.getByRole('link', { name: 'Exact accumulation', exact: true }).click();
        await calculate(page, '1/3');
        await page.setViewportSize({ width: 390, height: 844 });
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
        await page.getByRole('link', { name: 'Benchmarks', exact: true }).click();
        await page.getByLabel('Dataset').selectOption('1');
        await page.getByRole('table', { name: 'Benchmark measurements and output accuracy' }).getByText('PeterO ERational').waitFor();
        await page.getByLabel('Chart').selectOption('scaling');
        await page.locator('canvas').waitFor();
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true);
        await page.getByRole('button', { name: 'Switch to light theme' }).click();
        await page.reload();
        await page.getByRole('table', { name: 'Benchmark measurements and output accuracy' }).waitFor();
        assert.equal(await page.locator('html').getAttribute('data-theme'), 'light');
        assert.deepEqual(errors, []);

        await page.goto(site.url + '#playground/resource');
        await calculate(page, 'Success');
        await page.getByLabel(/Limits: input length/).fill('128,40,40,40,100,1024,2000000,2,128,128,256,256');
        await calculate(page, 'BudgetExceeded');
        assert.equal(await page.getByRole('table').getByText('2', { exact: true }).count() >= 1, true);

        await page.goto(site.url + '#applications/engineering');
        await page.getByText('C# example with the default inputs').click();
        if (engine === 'chromium') {
            await context.grantPermissions(['clipboard-read', 'clipboard-write']);
            await page.getByRole('button', { name: 'Copy C#' }).click();
            await page.getByText('C# copied.').waitFor();
            assert.match(await page.evaluate(() => navigator.clipboard.readText()), /DRNumber128.FromFraction/);
        } else {
            await page.getByRole('button', { name: 'Copy C#' }).click();
            await page.getByText(/C# copied\.|Clipboard unavailable\./).waitFor();
        }
        console.log(`${engine} clipboard: ${await page.getByText(/C# copied\.|Clipboard unavailable\./).innerText()}`);
        if (engine !== 'chromium') await cancelAndRecover(page);
    } finally { await context.close(); }
}

async function cancelAndRecover(page) {
    site.injectWorker(`self.postMessage({ version: '${candidate}' }); self.onmessage = () => { for (;;) {} };`);
    await page.goto(site.url + '#playground/number');
    await page.reload();
    await page.getByRole('button', { name: 'Calculate', exact: true }).click();
    await page.locator('form').evaluate(form => { form.requestSubmit(); form.requestSubmit(); });
    await page.getByRole('button', { name: 'Cancel' }).click();
    await page.getByText('Calculation cancelled. The worker was stopped.').waitFor();
    await calculate(page, '1/3');
}

async function lifecycle(browser) {
    const page = await browser.newPage();
    try {
        const ready = `self.postMessage({ version: '${candidate}' });`;
        const loop = ready + 'self.onmessage = () => { for (;;) {} };';
        for (const [source, expected] of [
            [loop, 'The calculation exceeded 2 seconds. The worker was stopped.'],
            ['', 'The numerical engine exceeded its 20-second startup deadline.'],
            ['throw new Error("test startup exception");', 'The numerical worker failed. You can try the calculation again.'],
            [ready + 'self.onmessage = () => { throw new Error("test request exception"); };',
                'The numerical worker failed. You can try the calculation again.'],
            [ready + 'self.onmessage = () => new WebAssembly.Memory({initial:1, maximum:1}).grow(1);',
                'The numerical worker failed. You can try the calculation again.']
        ]) {
            site.injectWorker(source);
            await page.goto(site.url + '#playground/number');
            await page.reload();
            await page.getByRole('button', { name: 'Calculate', exact: true }).click();
            await page.getByText(expected, { exact: true }).waitFor({ timeout: 25000 });
            await calculate(page, '1/3');
        }
        await cancelAndRecover(page);
        console.log('PASS browser worker cancellation, repeated submit, real deadlines, injected failures and recovery');
    } finally { await page.close(); }
}

let failed = false;
try {
    for (const engine of requested) {
        let browser;
        try {
            browser = await playwright[engine].launch(engine === 'chromium' ? {
                executablePath: process.env.CHROME_BIN || '/usr/bin/google-chrome',
                chromiumSandbox: process.env.CHROME_NO_SANDBOX !== '1'
            } : {});
        } catch (error) {
            failed = true;
            console.error(`BLOCKED ${engine}: ${error.message}`);
            continue;
        }
        try {
            await exercise(browser, engine);
            if (engine === 'chromium') await lifecycle(browser);
            console.log(`PASSED ${engine} ${browser.version()}`);
        } catch (error) {
            failed = true;
            console.error(`FAILED ${engine} ${browser.version()}: ${error.stack}`);
        } finally { await browser.close(); }
    }
} finally { await site.close(); }
if (failed) process.exitCode = 1;

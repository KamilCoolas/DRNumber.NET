const { chromium, firefox } = require('playwright');
const { pathToFileURL } = require('node:url');
const assert = require('node:assert/strict');

(async () => {
    for(const engine of [chromium,firefox]) {
        const browser = await engine.launch({headless:true});
        try {
            for(const width of [390,1400]) {
                const p=await browser.newPage({viewport:{width,height:900},offline:true});
                const errors=[];
                p.on('pageerror',e=>errors.push(e.message));
                const load=file=>p.goto(pathToFileURL(file).href);
                const tab=i=>p.locator('nav button').nth(i).click();
                const select=(i,value)=>p.locator('select').nth(i).selectOption(value);
                const body=()=>p.innerText('tbody');
                async function check(n) {
                    const count=await p.locator('tbody tr').count();
                    assert(n==null ? count>0 : count===n);
                    assert(!/NaN|undefined|Infinity/.test(await body()));
                    assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
                    assert.deepEqual(errors,[]);
                }
                await load('DRNumber-benchmark.html');
                await check(6);
                await select(0,'binary64');await select(1,'input');
                assert((await body()).includes('50,208%'));
                await tab(1);await select(2,'18');await check(4);
                await tab(2);assert((await body()).includes('92,2843'));
                for(const panel of ['geometry','competitive','application']){
                    await select(0,panel);await check();
                }
                console.log(engine.name(),browser.version(),width,'PL pilot passed');
                if(process.argv.includes('--pilot-only')) { await p.close(); continue; }
                await load('DRNumber-benchmark.en.html');
                await check(6);
                await select(0,'binary64');await select(1,'input');
                assert((await body()).includes('50.208%'));
                await tab(1);await select(2,'18');await check(4);
                await tab(2);await check(4);
                assert((await body()).includes('50,208'));
                await select(0,'wide');await select(1,'divide');await check(4);
                await tab(3);await check(8);
                await select(1,'Large');await select(2,'Multiply');await check(8);
                for(const [kind,scenario] of [['extended','chain-Add'],['phases','mixed-64'],['control','covariance']]){
                    await select(0,kind);await select(1,scenario);await check();
                    if(kind==='phases')assert((await body()).includes('ERational.gcd'));
                }
                await tab(4);
                for(const panel of ['geometry','competitive','application','offset-statistics']){
                    await select(0,panel);await check();
                }
                await select(1,'covariance');assert((await body()).includes('111.04063'));
                console.log(engine.name(),browser.version(),width,'EN all five views passed');
                await p.close();
            }
        }finally{await browser.close()}
    }
})().catch(err=>{console.error(err);process.exitCode=1});

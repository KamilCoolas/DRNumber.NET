const {chromium,firefox}=require('playwright')
const assert=require('node:assert/strict')
const url=require('node:url').pathToFileURL(__dirname+'/index.html').href
;(async()=>{
 for(const engine of [chromium,firefox]){
  const browser=await engine.launch({headless:true})
  try{
   for(const [width,height] of [[1440,900],[390,844]]){
    const p=await browser.newPage({viewport:{width,height},offline:true})
    const errors=[]
    p.on('pageerror',e=>errors.push(String(e)))
    await p.goto(url)
    assert.equal(await p.locator('nav button').count(),12)
    assert.equal(await p.locator('#chart div').count(),6)
    for(let i=0;i<12;i++){
      await p.locator('nav button').nth(i).click()
      assert.ok(await p.locator('tbody tr').count())
      assert.equal(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),true)
      assert.doesNotMatch(await p.locator('tbody').innerText(),/NaN|undefined|Infinity/)
      if(await p.locator('#next').isEnabled()){
        await p.locator('#next').click()
        await p.locator('#prev').click()
      }
      await p.locator('th').first().click()
    }
    await p.locator('nav button').nth(3).click()
    for(const [key,value] of Object.entries({Format:'DR128',Accuracy:'999',Policy:'BestFraction',N:'16',Profile:'fields'}))await p.locator('#'+key).selectOption(value)
    const result=await p.locator('tbody').innerText()
    assert.match(result,/Exact/)
    assert.doesNotMatch(result,/DR64/)
    await p.locator('nav button').nth(6).click()
    for(const [key,value] of Object.entries({Format:'DR64',Competitor:'Double',N:'10000000',Operation:'Sum',Phase:'Query ×1'}))await p.locator('#'+key).selectOption(value)
    assert.equal(await p.locator('tbody tr').count(),3)
    await p.locator('#reset').click()
    assert.deepEqual(errors,[])
    console.log('PASS',engine.name(),browser.version(),width,height,'12 views, all filters, sort, pages, reset, offline')
    await p.close()
   }
  }finally{await browser.close()}
 }
})().catch(err=>{console.error(err);process.exitCode=1})

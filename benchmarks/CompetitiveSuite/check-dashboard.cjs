const fs = require('node:fs'), vm = require('node:vm'), assert = require('node:assert')
const script=fs.readFileSync('DRNumber-benchmark.html','utf8').split('<script>')[1].split('</script>')[0]
const buttons=[{},{},{}].map(()=>({setAttribute(){}})), section={},filters={replaceChildren(){},append(){}}
const env={Option:function(){},document:{querySelectorAll:()=>buttons,querySelector:k=>k==='section'?section:filters,createElement:()=>({add(){},append(){}})}}
vm.runInNewContext(script+`
let tests=0
function check(n) {
  render()
  if(!section.innerHTML.includes('<tbody>') || section.innerHTML.includes('NaN') || section.innerHTML.includes('undefined') || section.innerHTML.split('<tr class=').length-1!==n)throw Error(JSON.stringify(state))
  tests++
}
for(tab of [0,1]) for(state.f in fam) for(state.o in op) for(state.tol of ['3','6','9','12','15','18','24','28','32']) check(tab?4:6)
tab=2
for(let r of data[2]){
state.s=r.scenario;state.t=r.phase;state.p=r.panel
check(data[2].filter(x=>x.scenario===state.s&&x.panel===state.p&&x.phase===state.t).length)
}
report(tests)
`,{...env,report:n=>console.log(n,'render checks passed in simulated DOM')})

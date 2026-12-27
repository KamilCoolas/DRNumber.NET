"""Inject tracing into an archived harness copy only, never into the timed build."""
from pathlib import Path
import sys,subprocess,csv,math
from collections import Counter
out=Path(__file__).parent/'data'
w=Path(sys.argv[1])
rows=[]
for version,commit in [('b3','ee74c10'),('b4','ea6fbd4')]:
    folder=w/('probe'+version)
    folder.mkdir(exist_ok=True)
    subprocess.run(['tar','-x','-C',folder],input=subprocess.check_output(['git','archive',commit,'src','tests','benchmarks/CompetitiveSuite','benchmarks/DRNumber.Benchmarks','global.json','Directory.Build.props']),check=True)
    source=folder/'benchmarks/CompetitiveSuite/Program.cs'
    code=source.read_text().replace('if (args is ["check-scalar"])','if(args is ["paths"]){Operators.Probe();return;}\nif (args is ["check-scalar"])')
    code=code.replace('    private const int N = 256;', '''    internal static void Probe()
    {
        foreach(string shape in new[]{"Integer","Dyadic","Shared","Small","Repeated","Large","Decimal","Mixed"}){
            var x=new Operators{Shape=shape};
            x.Setup();
            foreach(var (a,b) in x.raw)Console.WriteLine($"{shape},{a},{b}");
            foreach(string op in new[]{"Create","Add","Subtract","Multiply","Divide"}){
                x.Operation=op;
                foreach(string type in new[]{"DR64Best","DR64Binary","DR128Best","DR128Binary"}){
                    Console.Error.WriteLine($"@{shape},{op},{type}");
                    AppContext.SetSwitch("DRNumber.ResearchTrace",true);
                    typeof(Operators).GetMethod(type)!.Invoke(x,null);
                    AppContext.SetSwitch("DRNumber.ResearchTrace",false);
                }
            }
        }
    }
    private const int N = 256;''')
    source.write_text(code)
    subprocess.run(['dotnet','build','CompetitiveSuite.csproj','-m:1','-c','Release','-p:DefineConstants=DRNUMBER_RESEARCH_TRACE'],cwd=source.parent,check=True)
    res=subprocess.run(['dotnet','bin/Release/net10.0/CompetitiveSuite.dll','paths'],cwd=source.parent,capture_output=True,text=True,check=True)
    paths={}
    values={}
    for s,a,b in csv.reader(res.stdout.splitlines()):
        p=abs(int(a));q=int(b)
        g=math.gcd(p,q)
        p//=g;q//=g
        e=p.bit_length()-q.bit_length()
        e-=(p<<max(0,-e))<(q<<max(0,e))
        values.setdefault(s,[]).append((p.bit_length(),q.bit_length(),e,q&(q-1)==0))
    for line in res.stderr.splitlines():
        if line.startswith('@'):
            key=tuple(line[1:].split(','))
            paths[key]=Counter()
        else:paths[key][line]+=1
    assert len(paths)==160
    for (s,o,t),hits in paths.items():
        a=values[s]
        u=a[:256] if o=='Create' else a
        gaps=[] if o=='Create' else [abs(x[2]-y[2]) for x,y in zip(a,a[256:])]
        rows.append([version,s,o,t,len(u),sum(x[3] for x in u),max(x[0] for x in u),max(x[1] for x in u),
                     max(gaps,default=''),hits['big-integer-fallback'],hits['certified-window'],' '.join(f'{k}={v}' for k,v in sorted(hits.items()))])
with (out/'scalar-trace.csv').open('w') as f:
    writer=csv.writer(f,lineterminator='\n')
    writer.writerow('version shape op type operands dyadic maxNum maxDen maxTopGap fallback certified paths'.split())
    writer.writerows(rows)

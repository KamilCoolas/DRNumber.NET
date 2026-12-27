"""Extra stabilization panel for the tier transition visible in dual/A1."""
from pathlib import Path
import shutil,sys
v=Path(__file__).parent
dest=Path(sys.argv[1])
dest.mkdir(exist_ok=True)
shutil.copy(v/'Phase2.csproj',dest)
s=(v/'Engine.csx').read_text()
s=s.replace('        run();\n        for(int i=0;i<20;i++)','''        run();
        long started=Stopwatch.GetTimestamp();
        do {
            double elapsed=Interval(run,count,out _);
            count=(int)Math.Clamp(Math.Ceiling(count*20000000.0/Math.Max(1,elapsed)),1,10000000);
        }while(Stopwatch.GetElapsedTime(started).TotalMilliseconds<800);
        count=1;
        for(int i=0;i<20;i++)''')
s=s.replace('        var x=new A[32];','''        var list=Source("int-ratio",64);
        Time("int-ratio","DR64","Load",()=>Array.ConvertAll(list,t=>A.FromFraction(t.n,t.d)));
        var x=new A[32];''')
(dest/'Engine.csx').write_text(s)

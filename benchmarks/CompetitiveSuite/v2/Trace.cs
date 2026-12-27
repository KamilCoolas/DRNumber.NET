using DRNumber;

internal static partial class PhasePanel
{
    internal static void Trace()
    {
        foreach(string name in new[]{"changing-sum","changing-64","mixed-64","repeated-64","covariance"})
        {
            if(name=="covariance")
            {
                var (_,x,y)=CompetitiveCases.Get(name);
                var a=CompetitiveMath.Load<DRNumber64>(x);
                var b=CompetitiveMath.Load<DRNumber64>(y);
                Mark("DR64",()=>Statistics64.PopulationCovariance(a,b));
                continue;
            }
            var app=new ApplicationPanel{Scenario=name};
            app.Setup();
            try
            {
                Mark("DR64",app.Dr64Prepared);
                Mark("DR128",app.Dr128Prepared);
            }
            finally { app.CleanUp(); }

            void Mark<T>(string type,Func<T> run)
            {
                Console.Error.WriteLine($"[{name} {type}]");
                AppContext.SetSwitch("DRNumber.ResearchTrace",true);
                run();
                AppContext.SetSwitch("DRNumber.ResearchTrace",false);
            }
        }
    }
}

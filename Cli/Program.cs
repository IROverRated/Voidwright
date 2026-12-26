using Voidwright;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
if(args.Length==0 || args[0] is "--help" or "help")
{
    Console.WriteLine("""
    Voidwright | galaxy v1
    generate  [--out map.json]
    validate  [--seeds 100] [--out report.json]
    benchmark [--module galaxy] [--runs 25] [--out report.json]
    Shared: --seed 42 --systems 500 --shape spiral|ellipse --spacing 12 --arms 4
    Validation begins at --seed. Benchmarks repeat one seed. Exit 1 on error.
    """);
    return 0;
}
try
{
    var opts=new Dictionary<string,string>();
    for(int i=1;i<args.Length;i+=2)
        if(i+1==args.Length || !args[i].StartsWith("--") || args[i+1].StartsWith("--") ||
           !opts.TryAdd(args[i],args[i+1])) throw new ArgumentException("Expected unique --option value pairs.");
    string Take(string k,string d)=>opts.Remove("--"+k,out var v)?v:d;
    int Number(string k,int d)=>int.Parse(Take(k,d.ToString()));
    var s=new Settings(Number("seed",42),Number("systems",500),Take("shape","spiral"),
                       double.Parse(Take("spacing","12")),Number("arms",4));
    string output=Take("out","");
    int seeds=args[0]=="validate"?Number("seeds",100):1;
    int runs=args[0]=="benchmark"?Number("runs",25):1;
    if(args[0]=="benchmark" && Take("module","galaxy")!="galaxy") throw new ArgumentException("Only galaxy is available.");
    if(opts.Count>0 || seeds is <1 or >100000 || runs is <1 or >10000 || (long)s.Seed+seeds-1>int.MaxValue)
        throw new ArgumentException("Check options, seed range, runs (1..10000) or seeds (1..100000).");
    object result;
    switch(args[0])
    {
        case "generate":
            var map=Generator.Create(s);
            Checks.Validate(map);
            result=map;
            break;
        case "validate":
            for(int i=0;i<seeds;i++)
            {
                var config=s with {Seed=s.Seed+i};
                try
                {
                    var a=Generator.Create(config);
                    Checks.Validate(a);
                    if(JsonSerializer.Serialize(a)!=JsonSerializer.Serialize(Generator.Create(config)))
                        throw new InvalidDataException("Replay mismatch");
                }
                catch(Exception e){ throw new InvalidDataException($"Seed {config.Seed}: {e.Message}"); }
            }
            result=new {Settings=s,Passed=seeds,LastSeed=s.Seed+(seeds-1)};
            break;
        case "benchmark":
            for(int i=0;i<5;i++) Generator.Create(s);
            double[] ms=new double[runs];
            long bytes=0;
            for(int i=0;i<runs;i++)
            {
                long before=GC.GetAllocatedBytesForCurrentThread();
                long start=Stopwatch.GetTimestamp();
                var sample=Generator.Create(s);
                ms[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                GC.KeepAlive(sample);
            }
            var sorted=ms.Order().ToArray();
            result=new {Settings=s,Runtime=Environment.Version.ToString(),CPU=Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
                Runs=runs,Warmup=5,MedianMs=(sorted[(runs-1)/2]+sorted[runs/2])/2,P95Ms=sorted[(int)Math.Ceiling(.95*runs)-1],
                MeanAllocatedBytes=bytes/runs,SamplesMs=ms};
            break;
        default: throw new ArgumentException("Unknown command. Use --help.");
    }
    var json=JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true});
    if(output=="") Console.WriteLine(json);
    else {File.WriteAllText(output,json); Console.WriteLine($"Wrote {output}");}
    return 0;
}
catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}

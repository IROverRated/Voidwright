using Voidwright;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
if (args.Length == 0 || args[0] is "--help" or "help")
{
    Console.WriteLine($"""
    Voidwright | Galaxy Lab 0.2 | snapshot v{Map.CurrentVersion}
    generate  [--out map.json]
    validate  [--seeds 100] [--out report.json]
    benchmark [--module galaxy] [--runs 25] [--out report.json]
    inspect   --input map.json [--out converted.json]

    Options for generate, validate and benchmark (defaults shown):
      --seed 42 --systems 500 --shape spiral --spacing 12 --radius 1000
      --arms 4 --arm-width 0.65 --curvature 4.6 --inter-arm-fraction 0.14
      --core-fraction 0 --clusters 0 --cluster-fraction 0.35 --cluster-radius 90
      --voids 0 --void-radius 100
    Shapes: {string.Join(", ", Settings.Shapes)}
    Presets (--preset NAME): {string.Join(", ", Presets.Names)}
    Explicit options override the preset in any order. Fractions range from 0 to 1.
    Validation begins at --seed. Benchmarks repeat one seed. Exit 1 on error.
    Inspect prints statistics and optionally saves a current-format snapshot.
    """);
    return 0;
}
try
{
    var opts = new Dictionary<string, string>();
    for (int i = 1; i < args.Length; i += 2)
        if (i + 1 == args.Length || !args[i].StartsWith("--") || args[i+1].StartsWith("--") ||
            string.IsNullOrWhiteSpace(args[i+1]) || !opts.TryAdd(args[i], args[i+1]))
            throw new ArgumentException("Expected unique --option value pairs.");

    string Take(string key, string fallback) => opts.Remove("--" + key, out var v) ? v : fallback;
    int Number(string key, int fallback)
    {
        if (!opts.Remove("--" + key, out var text)) return fallback;
        if (int.TryParse(text, out int n)) return n;
        throw new ArgumentException($"--{key} requires a 32-bit integer.");
    }
    double Real(string key, double fallback)
    {
        if (!opts.Remove("--" + key, out var text)) return fallback;
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n))
            return n;
        throw new ArgumentException($"--{key} requires a finite decimal number.");
    }
    void CheckRemaining()
    {
        if (opts.Count > 0)
            throw new ArgumentException($"Unexpected option for {args[0]}: {opts.Keys.First()}. Use --help.");
    }

    string output = Take("out", "");
    if (args[0] == "inspect")
    {
        string input = Take("input", "");
        if (input == "") throw new ArgumentException("inspect requires --input map.json.");
        CheckRemaining();
        var loaded = Snapshots.Load(input);
        if (output != "") Snapshots.Save(loaded, output);
        var report = new
        {
            loaded.Version, loaded.Settings,
            Systems = loaded.Systems.Length,
            Stars = loaded.Systems.Sum(x => x.Stars.Length),
            Lanes = loaded.Lanes.Length,
            Clusters = loaded.Clusters.Length,
            ClusteredSystems = loaded.Systems.Count(x => x.ClusterId.HasValue),
            Voids = loaded.Voids.Length
        };
        Console.WriteLine(JsonSerializer.Serialize(report, jsonOptions));
        return 0;
    }

    var defaults = new Settings();
    int seed = Number("seed", defaults.Seed);
    if (opts.Remove("--preset", out var preset)) defaults = Presets.Create(preset, seed);
    var s = defaults with
    {
        Seed = seed,
        Systems = Number("systems", defaults.Systems),
        Shape = Take("shape", defaults.Shape),
        Spacing = Real("spacing", defaults.Spacing),
        Radius = Real("radius", defaults.Radius),
        Arms = Number("arms", defaults.Arms),
        ArmWidth = Real("arm-width", defaults.ArmWidth),
        Curvature = Real("curvature", defaults.Curvature),
        InterArmFraction = Real("inter-arm-fraction", defaults.InterArmFraction),
        CoreFraction = Real("core-fraction", defaults.CoreFraction),
        Clusters = Number("clusters", defaults.Clusters),
        ClusterFraction = Real("cluster-fraction", defaults.ClusterFraction),
        ClusterRadius = Real("cluster-radius", defaults.ClusterRadius),
        Voids = Number("voids", defaults.Voids),
        VoidRadius = Real("void-radius", defaults.VoidRadius)
    };
    s.Validate();
    int seeds = args[0] == "validate" ? Number("seeds", 100) : 1;
    int runs = args[0] == "benchmark" ? Number("runs", 25) : 1;
    if (args[0] == "benchmark" && Take("module", "galaxy") != "galaxy")
        throw new ArgumentException("Only the galaxy benchmark is available.");
    CheckRemaining();
    if (seeds is <1 or >100000 || runs is <1 or >10000 || (long)s.Seed + seeds - 1 > int.MaxValue)
        throw new ArgumentException("Check seed range, runs (1..10000) or seeds (1..100000).");
    object result;
    switch (args[0])
    {
        case "generate":
            var map = Generator.Create(s);
            if (output != "")
            {
                Snapshots.Save(map, output);
                Console.WriteLine($"Wrote {output}");
                return 0;
            }
            Checks.Validate(map);
            result = map;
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
    var json=JsonSerializer.Serialize(result,jsonOptions);
    if(output=="") Console.WriteLine(json);
    else {File.WriteAllText(output,json); Console.WriteLine($"Wrote {output}");}
    return 0;
}
catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}

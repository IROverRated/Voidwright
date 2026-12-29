using Voidwright;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
if (args.Length == 0 || args[0] is "--help" or "help")
{
    Console.WriteLine($"""
    Voidwright | Galaxy Lab 0.4 + P2 Economy + P4 Combat + P5 Autonomy + P6 Campaign + P7 Enterprise | snapshot v{Map.CurrentVersion}
    generate  [--out map.json]
    validate  [--seeds 100] [--out report.json]
    benchmark [--module galaxy|economy|combat] [--runs 25] [--out report.json]
    inspect   --input map.json [--out converted.json]
    topology  [--input map.json] [--out report.json]
    simulate  [--scenario minimal|frontier] [--ticks 240] [--seed 42] [--systems 15]
              [--disrupt-tick 0] [--restore-tick 0] [--raid-tick 0] [--trace false]
              [--piracy 0.0] [--events false] [--out report.json]
    combat    [--scenario convoy|skirmish] [--mode continuous|arena] [--ships 45]
              [--seed 42] [--ticks 900] [--out report.json]
    autonomy  [--ticks 300] [--cap 18] [--seed 42] [--systems 15] [--crisis-tick 120]
              [--out report.json]
    campaign  [--seed 42] [--ticks 120] [--systems 15] [--out report.json]
    enterprise [--seed 42] [--ticks 180] [--systems 15] [--out report.json]

    Options for generate, validate, benchmark (--module galaxy) and topology (defaults shown):
      --seed 42 --systems 500 --shape spiral --spacing 12 --radius 1000
      --arms 4 --arm-width 0.65 --curvature 4.6 --inter-arm-fraction 0.14
      --core-fraction 0 --clusters 0 --cluster-fraction 0.35 --cluster-radius 90
      --voids 0 --void-radius 100
      --routing prim --max-lane-length 0 --extra-links 0.25
      --allow-disconnected false --resource-abundance 1.0
    Shapes: {string.Join(", ", Settings.Shapes)}
    Routing: {string.Join(", ", Settings.RoutingModes)}
    Presets (--preset NAME): {string.Join(", ", Presets.Names)}
    Economy scenarios (--scenario NAME): {string.Join(", ", Scenarios.Names)}
    Explicit options override the preset in any order. Fractions range from 0 to 1.
    Validation begins at --seed. Benchmarks repeat one seed. Exit 1 on error.
    Inspect prints system, resource and topology statistics and optionally saves v{Map.CurrentVersion}.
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
    bool Flag(string key, bool fallback)
    {
        if (!opts.Remove("--" + key, out var text)) return fallback;
        if (bool.TryParse(text, out bool b)) return b;
        throw new ArgumentException($"--{key} requires true or false.");
    }
    void CheckRemaining()
    {
        if (opts.Count > 0)
            throw new ArgumentException($"Unexpected option for {args[0]}: {opts.Keys.First()}. Use --help.");
    }

    Settings ParseSettings()
    {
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
            VoidRadius = Real("void-radius", defaults.VoidRadius),
            Routing = Take("routing", defaults.Routing),
            MaxLaneLength = Real("max-lane-length", defaults.MaxLaneLength),
            ExtraLinks = Real("extra-links", defaults.ExtraLinks),
            AllowDisconnected = Flag("allow-disconnected", defaults.AllowDisconnected),
            ResourceAbundance = Real("resource-abundance", defaults.ResourceAbundance)
        };
        s.Validate();
        return s;
    }

    string output = Take("out", "");
    if (args[0] == "combat")
    {
        string scenario = Take("scenario", "convoy");
        string modeStr = Take("mode", "continuous");
        int ships = Number("ships", 45);
        int seed = Number("seed", 42);
        int ticks = Number("ticks", 900);
        CheckRemaining();
        if (ticks is <1 or >50000) throw new ArgumentException("--ticks must be 1..50000.");
        CombatMode cmode = modeStr.ToLowerInvariant() switch
        {
            "continuous" => CombatMode.Continuous,
            "arena" => CombatMode.Arena,
            _ => throw new ArgumentException("Unknown --mode. Choose continuous or arena.")
        };
        CombatWorld cw = scenario switch
        {
            "convoy" => CombatScenarios.ConvoyAmbush(seed, cmode),
            "skirmish" => CombatScenarios.FleetSkirmish(seed, ships, cmode),
            _ => throw new ArgumentException($"Unknown combat scenario '{scenario}'. Choose convoy or skirmish.")
        };
        long start = Stopwatch.GetTimestamp();
        var outcome = CombatEngine.Run(cw, ticks);
        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var combatReport = new
        {
            Outcome = outcome,
            ElapsedMs = Math.Round(elapsedMs, 3),
            TicksPerSecond = elapsedMs > 0 ? Math.Round(outcome.Ticks / (elapsedMs / 1000.0), 1) : 0,
            RecentEvents = cw.Events.TakeLast(10).ToArray()
        };
        var cJson = JsonSerializer.Serialize(combatReport, jsonOptions);
        if (output == "") Console.WriteLine(cJson);
        else { File.WriteAllText(output, cJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "enterprise")
    {
        int seed = Number("seed", 42);
        int ticks = Number("ticks", 180);
        int systems = Number("systems", 15);
        CheckRemaining();
        if (ticks is <1 or >10000) throw new ArgumentException("--ticks must be 1..10000.");

        long start = Stopwatch.GetTimestamp();
        var camp = CampaignEngine.StartNew(seed, systems, hardCap: 18);
        // Grant seed capital (accounted in InitialTotalCredits) to exercise full enterprise expansion
        var pf = PlayerActions.GetPlayerFirm(camp.World.Economy);
        pf.Credits += 12000;
        camp.World.Economy.InitialTotalCredits += 12000;

        EnterpriseActions.CommissionFreighter(camp);
        EnterpriseActions.BuildStation(camp, "mine");
        int builtId = camp.World.Economy.Stations[^1].Id;
        EnterpriseActions.AddStationModule(camp, builtId, "storage");
        EnterpriseActions.AddStationModule(camp, builtId, "production");
        EnterpriseActions.CommissionPatrol(camp);

        for (int i = 0; i < ticks; i++) CampaignEngine.Step(camp);
        PersistenceChecks.Validate(camp.World);
        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var entReport = new
        {
            camp.Seed,
            camp.World.Tick,
            camp.World.CurrentYear,
            Summary = EnterpriseActions.GetSummary(camp),
            MoneyConserved = (camp.World.Economy.LaborPoolCredits + camp.World.Economy.Firms.Sum(f => f.Credits)) == camp.World.Economy.InitialTotalCredits,
            ElapsedMs = Math.Round(elapsedMs, 3)
        };
        var eJson = JsonSerializer.Serialize(entReport, jsonOptions);
        if (output == "") Console.WriteLine(eJson);
        else { File.WriteAllText(output, eJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "campaign")
    {
        int seed = Number("seed", 42);
        int ticks = Number("ticks", 120);
        int systems = Number("systems", 15);
        CheckRemaining();
        if (ticks is <1 or >10000) throw new ArgumentException("--ticks must be 1..10000.");

        long start = Stopwatch.GetTimestamp();
        var camp = CampaignEngine.StartNew(seed, systems, hardCap: 18);
        for (int i = 0; i < ticks / 2; i++) CampaignEngine.Step(camp);

        // Exercise a live tactical encounter and resolve back into the campaign
        var enc = CampaignEngine.StartEncounter(camp, "CLI campaign ambush", raiderCount: 2);
        CombatEngine.Run(enc, 900);
        var (encResult, encSummary) = CampaignEngine.ResolveEncounter(camp);

        for (int i = 0; i < ticks - ticks / 2; i++) CampaignEngine.Step(camp);
        PersistenceChecks.Validate(camp.World);
        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        var campReport = new
        {
            camp.Seed,
            camp.Dossier,
            camp.World.Tick,
            camp.World.CurrentYear,
            EncounterResult = encResult,
            EncounterSummary = encSummary,
            camp.EncountersWon,
            camp.EncountersFled,
            camp.BountiesEarned,
            camp.SuccessionsSurvived,
            IntelKnownSystems = camp.KnownIntel.Count,
            PlayerCredits = PlayerActions.GetPlayerFirm(camp.World.Economy).Credits,
            ActiveCharacters = camp.World.ActiveCharacters.Count,
            camp.World.HardCap,
            MoneyConserved = (camp.World.Economy.LaborPoolCredits + camp.World.Economy.Firms.Sum(f => f.Credits)) == camp.World.Economy.InitialTotalCredits,
            ElapsedMs = Math.Round(elapsedMs, 3)
        };
        var campJson = JsonSerializer.Serialize(campReport, jsonOptions);
        if (output == "") Console.WriteLine(campJson);
        else { File.WriteAllText(output, campJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "autonomy")
    {
        int ticks = Number("ticks", 300);
        int cap = Number("cap", 18);
        int seed = Number("seed", 42);
        int systems = Number("systems", 15);
        int crisisTick = Number("crisis-tick", 120);
        CheckRemaining();
        if (ticks is <1 or >50000 || cap is <4 or >5000)
            throw new ArgumentException("Check --ticks (1..50000) and --cap (4..5000).");

        var aw = AutonomyEngine.Create(seed, cap, systems);
        long start = Stopwatch.GetTimestamp();
        bool crisisFired = false;
        for (int i = 0; i < ticks; i++)
        {
            AutonomyEngine.Step(aw);
            if (!crisisFired && crisisTick > 0 && aw.Tick >= crisisTick && aw.FirmCeoByFirmId.Count > 0)
            {
                int victimCeo = aw.FirmCeoByFirmId.Values.First();
                AutonomyEngine.RemoveLeader(aw, victimCeo, "CLI crisis removal at capacity");
                crisisFired = true;
            }
            PersistenceChecks.Validate(aw);
        }
        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var autoReport = new
        {
            aw.Seed,
            aw.Tick,
            aw.CurrentYear,
            aw.HardCap,
            ActiveCharacters = aw.ActiveCharacters.Count,
            ArchivedCharacters = aw.ArchivedCharacters.Count,
            PendingVacancies = aw.PendingVacancies.Count,
            StatisticalPopulation = aw.StatisticalPop.Sum(b => b.Total),
            aw.PromotionsTotal,
            aw.DeathsTotal,
            aw.CorporateExpansions,
            EconomyDeliveries = aw.Economy.TotalDeliveries,
            MoneyConserved = (aw.Economy.LaborPoolCredits + aw.Economy.Firms.Sum(f => f.Credits)) == aw.Economy.InitialTotalCredits,
            ElapsedMs = Math.Round(elapsedMs, 3),
            RecentHistory = aw.History.TakeLast(10).ToArray()
        };
        var aJson = JsonSerializer.Serialize(autoReport, jsonOptions);
        if (output == "") Console.WriteLine(aJson);
        else { File.WriteAllText(output, aJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "simulate")
    {
        string scenario = Take("scenario", "minimal");
        int ticks = Number("ticks", 240);
        int seed = Number("seed", 42);
        int systems = Number("systems", 15);
        int disruptTick = Number("disrupt-tick", 0);
        int restoreTick = Number("restore-tick", 0);
        int raidTick = Number("raid-tick", 0);
        double attritionRate = Real("attrition-rate", -1);
        bool piracySupplied = opts.ContainsKey("--piracy");
        bool eventsSupplied = opts.ContainsKey("--events");
        double piracyRate = Real("piracy", -1);
        bool events = Flag("events", false);
        bool trace = Flag("trace", false);
        CheckRemaining();
        if (ticks is <1 or >100000)
            throw new ArgumentException("--ticks must be between 1 and 100000.");
        if (disruptTick < 0 || restoreTick < 0 || raidTick < 0)
            throw new ArgumentException("Disruption/restore/raid ticks must be non-negative.");
        if (restoreTick > 0 && disruptTick > 0 && restoreTick <= disruptTick)
            throw new ArgumentException("--restore-tick must be greater than --disrupt-tick.");

        var world = Scenarios.Create(scenario, seed, systems);
        if (piracySupplied)
        {
            if (!double.IsFinite(piracyRate) || piracyRate < 0 || piracyRate > 1)
                throw new ArgumentException("--piracy must be a finite number between 0 and 1.");
            world.PiracyRate = piracyRate;
        }
        if (eventsSupplied) world.EnableGalaxyEvents = events;
        if (attritionRate >= 0)
        {
            if (attritionRate > 1) throw new ArgumentException("--attrition-rate must be between 0 and 1.");
            world.AttritionRate = attritionRate;
        }
        if (disruptTick > 0)
        {
            var lane = scenario == "minimal"
                ? world.Map.Lanes[0]
                : PickCriticalLane(world);
            int? endTick = restoreTick > 0 ? restoreTick : null;
            Simulator.AddDisruption(world, lane.A, lane.B, disruptTick, endTick, "CLI scheduled blockade");
        }

        int checkpointInterval = trace ? Math.Max(1, ticks / 20) : 0;
        bool raidPending = raidTick > 0;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < ticks; i++)
        {
            Simulator.Step(world);
            if (raidPending && world.Tick >= raidTick)
            {
                var loaded = world.Haulers.FirstOrDefault(h => h.CargoQty > 0);
                if (loaded != null)
                {
                    Simulator.InterceptHauler(world, loaded.Id, "CLI scheduled raider interception");
                    raidPending = false;
                }
            }
            EconomyChecks.Reconcile(world);
            if (checkpointInterval > 0 && (world.Tick % checkpointInterval == 0 || i == ticks - 1))
                world.Checkpoints.Add(Simulator.CaptureCheckpoint(world));
        }
        double elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var simReport = EconomyReporting.BuildReport(world, elapsedMs, trace);
        var simJson = JsonSerializer.Serialize(simReport, jsonOptions);
        if (output == "") Console.WriteLine(simJson);
        else { File.WriteAllText(output, simJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "inspect")
    {
        string input = Take("input", "");
        if (input == "") throw new ArgumentException("inspect requires --input map.json.");
        CheckRemaining();
        var loaded = Snapshots.Load(input);
        if (output != "") Snapshots.Save(loaded, output);
        var bodies = loaded.Systems.Where(x => x.Bodies != null).SelectMany(x => x.Bodies!).ToArray();
        var withRes = loaded.Systems.Where(x => x.Resources != null).ToArray();
        var topo = Topology.Analyze(loaded);
        var report = new
        {
            loaded.Version,
            loaded.Settings,
            Systems = loaded.Systems.Length,
            Stars = loaded.Systems.Sum(x => x.Stars.Length),
            MultiStarSystems = loaded.Systems.Count(x => x.Stars.Length > 1),
            Bodies = bodies.Length,
            Planets = loaded.Systems.Sum(x => x.Planets),
            Belts = bodies.Count(b => b.Kind == "belt"),
            HabitableWorlds = bodies.Count(b => b.Habitability >= 0.4),
            Lanes = loaded.Lanes.Length,
            LanesByKind = loaded.Lanes.GroupBy(l => l.Kind).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            Clusters = loaded.Clusters.Length,
            ClusteredSystems = loaded.Systems.Count(x => x.ClusterId.HasValue),
            Voids = loaded.Voids.Length,
            MeanResources = withRes.Length == 0 ? null : new
            {
                Metals = Math.Round(withRes.Average(x => x.Resources!.Metals), 1),
                Hydrogen = Math.Round(withRes.Average(x => x.Resources!.Hydrogen), 1),
                RareMinerals = Math.Round(withRes.Average(x => x.Resources!.RareMinerals), 1),
                Organics = Math.Round(withRes.Average(x => x.Resources!.Organics), 1)
            },
            Topology = topo.Summary
        };
        Console.WriteLine(JsonSerializer.Serialize(report, jsonOptions));
        return 0;
    }

    if (args[0] == "topology")
    {
        string input = Take("input", "");
        Map target;
        if (input != "")
        {
            CheckRemaining();
            target = Snapshots.Load(input);
        }
        else
        {
            var cfg = ParseSettings();
            CheckRemaining();
            target = Generator.Create(cfg);
            Checks.Validate(target);
        }
        var topoReport = new
        {
            target.Version,
            target.Settings,
            Topology = Topology.Analyze(target).Summary
        };
        var topoJson = JsonSerializer.Serialize(topoReport, jsonOptions);
        if (output == "") Console.WriteLine(topoJson);
        else { File.WriteAllText(output, topoJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "benchmark" && opts.TryGetValue("--module", out var modPeek) && modPeek == "economy")
    {
        opts.Remove("--module");
        string scenario = Take("scenario", "frontier");
        int ticks = Number("ticks", 300);
        int seed = Number("seed", 42);
        int systems = Number("systems", 15);
        int runs = Number("runs", 25);
        int haulerCap = Number("hauler-cap", 80);
        int targetHaulers = Number("target-haulers", 0);
        CheckRemaining();
        if (runs is <1 or >1000 || ticks is <1 or >100000 || haulerCap is <0 or >10000 || targetHaulers is <0 or >10000)
            throw new ArgumentException("Check runs (1..1000), ticks (1..100000), hauler-cap (0..10000) or target-haulers (0..10000).");

        for (int i = 0; i < 3; i++)
        {
            var warm = Scenarios.Create(scenario, seed, systems, individualHaulerCap: haulerCap, targetHaulers: targetHaulers);
            Simulator.Run(warm, ticks, verifyEveryTick: false);
        }
        double[] ms = new double[runs];
        long bytes = 0;
        int deliveries = 0;
        for (int i = 0; i < runs; i++)
        {
            var world = Scenarios.Create(scenario, seed, systems, individualHaulerCap: haulerCap, targetHaulers: targetHaulers);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            Simulator.Run(world, ticks, verifyEveryTick: false);
            ms[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            EconomyChecks.Reconcile(world);
            deliveries = world.TotalDeliveries;
        }
        var sorted = ms.Order().ToArray();
        double median = (sorted[(runs - 1) / 2] + sorted[runs / 2]) / 2;
        var benchRes = new
        {
            Module = "economy",
            Scenario = scenario,
            Seed = seed,
            Systems = systems,
            Ticks = ticks,
            Runtime = Environment.Version.ToString(),
            CPU = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
            Runs = runs,
            Warmup = 3,
            MedianMs = Math.Round(median, 3),
            P95Ms = Math.Round(sorted[(int)Math.Ceiling(.95 * runs) - 1], 3),
            MedianTicksPerSecond = median > 0 ? Math.Round(ticks / (median / 1000.0), 1) : 0,
            MeanAllocatedBytes = bytes / runs,
            HaulerCap = haulerCap,
            TargetHaulers = targetHaulers,
            Deliveries = deliveries,
            SamplesMs = ms
        };
        var benchJson = JsonSerializer.Serialize(benchRes, jsonOptions);
        if (output == "") Console.WriteLine(benchJson);
        else { File.WriteAllText(output, benchJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    if (args[0] == "benchmark" && opts.TryGetValue("--module", out var modPeek2) && modPeek2 == "combat")
    {
        opts.Remove("--module");
        int ships = Number("ships", 45);
        int ticks = Number("ticks", 600);
        int seed = Number("seed", 42);
        int runs = Number("runs", 10);
        CheckRemaining();
        if (runs is <1 or >500 || ticks is <1 or >20000)
            throw new ArgumentException("Check runs (1..500) or ticks (1..20000).");

        for (int i = 0; i < 2; i++) CombatEngine.Run(CombatScenarios.FleetSkirmish(seed, ships), ticks);
        double[] ms = new double[runs];
        long bytes = 0;
        CombatOutcome? last = null;
        for (int i = 0; i < runs; i++)
        {
            var cw = CombatScenarios.FleetSkirmish(seed, ships);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            last = CombatEngine.Run(cw, ticks);
            ms[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var sorted = ms.Order().ToArray();
        double median = (sorted[(runs - 1) / 2] + sorted[runs / 2]) / 2;
        var benchRes = new
        {
            Module = "combat",
            Ships = ships,
            Seed = seed,
            TicksRun = last?.Ticks ?? ticks,
            Runtime = Environment.Version.ToString(),
            CPU = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
            Runs = runs,
            Warmup = 2,
            MedianMs = Math.Round(median, 3),
            P95Ms = Math.Round(sorted[(int)Math.Ceiling(.95 * runs) - 1], 3),
            MeanAllocatedBytes = bytes / runs,
            OutcomeHash = last?.OutcomeHash,
            SamplesMs = ms
        };
        var benchJson = JsonSerializer.Serialize(benchRes, jsonOptions);
        if (output == "") Console.WriteLine(benchJson);
        else { File.WriteAllText(output, benchJson); Console.WriteLine($"Wrote {output}"); }
        return 0;
    }

    var s = ParseSettings();
    int seeds = args[0] == "validate" ? Number("seeds", 100) : 1;
    int runsVal = args[0] == "benchmark" ? Number("runs", 25) : 1;
    if (args[0] == "benchmark" && Take("module", "galaxy") != "galaxy")
        throw new ArgumentException("Available benchmark modules: galaxy, economy, combat.");
    CheckRemaining();
    if (seeds is <1 or >100000 || runsVal is <1 or >10000 || (long)s.Seed + seeds - 1 > int.MaxValue)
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
            double[] ms=new double[runsVal];
            long bytes=0;
            for(int i=0;i<runsVal;i++)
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
                Runs=runsVal,Warmup=5,MedianMs=(sorted[(runsVal-1)/2]+sorted[runsVal/2])/2,P95Ms=sorted[(int)Math.Ceiling(.95*runsVal)-1],
                MeanAllocatedBytes=bytes/runsVal,SamplesMs=ms};
            break;
        default: throw new ArgumentException("Unknown command. Use --help.");
    }
    var json=JsonSerializer.Serialize(result,jsonOptions);
    if(output=="") Console.WriteLine(json);
    else {File.WriteAllText(output,json); Console.WriteLine($"Wrote {output}");}
    return 0;
}
catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}

static Lane PickCriticalLane(EconomyWorld world)
{
    var refinery = world.Stations.FirstOrDefault(st => st.Role == "refinery") ?? world.Stations[0];
    var incident = world.Map.Lanes.FirstOrDefault(l => l.A == refinery.SystemId || l.B == refinery.SystemId);
    return incident ?? world.Map.Lanes[0];
}

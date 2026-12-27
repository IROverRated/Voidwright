namespace Voidwright.Economy;

public static class Scenarios
{
    public static readonly string[] Names = ["minimal", "frontier"];

    public static EconomyWorld Create(string name, int seed = 42, int systems = 15, string shape = "spiral") => name switch
    {
        "minimal" => MinimalCycle(seed),
        "frontier" => FrontierEconomy(Generator.Create(BuildFrontierSettings(seed, systems, shape))),
        _ => throw new ArgumentException($"Unknown economy scenario '{name}'. Choose {string.Join(", ", Names)}.")
    };

    public static Settings BuildFrontierSettings(int seed, int systems, string shape = "spiral")
    {
        int clamped = Math.Clamp(systems, 6, 500);
        double radius = clamped <= 30 ? 450 : Math.Min(1100, Math.Round(360 + Math.Sqrt(clamped) * 36));
        double spacing = clamped <= 60 ? 20 : 14;
        return new Settings(
            Seed: seed,
            Systems: clamped,
            Shape: shape,
            Spacing: spacing,
            Radius: radius,
            Routing: "delaunay",
            ExtraLinks: 0.35);
    }

    // Exact P2 baseline: Ore, a Mine, a Hauler, a Refinery (2 Ore -> 1 Metal), a Fuel Depot and a Buyer.
    public static EconomyWorld MinimalCycle(int seed = 42)
    {
        var cfg = new Settings(Seed: seed, Systems: 3, Spacing: 12, Radius: 300, Routing: "prim");
        var systems = new[]
        {
            new StarSystem(0, -110, 0, [new Star("K")], 2, 85, null, "Iron Ridge"),
            new StarSystem(1, 0, 0, [new Star("G")], 3, 50, null, "Foundry Hub"),
            new StarSystem(2, 110, 0, [new Star("F")], 4, 25, null, "Meridian Market")
        };
        var lanes = new[] { new Lane(0, 1, "lane"), new Lane(1, 2, "lane") };
        var map = new Map(Map.CurrentVersion, cfg, systems, lanes, [], []);
        Checks.Validate(map);

        var world = new EconomyWorld
        {
            ScenarioName = "minimal",
            Seed = seed,
            Map = map,
            LaborPoolCredits = 4000,
            FuelUnitsPerDistance = 0.015
        };

        var miningFirm = AddFirm(world, "Ridge Mining Co.", "mining", 3000);
        var refiningFirm = AddFirm(world, "Foundry Prime Corp.", "refining", 6000);
        var logisticsFirm = AddFirm(world, "Kestrel Freight", "logistics", 5000);
        var buyerFirm = AddFirm(world, "Meridian Civic Authority", "civic", 12000);

        var mine = AddStation(world, "Iron Ridge Mine", systemId: 0, ownerFirmId: miningFirm.Id, role: "mine");
        SetCap(mine, Commodity.Ore, 120);
        SeedStock(world, mine, Commodity.Ore, 40);
        mine.Production.Add(new ProductionRule
        {
            Name = "Ore Extraction",
            Inputs = [],
            Outputs = [new(Commodity.Ore, 4)],
            TicksPerCycle = 3,
            OperatingWage = 6
        });

        var refinery = AddStation(world, "Foundry Prime Refinery", systemId: 1, ownerFirmId: refiningFirm.Id, role: "refinery");
        SetCap(refinery, Commodity.Ore, 120);
        SetCap(refinery, Commodity.Metal, 100);
        SetCap(refinery, Commodity.Fuel, 120);
        SeedStock(world, refinery, Commodity.Ore, 12);
        SeedStock(world, refinery, Commodity.Metal, 6);
        SeedStock(world, refinery, Commodity.Fuel, 80);
        refinery.Production.Add(new ProductionRule
        {
            Name = "Ore Smelting",
            Inputs = [new(Commodity.Ore, 2)],
            Outputs = [new(Commodity.Metal, 1)],
            TicksPerCycle = 3,
            OperatingWage = 8
        });
        refinery.Production.Add(new ProductionRule
        {
            Name = "Hydrogen Cracking",
            Inputs = [],
            Outputs = [new(Commodity.Fuel, 3)],
            TicksPerCycle = 4,
            OperatingWage = 4
        });

        var buyer = AddStation(world, "Meridian Exchange", systemId: 2, ownerFirmId: buyerFirm.Id, role: "buyer");
        SetCap(buyer, Commodity.Metal, 80);
        SeedStock(world, buyer, Commodity.Metal, 6);
        buyer.Demands.Add(new DemandRule
        {
            Commodity = Commodity.Metal,
            TargetStock = 40,
            ConsumePerCycle = 2,
            TicksPerCycle = 5
        });

        AddHauler(world, "MV Kestrel-1", logisticsFirm.Id, startSystemId: 1, cargoCap: 16, fuel: 50, fuelCap: 60, speed: 40);

        FinalizeInitialMoney(world);
        EconomyChecks.Reconcile(world);
        return world;
    }

    // Competing firms, full multi-tier supply chain (Ore->Metal->HullParts, RareOre+Metal->Electronics, Fuel, Supplies)
    // placed directly onto any generated Voidwright Map using its real regional resources and topology hubs.
    public static EconomyWorld FrontierEconomy(Map map)
    {
        Checks.Validate(map);
        var topo = Topology.Analyze(map);
        if (map.Systems.Length < 4)
            throw new ArgumentException("Frontier economy requires at least 4 systems.");

        var world = new EconomyWorld
        {
            ScenarioName = "frontier",
            Seed = map.Settings.Seed,
            Map = map,
            LaborPoolCredits = 25000,
            FuelUnitsPerDistance = 0.012
        };

        var ironCorp = AddFirm(world, "Aegis Extraction", "mining", 15000);
        var fuelCorp = AddFirm(world, "Helios Gasworks", "mining", 15000);
        var forgeCorp = AddFirm(world, "Vulcan Foundries", "refining", 22000);
        var techCorp = AddFirm(world, "Vector Components", "refining", 24000);
        var freightA = AddFirm(world, "Meridian Lines", "logistics", 18000);
        var freightB = AddFirm(world, "Vanguard Haulage", "logistics", 18000);
        var civic = AddFirm(world, "Sector Trade Directorate", "civic", 45000);

        // Pick systems from the largest connected component ranked by resource richness & hub centrality
        int largestComp = topo.ComponentBySystem
            .GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .First().Key;
        var pool = map.Systems.Where(s => topo.ComponentBySystem[s.Id] == largestComp).ToList();
        if (pool.Count < 4) pool = map.Systems.ToList();

        var used = new HashSet<int>();
        StarSystem PickBest(Func<StarSystem, double> score)
        {
            var chosen = pool.Where(s => !used.Contains(s.Id))
                .OrderByDescending(score).ThenBy(s => s.Id).FirstOrDefault()
                ?? pool.OrderByDescending(score).ThenBy(s => s.Id).First();
            used.Add(chosen.Id);
            return chosen;
        }

        var hubA = PickBest(s => topo.Centrality[s.Id] * 100 + (s.Resources?.Organics ?? 0));
        var hubB = PickBest(s => topo.Centrality[s.Id] * 80 + (s.Resources?.Metals ?? 0));
        var mineSys1 = PickBest(s => s.Resources?.Metals ?? s.Ore);
        var mineSys2 = PickBest(s => s.Resources?.RareMinerals ?? s.Ore);
        var fuelSys = PickBest(s => s.Resources?.Hydrogen ?? 50);
        var forgeSys = PickBest(s => topo.Centrality[s.Id] * 60 + (s.Resources?.Metals ?? 40));
        var agriSys = PickBest(s => s.Resources?.Organics ?? 40);

        // 1. Iron Mine
        var mine1 = AddStation(world, $"{Label(mineSys1)} Mine", mineSys1.Id, ironCorp.Id, "mine");
        SetCap(mine1, Commodity.Ore, 180);
        SeedStock(world, mine1, Commodity.Ore, 60);
        mine1.Production.Add(new ProductionRule
        {
            Name = "Deep Ore Extraction",
            Outputs = [new(Commodity.Ore, 5)],
            TicksPerCycle = 3,
            OperatingWage = 7
        });

        // 2. Rare Ore Mine
        var mine2 = AddStation(world, $"{Label(mineSys2)} Rare Pit", mineSys2.Id, ironCorp.Id, "mine");
        SetCap(mine2, Commodity.RareOre, 140);
        SetCap(mine2, Commodity.Ore, 120);
        SeedStock(world, mine2, Commodity.RareOre, 36);
        SeedStock(world, mine2, Commodity.Ore, 30);
        mine2.Production.Add(new ProductionRule
        {
            Name = "Rare Mineral Mining",
            Outputs = [new(Commodity.RareOre, 3), new(Commodity.Ore, 2)],
            TicksPerCycle = 4,
            OperatingWage = 9
        });

        // 3. Fuel Depot
        var depot = AddStation(world, $"{Label(fuelSys)} Fuel Works", fuelSys.Id, fuelCorp.Id, "fuel_depot");
        SetCap(depot, Commodity.Fuel, 240);
        SeedStock(world, depot, Commodity.Fuel, 120);
        depot.Production.Add(new ProductionRule
        {
            Name = "Hydrogen Refining",
            Outputs = [new(Commodity.Fuel, 6)],
            TicksPerCycle = 3,
            OperatingWage = 6
        });

        // 4. Refinery (Ore + Fuel -> Metal)
        var refinery = AddStation(world, $"{Label(forgeSys)} Refinery", forgeSys.Id, forgeCorp.Id, "refinery");
        SetCap(refinery, Commodity.Ore, 160);
        SetCap(refinery, Commodity.Fuel, 120);
        SetCap(refinery, Commodity.Metal, 140);
        SeedStock(world, refinery, Commodity.Ore, 24);
        SeedStock(world, refinery, Commodity.Fuel, 40);
        SeedStock(world, refinery, Commodity.Metal, 18);
        refinery.Production.Add(new ProductionRule
        {
            Name = "Industrial Smelting",
            Inputs = [new(Commodity.Ore, 2), new(Commodity.Fuel, 1)],
            Outputs = [new(Commodity.Metal, 2)],
            TicksPerCycle = 4,
            OperatingWage = 10
        });

        // 5. Component & Electronics Factory
        var factory = AddStation(world, $"{Label(hubB)} Fabricator", hubB.Id, techCorp.Id, "factory");
        SetCap(factory, Commodity.Metal, 120);
        SetCap(factory, Commodity.RareOre, 100);
        SetCap(factory, Commodity.Fuel, 100);
        SetCap(factory, Commodity.HullParts, 100);
        SetCap(factory, Commodity.Electronics, 100);
        SeedStock(world, factory, Commodity.Metal, 18);
        SeedStock(world, factory, Commodity.RareOre, 12);
        SeedStock(world, factory, Commodity.Fuel, 30);
        SeedStock(world, factory, Commodity.HullParts, 10);
        SeedStock(world, factory, Commodity.Electronics, 10);
        factory.Production.Add(new ProductionRule
        {
            Name = "Hull Assembly",
            Inputs = [new(Commodity.Metal, 2), new(Commodity.Fuel, 1)],
            Outputs = [new(Commodity.HullParts, 1)],
            TicksPerCycle = 5,
            OperatingWage = 12
        });
        factory.Production.Add(new ProductionRule
        {
            Name = "Electronics Fab",
            Inputs = [new(Commodity.RareOre, 1), new(Commodity.Metal, 1)],
            Outputs = [new(Commodity.Electronics, 1)],
            TicksPerCycle = 5,
            OperatingWage = 14
        });

        // 6. Agri Habitat (Supplies)
        var agri = AddStation(world, $"{Label(agriSys)} Habitat", agriSys.Id, fuelCorp.Id, "mine");
        SetCap(agri, Commodity.Supplies, 160);
        SeedStock(world, agri, Commodity.Supplies, 50);
        agri.Production.Add(new ProductionRule
        {
            Name = "Hydroponics Harvest",
            Outputs = [new(Commodity.Supplies, 4)],
            TicksPerCycle = 4,
            OperatingWage = 6
        });

        // 7. Primary Civic Shipyard / Market Buyer
        var buyer = AddStation(world, $"{Label(hubA)} Exchange", hubA.Id, civic.Id, "buyer");
        SetCap(buyer, Commodity.Metal, 100);
        SetCap(buyer, Commodity.HullParts, 80);
        SetCap(buyer, Commodity.Electronics, 80);
        SetCap(buyer, Commodity.Supplies, 100);
        SetCap(buyer, Commodity.Fuel, 140);
        SeedStock(world, buyer, Commodity.Metal, 14);
        SeedStock(world, buyer, Commodity.HullParts, 8);
        SeedStock(world, buyer, Commodity.Electronics, 8);
        SeedStock(world, buyer, Commodity.Supplies, 18);
        SeedStock(world, buyer, Commodity.Fuel, 60);
        buyer.Demands.Add(new DemandRule { Commodity = Commodity.Metal, TargetStock = 45, ConsumePerCycle = 2, TicksPerCycle = 6 });
        buyer.Demands.Add(new DemandRule { Commodity = Commodity.HullParts, TargetStock = 30, ConsumePerCycle = 1, TicksPerCycle = 7 });
        buyer.Demands.Add(new DemandRule { Commodity = Commodity.Electronics, TargetStock = 30, ConsumePerCycle = 1, TicksPerCycle = 8 });
        buyer.Demands.Add(new DemandRule { Commodity = Commodity.Supplies, TargetStock = 50, ConsumePerCycle = 2, TicksPerCycle = 5 });
        buyer.Demands.Add(new DemandRule { Commodity = Commodity.Fuel, TargetStock = 70, ConsumePerCycle = 2, TicksPerCycle = 7 });

        // Competing independent logistics haulers (deliberate interstellar pacing)
        AddHauler(world, "ML-1 Aurora", freightA.Id, hubA.Id, cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        AddHauler(world, "ML-2 Borealis", freightA.Id, forgeSys.Id, cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        AddHauler(world, "VH-1 Titan", freightB.Id, mineSys1.Id, cargoCap: 22, fuel: 75, fuelCap: 95, speed: 18);
        AddHauler(world, "VH-2 Nomad", freightB.Id, fuelSys.Id, cargoCap: 16, fuel: 80, fuelCap: 100, speed: 24);

        // Satellite stations: ~1 per 6 systems beyond the 7-station core
        // chain, so the galaxy is a living economy, not a ghost town.
        // Deterministic: unused pool systems ranked by resource score,
        // roles rotate.
        int targetStations = Math.Max(7, (int)Math.Ceiling(map.Systems.Length / 6.0));
        var satelliteRoles = new (string role, Func<StarSystem, double> score, Action<Station> setup)[]
        {
            ("mine", s => s.Resources?.Metals ?? s.Ore, st => { SetCap(st, Commodity.Ore, 160); SeedStock(world, st, Commodity.Ore, 40); st.Production.Add(new ProductionRule { Name = "Ore Extraction", Outputs = [new(Commodity.Ore, 4)], TicksPerCycle = 3, OperatingWage = 7 }); }),
            ("fuel_depot", s => s.Resources?.Hydrogen ?? 50, st => { SetCap(st, Commodity.Fuel, 220); SeedStock(world, st, Commodity.Fuel, 90); st.Production.Add(new ProductionRule { Name = "Hydrogen Refining", Outputs = [new(Commodity.Fuel, 5)], TicksPerCycle = 3, OperatingWage = 6 }); }),
            ("mine", s => s.Resources?.Organics ?? 40, st => { SetCap(st, Commodity.Supplies, 150); SeedStock(world, st, Commodity.Supplies, 40); st.Production.Add(new ProductionRule { Name = "Hydroponics Harvest", Outputs = [new(Commodity.Supplies, 4)], TicksPerCycle = 4, OperatingWage = 6 }); }),
            ("buyer", s => topo.Centrality[s.Id] * 60, st => { SetCap(st, Commodity.Metal, 90); SetCap(st, Commodity.Fuel, 120); SetCap(st, Commodity.Supplies, 90); SeedStock(world, st, Commodity.Metal, 12); SeedStock(world, st, Commodity.Fuel, 50); SeedStock(world, st, Commodity.Supplies, 15); st.Demands.Add(new DemandRule { Commodity = Commodity.Metal, TargetStock = 40, ConsumePerCycle = 2, TicksPerCycle = 6 }); st.Demands.Add(new DemandRule { Commodity = Commodity.Fuel, TargetStock = 60, ConsumePerCycle = 2, TicksPerCycle = 7 }); }),
        };
        int satIdx = 0;
        while (world.Stations.Count < targetStations)
        {
            var (role, score, setup) = satelliteRoles[satIdx % satelliteRoles.Length];
            var sys = pool.Where(s => !used.Contains(s.Id)).OrderByDescending(score).ThenBy(s => s.Id).FirstOrDefault();
            if (sys == null) break;
            used.Add(sys.Id);
            var owner = role == "buyer" ? civic : role == "fuel_depot" ? fuelCorp : ironCorp;
            var st = AddStation(world, $"{Label(sys)} {role switch { "mine" => "Outpost", "fuel_depot" => "Fuel Works", "buyer" => "Exchange", _ => "Station" }}", sys.Id, owner.Id, role);
            setup(st);
            satIdx++;
        }

        // Extra haulers: ~1 per 10 systems (the galaxy is the simulation;
        // a handful of haulers cannot keep it moving).
        int targetHaulers = Math.Clamp(map.Systems.Length / 10, 4, 60);
        var stationSystems = world.Stations.Select(st => st.SystemId).ToArray();
        for (int hi = world.Haulers.Count; hi < targetHaulers; hi++)
        {
            var owner = hi % 2 == 0 ? freightA : freightB;
            AddHauler(world, $"{owner.Name.Split(' ')[0]}-{hi + 1}", owner.Id, stationSystems[hi % stationSystems.Length], cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        }

        FinalizeInitialMoney(world);
        EconomyChecks.Reconcile(world);
        return world;
    }

    static string Label(StarSystem s) => string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;

    static Firm AddFirm(EconomyWorld world, string name, string kind, long credits)
    {
        var f = new Firm { Id = world.Firms.Count, Name = name, Kind = kind, Credits = credits };
        world.Firms.Add(f);
        return f;
    }

    static Station AddStation(EconomyWorld world, string name, int systemId, int ownerFirmId, string role)
    {
        var st = new Station { Id = world.Stations.Count, Name = name, SystemId = systemId, OwnerFirmId = ownerFirmId, Role = role };
        world.Stations.Add(st);
        return st;
    }

    static void SetCap(Station st, Commodity c, int cap) => st.Capacity[c] = cap;

    static void SeedStock(EconomyWorld world, Station st, Commodity c, int qty)
    {
        st.Stock[c] = st.GetStock(c) + qty;
        world.Inventory.Founding[c] += qty;
    }

    static Hauler AddHauler(EconomyWorld world, string name, int ownerFirmId, int startSystemId,
        int cargoCap, int fuel, int fuelCap, double speed)
    {
        var h = new Hauler
        {
            Id = world.Haulers.Count,
            Name = name,
            OwnerFirmId = ownerFirmId,
            CurrentSystemId = startSystemId,
            CargoCapacity = cargoCap,
            Fuel = fuel,
            FuelCapacity = fuelCap,
            Speed = speed
        };
        world.Inventory.Founding[Commodity.Fuel] += fuel;
        world.Haulers.Add(h);
        return h;
    }

    static void FinalizeInitialMoney(EconomyWorld world)
    {
        world.InitialTotalCredits = world.LaborPoolCredits + world.Firms.Sum(f => f.Credits);
    }
}

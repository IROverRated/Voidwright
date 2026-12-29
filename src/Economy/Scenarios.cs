namespace Voidwright.Economy;

public static class Scenarios
{
    public static readonly string[] Names = ["minimal", "frontier"];

    public static EconomyWorld Create(string name, int seed = 42, int systems = 15, string shape = "spiral", int individualHaulerCap = 80, int targetHaulers = 0) => name switch
    {
        "minimal" => MinimalCycle(seed),
        "frontier" => FrontierEconomy(Generator.Create(BuildFrontierSettings(seed, systems, shape)), individualHaulerCap, targetHaulers),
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
        mine.Production.Add(Recipes.Create("Ore Extraction"));

        var refinery = AddStation(world, "Foundry Prime Refinery", systemId: 1, ownerFirmId: refiningFirm.Id, role: "refinery");
        SetCap(refinery, Commodity.Ore, 120);
        SetCap(refinery, Commodity.Metal, 100);
        SetCap(refinery, Commodity.Fuel, 120);
        SeedStock(world, refinery, Commodity.Ore, 12);
        SeedStock(world, refinery, Commodity.Metal, 6);
        SeedStock(world, refinery, Commodity.Fuel, 80);
        refinery.Production.Add(Recipes.Create("Ore Smelting"));
        refinery.Production.Add(Recipes.Create("Hydrogen Cracking"));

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

        Reserves.Derive(world);
        FinalizeInitialMoney(world);
        EconomyChecks.Reconcile(world);
        return world;
    }

    // Competing firms, full multi-tier supply chain (Ore->Metal->HullParts, RareOre+Metal->Electronics, Fuel, Supplies)
    // placed directly onto any generated Voidwright Map using its real regional resources and topology hubs.
    public static EconomyWorld FrontierEconomy(Map map, int individualHaulerCap = 80, int targetHaulers = 0)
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

        // Slice 4: three factions, neutral relations by default (0 tariff,
        // no embargo) so existing frontier baselines stay healthy.
        // Faction ids start at 1; 0 remains neutral/independent.
        var hegemony = AddFaction(world, "Core Hegemony", "CORE");
        var syndicate = AddFaction(world, "Rim Syndicate", "RIM");
        var guilds = AddFaction(world, "Free Guilds", "GUILD");
        ironCorp.FactionId = hegemony.Id;
        fuelCorp.FactionId = syndicate.Id;
        forgeCorp.FactionId = hegemony.Id;
        techCorp.FactionId = guilds.Id;
        freightA.FactionId = hegemony.Id;
        freightB.FactionId = syndicate.Id;
        civic.FactionId = guilds.Id;
        foreach (var (a, b) in new[] { (hegemony.Id, syndicate.Id), (hegemony.Id, guilds.Id), (syndicate.Id, guilds.Id) })
            world.FactionRelations.Add(new FactionRelation { FactionAId = a, FactionBId = b });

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
        var mineSys1 = PickBest(s => s.Resources?.Metals ?? s.Ore);
        var mineSys2 = PickBest(s => s.Resources?.RareMinerals ?? s.Ore);
        var fuelSys = PickBest(s => s.Resources?.Hydrogen ?? 50);
        var agriSys = PickBest(s => s.Resources?.Organics ?? 40);

        // 1. Iron Mine
        var mine1 = AddStation(world, $"{Label(mineSys1)} Mine", mineSys1.Id, ironCorp.Id, "mine");
        SetCap(mine1, Commodity.Ore, 180);
        SeedStock(world, mine1, Commodity.Ore, 60);
        mine1.Production.Add(Recipes.Create("Deep Ore Extraction"));

        // 2. Rare Ore Mine
        var mine2 = AddStation(world, $"{Label(mineSys2)} Rare Pit", mineSys2.Id, ironCorp.Id, "mine");
        SetCap(mine2, Commodity.RareOre, 140);
        SetCap(mine2, Commodity.Ore, 120);
        SeedStock(world, mine2, Commodity.RareOre, 36);
        SeedStock(world, mine2, Commodity.Ore, 30);
        mine2.Production.Add(Recipes.Create("Rare Mineral Mining"));

        // 3. Fuel Depot
        var depot = AddStation(world, $"{Label(fuelSys)} Fuel Works", fuelSys.Id, fuelCorp.Id, "fuel_depot");
        SetCap(depot, Commodity.Fuel, 240);
        SeedStock(world, depot, Commodity.Fuel, 120);
        depot.Production.Add(Recipes.Create("Hydrogen Refining"));

        // 4. Refinery (Ore + Fuel -> Metal), co-located with the iron mine
        // so the local mine -> refinery loop is visible before haulers move.
        var refinery = AddStation(world, $"{Label(mineSys1)} Refinery", mineSys1.Id, forgeCorp.Id, "refinery");
        SetCap(refinery, Commodity.Ore, 160);
        SetCap(refinery, Commodity.Fuel, 120);
        SetCap(refinery, Commodity.Metal, 140);
        SeedStock(world, refinery, Commodity.Ore, 24);
        SeedStock(world, refinery, Commodity.Fuel, 40);
        SeedStock(world, refinery, Commodity.Metal, 18);
        refinery.Production.Add(Recipes.Create("Industrial Smelting"));

        // 5. Component & Electronics Factory, in the refinery's system.
        var factory = AddStation(world, $"{Label(mineSys1)} Fabricator", mineSys1.Id, techCorp.Id, "factory");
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
        factory.Production.Add(Recipes.Create("Hull Assembly"));
        factory.Production.Add(Recipes.Create("Electronics Fab"));

        // 6. Agri Habitat (Supplies)
        var agri = AddStation(world, $"{Label(agriSys)} Habitat", agriSys.Id, fuelCorp.Id, "mine");
        SetCap(agri, Commodity.Supplies, 160);
        SeedStock(world, agri, Commodity.Supplies, 50);
        agri.Production.Add(Recipes.Create("Hydroponics Harvest"));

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

        // 8. Shipyard: builds replacement haulers from physical inputs
        // (HullParts, Electronics, Metal, Fuel) plus firm credits.
        var shipyard = AddStation(world, $"{Label(hubA)} Shipyard", hubA.Id, civic.Id, "shipyard");
        SetCap(shipyard, Commodity.HullParts, 100);
        SetCap(shipyard, Commodity.Electronics, 100);
        SetCap(shipyard, Commodity.Metal, 100);
        SetCap(shipyard, Commodity.Fuel, 200);
        SeedStock(world, shipyard, Commodity.HullParts, 10);
        SeedStock(world, shipyard, Commodity.Electronics, 10);
        SeedStock(world, shipyard, Commodity.Metal, 18);
        SeedStock(world, shipyard, Commodity.Fuel, 60);
        // Buy demands so haulers deliver construction inputs to the yard.
        shipyard.Demands.Add(new DemandRule { Commodity = Commodity.HullParts, TargetStock = 20, ConsumePerCycle = 1, TicksPerCycle = 20, AccumulateOnly = true });
        shipyard.Demands.Add(new DemandRule { Commodity = Commodity.Electronics, TargetStock = 20, ConsumePerCycle = 1, TicksPerCycle = 20, AccumulateOnly = true });
        shipyard.Demands.Add(new DemandRule { Commodity = Commodity.Metal, TargetStock = 30, ConsumePerCycle = 1, TicksPerCycle = 20, AccumulateOnly = true });
        // Attrition is opt-in (CLI --attrition-rate / world.AttritionRate)
        // so default runs keep exact fleet-count invariants.

        // Freight depots: give each logistics firm a home station holding
        // construction inputs, so a firm that accumulates >3x capital can
        // actually expand (Slice 2) instead of being input-blocked forever.
        foreach (var freight in new[] { freightA, freightB })
        {
            var depotSt = AddStation(world, $"{Label(hubA)} {freight.Name} Depot", hubA.Id, freight.Id, "depot");
            SetCap(depotSt, Commodity.Metal, 100); SetCap(depotSt, Commodity.HullParts, 100); SetCap(depotSt, Commodity.Fuel, 120);
            SeedStock(world, depotSt, Commodity.Metal, 10); SeedStock(world, depotSt, Commodity.HullParts, 10); SeedStock(world, depotSt, Commodity.Fuel, 30);
        }

        // Competing independent logistics haulers (deliberate interstellar pacing)
        AddHauler(world, "ML-1 Aurora", freightA.Id, hubA.Id, cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        AddHauler(world, "ML-2 Borealis", freightA.Id, mineSys2.Id, cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        AddHauler(world, "VH-1 Titan", freightB.Id, mineSys1.Id, cargoCap: 22, fuel: 75, fuelCap: 95, speed: 18);
        AddHauler(world, "VH-2 Nomad", freightB.Id, fuelSys.Id, cargoCap: 16, fuel: 80, fuelCap: 100, speed: 24);

        // Population: every system in the largest connected component gets
        // a resource-matched cluster, so no connected system is a ghost
        // town. Extraction is always paired with a local consumer (a
        // refinery/factory in the same system) and its own miner, because
        // miners only work where a station refines the belt commodity.
        // Deterministic: unused pool systems in Id order, dominant
        // resource decides the cluster. Systems outside the largest
        // component stay unpopulated (no safe route in or out).
        foreach (var sys in pool.Where(s => !used.Contains(s.Id)).OrderBy(s => s.Id))
        {
            used.Add(sys.Id);
            var res = sys.Resources;
            double metals = res?.Metals ?? sys.Ore, rare = res?.RareMinerals ?? 0,
                   hydrogen = res?.Hydrogen ?? 0, organics = res?.Organics ?? 0;
            if (metals >= rare && metals >= hydrogen && metals >= organics)
            {
                var mine = AddStation(world, $"{Label(sys)} Mine", sys.Id, ironCorp.Id, "mine");
                SetCap(mine, Commodity.Ore, 160); SeedStock(world, mine, Commodity.Ore, 40);
                mine.Production.Add(Recipes.Create("Ore Extraction"));
                var ref2 = AddStation(world, $"{Label(sys)} Refinery", sys.Id, forgeCorp.Id, "refinery");
                SetCap(ref2, Commodity.Ore, 160); SetCap(ref2, Commodity.Fuel, 120); SetCap(ref2, Commodity.Metal, 140);
                SeedStock(world, ref2, Commodity.Ore, 24); SeedStock(world, ref2, Commodity.Fuel, 40); SeedStock(world, ref2, Commodity.Metal, 18);
                ref2.Production.Add(Recipes.Create("Industrial Smelting"));
                AddMiner(world, $"EX-{world.Miners.Count + 1} Prospector", ironCorp.Id, sys.Id, cargoCap: 20, fuel: 50, fuelCap: 60, speed: 30);
            }
            else if (rare >= hydrogen && rare >= organics)
            {
                var pit = AddStation(world, $"{Label(sys)} Rare Pit", sys.Id, ironCorp.Id, "mine");
                SetCap(pit, Commodity.RareOre, 140); SetCap(pit, Commodity.Ore, 120);
                SeedStock(world, pit, Commodity.RareOre, 36); SeedStock(world, pit, Commodity.Ore, 30);
                pit.Production.Add(Recipes.Create("Rare Mineral Mining"));
                var fac2 = AddStation(world, $"{Label(sys)} Fabricator", sys.Id, techCorp.Id, "factory");
                SetCap(fac2, Commodity.Metal, 120); SetCap(fac2, Commodity.RareOre, 100); SetCap(fac2, Commodity.Fuel, 100); SetCap(fac2, Commodity.Electronics, 100);
                SeedStock(world, fac2, Commodity.Metal, 18); SeedStock(world, fac2, Commodity.RareOre, 12); SeedStock(world, fac2, Commodity.Fuel, 30); SeedStock(world, fac2, Commodity.Electronics, 10);
                fac2.Production.Add(Recipes.Create("Electronics Fab"));
                AddMiner(world, $"EX-{world.Miners.Count + 1} Prospector", ironCorp.Id, sys.Id, cargoCap: 20, fuel: 50, fuelCap: 60, speed: 30);
            }
            else if (hydrogen >= organics)
            {
                var dep2 = AddStation(world, $"{Label(sys)} Fuel Works", sys.Id, fuelCorp.Id, "fuel_depot");
                SetCap(dep2, Commodity.Fuel, 220); SeedStock(world, dep2, Commodity.Fuel, 90);
                dep2.Production.Add(Recipes.Create("Hydrogen Refining"));
                var fac2 = AddStation(world, $"{Label(sys)} Fabricator", sys.Id, techCorp.Id, "factory");
                SetCap(fac2, Commodity.Metal, 120); SetCap(fac2, Commodity.Fuel, 100); SetCap(fac2, Commodity.HullParts, 100);
                SeedStock(world, fac2, Commodity.Metal, 18); SeedStock(world, fac2, Commodity.Fuel, 30); SeedStock(world, fac2, Commodity.HullParts, 10);
                fac2.Production.Add(Recipes.Create("Hull Assembly"));
                AddMiner(world, $"EX-{world.Miners.Count + 1} Prospector", fuelCorp.Id, sys.Id, cargoCap: 20, fuel: 50, fuelCap: 60, speed: 30);
            }
            else
            {
                var habitat = AddStation(world, $"{Label(sys)} Habitat", sys.Id, fuelCorp.Id, "mine");
                SetCap(habitat, Commodity.Supplies, 160); SeedStock(world, habitat, Commodity.Supplies, 50);
                habitat.Production.Add(Recipes.Create("Hydroponics Harvest"));
                var exchange = AddStation(world, $"{Label(sys)} Exchange", sys.Id, civic.Id, "buyer");
                SetCap(exchange, Commodity.Metal, 90); SetCap(exchange, Commodity.Fuel, 120); SetCap(exchange, Commodity.Supplies, 90);
                SeedStock(world, exchange, Commodity.Metal, 12); SeedStock(world, exchange, Commodity.Fuel, 50); SeedStock(world, exchange, Commodity.Supplies, 15);
                exchange.Demands.Add(new DemandRule { Commodity = Commodity.Metal, TargetStock = 40, ConsumePerCycle = 2, TicksPerCycle = 6 });
                exchange.Demands.Add(new DemandRule { Commodity = Commodity.Fuel, TargetStock = 60, ConsumePerCycle = 2, TicksPerCycle = 7 });
                exchange.Demands.Add(new DemandRule { Commodity = Commodity.Supplies, TargetStock = 50, ConsumePerCycle = 2, TicksPerCycle = 5 });
            }
        }

        // Miner for the co-located mine -> refinery loop in mineSys1.
        AddMiner(world, "EX-0 Prospector", ironCorp.Id, mineSys1.Id, cargoCap: 20, fuel: 50, fuelCap: 60, speed: 30);

        // Extra haulers: ~1 per 8 systems (the galaxy is the simulation;
        // a handful of haulers cannot keep it moving).
        // Exact fleet size when targetHaulers > 0 (benchmark stress);
        // otherwise ~1 per 8 systems, capped at 80 (historical default).
        int fleetTarget = targetHaulers > 0 ? targetHaulers : Math.Clamp(map.Systems.Length / 8, 4, 80);
        var stationSystems = world.Stations.Select(st => st.SystemId).ToArray();
        int individualTarget = Math.Min(fleetTarget, individualHaulerCap);
        for (int hi = world.Haulers.Count; hi < individualTarget; hi++)
        {
            var owner = hi % 2 == 0 ? freightA : freightB;
            AddHauler(world, $"{owner.Name.Split(' ')[0]}-{hi + 1}", owner.Id, stationSystems[hi % stationSystems.Length], cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        }
        // Fleet above the individual cap is pooled: one aggregate per
        // (owner, home system), up to 8 ships each. Pooled ships
        // materialize as individual Haulers only when dispatched.
        for (int hi = individualTarget; hi < fleetTarget; hi++)
        {
            var owner = hi % 2 == 0 ? freightA : freightB;
            AddHaulerPool(world, owner, stationSystems[hi % stationSystems.Length], cargoCap: 18, fuel: 70, fuelCap: 90, speed: 20);
        }

        // Working capital must scale with station count: production and
        // miner wages scale with stations, but fixed starting capital
        // was exhausted by ~90 ticks at 500 systems, leaving every firm
        // at 0 credits and dispatch dead (qty=0 for all candidates).
        int capitalScale = Math.Clamp(map.Systems.Length / 15, 1, 8);
        if (capitalScale > 1)
            foreach (var f in world.Firms) { f.Credits *= capitalScale; f.StartingCredits *= capitalScale; }
        Reserves.Derive(world);
        FinalizeInitialMoney(world);
        EconomyChecks.Reconcile(world);
        return world;
    }

    static string Label(StarSystem s) => string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;

    static Faction AddFaction(EconomyWorld world, string name, string code)
    {
        var f = new Faction { Id = world.Factions.Count + 1, Name = name, Code = code };
        world.Factions.Add(f);
        return f;
    }

    static Firm AddFirm(EconomyWorld world, string name, string kind, long credits)
    {
        var f = new Firm { Id = world.Firms.Count, Name = name, Kind = kind, Credits = credits, StartingCredits = credits };
        world.Firms.Add(f);
        return f;
    }

    static Station AddStation(EconomyWorld world, string name, int systemId, int ownerFirmId, string role)
    {
        var st = new Station { Id = world.Stations.Count, Name = name, SystemId = systemId, OwnerFirmId = ownerFirmId, Role = role, Population = role is "buyer" or "exchange" ? 40 : 10 };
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

    static HaulerPool AddHaulerPool(EconomyWorld world, Firm owner, int homeSystemId,
        int cargoCap, int fuel, int fuelCap, double speed)
    {
        var existing = world.HaulerPools.FirstOrDefault(p => p.OwnerFirmId == owner.Id && p.HomeSystemId == homeSystemId && p.Count < 8);
        if (existing != null)
        {
            existing.Count++;
            existing.AggregateFuel += fuel;
            world.Inventory.Founding[Commodity.Fuel] += fuel;
            return existing;
        }
        var pool = new HaulerPool
        {
            Id = world.HaulerPools.Count,
            Name = $"{owner.Name.Split(' ')[0]} Pool {homeSystemId}",
            OwnerFirmId = owner.Id,
            HomeSystemId = homeSystemId,
            Count = 1,
            CargoCapacity = cargoCap,
            FuelCapacity = fuelCap,
            Speed = speed,
            AggregateFuel = fuel
        };
        world.Inventory.Founding[Commodity.Fuel] += fuel;
        world.HaulerPools.Add(pool);
        return pool;
    }

    static Miner AddMiner(EconomyWorld world, string name, int ownerFirmId, int startSystemId,
        int cargoCap, int fuel, int fuelCap, double speed)
    {
        var m = new Miner
        {
            Id = world.Miners.Count,
            Name = name,
            OwnerFirmId = ownerFirmId,
            CurrentSystemId = startSystemId,
            CargoCapacity = cargoCap,
            Fuel = fuel,
            FuelCapacity = fuelCap,
            Speed = speed
        };
        world.Inventory.Founding[Commodity.Fuel] += fuel;
        world.Miners.Add(m);
        return m;
    }

    static void FinalizeInitialMoney(EconomyWorld world)
    {
        world.InitialTotalCredits = world.LaborPoolCredits + world.Firms.Sum(f => f.Credits);
    }
}

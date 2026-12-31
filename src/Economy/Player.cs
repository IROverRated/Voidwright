namespace Voidwright.Economy;

public sealed record RefitUpgrade(string Slot, int Tier, string Name, int Cost, string Summary);

public sealed record HullModSpec(string Id, string Name, int MetalCost, int HullPartsCost, int ElectronicsCost, long CreditCost, string Summary);

public static class HullModCatalog
{
    public static readonly HullModSpec[] All =
    [
        new("hardened_shields", "Hardened Shields", 2, 0, 2, 250, "-15% shield hard flux efficiency"),
        new("heavy_armor", "Heavy Armor", 4, 2, 0, 250, "+35% starting Armor, -10% thrust"),
        new("flux_distributor", "Flux Distributor", 2, 0, 3, 300, "+20% flux dissipation"),
        new("auxiliary_thrusters", "Auxiliary Thrusters", 2, 2, 0, 200, "+20% thrust and turn rate"),
        new("expanded_cargo_holds", "Expanded Cargo Holds", 3, 2, 0, 200, "+10 CargoCapacity"),
        new("targeting_core", "Advanced Targeting Core", 2, 1, 3, 350, "+15% weapon range on all non-PD hardpoints"),
        new("missile_racks", "Expanded Missile Racks", 3, 2, 2, 380, "+1 extra missile per salvo on Missile hardpoints")
    ];
    public static HullModSpec? TryGet(string? id) => All.FirstOrDefault(m => m.Id == id);
}

public sealed class PlayerJob
{
    public int Id { get; init; }
    public int DestStationId { get; init; }
    public string DestStationName { get; init; } = "";
    public int DestSystemId { get; init; }
    public Commodity Commodity { get; init; }
    public int Quantity { get; init; }
    public int Delivered { get; set; }
    public long BonusCredits { get; init; }
    public int AcceptedTick { get; set; }
    public int DeadlineTick { get; init; }
    public bool IsUrgentShortage { get; init; }
    public bool Completed { get; set; }
}

public sealed class PlayerEscortShip
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string HullId { get; set; } = "";
    public double CombatReadiness { get; set; } = 1.0;
    public double HullFraction { get; set; } = 1.0;
    public string DefaultOrder { get; set; } = "Escort";
    public int Kills { get; set; }
    public int BattlesSurvived { get; set; }
    public int VeteranRank => Kills >= 5 || BattlesSurvived >= 6 ? 2 : (Kills >= 2 || BattlesSurvived >= 2 ? 1 : 0);
    public string VeteranLabel => VeteranRank switch { 2 => "ACE", 1 => "VETERAN", _ => "REGULAR" };
    public Dictionary<int, string> FittedWeapons { get; } = new();
}

public sealed record BountyContract(
    int IssuerFirmId,
    int IssuerFactionId,
    int TargetSystemId,
    string TargetSystemName,
    long RewardCredits,
    int StandingBonus);

public sealed class PlayerShip
{
    public int FirmId { get; init; }
    public string ShipName { get; set; } = "MV Wayfarer";
    public string HullName { get; set; } = "Kestrel Light Freighter";
    public string HullId { get; set; } = "kestrel_freighter";
    public int CurrentSystemId { get; set; }
    public int? DockedStationId { get; set; }
    public Dictionary<Commodity, int> Cargo { get; } = new();
    public int CargoCapacity { get; set; } = 16;
    public int Fuel { get; set; } = 60;
    public int FuelCapacity { get; set; } = 70;
    public double CruiseSpeed { get; set; } = 55.0;
    public double ThrustAccel { get; set; } = 260.0;
    public double TurnSpeed { get; set; } = 3.2;
    public double CombatReadiness { get; set; } = 1.0;
    public int CargoTier { get; set; } = 1;
    public int EngineTier { get; set; } = 1;
    public int FuelTankTier { get; set; } = 1;
    public PlayerJob? ActiveJob { get; set; }
    public BountyContract? ActiveBounty { get; set; }
    public int BountiesCompleted { get; set; }
    public int JobsCompleted { get; set; }
    public int TradesCompleted { get; set; }
    public int JumpsCompleted { get; set; }
    public Dictionary<int, int> FactionStanding { get; } = new();
    public Dictionary<int, int> FactionMarketIntelTier { get; } = new();
    public List<PlayerEscortShip> Escorts { get; } = new();
    public string FleetFormation { get; set; } = "Wedge";
    public bool AutoRetreatCrippled { get; set; }
    public List<string> InstalledHullMods { get; } = new();
    public Dictionary<int, string> FittedWeapons { get; } = new();
    public int CombatXp { get; set; }
    public int BattlesWon { get; set; }
    public int EnemiesDestroyed { get; set; }
    public string CareerRank
    {
        get
        {
            int score = CombatXp / 50 + BountiesCompleted * 3 + BattlesWon * 2 + Escorts.Count * 2;
            return score switch
            {
                >= 25 => "Void Admiral",
                >= 14 => "Fleet Commander",
                >= 6 => "Sector Captain",
                >= 2 => "Armed Contractor",
                _ => "Freelance Courier"
            };
        }
    }
    public int GunnerySkill { get; set; }
    public int ShieldsSkill { get; set; }
    public int HelmSkill { get; set; }
    public int UnspentSkillPoints { get; set; }
    public int TotalSkillPointsEarned { get; set; }
    public int? CommissionFactionId { get; set; }
    public int LastStipendTick { get; set; }
    public long TotalStipendsReceived { get; set; }
    public long TotalTradeRevenue { get; set; }
    public long TotalBountyEarnings { get; set; }
    public HashSet<int> BookmarkedSystems { get; } = new();
    public List<string> Log { get; } = new();

    public int GetStanding(int factionId) => FactionStanding.GetValueOrDefault(factionId);
    public int GetMarketIntelTier(int factionId) => FactionMarketIntelTier.GetValueOrDefault(factionId, 0);
    public static string MarketIntelTierLabel(int tier) => tier switch
    {
        1 => "In-System",
        2 => "3 Jumps",
        3 => "5 Jumps",
        4 => "Galaxy-Wide",
        _ => "None"
    };
    public void AdjustStanding(int factionId, int delta) =>
        FactionStanding[factionId] = Math.Clamp(GetStanding(factionId) + delta, -100, 100);

    public int GetCargo(Commodity c) => Cargo.GetValueOrDefault(c);
    public int CargoUsed => Cargo.Values.Sum();
    public int CargoFree => Math.Max(0, CargoCapacity - CargoUsed);

    public void AddLog(int tick, string msg)
    {
        Log.Add($"[t={tick}] {msg}");
        if (Log.Count > 30) Log.RemoveAt(0);
    }
}

public static class PlayerActions
{
    static readonly RefitUpgrade[] Upgrades =
    [
        new("cargo", 2, "Expanded Cargo Bay", 1600, "Cargo capacity 16 -> 28"),
        new("cargo", 3, "Heavy Freighter Hold", 3600, "Cargo capacity 28 -> 44"),
        new("engine", 2, "Vector Thrusters", 1400, "Speed 55 -> 80, Accel +35%"),
        new("engine", 3, "Overdrive Thrusters", 3200, "Speed 80 -> 110, Accel +70%"),
        new("fuel", 2, "Long-Range Fuel Tanks", 1100, "Fuel capacity 70 -> 110"),
        new("fuel", 3, "Cryo Auxiliary Tanks", 2500, "Fuel capacity 110 -> 160")
    ];

    public static bool ToggleBookmark(EconomyWorld world, int systemId)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.BookmarkedSystems.Remove(systemId))
            p.BookmarkedSystems.Add(systemId);
        return p.BookmarkedSystems.Contains(systemId);
    }

    public static PlayerShip EnablePlayer(EconomyWorld world, string captainName = "Independent Captain", long startingCredits = 3500)
    {
        if (world.Player != null) return world.Player;

        var firm = new Firm
        {
            Id = world.Firms.Count,
            Name = captainName,
            Kind = "player",
            Credits = startingCredits
        };
        world.Firms.Add(firm);
        world.InitialTotalCredits += startingCredits;

        // Start docked at the primary refinery or first available station
        var startStation = world.Stations.FirstOrDefault(st => st.Role == "refinery") ?? world.Stations[0];
        var ship = new PlayerShip
        {
            FirmId = firm.Id,
            CurrentSystemId = startStation.SystemId,
            DockedStationId = startStation.Id,
            Fuel = 60,
            FuelCapacity = 70,
            CargoCapacity = 16
        };
        world.Inventory.Founding[Commodity.Fuel] += ship.Fuel;
        ship.AddLog(world.Tick, $"Commissioned {ship.ShipName} ({ship.HullName}) docked at {startStation.Name} with {startingCredits} cr.");
        world.Player = ship;
        Pricing.RefreshQuotes(world);
        EconomyChecks.Reconcile(world);
        return ship;
    }

    public static (bool Ok, string Message) TrainSkill(EconomyWorld world, string skillName)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        string key = (skillName ?? "").Trim().ToLowerInvariant();
        if (key is not ("gunnery" or "shields" or "helm"))
            return (false, $"Unknown skill '{skillName}'.");
        if (p.UnspentSkillPoints <= 0)
            return (false, "No unspent skill points.");
        int current = key switch { "gunnery" => p.GunnerySkill, "shields" => p.ShieldsSkill, _ => p.HelmSkill };
        if (current >= 3)
            return (false, $"{key} is already at maximum level 3.");
        p.UnspentSkillPoints--;
        switch (key)
        {
            case "gunnery": p.GunnerySkill++; break;
            case "shields": p.ShieldsSkill++; break;
            default: p.HelmSkill++; break;
        }
        world.Events.Add(new SimEvent(world.Tick, "captain_skill_trained", $"Captain trained {key} to level {current + 1} ({p.UnspentSkillPoints} unspent)."));
        p.AddLog(world.Tick, $"Trained {key} to level {current + 1}.");
        return (true, $"Trained {key} to level {current + 1}.");
    }

    public static bool CanViewStationMarket(EconomyWorld world, Station station)
    {
        if (world.Player == null) return true;
        if (world.Player.DockedStationId == station.Id) return true;
        int fid = world.GetFirm(station.OwnerFirmId).FactionId;
        if (fid <= 0) return false;
        int tier = world.Player.GetMarketIntelTier(fid);
        return tier switch
        {
            0 => false,
            1 => station.SystemId == world.Player.CurrentSystemId,
            4 => true,
            2 => JumpDistance(world, world.Player.CurrentSystemId, station.SystemId) <= 3,
            3 => JumpDistance(world, world.Player.CurrentSystemId, station.SystemId) <= 5,
            _ => false
        };
    }

    static int JumpDistance(EconomyWorld world, int fromSys, int toSys)
    {
        if (fromSys == toSys) return 0;
        var path = Pathfinding.ShortestSafePath(world, fromSys, toSys);
        return path == null ? int.MaxValue : path.Systems.Length - 1;
    }

    public static (int RequiredStanding, long Cost) MarketIntelRequirement(int nextTier) => nextTier switch
    {
        1 => (0, 500),
        2 => (10, 1200),
        3 => (25, 2500),
        4 => (50, 5000),
        _ => (int.MaxValue, 0)
    };

    public static (bool Ok, string Message) UpgradeMarketIntel(EconomyWorld world, int factionId)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!world.Factions.Any(f => f.Id == factionId)) return (false, $"Faction {factionId} does not exist.");
        int current = p.GetMarketIntelTier(factionId);
        if (current >= 4) return (false, "Market intel is already Galaxy-Wide.");
        int nextTier = current + 1;
        var (requiredStanding, cost) = MarketIntelRequirement(nextTier);
        int standing = p.GetStanding(factionId);
        if (standing < requiredStanding)
            return (false, $"{PlayerShip.MarketIntelTierLabel(nextTier)} requires standing >= {requiredStanding} (have {standing}).");
        if (!Simulator.TryTransfer(world, p.FirmId, EconomyWorld.LaborPoolAccountId, cost, "market_intel_subscription"))
            return (false, $"Need {cost:N0} cr for {PlayerShip.MarketIntelTierLabel(nextTier)} market intel.");
        p.FactionMarketIntelTier[factionId] = nextTier;
        world.Events.Add(new SimEvent(world.Tick, "market_intel_upgraded", $"{p.ShipName} upgraded market intel for faction {factionId} to tier {nextTier} ({PlayerShip.MarketIntelTierLabel(nextTier)}) for {cost:N0} cr."));
        p.AddLog(world.Tick, $"Market intel for faction {factionId} upgraded to {PlayerShip.MarketIntelTierLabel(nextTier)} (-{cost:N0} cr).");
        return (true, $"Market intel upgraded to {PlayerShip.MarketIntelTierLabel(nextTier)} for {cost:N0} cr.");
    }

    public static Firm GetPlayerFirm(EconomyWorld world)
    {
        if (world.Player == null) throw new InvalidOperationException("Player is not enabled in this world.");
        return world.GetFirm(world.Player.FirmId);
    }

    public static (bool Ok, string Message) Dock(EconomyWorld world, int stationId)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        var st = world.GetStation(stationId);
        if (st.SystemId != p.CurrentSystemId)
            return (false, $"{st.Name} is not in the current system.");
        int ownerFaction = world.GetFirm(st.OwnerFirmId).FactionId;
        if (ownerFaction > 0 && p.GetStanding(ownerFaction) <= -50)
            return (false, "Hostile faction refuses docking.");
        p.DockedStationId = stationId;
        p.AddLog(world.Tick, $"Docked at {st.Name}.");
        return (true, $"Docked at {st.Name}.");
    }

    public static void Undock(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null || !p.DockedStationId.HasValue) return;
        string name = world.GetStation(p.DockedStationId.Value).Name;
        p.DockedStationId = null;
        p.AddLog(world.Tick, $"Undocked from {name}.");
    }

    public static int JumpFuelCost(EconomyWorld world, int fromSys, int toSys)
    {
        double dist = Pathfinding.Distance(world.Map, fromSys, toSys);
        return Math.Max(1, (int)Math.Ceiling(dist * world.FuelUnitsPerDistance));
    }

    public static (bool Ok, string Message) JumpToSystem(EconomyWorld world, int targetSystemId)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (targetSystemId == p.CurrentSystemId)
            return (false, "Already in that system.");
        bool hasLane = world.Map.Lanes.Any(l =>
            (l.A == p.CurrentSystemId && l.B == targetSystemId) ||
            (l.B == p.CurrentSystemId && l.A == targetSystemId));
        if (!hasLane)
            return (false, "No hyperlane connects to that system.");
        if (Pathfinding.IsLaneDisrupted(world, p.CurrentSystemId, targetSystemId))
            return (false, "Hyperlane is currently blockaded / disrupted!");

        int fuelCost = JumpFuelCost(world, p.CurrentSystemId, targetSystemId);
        if (p.Fuel < fuelCost)
            return (false, $"Insufficient fuel: need {fuelCost}, have {p.Fuel}.");

        p.DockedStationId = null;
        p.Fuel -= fuelCost;
        world.Inventory.ConsumedByDemand[Commodity.Fuel] += fuelCost;
        p.CurrentSystemId = targetSystemId;
        p.JumpsCompleted++;
        string sysName = string.IsNullOrEmpty(world.Map.Systems[targetSystemId].Name)
            ? $"VW-{targetSystemId:D5}"
            : world.Map.Systems[targetSystemId].Name;
        p.AddLog(world.Tick, $"Jumped to {sysName} (-{fuelCost} Fuel).");
        return (true, $"Arrived in {sysName} (-{fuelCost} Fuel).");
    }

    public static int GetStationSellPrice(Station st, Commodity c) =>
        Pricing.SellPrice(c, st.GetStock(c), st.GetCapacity(c));

    public static int GetStationBuyPrice(Station st, Commodity c)
    {
        var existing = st.Quotes.FirstOrDefault(q => !q.IsSell && q.Commodity == c);
        if (existing != null) return existing.UnitPrice;
        bool starved = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal))
            || st.Demands.Any(d => d.Commodity == c && d.Status.StartsWith("Shortage", StringComparison.Ordinal));
        int target = st.Demands.FirstOrDefault(d => d.Commodity == c)?.TargetStock
            ?? Math.Max(20, st.GetCapacity(c) / 2);
        return Pricing.BuyPrice(c, st.GetStock(c), target, starved);
    }

    static bool TariffApplies(EconomyWorld world, PlayerShip p, Station st, out int factionId)
    {
        factionId = world.GetFirm(st.OwnerFirmId).FactionId;
        return factionId > 0 && p.GetStanding(factionId) < 0 && p.CommissionFactionId != factionId;
    }

    static void OnFactionTrade(PlayerShip p, Station st, EconomyWorld world)
    {
        int factionId = world.GetFirm(st.OwnerFirmId).FactionId;
        if (factionId > 0) p.AdjustStanding(factionId, +1);
    }

    public static (bool Ok, string Message) BuyCommodity(EconomyWorld world, Commodity c, int requestedQty)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to trade.");
        if (requestedQty <= 0) return (false, "Quantity must be positive.");

        var st = world.GetStation(p.DockedStationId.Value);
        int avail = st.AvailableToSell(c);
        if (avail <= 0) return (false, $"{st.Name} has no available {c} to sell.");
        if (p.CargoFree <= 0) return (false, "Cargo hold is full.");

        int unitPrice = GetStationSellPrice(st, c);
        var playerFirm = world.GetFirm(p.FirmId);
        int afford = (int)Math.Min(int.MaxValue, playerFirm.Credits / Math.Max(1, unitPrice));
        int qty = Math.Min(requestedQty, Math.Min(avail, Math.Min(p.CargoFree, afford)));
        bool tariff = TariffApplies(world, p, st, out _);
        while (qty > 0 && tariff)
        {
            long t = (long)qty * unitPrice;
            if (playerFirm.Credits >= t + Math.Max(1, t / 10)) break;
            qty--;
        }
        if (qty <= 0) return (false, $"Insufficient credits for {c} ({unitPrice} cr/unit).");

        long total = (long)qty * unitPrice;
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, total, $"{p.ShipName} bought {qty} {c} at {st.Name}"))
            return (false, "Credit transfer failed.");
        if (tariff && !Simulator.TryTransfer(world, p.FirmId, EconomyWorld.LaborPoolAccountId, Math.Max(1, total / 10), "player_faction_tariff"))
            return (false, "Tariff transfer failed.");

        st.Stock[c] = st.GetStock(c) - qty;
        p.Cargo[c] = p.GetCargo(c) + qty;
        p.TradesCompleted++;
        OnFactionTrade(p, st, world);
        Pricing.RefreshQuotes(world);
        p.AddLog(world.Tick, $"Bought {qty} {c} at {st.Name} for {total} cr ({unitPrice}/u).");
        return (true, $"Bought {qty} {c} for {total} cr.");
    }

    public static (bool Ok, string Message) SellCommodity(EconomyWorld world, Commodity c, int requestedQty)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to trade.");
        if (requestedQty <= 0) return (false, "Quantity must be positive.");

        int onBoard = p.GetCargo(c);
        if (onBoard <= 0) return (false, $"No {c} in cargo hold.");

        var st = world.GetStation(p.DockedStationId.Value);
        int space = st.AvailableSpace(c);
        if (space <= 0) return (false, $"{st.Name} has no storage space for {c}.");

        // Stations only buy goods they have capacity configured for
        int unitPrice = GetStationBuyPrice(st, c);
        long buyerAvailCash = Simulator.AvailableCash(world, st.OwnerFirmId);
        int afford = (int)Math.Min(int.MaxValue, buyerAvailCash / Math.Max(1, unitPrice));
        int qty = Math.Min(requestedQty, Math.Min(onBoard, Math.Min(space, afford)));
        if (qty <= 0) return (false, $"{st.Name} cannot currently afford {c}.");

        long total = (long)qty * unitPrice;
        if (!Simulator.TryTransfer(world, st.OwnerFirmId, p.FirmId, total, $"{p.ShipName} sold {qty} {c} to {st.Name}"))
            return (false, "Buyer payment failed.");
        p.TotalTradeRevenue += total;
        if (TariffApplies(world, p, st, out _))
        {
            long tariff = Math.Min(Math.Max(1, total / 10), world.GetFirm(p.FirmId).Credits);
            if (tariff > 0 && !Simulator.TryTransfer(world, p.FirmId, EconomyWorld.LaborPoolAccountId, tariff, "player_faction_tariff"))
                return (false, "Tariff transfer failed.");
        }

        p.Cargo[c] = onBoard - qty;
        if (p.Cargo[c] == 0) p.Cargo.Remove(c);
        st.Stock[c] = st.GetStock(c) + qty;
        p.TradesCompleted++;
        OnFactionTrade(p, st, world);
        Pricing.RefreshQuotes(world);

        string bonusNote = "";
        if (p.ActiveJob is PlayerJob job && !job.Completed && job.DestStationId == st.Id && job.Commodity == c)
        {
            job.Delivered += qty;
            if (job.Delivered >= job.Quantity)
            {
                job.Completed = true;
                long bonus = Math.Min(job.BonusCredits, Simulator.AvailableCash(world, st.OwnerFirmId));
                if (bonus > 0 && Simulator.TryTransfer(world, st.OwnerFirmId, p.FirmId, bonus, $"{p.ShipName} contract bonus at {st.Name}"))
                    p.TotalBountyEarnings += bonus;
                p.JobsCompleted++;
                p.ActiveJob = null;
                bonusNote = $" + {bonus} cr contract bonus!";
                world.Events.Add(new SimEvent(world.Tick, "PlayerContractComplete", $"{p.ShipName} completed {job.Quantity} {c} delivery to {st.Name}."));
            }
        }

        p.AddLog(world.Tick, $"Sold {qty} {c} to {st.Name} for {total} cr ({unitPrice}/u){bonusNote}");
        return (true, $"Sold {qty} {c} for {total} cr{bonusNote}");
    }

    public static (long Cost, int DamagedEscorts, int LowCrShips) EstimateFleetRepairCost(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null) return (0, 0, 0);
        long cost = p.CombatReadiness < 0.999 ? (long)Math.Ceiling((1.0 - p.CombatReadiness) * 120.0) : 0;
        int damaged = 0, lowCr = 0;
        if (p.CombatReadiness < 0.999) lowCr++;
        foreach (var e in p.Escorts)
        {
            if (e.HullFraction < 0.999) { cost += (long)Math.Ceiling((1.0 - e.HullFraction) * 180.0); damaged++; }
            if (e.CombatReadiness < 0.999) { cost += (long)Math.Ceiling((1.0 - e.CombatReadiness) * 100.0); lowCr++; }
        }
        return (cost, damaged, lowCr);
    }

    public static (bool Ok, string Message) RepairAndRestoreFleet(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to repair the fleet.");
        var (cost, _, _) = EstimateFleetRepairCost(world);
        if (cost <= 0) return (false, "All fleet hulls and readiness are already at 100%.");
        var st = world.GetStation(p.DockedStationId.Value);
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, cost, "fleet_repair"))
            return (false, $"Need {cost:N0} cr for fleet repair.");
        p.CombatReadiness = 1.0;
        foreach (var e in p.Escorts) { e.HullFraction = 1.0; e.CombatReadiness = 1.0; }
        world.Events.Add(new SimEvent(world.Tick, "player_fleet_repaired", $"{p.ShipName} repaired fleet and restored readiness at {st.Name} for {cost:N0} cr."));
        p.AddLog(world.Tick, $"Repaired fleet and restored readiness at {st.Name} (-{cost:N0} cr).");
        return (true, $"Repaired fleet and restored readiness for {cost:N0} cr.");
    }

    public static (bool Ok, string Message) Refuel(EconomyWorld world, int requestedQty)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked to refuel.");
        int needed = p.FuelCapacity - p.Fuel;
        if (needed <= 0) return (false, "Fuel tanks are already full.");

        var st = world.GetStation(p.DockedStationId.Value);
        int avail = st.AvailableToSell(Commodity.Fuel);
        if (avail <= 0) return (false, $"{st.Name} has no Fuel available.");

        int price = GetStationSellPrice(st, Commodity.Fuel);
        var playerFirm = world.GetFirm(p.FirmId);
        int afford = (int)Math.Min(int.MaxValue, playerFirm.Credits / Math.Max(1, price));
        int qty = Math.Min(requestedQty > 0 ? requestedQty : needed, Math.Min(needed, Math.Min(avail, afford)));
        if (qty <= 0) return (false, $"Insufficient credits for Fuel ({price} cr/u).");

        long total = (long)qty * price;
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, total, $"{p.ShipName} refueled {qty} at {st.Name}"))
            return (false, "Credit transfer failed.");
        st.Stock[Commodity.Fuel] = st.GetStock(Commodity.Fuel) - qty;
        p.Fuel += qty;
        Pricing.RefreshQuotes(world);
        p.AddLog(world.Tick, $"Refueled +{qty} Fuel at {st.Name} for {total} cr.");
        return (true, $"Refueled +{qty} Fuel for {total} cr.");
    }

    public static (bool Ok, string Message) FullServiceAtStation(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null || !p.DockedStationId.HasValue) return (false, "Must be docked at a station.");
        var st = world.GetStation(p.DockedStationId.Value);
        var (repairCost, _, _) = EstimateFleetRepairCost(world);
        if (p.Fuel >= p.FuelCapacity && repairCost <= 0)
            return (false, "Fleet is already fueled and at 100% readiness.");
        var parts = new List<string>();
        bool anyOk = false;
        if (p.Fuel < p.FuelCapacity && st.AvailableToSell(Commodity.Fuel) > 0)
        {
            var r = Refuel(world, p.FuelCapacity - p.Fuel);
            if (r.Ok) anyOk = true;
            parts.Add(r.Message);
        }
        if (repairCost > 0)
        {
            var r = RepairAndRestoreFleet(world);
            if (r.Ok) anyOk = true;
            parts.Add(r.Message);
        }
        if (!anyOk)
            return (false, parts.Count > 0 ? string.Join(" ", parts) : "No fuel available and fleet repair not needed.");
        return (true, string.Join(" ", parts));
    }

    public static (bool Ok, string Message) BuyEscortShip(EconomyWorld world, string hullId, string? name = null)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (string.IsNullOrWhiteSpace(hullId)) return (false, "Hull id must be non-empty.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to buy an escort ship.");
        var st = world.GetStation(p.DockedStationId.Value);
        if (st.AvailableToSell(Commodity.Metal) < 4) return (false, $"{st.Name} has insufficient Metal for an escort ship.");
        if (st.AvailableToSell(Commodity.HullParts) < 3) return (false, $"{st.Name} has insufficient HullParts for an escort ship.");
        if (st.AvailableToSell(Commodity.Electronics) < 2) return (false, $"{st.Name} has insufficient Electronics for an escort ship.");
        var playerFirm = world.GetFirm(p.FirmId);
        if (playerFirm.Credits < 600) return (false, $"Need 600 cr for an escort ship (have {playerFirm.Credits} cr).");
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, 600, "player_buy_escort"))
            return (false, "Credit transfer failed.");
        st.Stock[Commodity.Metal] = st.GetStock(Commodity.Metal) - 4;
        st.Stock[Commodity.HullParts] = st.GetStock(Commodity.HullParts) - 3;
        st.Stock[Commodity.Electronics] = st.GetStock(Commodity.Electronics) - 2;
        world.Inventory.ConsumedByRecipe[Commodity.Metal] += 4;
        world.Inventory.ConsumedByRecipe[Commodity.HullParts] += 3;
        world.Inventory.ConsumedByRecipe[Commodity.Electronics] += 2;
        int id = p.Escorts.Count == 0 ? 1 : p.Escorts.Max(e => e.Id) + 1;
        var escort = new PlayerEscortShip { Id = id, Name = name ?? $"Escort-{id}", HullId = hullId };
        p.Escorts.Add(escort);
        p.AddLog(world.Tick, $"Bought escort {escort.Name} ({hullId}) at {st.Name} for 600 cr.");
        world.Events.Add(new SimEvent(world.Tick, "player_bought_escort", $"{p.ShipName} bought escort {escort.Name} ({hullId}) at {st.Name} for 600 cr."));
        return (true, $"Bought escort {escort.Name} ({hullId}) for 600 cr.");
    }

    public static long EscortResaleValue(PlayerEscortShip escort) =>
        Math.Max(150, (long)Math.Round(300.0 * Math.Clamp(escort.HullFraction, 0.25, 1.0)));

    public static (bool Ok, string Message) SellEscortShip(EconomyWorld world, int escortId)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to decommission an escort.");
        var escort = p.Escorts.FirstOrDefault(e => e.Id == escortId);
        if (escort == null) return (false, $"Escort {escortId} not found.");
        var st = world.GetStation(p.DockedStationId.Value);
        long refund = EscortResaleValue(escort);
        long paid = 0;
        if (st.OwnerFirmId == p.FirmId)
        {
            paid = refund;
        }
        else
        {
            long ownerCredits = st.OwnerFirmId >= 0 && st.OwnerFirmId < world.Firms.Count ? world.GetFirm(st.OwnerFirmId).Credits : 0;
            long fromOwner = Math.Min(refund, Math.Max(0, ownerCredits));
            if (fromOwner > 0 && Simulator.TryTransfer(world, st.OwnerFirmId, p.FirmId, fromOwner, "escort_resale"))
                paid += fromOwner;
            long shortfall = refund - paid;
            if (shortfall > 0)
            {
                long fromPool = Math.Min(shortfall, Math.Max(0, world.LaborPoolCredits));
                if (fromPool > 0 && Simulator.TryTransfer(world, EconomyWorld.LaborPoolAccountId, p.FirmId, fromPool, "escort_resale"))
                    paid += fromPool;
            }
        }
        p.Escorts.Remove(escort);
        world.Events.Add(new SimEvent(world.Tick, "player_sold_escort", $"{p.ShipName} decommissioned escort {escort.Name} ({escort.HullId}) at {st.Name} for {paid:N0} cr."));
        p.AddLog(world.Tick, $"Decommissioned escort {escort.Name} at {st.Name} (+{paid:N0} cr).");
        return (true, $"Decommissioned {escort.Name} for {paid:N0} cr.");
    }

    /// <summary>Transfers command flag to an escort: swaps ship name, hull
    /// identity, combat readiness and fitted weapons with the flagship.
    /// Economy has no Combat reference, so the caller (Viewer) resolves the
    /// escort hull's display name via HullCatalog and passes it in.</summary>
    public static (bool Ok, string Message) PromoteEscortToFlagship(EconomyWorld world, int escortId, string newFlagshipHullDisplayName)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        var escort = p.Escorts.FirstOrDefault(e => e.Id == escortId);
        if (escort == null) return (false, $"Escort {escortId} not found.");
        if (string.IsNullOrWhiteSpace(escort.HullId)) return (false, $"Escort {escortId} has no hull identity.");
        string oldShipName = p.ShipName;
        string oldHullId = p.HullId;
        double oldReadiness = p.CombatReadiness;
        var oldWeapons = new Dictionary<int, string>(p.FittedWeapons);
        p.ShipName = escort.Name;
        p.HullId = escort.HullId;
        p.HullName = string.IsNullOrWhiteSpace(newFlagshipHullDisplayName) ? p.HullName : newFlagshipHullDisplayName;
        p.CombatReadiness = escort.CombatReadiness;
        p.FittedWeapons.Clear();
        foreach (var kv in escort.FittedWeapons) p.FittedWeapons[kv.Key] = kv.Value;
        escort.Name = oldShipName;
        escort.HullId = oldHullId;
        escort.CombatReadiness = oldReadiness;
        escort.FittedWeapons.Clear();
        foreach (var kv in oldWeapons) escort.FittedWeapons[kv.Key] = kv.Value;
        world.Events.Add(new SimEvent(world.Tick, "player_flagship_changed", $"Command flag transferred to {p.ShipName} ({p.HullName}); former flagship now {escort.Name} ({escort.HullId})."));
        p.AddLog(world.Tick, $"Transferred command flag to {p.ShipName} ({p.HullName}).");
        return (true, $"Transferred command flag to {p.ShipName} ({p.HullName}).");
    }

    public static (bool Ok, string Message) InstallHullMod(EconomyWorld world, string modId)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        var spec = HullModCatalog.TryGet(modId);
        if (spec == null) return (false, $"Unknown hull mod '{modId}'.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to install hull mods.");
        if (p.InstalledHullMods.Contains(spec.Id)) return (false, $"Hull mod '{spec.Id}' is already installed.");
        if (p.InstalledHullMods.Count >= 3) return (false, "Maximum of 3 hull mods installed.");
        var st = world.GetStation(p.DockedStationId.Value);
        if (st.AvailableToSell(Commodity.Metal) < spec.MetalCost) return (false, $"{st.Name} has insufficient Metal for {spec.Name}.");
        if (st.AvailableToSell(Commodity.HullParts) < spec.HullPartsCost) return (false, $"{st.Name} has insufficient HullParts for {spec.Name}.");
        if (st.AvailableToSell(Commodity.Electronics) < spec.ElectronicsCost) return (false, $"{st.Name} has insufficient Electronics for {spec.Name}.");
        var playerFirm = world.GetFirm(p.FirmId);
        if (playerFirm.Credits < spec.CreditCost) return (false, $"Need {spec.CreditCost} cr for {spec.Name} (have {playerFirm.Credits} cr).");
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, spec.CreditCost, "player_install_hullmod"))
            return (false, "Credit transfer failed.");
        st.Stock[Commodity.Metal] = st.GetStock(Commodity.Metal) - spec.MetalCost;
        st.Stock[Commodity.HullParts] = st.GetStock(Commodity.HullParts) - spec.HullPartsCost;
        st.Stock[Commodity.Electronics] = st.GetStock(Commodity.Electronics) - spec.ElectronicsCost;
        world.Inventory.ConsumedByRecipe[Commodity.Metal] += spec.MetalCost;
        world.Inventory.ConsumedByRecipe[Commodity.HullParts] += spec.HullPartsCost;
        world.Inventory.ConsumedByRecipe[Commodity.Electronics] += spec.ElectronicsCost;
        p.InstalledHullMods.Add(spec.Id);
        if (spec.Id == "expanded_cargo_holds") p.CargoCapacity += 10;
        p.AddLog(world.Tick, $"Installed hull mod {spec.Name} at {st.Name} (-{spec.CreditCost} cr).");
        world.Events.Add(new SimEvent(world.Tick, "player_hullmod_installed", $"{p.ShipName} installed hull mod {spec.Id} ({spec.Name}) at {st.Name} for {spec.CreditCost} cr."));
        return (true, $"Installed {spec.Name}.");
    }

    public static (bool Ok, string Message) RemoveHullMod(EconomyWorld world, string modId)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to remove hull mods.");
        if (!p.InstalledHullMods.Contains(modId)) return (false, $"Hull mod '{modId}' is not installed.");
        var spec = HullModCatalog.TryGet(modId);
        if (spec == null) return (false, $"Unknown hull mod '{modId}'.");
        if (spec.Id == "expanded_cargo_holds" && p.CargoUsed > p.CargoCapacity - 10)
            return (false, "Unload cargo before removing Expanded Cargo Holds.");
        p.InstalledHullMods.Remove(spec.Id);
        if (spec.Id == "expanded_cargo_holds") p.CargoCapacity -= 10;
        var st = world.GetStation(p.DockedStationId.Value);
        p.AddLog(world.Tick, $"Removed hull mod {spec.Name} at {st.Name}.");
        world.Events.Add(new SimEvent(world.Tick, "player_hullmod_removed", $"{p.ShipName} removed hull mod {spec.Id} ({spec.Name}) at {st.Name}."));
        return (true, $"Removed {spec.Name} from {p.ShipName}.");
    }

    public static (bool Ok, string Message) FitFlagshipWeapon(EconomyWorld world, int hardpointIndex, string weaponId, long creditCost)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to refit weapons.");
        if (hardpointIndex < 0) return (false, "Hardpoint index must be non-negative.");
        if (string.IsNullOrWhiteSpace(weaponId)) return (false, "Weapon id must be non-empty.");
        if (creditCost < 0) return (false, "Credit cost must be non-negative.");
        var st = world.GetStation(p.DockedStationId.Value);
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, creditCost, "weapon_refit"))
            return (false, "Credit transfer failed.");
        p.FittedWeapons[hardpointIndex] = weaponId;
        p.AddLog(world.Tick, $"Fitted {weaponId} on hardpoint #{hardpointIndex + 1} at {st.Name} (-{creditCost} cr).");
        world.Events.Add(new SimEvent(world.Tick, "player_weapon_fitted", $"{p.ShipName} fitted {weaponId} on hardpoint #{hardpointIndex + 1} at {st.Name} for {creditCost} cr."));
        return (true, $"Fitted {weaponId} on hardpoint #{hardpointIndex + 1} for {creditCost:N0} cr.");
    }

    public static (bool Ok, string Message) FitEscortWeapon(EconomyWorld world, int escortId, int hardpointIndex, string weaponId, long creditCost)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to refit weapons.");
        var escort = p.Escorts.FirstOrDefault(e => e.Id == escortId);
        if (escort == null) return (false, $"Escort {escortId} not found.");
        if (hardpointIndex < 0) return (false, "Hardpoint index must be non-negative.");
        if (string.IsNullOrWhiteSpace(weaponId)) return (false, "Weapon id must be non-empty.");
        if (creditCost < 0) return (false, "Credit cost must be non-negative.");
        var st = world.GetStation(p.DockedStationId.Value);
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, creditCost, "weapon_refit"))
            return (false, "Credit transfer failed.");
        escort.FittedWeapons[hardpointIndex] = weaponId;
        p.AddLog(world.Tick, $"Fitted {weaponId} on {escort.Name} hardpoint #{hardpointIndex + 1} at {st.Name} (-{creditCost} cr).");
        world.Events.Add(new SimEvent(world.Tick, "player_escort_weapon_fitted", $"{p.ShipName} fitted {weaponId} on {escort.Name} hardpoint #{hardpointIndex + 1} at {st.Name} for {creditCost} cr."));
        return (true, $"Fitted {weaponId} on {escort.Name} hardpoint #{hardpointIndex + 1} for {creditCost:N0} cr.");
    }

    public static BountyContract? GetStationBounty(EconomyWorld world, Station station)
    {
        var owner = world.GetFirm(station.OwnerFirmId);
        if (owner.FactionId <= 0) return null;
        string targetName = station.SystemId >= 0 && station.SystemId < world.Map.Systems.Length
            ? (string.IsNullOrEmpty(world.Map.Systems[station.SystemId].Name) ? $"VW-{station.SystemId:D5}" : world.Map.Systems[station.SystemId].Name)
            : $"System {station.SystemId}";
        return new BountyContract(station.OwnerFirmId, owner.FactionId, station.SystemId, targetName, 450, 8);
    }

    public static (bool Ok, string Message) AcceptBounty(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to accept a bounty.");
        if (p.ActiveBounty != null) return (false, "Already carrying an active bounty contract.");
        var station = world.GetStation(p.DockedStationId.Value);
        var bounty = GetStationBounty(world, station);
        if (bounty == null) return (false, "This station has no faction bounty available.");
        p.ActiveBounty = bounty;
        world.Events.Add(new SimEvent(world.Tick, "bounty_accepted", $"{p.ShipName} accepted Raider Bounty in {bounty.TargetSystemName} (+{bounty.RewardCredits:N0} cr, +{bounty.StandingBonus} standing)."));
        p.AddLog(world.Tick, $"Accepted Raider Bounty in {bounty.TargetSystemName} (+{bounty.RewardCredits:N0} cr, +{bounty.StandingBonus} standing).");
        return (true, $"Accepted Raider Bounty in {bounty.TargetSystemName} (+{bounty.RewardCredits:N0} cr, +{bounty.StandingBonus} standing).");
    }

    public static (bool Ok, string Message) CompleteActiveBounty(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null) return (false, "No player ship.");
        if (p.ActiveBounty is not { } b) return (false, "No active bounty contract.");
        if (p.CurrentSystemId != b.TargetSystemId) return (false, $"Bounty target is {b.TargetSystemName}, not the current system.");
        long paid = 0;
        if (b.IssuerFirmId != p.FirmId)
        {
            long issuerCredits = b.IssuerFirmId >= 0 && b.IssuerFirmId < world.Firms.Count ? world.GetFirm(b.IssuerFirmId).Credits : 0;
            long fromIssuer = Math.Min(b.RewardCredits, Math.Max(0, issuerCredits));
            if (fromIssuer > 0 && Simulator.TryTransfer(world, b.IssuerFirmId, p.FirmId, fromIssuer, "bounty_payout"))
                paid += fromIssuer;
            long shortfall = b.RewardCredits - paid;
            if (shortfall > 0)
            {
                long fromPool = Math.Min(shortfall, Math.Max(0, world.LaborPoolCredits));
                if (fromPool > 0 && Simulator.TryTransfer(world, EconomyWorld.LaborPoolAccountId, p.FirmId, fromPool, "bounty_payout"))
                    paid += fromPool;
            }
        }
        else
        {
            paid = b.RewardCredits;
        }
        p.AdjustStanding(b.IssuerFactionId, b.StandingBonus);
        p.BountiesCompleted++;
        p.TotalBountyEarnings += paid;
        p.ActiveBounty = null;
        world.Events.Add(new SimEvent(world.Tick, "bounty_completed", $"{p.ShipName} completed Raider Bounty in {b.TargetSystemName} (+{paid:N0} cr, +{b.StandingBonus} standing)."));
        p.AddLog(world.Tick, $"Completed Raider Bounty in {b.TargetSystemName} (+{paid:N0} cr, +{b.StandingBonus} standing).");
        return (true, $"Bounty completed: +{paid:N0} cr, +{b.StandingBonus} standing.");
    }

    public static (bool Ok, string Message) AcceptCommission(EconomyWorld world, int factionId)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!world.Factions.Any(f => f.Id == factionId))
            return (false, $"Faction {factionId} does not exist.");
        if (p.GetStanding(factionId) < 25)
            return (false, $"Standing with faction {factionId} is {p.GetStanding(factionId)}; commission requires +25.");
        p.CommissionFactionId = factionId;
        p.LastStipendTick = world.Tick;
        p.AddLog(world.Tick, $"Accepted commission from faction {factionId}.");
        world.Events.Add(new SimEvent(world.Tick, "player_commission", $"{p.ShipName} accepted a commission from faction {factionId} (standing {p.GetStanding(factionId)})."));
        return (true, $"Commission accepted from faction {factionId}.");
    }

    public static (bool Ok, string Message) ResignCommission(EconomyWorld world)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.CommissionFactionId.HasValue) return (false, "No active commission.");
        int factionId = p.CommissionFactionId.Value;
        p.CommissionFactionId = null;
        p.AddLog(world.Tick, $"Resigned commission from faction {factionId}.");
        world.Events.Add(new SimEvent(world.Tick, "player_commission_resigned", $"{p.ShipName} resigned commission from faction {factionId}."));
        return (true, $"Commission from faction {factionId} resigned.");
    }

    public static List<PlayerJob> GetAvailableJobs(EconomyWorld world)
    {
        var jobs = new List<PlayerJob>();
        int nextId = 1;
        foreach (var st in world.Stations)
        {
            foreach (var q in st.Quotes.Where(x => !x.IsSell))
            {
                bool urgent = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal)
                    && r.Inputs.Any(i => i.Commodity == q.Commodity))
                    || st.Demands.Any(d => d.Commodity == q.Commodity && d.Status.StartsWith("Shortage", StringComparison.Ordinal));
                int qty = Math.Clamp(q.AvailableQty, 4, 16);
                long bonus = (long)Math.Round(qty * CommodityCatalog.BasePrice(q.Commodity) * (urgent ? 0.55 : 0.25));
                jobs.Add(new PlayerJob
                {
                    Id = nextId++,
                    DestStationId = st.Id,
                    DestStationName = st.Name,
                    DestSystemId = st.SystemId,
                    Commodity = q.Commodity,
                    Quantity = qty,
                    BonusCredits = Math.Max(40, bonus),
                    DeadlineTick = world.Tick + 120,
                    IsUrgentShortage = urgent
                });
            }
        }
        return jobs.OrderByDescending(j => j.IsUrgentShortage)
                   .ThenByDescending(j => j.BonusCredits)
                   .Take(6)
                   .ToList();
    }

    public static (bool Ok, string Message) AcceptJob(EconomyWorld world, PlayerJob job)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (p.ActiveJob != null) return (false, "Already carrying an active delivery contract.");
        job.AcceptedTick = world.Tick;
        p.ActiveJob = job;
        string tag = job.IsUrgentShortage ? "URGENT " : "";
        p.AddLog(world.Tick, $"Accepted {tag}contract: deliver {job.Quantity} {job.Commodity} to {job.DestStationName} (+{job.BonusCredits} cr bonus).");
        return (true, $"Accepted contract to {job.DestStationName}.");
    }

    public static RefitUpgrade? GetNextRefit(PlayerShip p, string slot)
    {
        int nextTier = slot switch
        {
            "cargo" => p.CargoTier + 1,
            "engine" => p.EngineTier + 1,
            "fuel" => p.FuelTankTier + 1,
            _ => -1
        };
        return Upgrades.FirstOrDefault(u => u.Slot == slot && u.Tier == nextTier);
    }

    public static (bool Ok, string Message) BuyRefit(EconomyWorld world, string slot)
    {
        var p = world.Player ?? throw new InvalidOperationException("No player ship.");
        if (!p.DockedStationId.HasValue) return (false, "Must be docked at a station to refit.");
        var upgrade = GetNextRefit(p, slot);
        if (upgrade == null) return (false, $"Slot '{slot}' is already at maximum tier.");

        var playerFirm = world.GetFirm(p.FirmId);
        if (playerFirm.Credits < upgrade.Cost)
            return (false, $"Need {upgrade.Cost} cr for {upgrade.Name} (have {playerFirm.Credits} cr).");

        var st = world.GetStation(p.DockedStationId.Value);
        if (!Simulator.TryTransfer(world, p.FirmId, st.OwnerFirmId, upgrade.Cost, $"{p.ShipName} refit: {upgrade.Name}"))
            return (false, "Credit transfer failed.");

        switch (slot)
        {
            case "cargo":
                p.CargoTier = upgrade.Tier;
                p.CargoCapacity = upgrade.Tier == 2 ? 28 : 44;
                break;
            case "engine":
                p.EngineTier = upgrade.Tier;
                p.CruiseSpeed = upgrade.Tier == 2 ? 80.0 : 110.0;
                p.ThrustAccel = upgrade.Tier == 2 ? 350.0 : 440.0;
                break;
            case "fuel":
                p.FuelTankTier = upgrade.Tier;
                p.FuelCapacity = upgrade.Tier == 2 ? 110 : 160;
                break;
        }
        p.AddLog(world.Tick, $"Installed {upgrade.Name} at {st.Name} (-{upgrade.Cost} cr).");
        return (true, $"Installed {upgrade.Name}!");
    }
}

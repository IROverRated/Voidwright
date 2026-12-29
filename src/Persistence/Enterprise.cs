using Voidwright.Economy;

namespace Voidwright.Persistence;

public sealed record EnterpriseSummary(
    long FirmCredits,
    int OwnedFreighters,
    int FreighterDeliveries,
    int OwnedStations,
    int OwnedPatrols,
    int PatrolBlockadesCleared,
    int ModulesInstalled);

public static class EnterpriseActions
{
    public const long FreighterCost = 2400;
    public const long StationCost = 3200;
    public const long StorageModuleCost = 1200;
    public const long ProductionModuleCost = 1800;
    public const long PatrolCost = 2800;

    public static (bool Ok, string Message) CommissionFreighter(CampaignState state, string? customName = null)
    {
        var econ = state.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        long avail = Simulator.AvailableCash(econ, p.FirmId);
        if (avail < FreighterCost)
            return (false, $"Need {FreighterCost} cr available to commission a freighter (have {avail} cr).");

        if (!Simulator.TryTransfer(econ, p.FirmId, EconomyWorld.LaborPoolAccountId, FreighterCost, "Player commissioned autonomous freighter"))
            return (false, "Credit transfer failed.");

        int ownedCount = econ.Haulers.Count(h => h.OwnerFirmId == p.FirmId) + 1;
        string name = string.IsNullOrWhiteSpace(customName) ? $"Wayfarer Freight-{ownedCount}" : customName;
        int initFuel = 60;
        var hauler = new Hauler
        {
            Id = econ.Haulers.Count,
            Name = name,
            OwnerFirmId = p.FirmId,
            CurrentSystemId = p.CurrentSystemId,
            CargoCapacity = 18,
            Fuel = initFuel,
            FuelCapacity = 90,
            Speed = 58
        };
        econ.Inventory.Founding[Commodity.Fuel] += initFuel;
        econ.Haulers.Add(hauler);

        string msg = $"Commissioned autonomous freighter {name} in system #{p.CurrentSystemId} (-{FreighterCost} cr).";
        state.LastStatus = msg;
        p.AddLog(state.World.Tick, msg);
        state.World.History.Add(new HistoryRecord(state.World.Tick, state.World.CurrentYear, "Enterprise",
            $"{state.Dossier.CaptainName} commissioned freighter {name}.", [state.PlayerCharacterId]));
        PersistenceChecks.Validate(state.World);
        return (true, msg);
    }

    public static (bool Ok, string Message) ConfigureFreighterOrder(CampaignState campaign, int haulerId, int? homeSystemId, int maxJumpRange, IEnumerable<Commodity>? allowedCommodities)
    {
        var econ = campaign.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        var hauler = econ.Haulers.FirstOrDefault(h => h.Id == haulerId);
        if (hauler == null)
            return (false, $"No freighter with ID {haulerId}.");
        if (hauler.OwnerFirmId != p.FirmId)
            return (false, $"{hauler.Name} is not owned by your enterprise.");

        hauler.HomeSystemId = homeSystemId;
        hauler.MaxJumpRange = Math.Max(0, maxJumpRange);
        hauler.AllowedCommodities.Clear();
        if (allowedCommodities != null)
            foreach (var c in allowedCommodities)
                if (!hauler.AllowedCommodities.Contains(c)) hauler.AllowedCommodities.Add(c);

        string commodities = hauler.AllowedCommodities.Count == 0 ? "all" : string.Join(", ", hauler.AllowedCommodities);
        string msg = $"Standing order set for {hauler.Name}: home {(homeSystemId?.ToString() ?? "none")}, max jump range {hauler.MaxJumpRange}, commodities {commodities}.";
        campaign.LastStatus = msg;
        p.AddLog(campaign.World.Tick, msg);
        econ.Events.Add(new SimEvent(campaign.World.Tick, "freighter_order", msg));
        PersistenceChecks.Validate(campaign.World);
        return (true, msg);
    }

    public static (bool Ok, string Message) BuildStation(CampaignState state, string role)
    {
        var econ = state.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        role = role.ToLowerInvariant();
        if (role is not ("mine" or "refinery" or "fuel_depot"))
            return (false, "Choose station role: mine, refinery, or fuel_depot.");

        long avail = Simulator.AvailableCash(econ, p.FirmId);
        if (avail < StationCost)
            return (false, $"Need {StationCost} cr available to build a {role} (have {avail} cr).");

        if (!Simulator.TryTransfer(econ, p.FirmId, EconomyWorld.LaborPoolAccountId, StationCost, $"Player constructed {role} station"))
            return (false, "Credit transfer failed.");

        var sys = econ.Map.Systems[p.CurrentSystemId];
        string sysLabel = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        string suffix = role switch { "mine" => "Outpost Mine", "refinery" => "Refinery Hub", _ => "Fuel Works" };
        var st = new Station
        {
            Id = econ.Stations.Count,
            Name = $"{sysLabel} {suffix}",
            SystemId = p.CurrentSystemId,
            OwnerFirmId = p.FirmId,
            Role = role
        };

        switch (role)
        {
            case "mine":
                st.Capacity[Commodity.Ore] = 160;
                st.Production.Add(new ProductionRule
                {
                    Name = "Player Ore Extraction",
                    Outputs = [new(Commodity.Ore, 5)],
                    TicksPerCycle = 3,
                    OperatingWage = 6
                });
                break;
            case "refinery":
                st.Capacity[Commodity.Ore] = 160;
                st.Capacity[Commodity.Fuel] = 120;
                st.Capacity[Commodity.Metal] = 140;
                st.Production.Add(new ProductionRule
                {
                    Name = "Player Industrial Smelting",
                    Inputs = [new(Commodity.Ore, 2), new(Commodity.Fuel, 1)],
                    Outputs = [new(Commodity.Metal, 2)],
                    TicksPerCycle = 4,
                    OperatingWage = 9
                });
                break;
            case "fuel_depot":
                st.Capacity[Commodity.Fuel] = 200;
                st.Production.Add(new ProductionRule
                {
                    Name = "Player Hydrogen Cracking",
                    Outputs = [new(Commodity.Fuel, 6)],
                    TicksPerCycle = 3,
                    OperatingWage = 5
                });
                break;
        }

        econ.Stations.Add(st);
        Pricing.RefreshQuotes(econ);

        string msg = $"Constructed {st.Name} ({role}) in {sysLabel} (-{StationCost} cr).";
        state.LastStatus = msg;
        p.AddLog(state.World.Tick, msg);
        state.World.History.Add(new HistoryRecord(state.World.Tick, state.World.CurrentYear, "Enterprise",
            $"{state.Dossier.CaptainName} constructed {st.Name} in {sysLabel}.", [state.PlayerCharacterId, st.Id]));
        PersistenceChecks.Validate(state.World);
        return (true, msg);
    }

    public static (bool Ok, string Message) AddStationModule(CampaignState state, int stationId, string moduleKind)
    {
        var econ = state.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        if (stationId < 0 || stationId >= econ.Stations.Count)
            return (false, "Invalid station ID.");
        var st = econ.Stations[stationId];
        if (st.OwnerFirmId != p.FirmId)
            return (false, $"{st.Name} is not owned by your enterprise.");

        moduleKind = moduleKind.ToLowerInvariant();
        long cost = moduleKind switch
        {
            "storage" => StorageModuleCost,
            "production" => ProductionModuleCost,
            _ => -1
        };
        if (cost < 0) return (false, "Choose moduleKind: storage or production.");

        long avail = Simulator.AvailableCash(econ, p.FirmId);
        if (avail < cost)
            return (false, $"Need {cost} cr for {moduleKind} module (have {avail} cr).");

        if (!Simulator.TryTransfer(econ, p.FirmId, EconomyWorld.LaborPoolAccountId, cost, $"Station module {moduleKind} at {st.Name}"))
            return (false, "Credit transfer failed.");

        st.InstalledModules.Add(moduleKind);

        if (moduleKind == "storage")
        {
            foreach (var key in st.Capacity.Keys.ToArray())
                st.Capacity[key] += 80;
        }
        else
        {
            for (int i = 0; i < st.Production.Count; i++)
            {
                var r = st.Production[i];
                st.Production[i] = new ProductionRule
                {
                    Name = r.Name,
                    Inputs = r.Inputs,
                    Outputs = r.Outputs,
                    TicksPerCycle = Math.Max(2, r.TicksPerCycle - 1),
                    OperatingWage = r.OperatingWage,
                    ProgressTicks = r.ProgressTicks,
                    CyclesCompleted = r.CyclesCompleted,
                    StarvedTicks = r.StarvedTicks,
                    OutputFullTicks = r.OutputFullTicks,
                    Status = r.Status
                };
            }
        }

        string msg = $"Installed {moduleKind} module on {st.Name} (-{cost} cr).";
        state.LastStatus = msg;
        p.AddLog(state.World.Tick, msg);
        PersistenceChecks.Validate(state.World);
        return (true, msg);
    }

    public static (bool Ok, string Message) CommissionPatrol(CampaignState state)
    {
        var econ = state.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        long avail = Simulator.AvailableCash(econ, p.FirmId);
        if (avail < PatrolCost)
            return (false, $"Need {PatrolCost} cr available to commission a patrol group (have {avail} cr).");

        if (!Simulator.TryTransfer(econ, p.FirmId, EconomyWorld.LaborPoolAccountId, PatrolCost, "Player commissioned delegated patrol fleet"))
            return (false, "Credit transfer failed.");

        int idx = state.World.DelegatedFleets.Count + 1;
        var fleet = new DelegatedFleet
        {
            Id = idx,
            Name = $"Wayfarer Security-{idx}",
            FirmId = p.FirmId,
            CommanderId = state.PlayerCharacterId,
            HomeSystemId = p.CurrentSystemId,
            CurrentSystemId = p.CurrentSystemId,
            Ships = 4,
            Policy = "Patrol"
        };
        state.World.DelegatedFleets.Add(fleet);

        string msg = $"Commissioned delegated patrol {fleet.Name} (-{PatrolCost} cr).";
        state.LastStatus = msg;
        p.AddLog(state.World.Tick, msg);
        state.World.History.Add(new HistoryRecord(state.World.Tick, state.World.CurrentYear, "Enterprise",
            $"{state.Dossier.CaptainName} commissioned patrol fleet {fleet.Name}.", [state.PlayerCharacterId, fleet.Id]));
        PersistenceChecks.Validate(state.World);
        return (true, msg);
    }

    public static EnterpriseSummary GetSummary(CampaignState state)
    {
        var econ = state.World.Economy;
        var p = econ.Player!;
        var ownedHaulers = econ.Haulers.Where(h => h.OwnerFirmId == p.FirmId).ToArray();
        var ownedStations = econ.Stations.Where(st => st.OwnerFirmId == p.FirmId).ToArray();
        var ownedPatrols = state.World.DelegatedFleets.Where(f => f.FirmId == p.FirmId).ToArray();
        int modules = ownedStations.Sum(st => st.InstalledModules.Count);
        return new EnterpriseSummary(
            FirmCredits: econ.GetFirm(p.FirmId).Credits,
            OwnedFreighters: ownedHaulers.Length,
            FreighterDeliveries: ownedHaulers.Sum(h => h.DeliveriesCompleted),
            OwnedStations: ownedStations.Length,
            OwnedPatrols: ownedPatrols.Length,
            PatrolBlockadesCleared: ownedPatrols.Sum(f => f.BlockadesCleared),
            ModulesInstalled: modules);
    }
}

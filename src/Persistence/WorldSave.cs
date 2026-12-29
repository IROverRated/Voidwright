using System.Text.Json;
using System.Text.Json.Serialization;
using Voidwright.Economy;

namespace Voidwright.Persistence;

public sealed record WorldSaveEnvelope(
    int SaveVersion,
    Map Map,
    AutonomyWorld World);

public static class WorldSave
{
    public const int CurrentSaveVersion = 1;

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate
    };

    public static void Save(AutonomyWorld world, string path)
    {
        PersistenceChecks.Validate(world);
        var envelope = new WorldSaveEnvelope(CurrentSaveVersion, world.Economy.Map, world);
        string target = Path.GetFullPath(path);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(fs, envelope, JsonOpts);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static AutonomyWorld Load(string path)
    {
        using var fs = File.OpenRead(path);
        var envelope = JsonSerializer.Deserialize<WorldSaveEnvelope>(fs, JsonOpts)
            ?? throw new InvalidDataException("Empty or unreadable Voidwright save file.");
        if (envelope.SaveVersion != CurrentSaveVersion)
            throw new InvalidDataException($"Unsupported save version {envelope.SaveVersion} (expected {CurrentSaveVersion}).");
        if (envelope.Map == null || envelope.World == null || envelope.World.Economy == null)
            throw new InvalidDataException("Incomplete Voidwright save file.");

        Checks.Validate(envelope.Map);
        // Reattach non-serialized Map reference inside EconomyWorld
        var reloadedEcon = new EconomyWorld
        {
            ScenarioName = envelope.World.Economy.ScenarioName,
            Seed = envelope.World.Economy.Seed,
            Map = envelope.Map,
            Tick = envelope.World.Economy.Tick,
            InitialTotalCredits = envelope.World.Economy.InitialTotalCredits,
            LaborPoolCredits = envelope.World.Economy.LaborPoolCredits,
            Player = envelope.World.Economy.Player,
            TotalDeliveries = envelope.World.Economy.TotalDeliveries,
            CancelledContracts = envelope.World.Economy.CancelledContracts,
            InterceptedShipments = envelope.World.Economy.InterceptedShipments,
            ShipyardDemand = envelope.World.Economy.ShipyardDemand,
            ShipsBuilt = envelope.World.Economy.ShipsBuilt,
            ShipsDestroyed = envelope.World.Economy.ShipsDestroyed,
            ShipyardCycles = envelope.World.Economy.ShipyardCycles,
            ProcurementOrdersIssued = envelope.World.Economy.ProcurementOrdersIssued,
            ProcurementDeliveries = envelope.World.Economy.ProcurementDeliveries,
            ProcurementUnitsDelivered = envelope.World.Economy.ProcurementUnitsDelivered,
            ProcurementCreditsSpent = envelope.World.Economy.ProcurementCreditsSpent,
            Expansions = envelope.World.Economy.Expansions,
            SystemsClaimed = envelope.World.Economy.SystemsClaimed,
            StationModulesBuilt = envelope.World.Economy.StationModulesBuilt,
            Auctions = envelope.World.Economy.Auctions,
            Bailouts = envelope.World.Economy.Bailouts,
            CrossFactionDeliveries = envelope.World.Economy.CrossFactionDeliveries,
            SameFactionDeliveries = envelope.World.Economy.SameFactionDeliveries,
            TariffCreditsCollected = envelope.World.Economy.TariffCreditsCollected,
            EmbargoBlockedContracts = envelope.World.Economy.EmbargoBlockedContracts,
            DiplomaticEventsCount = envelope.World.Economy.DiplomaticEventsCount,
            AttritionRate = envelope.World.Economy.AttritionRate,
            TotalSalvageUnitsRecovered = envelope.World.Economy.TotalSalvageUnitsRecovered,
            PatrolsBuilt = envelope.World.Economy.PatrolsBuilt,
            PatrolsLost = envelope.World.Economy.PatrolsLost,
            CombatRepairCreditsSpent = envelope.World.Economy.CombatRepairCreditsSpent,
            RaidsPrevented = envelope.World.Economy.RaidsPrevented,
            BlockadesCleared = envelope.World.Economy.BlockadesCleared,
            PiracyIncidents = envelope.World.Economy.PiracyIncidents,
            PiracyRate = envelope.World.Economy.PiracyRate,
            LastPiracySystemId = envelope.World.Economy.LastPiracySystemId,
            LastPiracyTick = envelope.World.Economy.LastPiracyTick,
            FuelUnitsPerDistance = envelope.World.Economy.FuelUnitsPerDistance,
            QuoteMaxAgeTicks = envelope.World.Economy.QuoteMaxAgeTicks,
            EnableGalaxyEvents = envelope.World.Economy.EnableGalaxyEvents,
            GalaxyEventsTriggered = envelope.World.Economy.GalaxyEventsTriggered
        };
        if (envelope.World.Economy.Factions != null) reloadedEcon.Factions.AddRange(envelope.World.Economy.Factions);
        if (envelope.World.Economy.FactionRelations != null) reloadedEcon.FactionRelations.AddRange(envelope.World.Economy.FactionRelations);
        reloadedEcon.Firms.AddRange(envelope.World.Economy.Firms);
        // Backfill Slice 2 field for saves written before StartingCredits existed.
        foreach (var f in reloadedEcon.Firms)
            if (f.StartingCredits <= 0) f.StartingCredits = f.Credits;
        reloadedEcon.Stations.AddRange(envelope.World.Economy.Stations);
        reloadedEcon.Haulers.AddRange(envelope.World.Economy.Haulers);
        reloadedEcon.HaulerPools.AddRange(envelope.World.Economy.HaulerPools);
        reloadedEcon.Miners.AddRange(envelope.World.Economy.Miners);
        if (envelope.World.Economy.Patrols != null) reloadedEcon.Patrols.AddRange(envelope.World.Economy.Patrols);
        reloadedEcon.Reserves.AddRange(envelope.World.Economy.Reserves);
        foreach (var r in reloadedEcon.Reserves) reloadedEcon.ReserveIndex[(r.SystemId, r.Commodity)] = r;
        if (envelope.World.Economy.ProcurementOrders != null)
            reloadedEcon.ProcurementOrders.AddRange(envelope.World.Economy.ProcurementOrders);
        if (envelope.World.Economy.ActiveGalaxyEvents != null)
            reloadedEcon.ActiveGalaxyEvents.AddRange(envelope.World.Economy.ActiveGalaxyEvents);
        reloadedEcon.Disruptions.AddRange(envelope.World.Economy.Disruptions);
        reloadedEcon.MoneyLedger.AddRange(envelope.World.Economy.MoneyLedger);
        reloadedEcon.Events.AddRange(envelope.World.Economy.Events);
        reloadedEcon.Checkpoints.AddRange(envelope.World.Economy.Checkpoints);
        foreach (var c in CommodityCatalog.All)
        {
            reloadedEcon.Inventory.Founding[c] = envelope.World.Economy.Inventory.Founding.GetValueOrDefault(c);
            reloadedEcon.Inventory.Extracted[c] = envelope.World.Economy.Inventory.Extracted.GetValueOrDefault(c);
            reloadedEcon.Inventory.Produced[c] = envelope.World.Economy.Inventory.Produced.GetValueOrDefault(c);
            reloadedEcon.Inventory.ConsumedByRecipe[c] = envelope.World.Economy.Inventory.ConsumedByRecipe.GetValueOrDefault(c);
            reloadedEcon.Inventory.ConsumedByDemand[c] = envelope.World.Economy.Inventory.ConsumedByDemand.GetValueOrDefault(c);
            reloadedEcon.Inventory.DestroyedInTransit[c] = envelope.World.Economy.Inventory.DestroyedInTransit.GetValueOrDefault(c);
            reloadedEcon.Inventory.Salvaged[c] = envelope.World.Economy.Inventory.Salvaged.GetValueOrDefault(c);
        }
        foreach (var kv in envelope.World.Economy.PriceStats)
            reloadedEcon.PriceStats[kv.Key] = kv.Value;
        if (envelope.World.Economy.PriceHistory != null)
            reloadedEcon.PriceHistory.AddRange(envelope.World.Economy.PriceHistory);

        envelope.World.Economy = reloadedEcon;
        PersistenceChecks.Validate(envelope.World);
        return envelope.World;
    }
}

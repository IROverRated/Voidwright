using System.Text.Json.Serialization;

namespace Voidwright.Economy;

public enum HaulerState
{
    Idle,
    HeadingToPickup,
    HeadingToDropoff,
    Refueling,
    Stranded
}

public sealed record CommodityAmount(Commodity Commodity, int Quantity);

public sealed class ProductionRule
{
    public string Name { get; init; } = "";
    public CommodityAmount[] Inputs { get; init; } = [];
    public CommodityAmount[] Outputs { get; init; } = [];
    public int TicksPerCycle { get; set; } = 5;
    public int OperatingWage { get; set; } = 8;
    // Extraction descriptor: when set (or when Inputs is empty), each output
    // is drawn from the finite reserve keyed by (station system, output
    // commodity) instead of being conjured. SourceCommodity is the primary
    // reserve commodity for reporting; per-output draws use each output's
    // own commodity so multi-output extraction (RareOre + Ore) draws both.
    public Commodity? SourceCommodity { get; init; }
    public bool IsExtraction => Inputs.Length == 0;
    public int ProgressTicks { get; set; }
    public int CyclesCompleted { get; set; }
    public int StarvedTicks { get; set; }
    public int OutputFullTicks { get; set; }
    public string Status { get; set; } = "Active";
}

public sealed class DemandRule
{
    public Commodity Commodity { get; init; }
    public int TargetStock { get; init; } = 40;
    public int ConsumePerCycle { get; init; } = 2;
    // Accumulate-only demands (shipyard construction inputs) never
    // consume stock, but still report Shortage below target so buy
    // quotes stay at the starved price that attracts deliveries.
    public bool AccumulateOnly { get; init; }
    public int TicksPerCycle { get; init; } = 6;
    public int ProgressTicks { get; set; }
    public int TotalConsumed { get; set; }
    public int ShortageTicks { get; set; }
    public string Status { get; set; } = "Supplied";
}

public sealed record MarketQuote(
    int StationId,
    int SystemId,
    Commodity Commodity,
    bool IsSell,
    int UnitPrice,
    int AvailableQty,
    int IssuedTick,
    int MaxAgeTicks);

public sealed class Faction
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Code { get; init; } = "";
}

// Canonical order: FactionAId < FactionBId. Standing -100..100,
// TariffBps 0..5000 (basis points of sell price per unit).
public sealed class FactionRelation
{
    public int FactionAId { get; set; }
    public int FactionBId { get; set; }
    public int Standing { get; set; }
    public int TariffBps { get; set; }
    public bool Embargo { get; set; }
    // Slice 5: dynamic diplomacy. DeliveriesCompleted counts cross-faction
    // dropoffs for this pair (every 10 nudges Standing +1); LastDiplomacyTick
    // records the last StepDiplomacy evaluation. Old saves default to 0.
    public int DeliveriesCompleted { get; set; }
    public int LastDiplomacyTick { get; set; }
}

public sealed class Firm
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "independent";
    // 0 = neutral / independent (no faction). Faction ids start at 1.
    public int FactionId { get; set; }
    public long Credits { get; set; }
    // Capital at creation (after any scenario scaling); expansion needs
    // Credits > 3 * StartingCredits. Old saves default to 0 and are
    // backfilled from Credits on load (WorldSave.Load).
    public long StartingCredits { get; set; }
    public long Revenue { get; set; }
    public long Expenses { get; set; }
    public long WagesPaid { get; set; }
    public bool Bankrupt { get; set; }
    // Consecutive ticks at 0 credits; insolvency after 50 (cash-starved).
    public int CashStarvedTicks { get; set; }
    // Consecutive ticks while Bankrupt; auction/bailout at >= 200.
    public int BankruptTicks { get; set; }
}

public sealed class Station
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int SystemId { get; init; }
    public int OwnerFirmId { get; set; }
    public string Role { get; init; } = "station";
    public Dictionary<Commodity, int> Stock { get; } = new();
    public Dictionary<Commodity, int> Capacity { get; } = new();
    public Dictionary<Commodity, int> ReservedOut { get; } = new();
    public Dictionary<Commodity, int> ReservedIn { get; } = new();
    public long ReservedCash { get; set; }
    public List<ProductionRule> Production { get; } = new();
    public List<string> InstalledModules { get; } = new();
    // Endogenous population: grows when Supplies and Fuel are stocked,
    // shrinks on shortage. Drives civic spending weight (not mass/money).
    public int Population { get; set; }
    // Slice 27: emergency rationing flag for colony stations (Demands
    // present) with zero Supplies or zero Fuel. Refreshed every tick by
    // Simulator.StepDemandAndCivicFlow; does not alter population formulas.
    public bool RationingActive { get; set; }
    public List<DemandRule> Demands { get; } = new();
    public List<MarketQuote> Quotes { get; } = new();

    public int GetStock(Commodity c) => Stock.GetValueOrDefault(c);
    public int GetCapacity(Commodity c) => Capacity.GetValueOrDefault(c);
    public int GetReservedOut(Commodity c) => ReservedOut.GetValueOrDefault(c);
    public int GetReservedIn(Commodity c) => ReservedIn.GetValueOrDefault(c);
    public int AvailableToSell(Commodity c) => Math.Max(0, GetStock(c) - GetReservedOut(c));
    public int AvailableSpace(Commodity c) => Math.Max(0, GetCapacity(c) - GetStock(c) - GetReservedIn(c));
}

public sealed class ProcurementOrder
{
    public int Id { get; init; }
    public int StationId { get; init; }
    public Commodity Commodity { get; init; }
    public int QuantityRequested { get; init; }
    public int QuantityDelivered { get; set; }
    // Premium over the normal market buy price (1.45x base price at
    // issuance; Pricing.RefreshQuotes boosts the live quote above the
    // dearest normal buy quote so procurement outbids normal demand).
    public double PriceMultiplier { get; init; } = 1.45;
    public int UnitPrice { get; set; }
    public int IssuedTick { get; init; }
    public int ExpiryTick { get; init; }
    public bool Completed { get; set; }
    public bool Expired { get; set; }
    public int Remaining => Math.Max(0, QuantityRequested - QuantityDelivered);
    public bool IsActive(int tick) => !Completed && !Expired && tick < ExpiryTick && Remaining > 0;
}

public sealed class TradeContract
{
    public int SourceStationId { get; init; }
    public int DestStationId { get; init; }
    public Commodity Commodity { get; init; }
    public int Quantity { get; set; }
    public int BuyUnitPrice { get; init; }
    public int SellUnitPrice { get; init; }
    public long DestReservedCash { get; set; }
    public int[] Route { get; set; } = [];
    public int RouteStep { get; set; }
    public double LegProgress { get; set; }
    public bool PickedUp { get; set; }
    public int CreatedTick { get; init; }
    public int ExpectedMargin { get; init; }
}

public sealed class Hauler
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int OwnerFirmId { get; init; }
    public int CurrentSystemId { get; set; }
    public int CargoCapacity { get; init; } = 20;
    public Commodity? CargoKind { get; set; }
    public int CargoQty { get; set; }
    public int Fuel { get; set; } = 40;
    public int FuelCapacity { get; init; } = 60;
    public double Speed { get; init; } = 35.0; // galaxy units per tick
    public int WagePerTick { get; init; } = 2;
    public int MaintenancePerTick { get; init; } = 1;
    public HaulerState State { get; set; } = HaulerState.Idle;
    public TradeContract? ActiveContract { get; set; }
    public int DeliveriesCompleted { get; set; }
    public int UnitsDelivered { get; set; }
    public int IdleTicks { get; set; }
    public int BlockedTicks { get; set; }
    public string StatusReason { get; set; } = "Ready for dispatch.";
    public string? LastOrderSummary { get; set; }
    public List<string> DecisionHistory { get; } = new();
    // Slice 23 standing orders: null home / 0 range / empty allow-list
    // mean unfiltered (historical behaviour). NetProfitEarned is the
    // cumulative (sell - buy) * delivered margin over completed dropoffs.
    public int? HomeSystemId { get; set; }
    public int MaxJumpRange { get; set; }
    public List<Commodity> AllowedCommodities { get; } = new();
    public long NetProfitEarned { get; set; }

    public void RecordDecision(int tick, string entry)
    {
        StatusReason = entry;
        DecisionHistory.Add($"[t={tick}] {entry}");
        if (DecisionHistory.Count > 24) DecisionHistory.RemoveAt(0);
    }
}

// Aggregate fleet pool: idle, uncontracted haulers of one firm sharing
// a home system and ship template. Pooled ships cost O(1) per pool per
// tick (one aggregate wage transfer, one dispatch attempt) instead of
// O(1) per ship. A ship materializes into an individual Hauler only
// when it takes a contract; pooled ships are never rendered or
// individually tracked. AggregateFuel is the sum of fuel across the
// pooled ships and is counted in conservation (Checks.Reconcile).
public sealed class HaulerPool
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int OwnerFirmId { get; init; }
    public int HomeSystemId { get; init; }
    public int Count { get; set; }
    public int CargoCapacity { get; init; } = 18;
    public int FuelCapacity { get; init; } = 90;
    public double Speed { get; init; } = 20.0;
    public int WagePerTick { get; init; } = 2;
    public int MaintenancePerTick { get; init; } = 1;
    public int AggregateFuel { get; set; }
    public int DeliveriesCompleted { get; set; }
    public int UnitsDelivered { get; set; }
    public int IdleTicks { get; set; }
}

// Incremental quote index, rebuilt by Pricing.RefreshQuotes each tick
// instead of re-GroupBy-ing all quotes in StepHaulers. Runtime cache
// only: never serialized, always rebuilt before dispatch reads it.
public sealed class QuoteIndexData
{
    public MarketQuote[] Sells { get; set; } = [];
    public Dictionary<Commodity, MarketQuote[]> BuysByCommodity { get; set; } = new();
}

public enum MinerState
{
    Idle,
    ToBelt,
    Loading,
    ToStation,
    Unloading
}

public sealed class Miner
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int OwnerFirmId { get; init; }
    public int CurrentSystemId { get; set; }
    public int CargoCapacity { get; init; } = 20;
    public Commodity? CargoKind { get; set; }
    public int CargoQty { get; set; }
    public int Fuel { get; set; } = 40;
    public int FuelCapacity { get; init; } = 60;
    public double Speed { get; init; } = 30.0;
    public int WagePerTick { get; init; } = 2;
    public int MaintenancePerTick { get; init; } = 1;
    public MinerState State { get; set; } = MinerState.Idle;
    public int TargetStationId { get; set; } = -1;
    public double LegProgress { get; set; }
    public int DeliveriesCompleted { get; set; }
    public int UnitsDelivered { get; set; }
    public int IdleTicks { get; set; }
    public int BlockedTicks { get; set; }
    public string StatusReason { get; set; } = "Ready for dispatch.";
    public List<string> DecisionHistory { get; } = new();

    public void RecordDecision(int tick, string entry)
    {
        StatusReason = entry;
        DecisionHistory.Add($"[t={tick}] {entry}");
        if (DecisionHistory.Count > 24) DecisionHistory.RemoveAt(0);
    }
}

public sealed class PatrolShip
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int OwnerFirmId { get; init; }
    public int FactionId { get; init; }
    public int HomeSystemId { get; init; }
    public int CurrentSystemId { get; set; }
    public int TargetSystemId { get; set; }
    public double LegProgress { get; set; }
    public int Fuel { get; set; }
    public int FuelCapacity { get; init; } = 60;
    public double Speed { get; init; } = 25.0;
    public int WagePerTick { get; init; } = 2;
    public double CombatReadiness { get; set; } = 1.0;
    public int PatrolsCompleted { get; set; }
    public int RaidsPrevented { get; set; }
    public int BlockadesCleared { get; set; }
    public string Status { get; set; } = "Patrolling";
}

public sealed record LedgerEntry(int Tick, int FromAccountId, int ToAccountId, long Amount, string Reason);

public sealed record SimEvent(int Tick, string Kind, string Detail);

public sealed class GalaxyEvent
{
    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public int SystemId { get; set; }
    public int StationId { get; set; } = -1;
    public int StartTick { get; set; }
    public int EndTick { get; set; }
    public string Detail { get; set; } = "";
    public bool IsActiveAt(int tick) => tick >= StartTick && tick < EndTick;
}

public sealed record RouteDisruption(int SystemA, int SystemB, int StartTick, int? EndTick, string Reason)
{
    public bool Matches(int a, int b) =>
        (SystemA == a && SystemB == b) || (SystemA == b && SystemB == a);

    public bool IsActiveAt(int tick) =>
        tick >= StartTick && (!EndTick.HasValue || tick < EndTick.Value);
}

public sealed class CommodityLedger
{
    public Dictionary<Commodity, long> Founding { get; } = new();
    public Dictionary<Commodity, long> Extracted { get; } = new();
    public Dictionary<Commodity, long> Produced { get; } = new();
    public Dictionary<Commodity, long> ConsumedByRecipe { get; } = new();
    public Dictionary<Commodity, long> ConsumedByDemand { get; } = new();
    public Dictionary<Commodity, long> DestroyedInTransit { get; } = new();
    // Slice 10: physical units recovered as post-battle salvage from
    // destroyed enemy ships into the player hold. Supply side of Reconcile.
    public Dictionary<Commodity, long> Salvaged { get; } = new();

    public CommodityLedger()
    {
        foreach (var c in CommodityCatalog.All)
        {
            Founding[c] = 0;
            Extracted[c] = 0;
            Produced[c] = 0;
            ConsumedByRecipe[c] = 0;
            ConsumedByDemand[c] = 0;
            DestroyedInTransit[c] = 0;
            Salvaged[c] = 0;
        }
    }
}

public sealed record EconomyCheckpoint(
    int Tick,
    int Deliveries,
    int ActiveShortageStations,
    int ActiveDisruptions,
    int IdleHaulers,
    int StrandedHaulers,
    Dictionary<string, double> MeanBuyPrices,
    Dictionary<string, int> TotalStock);

public sealed record PriceStat(int Min, int Max, long Sum, int Count);

public sealed record PriceSnapshot(int Tick, Dictionary<string, double> MeanBuyPrices);

public sealed record TradeOpportunity(Commodity Commodity, int SourceStationId, string SourceStationName, int SourceSystemId, int DestStationId, string DestStationName, int DestSystemId, int BuyPrice, int SellPrice, int UnitMargin, int AvailableQty, int JumpDistance);

public sealed class EconomyWorld
{
    public const int LaborPoolAccountId = -1;

    public string ScenarioName { get; init; } = "";
    public int Seed { get; init; }
    [JsonIgnore] public Map Map { get; init; } = null!;
    public int Tick { get; set; }
    public long InitialTotalCredits { get; set; }
    public long LaborPoolCredits { get; set; }
    public List<Firm> Firms { get; } = new();
    public List<Station> Stations { get; } = new();
    public List<Hauler> Haulers { get; } = new();
    public List<HaulerPool> HaulerPools { get; } = new();
    // Lane transit log for gate info: (tick, fromSystem, toSystem), capped.
    // Additive save field; old saves deserialize with an empty log.
    public List<(int Tick, int From, int To)> LaneTransitLog { get; } = new();
    public List<Miner> Miners { get; } = new();
    public List<PatrolShip> Patrols { get; } = new();
    public int PatrolsBuilt { get; set; }
    public int PatrolsLost { get; set; }
    // Slice 10: total physical units recovered as post-battle salvage.
    public int TotalSalvageUnitsRecovered { get; set; }
    public long CombatRepairCreditsSpent { get; set; }
    public int RaidsPrevented { get; set; }
    public int BlockadesCleared { get; set; }
    public int PiracyIncidents { get; set; }
    public double PiracyRate { get; set; }
    // Slice 21: most recent piracy hotspot (destination system of the
    // last successful raid). -1 = none recorded; old saves default to -1.
    public int LastPiracySystemId { get; set; } = -1;
    public int LastPiracyTick { get; set; } = -1;
    public List<ReserveState> Reserves { get; } = new();

    [JsonIgnore] public Dictionary<(int SystemId, Commodity Commodity), ReserveState> ReserveIndex { get; } = new();
    public ReserveState? GetReserve(int systemId, Commodity commodity) =>
        ReserveIndex.TryGetValue((systemId, commodity), out var r) ? r : null;
    public PlayerShip? Player { get; set; }
    public List<RouteDisruption> Disruptions { get; } = new();
    public CommodityLedger Inventory { get; } = new();
    public List<LedgerEntry> MoneyLedger { get; } = new();
    public List<SimEvent> Events { get; } = new();
    public List<EconomyCheckpoint> Checkpoints { get; } = new();

    // Rolling price observations per commodity
    public Dictionary<Commodity, PriceStat> PriceStats { get; } = new();
    // Slice 17: rolling galaxy-wide mean buy-price snapshots, sampled
    // every 20 ticks and capped at 60 entries. Additive save field;
    // old saves deserialize with an empty history.
    public List<PriceSnapshot> PriceHistory { get; } = new();
    [JsonIgnore] public QuoteIndexData QuoteIndex { get; set; } = new();

    // Per-tick path cache (disruptions are static within a Step). Cleared
    // at the start of Simulator.Step; never serialized.
    [JsonIgnore] public Dictionary<(int From, int To), PathResult?> PathCache { get; } = new();
    // Lane adjacency for the current tick (disruptions static within a Step).
    [JsonIgnore] public List<(int To, double Dist)>[]? AdjacencyCache { get; set; }
    [JsonIgnore] public int AdjacencyTick { get; set; } = -1;
    // Cash committed to unpicked contracts per firm (qty x buy price).
    // Rebuilt once per Simulator.Step and updated incrementally on
    // contract transitions; never serialized. AvailableCash reads it
    // in O(1) instead of rescanning every hauler per call.
    [JsonIgnore] public Dictionary<int, long> PendingPickupCash { get; } = new();
    // ReservedCash summed per firm, rebuilt once per Simulator.Step.
    // AvailableCash reads it in O(1) instead of rescanning all stations.
    [JsonIgnore] public Dictionary<int, long> ReservedCashByFirm { get; } = new();
    public int TotalDeliveries { get; set; }
    public int CancelledContracts { get; set; }
    public int InterceptedShipments { get; set; }
    // Shipyard loop: replacement demand raised by ship losses, fulfilled
    // by shipyard stations building haulers from physical inputs.
    public int ShipyardDemand { get; set; }
    public int ShipsBuilt { get; set; }
    public int ShipsDestroyed { get; set; }
    public int ShipyardCycles { get; set; }
    // Government procurement (Slice 3).
    public List<GalaxyEvent> ActiveGalaxyEvents { get; } = new();
    public int GalaxyEventsTriggered { get; set; }
    public bool EnableGalaxyEvents { get; set; }
    public List<ProcurementOrder> ProcurementOrders { get; } = new();
    public int ProcurementOrdersIssued { get; set; }
    public int ProcurementDeliveries { get; set; }
    public int ProcurementUnitsDelivered { get; set; }
    public long ProcurementCreditsSpent { get; set; }
    // Factions and diplomacy (Slice 4).
    public List<Faction> Factions { get; } = new();
    public List<FactionRelation> FactionRelations { get; } = new();
    public int CrossFactionDeliveries { get; set; }
    public int SameFactionDeliveries { get; set; }
    public long TariffCreditsCollected { get; set; }
    public int EmbargoBlockedContracts { get; set; }
    public int DiplomaticEventsCount { get; set; }
    // Firm lifecycle counters (Slice 2).
    public int Expansions { get; set; }
    // Slice 18: firm expansions that first claimed an unclaimed system.
    public int SystemsClaimed { get; set; }
    public int StationModulesBuilt { get; set; }
    public int Auctions { get; set; }
    public int Bailouts { get; set; }
    // Per-ship per-tick attrition probability (deterministic hash draw
    // over seed/tick/ship id; no RNG state, so save/load is exact).
    public double AttritionRate { get; set; }
    public double FuelUnitsPerDistance { get; init; } = 0.015;
    public int QuoteMaxAgeTicks { get; init; } = 12;

    public Firm GetFirm(int firmId) => Firms[firmId];
    public Station GetStation(int stationId) => Stations[stationId];

    // Neutral default when no relation is stored; never mutates state.
    public FactionRelation GetRelation(int factionA, int factionB)
    {
        int a = Math.Min(factionA, factionB), b = Math.Max(factionA, factionB);
        return FactionRelations.FirstOrDefault(r => r.FactionAId == a && r.FactionBId == b)
            ?? new FactionRelation { FactionAId = a, FactionBId = b };
    }

    public void SetTariff(int factionA, int factionB, int tariffBps)
    {
        var r = GetRelation(factionA, factionB);
        r.TariffBps = Math.Clamp(tariffBps, 0, 5000);
        UpsertRelation(r);
    }

    public void SetEmbargo(int factionA, int factionB, bool embargo)
    {
        var r = GetRelation(factionA, factionB);
        r.Embargo = embargo;
        UpsertRelation(r);
    }

    void UpsertRelation(FactionRelation relation)
    {
        int idx = FactionRelations.FindIndex(r => r.FactionAId == relation.FactionAId && r.FactionBId == relation.FactionBId);
        if (idx >= 0) FactionRelations[idx] = relation; else FactionRelations.Add(relation);
    }
}

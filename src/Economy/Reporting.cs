namespace Voidwright.Economy;

// Slice 27: corporate net-worth leaderboard entry. NetWorth =
// Credits + StockValue + StationCount * 800.
public sealed record FirmValuation(int FirmId, string Name, string Kind, int FactionId, long Credits, long StockValue, int StationCount, long NetWorth, bool Bankrupt);

public static class EconomyReporting
{
    // Slice 27: deterministic corporate net-worth leaderboard. Stock
    // value sums BasePrice * qty over every station owned by the firm.
    public static List<FirmValuation> ComputeFirmLeaderboard(EconomyWorld world)
    {
        var valuations = new List<FirmValuation>(world.Firms.Count);
        foreach (var firm in world.Firms)
        {
            var owned = world.Stations.Where(st => st.OwnerFirmId == firm.Id).ToArray();
            long stockValue = owned.Sum(st => st.Stock.Sum(kv => (long)kv.Value * CommodityCatalog.BasePrice(kv.Key)));
            long netWorth = firm.Credits + stockValue + owned.Length * 800L;
            valuations.Add(new FirmValuation(firm.Id, firm.Name, firm.Kind, firm.FactionId, firm.Credits, stockValue, owned.Length, netWorth, firm.Bankrupt));
        }
        return valuations.OrderByDescending(v => v.NetWorth).ThenBy(v => v.FirmId).ToList();
    }

    // Slice 17: deterministic trade-route advisor. Pairs active sell
    // quotes with active buy quotes of the same commodity at different
    // stations, respecting embargoes/tariffs and safe pathfinding.
    public static List<TradeOpportunity> ComputeTopTradeOpportunities(EconomyWorld world, int maxResults = 5)
    {
        if (maxResults <= 0) return [];
        bool IsActive(MarketQuote q) => q.AvailableQty > 0 && world.Tick - q.IssuedTick <= q.MaxAgeTicks;
        var sells = world.Stations.SelectMany(st => st.Quotes).Where(q => q.IsSell && IsActive(q))
            .OrderBy(q => q.StationId).ThenBy(q => q.Commodity).ThenBy(q => q.UnitPrice).ToArray();
        var buys = world.Stations.SelectMany(st => st.Quotes).Where(q => !q.IsSell && IsActive(q))
            .OrderBy(q => q.StationId).ThenBy(q => q.Commodity).ThenBy(q => q.UnitPrice).ToArray();
        var results = new List<TradeOpportunity>();
        foreach (var sell in sells)
        {
            var source = world.GetStation(sell.StationId);
            foreach (var buy in buys)
            {
                if (buy.Commodity != sell.Commodity || buy.StationId == sell.StationId) continue;
                var dest = world.GetStation(buy.StationId);
                int fA = world.GetFirm(source.OwnerFirmId).FactionId;
                int fB = world.GetFirm(dest.OwnerFirmId).FactionId;
                int tariffBps = 0;
                if (fA != 0 && fB != 0 && fA != fB)
                {
                    var rel = world.GetRelation(fA, fB);
                    if (rel.Embargo) continue;
                    tariffBps = rel.TariffBps;
                }
                var path = Pathfinding.ShortestSafePath(world, sell.SystemId, buy.SystemId);
                if (path == null) continue;
                int tariff = tariffBps > 0 ? (int)((long)buy.UnitPrice * tariffBps / 10000) : 0;
                int unitMargin = buy.UnitPrice - sell.UnitPrice - tariff;
                if (unitMargin <= 0) continue;
                results.Add(new TradeOpportunity(
                    sell.Commodity, sell.StationId, source.Name, sell.SystemId,
                    buy.StationId, dest.Name, buy.SystemId,
                    sell.UnitPrice, buy.UnitPrice, unitMargin,
                    Math.Min(sell.AvailableQty, buy.AvailableQty), path.Systems.Length - 1));
            }
        }
        return results
            .OrderByDescending(o => (long)o.UnitMargin * Math.Min(o.AvailableQty, 20))
            .ThenBy(o => o.JumpDistance)
            .ThenBy(o => o.SourceStationId)
            .ThenBy(o => o.DestStationId)
            .ThenBy(o => o.Commodity)
            .ThenBy(o => o.BuyPrice)
            .ThenBy(o => o.SellPrice)
            .Take(maxResults)
            .ToList();
    }

    public static object BuildReport(EconomyWorld world, double elapsedMs, bool includeTrace)
    {
        EconomyChecks.Reconcile(world);
        long finalMoney = world.LaborPoolCredits + world.Firms.Sum(f => f.Credits);
        long firmMoneyTotal = Math.Max(1, world.Firms.Sum(f => f.Credits));

        var commodities = new List<object>();
        foreach (var c in CommodityCatalog.All)
        {
            long onHand = world.Stations.Sum(st => st.GetStock(c))
                + world.Haulers.Sum(h => h.CargoKind == c ? h.CargoQty : 0)
                + (c == Commodity.Fuel ? world.Haulers.Sum(h => h.Fuel) : 0);
            bool active = world.Inventory.Founding[c] > 0 || world.Inventory.Extracted[c] > 0
                || world.Inventory.Produced[c] > 0 || onHand > 0;
            if (!active) continue;

            bool hasPrice = world.PriceStats.TryGetValue(c, out var ps) && ps != null && ps.Count > 0;
            commodities.Add(new
            {
                Commodity = c.ToString(),
                Founding = world.Inventory.Founding[c],
                Extracted = world.Inventory.Extracted[c],
                Produced = world.Inventory.Produced[c],
                ConsumedByRecipe = world.Inventory.ConsumedByRecipe[c],
                ConsumedByDemand = world.Inventory.ConsumedByDemand[c],
                DestroyedInTransit = world.Inventory.DestroyedInTransit[c],
                Salvaged = world.Inventory.Salvaged[c],
                FinalOnHand = onHand,
                MinBuyPrice = hasPrice ? ps!.Min : (int?)null,
                MeanBuyPrice = hasPrice ? Math.Round((double)ps!.Sum / ps.Count, 2) : (double?)null,
                PeakBuyPrice = hasPrice ? ps!.Max : (int?)null
            });
        }

        var territoryCounts = Simulator.ComputeFactionTerritoryCounts(world);
        return new
        {
            Scenario = world.ScenarioName,
            world.Seed,
            Systems = world.Map.Systems.Length,
            world.Tick,
            ElapsedMs = Math.Round(elapsedMs, 3),
            TicksPerSecond = elapsedMs > 0 ? Math.Round(world.Tick / (elapsedMs / 1000.0), 1) : 0,
            Conservation = new
            {
                MoneyConserved = finalMoney == world.InitialTotalCredits,
                InventoryConserved = true,
                world.InitialTotalCredits,
                FinalTotalCredits = finalMoney,
                world.LaborPoolCredits,
                world.TotalDeliveries,
                world.CancelledContracts,
                world.InterceptedShipments
            },
            GalaxyEvents = new
            {
                Enabled = world.EnableGalaxyEvents,
                Triggered = world.GalaxyEventsTriggered,
                Active = world.ActiveGalaxyEvents.Count(ev => ev.IsActiveAt(world.Tick)),
                ActiveEvents = world.ActiveGalaxyEvents.Select(ev => new { ev.Id, ev.Kind, ev.SystemId, ev.StationId, ev.StartTick, ev.EndTick, ev.Detail, Active = ev.IsActiveAt(world.Tick) }).ToArray()
            },
            Procurement = new
            {
                OrdersIssued = world.ProcurementOrdersIssued,
                Deliveries = world.ProcurementDeliveries,
                UnitsDelivered = world.ProcurementUnitsDelivered,
                CreditsSpent = world.ProcurementCreditsSpent,
                ActiveOrders = world.ProcurementOrders.Count(o => o.IsActive(world.Tick))
            },
            FirmLifecycle = new
            {
                world.Expansions,
                world.StationModulesBuilt,
                world.Auctions,
                world.Bailouts
            },
            Factions = new
            {
                List = world.Factions.Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.Code,
                    FirmCount = world.Firms.Count(x => x.FactionId == f.Id),
                    StationCount = world.Stations.Count(st => world.GetFirm(st.OwnerFirmId).FactionId == f.Id),
                    SystemsControlled = territoryCounts.GetValueOrDefault(f.Id),
                    ActiveEmbargoes = world.FactionRelations.Count(r => r.Embargo && (r.FactionAId == f.Id || r.FactionBId == f.Id))
                }).ToArray(),
                world.SystemsClaimed,
                Relations = world.FactionRelations.Select(r => new
                {
                    r.FactionAId,
                    r.FactionBId,
                    r.Standing,
                    r.TariffBps,
                    r.Embargo,
                    r.DeliveriesCompleted,
                    r.LastDiplomacyTick
                }).ToArray(),
                world.CrossFactionDeliveries,
                world.SameFactionDeliveries,
                world.TariffCreditsCollected,
                world.EmbargoBlockedContracts,
                world.DiplomaticEventsCount
            },
            Salvage = new
            {
                world.TotalSalvageUnitsRecovered,
                PlayerCombatReadiness = world.Player?.CombatReadiness,
                SalvagedByCommodity = CommodityCatalog.All.ToDictionary(c => c.ToString(), c => world.Inventory.Salvaged[c])
            },
            Patrols = new
            {
                ActivePatrols = world.Patrols.Count,
                world.PatrolsBuilt,
                world.PatrolsLost,
                world.CombatRepairCreditsSpent,
                world.RaidsPrevented,
                world.BlockadesCleared,
                world.PiracyIncidents,
                world.PiracyRate
            },
            Shipyard = new
            {
                world.ShipsBuilt,
                world.ShipsDestroyed,
                ActiveHaulers = world.Haulers.Count,
                ActiveMiners = world.Miners.Count,
                world.ShipyardCycles,
                world.ShipyardDemand,
                world.AttritionRate
            },
            Totals = new
            {
                OreExtracted = world.Inventory.Extracted[Commodity.Ore],
                MetalSmelted = world.Inventory.Produced[Commodity.Metal],
                HullPartsProduced = world.Inventory.Produced[Commodity.HullParts],
                ElectronicsProduced = world.Inventory.Produced[Commodity.Electronics],
                TotalDeliveries = world.TotalDeliveries
            },
            PriceHistoryCount = world.PriceHistory.Count,
            CorporateLeaderboard = ComputeFirmLeaderboard(world).Take(5).ToArray(),
            RationingStations = world.Stations.Count(st => st.RationingActive),
            TopTradeOpportunities = ComputeTopTradeOpportunities(world, 5).ToArray(),
            Commodities = commodities,
            Firms = world.Firms.Select(f => new
            {
                f.Id,
                f.Name,
                f.Kind,
                f.Credits,
                f.StartingCredits,
                f.BankruptTicks,
                WealthSharePct = Math.Round(100.0 * f.Credits / firmMoneyTotal, 1),
                f.Revenue,
                f.Expenses,
                f.WagesPaid,
                f.Bankrupt
            }).ToArray(),
            Stations = world.Stations.Select(st => new
            {
                st.Id,
                st.Name,
                st.SystemId,
                st.Role,
                st.Population,
                st.RationingActive,
                Stock = st.Stock.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                Production = st.Production.Select(p => new
                {
                    p.Name,
                    p.CyclesCompleted,
                    p.StarvedTicks,
                    p.OutputFullTicks,
                    p.Status
                }).ToArray(),
                Demands = st.Demands.Select(d => new
                {
                    Commodity = d.Commodity.ToString(),
                    d.TotalConsumed,
                    d.ShortageTicks,
                    d.Status
                }).ToArray()
            }).ToArray(),
            Haulers = world.Haulers.Select(h => new
            {
                h.Id,
                h.Name,
                State = h.State.ToString(),
                h.CurrentSystemId,
                h.Fuel,
                Cargo = h.CargoKind.HasValue ? $"{h.CargoQty} {h.CargoKind}" : "Empty",
                h.DeliveriesCompleted,
                h.UnitsDelivered,
                h.IdleTicks,
                h.BlockedTicks,
                h.StatusReason,
                h.LastOrderSummary,
                RecentDecisions = h.DecisionHistory.TakeLast(5).ToArray()
            }).ToArray(),
            Events = world.Events.ToArray(),
            Checkpoints = includeTrace ? world.Checkpoints.ToArray() : null
        };
    }
}

namespace Voidwright.Economy;

public static class EconomyReporting
{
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
                    ActiveEmbargoes = world.FactionRelations.Count(r => r.Embargo && (r.FactionAId == f.Id || r.FactionBId == f.Id))
                }).ToArray(),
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

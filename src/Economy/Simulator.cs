namespace Voidwright.Economy;

public static class Simulator
{
    // Slice 18: deterministic faction sovereignty per system. Stations
    // score 10 + Population (+15 for a defense turret); patrols score 5.
    // Highest score wins, ties break to the lowest FactionId; 0 = unclaimed.
    public static int GetSystemOwnerFactionId(EconomyWorld world, int systemId)
    {
        var scores = new Dictionary<int, int>();
        foreach (var st in world.Stations)
        {
            if (st.SystemId != systemId || st.OwnerFirmId < 0 || st.OwnerFirmId >= world.Firms.Count) continue;
            int fid = world.Firms[st.OwnerFirmId].FactionId;
            if (fid <= 0) continue;
            scores[fid] = scores.GetValueOrDefault(fid) + 10 + st.Population + (st.InstalledModules.Contains("defense_turret") ? 15 : 0);
        }
        foreach (var p in world.Patrols)
        {
            if (p.CurrentSystemId != systemId || p.FactionId <= 0) continue;
            scores[p.FactionId] = scores.GetValueOrDefault(p.FactionId) + 5;
        }
        int best = 0, bestScore = 0;
        foreach (var (fid, score) in scores.OrderBy(kv => kv.Key))
            if (score > bestScore) { best = fid; bestScore = score; }
        return best;
    }

    public static Dictionary<int, int> ComputeFactionTerritoryCounts(EconomyWorld world)
    {
        var counts = new Dictionary<int, int>();
        foreach (var sys in world.Map.Systems)
        {
            int owner = GetSystemOwnerFactionId(world, sys.Id);
            if (owner > 0) counts[owner] = counts.GetValueOrDefault(owner) + 1;
        }
        return counts;
    }

    public static long TotalReservedCashForFirm(EconomyWorld world, int firmId)
    {
        // Live scan: contracts created during a Step change ReservedCash
        // after the tick-start rebuild, and spends guarded by
        // AvailableCash must see those reservations immediately.
        long sum = 0;
        for (int i = 0; i < world.Stations.Count; i++)
            if (world.Stations[i].OwnerFirmId == firmId)
                sum += world.Stations[i].ReservedCash;
        return sum;
    }

    static void RebuildReservedCashByFirm(EconomyWorld world)
    {
        world.ReservedCashByFirm.Clear();
        foreach (var st in world.Stations)
            world.ReservedCashByFirm[st.OwnerFirmId] = world.ReservedCashByFirm.GetValueOrDefault(st.OwnerFirmId) + st.ReservedCash;
    }

    public static long AvailableCash(EconomyWorld world, int firmId, int excludeHaulerId = -1)
    {
        long pending = world.PendingPickupCash.GetValueOrDefault(firmId);
        if (excludeHaulerId >= 0)
        {
            // By Id, not list index: a pool-materialized candidate may
            // not be in world.Haulers yet when CompletePickup runs.
            var h = world.Haulers.FirstOrDefault(x => x.Id == excludeHaulerId);
            var c = h?.ActiveContract;
            if (h != null && h.OwnerFirmId == firmId && c != null && !c.PickedUp)
                pending -= (long)c.Quantity * c.BuyUnitPrice;
        }
        return Math.Max(0, world.GetFirm(firmId).Credits - TotalReservedCashForFirm(world, firmId) - pending);
    }

    static void RebuildPendingPickups(EconomyWorld world)
    {
        world.PendingPickupCash.Clear();
        foreach (var h in world.Haulers)
        {
            var c = h.ActiveContract;
            if (c != null && !c.PickedUp)
                world.PendingPickupCash[h.OwnerFirmId] = world.PendingPickupCash.GetValueOrDefault(h.OwnerFirmId) + (long)c.Quantity * c.BuyUnitPrice;
        }
    }

    static void AddPendingPickup(EconomyWorld world, int firmId, long amount) =>
        world.PendingPickupCash[firmId] = world.PendingPickupCash.GetValueOrDefault(firmId) + amount;

    static void RemovePendingPickup(EconomyWorld world, int firmId, long amount) =>
        world.PendingPickupCash[firmId] = Math.Max(0, world.PendingPickupCash.GetValueOrDefault(firmId) - amount);

    public static bool TryTransfer(EconomyWorld world, int fromAccountId, int toAccountId, long amount, string reason, bool isWage = false)
    {
        if (amount == 0) return true;
        if (amount < 0) throw new ArgumentException("Transfer amount cannot be negative.");
        if (fromAccountId == toAccountId) return true;

        long fromBalance = fromAccountId == EconomyWorld.LaborPoolAccountId
            ? world.LaborPoolCredits
            : world.GetFirm(fromAccountId).Credits;
        if (fromBalance < amount) return false;

        if (fromAccountId == EconomyWorld.LaborPoolAccountId)
        {
            world.LaborPoolCredits -= amount;
        }
        else
        {
            var f = world.GetFirm(fromAccountId);
            f.Credits -= amount;
            f.Expenses += amount;
            if (isWage) f.WagesPaid += amount;
        }

        if (toAccountId == EconomyWorld.LaborPoolAccountId)
        {
            world.LaborPoolCredits += amount;
        }
        else
        {
            var t = world.GetFirm(toAccountId);
            t.Credits += amount;
            t.Revenue += amount;
        }

        world.MoneyLedger.Add(new LedgerEntry(world.Tick, fromAccountId, toAccountId, amount, reason));
        if (world.MoneyLedger.Count > 1000) world.MoneyLedger.RemoveAt(0);
        return true;
    }

    public static void AddDisruption(EconomyWorld world, int sysA, int sysB, int startTick, int? endTick, string reason)
    {
        world.Disruptions.Add(new RouteDisruption(sysA, sysB, startTick, endTick, reason));
        world.Events.Add(new SimEvent(world.Tick, "DisruptionScheduled", $"Lane {sysA}-{sysB} disrupted t={startTick}..{(endTick?.ToString() ?? "open")}: {reason}"));
    }

    public static void RestoreAllDisruptions(EconomyWorld world)
    {
        for (int i = 0; i < world.Disruptions.Count; i++)
        {
            var d = world.Disruptions[i];
            if (!d.EndTick.HasValue || d.EndTick.Value > world.Tick)
                world.Disruptions[i] = d with { EndTick = world.Tick };
        }
        world.Events.Add(new SimEvent(world.Tick, "RoutesRestored", "All route disruptions lifted."));
    }

    public static int InterceptHauler(EconomyWorld world, int haulerId, string reason = "Raider interception")
    {
        var h = world.Haulers[haulerId];
        int lost = 0;
        if (h.CargoKind is Commodity kind && h.CargoQty > 0)
        {
            lost = h.CargoQty;
            world.Inventory.DestroyedInTransit[kind] += lost;
            h.CargoQty = 0;
            h.CargoKind = null;
            if (h.ActiveContract != null)
            {
                var c = h.ActiveContract;
                var dest = world.GetStation(c.DestStationId);
                dest.ReservedIn[c.Commodity] = Math.Max(0, dest.GetReservedIn(c.Commodity) - c.Quantity);
                dest.ReservedCash = Math.Max(0, dest.ReservedCash - c.DestReservedCash);
                h.ActiveContract = null;
            }
            h.State = HaulerState.Idle;
            h.RecordDecision(world.Tick, $"Intercepted ({reason}): lost {lost} {kind} in transit.");
            world.InterceptedShipments++;
            world.Events.Add(new SimEvent(world.Tick, "Interception", $"{h.Name} lost {lost} {kind} ({reason})."));
        }
        else if (h.ActiveContract != null && !h.ActiveContract.PickedUp)
        {
            // Intercepted before loading: release the unpicked contract's reservations
            // so the shipment does not linger as a phantom promise.
            var c = h.ActiveContract;
            RemovePendingPickup(world, h.OwnerFirmId, (long)c.Quantity * c.BuyUnitPrice);
            var src = world.GetStation(c.SourceStationId);
            var dest = world.GetStation(c.DestStationId);
            src.ReservedOut[c.Commodity] = Math.Max(0, src.GetReservedOut(c.Commodity) - c.Quantity);
            dest.ReservedIn[c.Commodity] = Math.Max(0, dest.GetReservedIn(c.Commodity) - c.Quantity);
            dest.ReservedCash = Math.Max(0, dest.ReservedCash - c.DestReservedCash);
            h.ActiveContract = null;
            h.State = HaulerState.Idle;
            h.RecordDecision(world.Tick, $"Intercepted ({reason}) before loading; contract cancelled.");
            world.Events.Add(new SimEvent(world.Tick, "Interception", $"{h.Name} intercepted before loading ({reason})."));
        }
        return lost;
    }

    public static void Step(EconomyWorld world)
    {
        world.Tick++;
        world.PathCache.Clear();
        RebuildPendingPickups(world);
        RebuildReservedCashByFirm(world);
        if (world.EnableGalaxyEvents) StepGalaxyEvents(world);
        Reserves.RegrowAll(world);
        StepProduction(world);
        StepDemandAndCivicFlow(world);
        StepProcurement(world);
        Pricing.RefreshQuotes(world);
        StepHaulers(world);
        StepMiners(world);
        StepShipyards(world);
        StepPatrols(world);
        RecoverPlayerReadiness(world);
        StepAttrition(world);

        // 5. Update insolvency status: 50 consecutive ticks at 0 credits
        // (cash-starved). Stock alone no longer shields a firm — a firm
        // that cannot pay wages for 50 ticks shuts down.
        foreach (var f in world.Firms)
        {
            f.CashStarvedTicks = f.Credits == 0 ? f.CashStarvedTicks + 1 : 0;
            f.Bankrupt = f.CashStarvedTicks >= 50;
        }
        StepFirmLifecycle(world);
        StepCommissionStipend(world);
        if (world.Tick % DiplomacyIntervalTicks == 0) StepDiplomacy(world);
        if (world.Tick > 0 && world.Tick % 20 == 0) SamplePriceHistory(world);
    }

    // Slice 17: mean buy price per commodity across active buy quotes.
    public static void SamplePriceHistory(EconomyWorld world)
    {
        var sums = new Dictionary<Commodity, double>();
        var counts = new Dictionary<Commodity, int>();
        foreach (var st in world.Stations)
            foreach (var q in st.Quotes)
            {
                if (q.IsSell || q.AvailableQty <= 0) continue;
                if (world.Tick - q.IssuedTick > q.MaxAgeTicks) continue;
                sums[q.Commodity] = sums.GetValueOrDefault(q.Commodity) + q.UnitPrice;
                counts[q.Commodity] = counts.GetValueOrDefault(q.Commodity) + 1;
            }
        var means = new Dictionary<string, double>();
        foreach (var c in CommodityCatalog.All)
            if (counts.TryGetValue(c, out int n) && n > 0)
                means[c.ToString()] = sums[c] / n;
        world.PriceHistory.Add(new PriceSnapshot(world.Tick, means));
        while (world.PriceHistory.Count > 60) world.PriceHistory.RemoveAt(0);
    }

    // ---- Slice 13: dynamic galaxy events ----
    public const int GalaxyEventIntervalTicks = 150;
    public const int GalaxyEventMaxActive = 2;
    static readonly string[] GalaxyEventKinds = ["resource_boom", "pirate_surge", "trade_fair", "industrial_strike"];
    static int GalaxyEventDuration(string kind) => kind switch { "resource_boom" => 120, "pirate_surge" => 120, "trade_fair" => 100, "industrial_strike" => 80, _ => 100 };
    static uint GalaxyEventHash(int seed, int tick) { uint h = (uint)(seed * 374761393 + tick * 668265263); h ^= h >> 13; h *= 1274126177u; h ^= h >> 16; return h; }

    public static void StepGalaxyEvents(EconomyWorld world)
    {
        world.ActiveGalaxyEvents.RemoveAll(ev => !ev.IsActiveAt(world.Tick));
        foreach (var ev in world.ActiveGalaxyEvents.ToArray())
        {
            if (ev.Kind == "resource_boom")
            {
                foreach (var r in world.Reserves.Where(r => r.SystemId == ev.SystemId)) r.Regrow();
            }
            else if (ev.Kind == "industrial_strike" && ev.StationId >= 0 && ev.EndTick > world.Tick)
            {
                var st = world.Stations.FirstOrDefault(s => s.Id == ev.StationId);
                if (st != null && st.GetCapacity(Commodity.Supplies) > 0 && st.GetStock(Commodity.Supplies) > st.GetCapacity(Commodity.Supplies) / 2.0)
                {
                    ev.EndTick = world.Tick;
                    world.Events.Add(new SimEvent(world.Tick, "galaxy_event_resolved", $"Industrial strike {ev.Id} at station {ev.StationId} resolved early: Supplies stocked above 50% capacity."));
                }
            }
        }
        if (world.Tick > 0 && world.Tick % GalaxyEventIntervalTicks == 0 && world.ActiveGalaxyEvents.Count < GalaxyEventMaxActive)
        {
            uint hash = GalaxyEventHash(world.Seed, world.Tick);
            string kind = GalaxyEventKinds[(int)(hash % (uint)GalaxyEventKinds.Length)];
            switch (kind)
            {
                case "resource_boom":
                {
                    var systems = world.Reserves.Select(r => r.SystemId).Distinct().OrderBy(id => id).ToArray();
                    if (systems.Length > 0) TriggerGalaxyEvent(world, kind, systems[(int)(hash % (uint)systems.Length)]);
                    break;
                }
                case "pirate_surge":
                {
                    var endpoints = world.Map.Lanes.SelectMany(l => new[] { l.A, l.B }).Distinct().OrderBy(id => id).ToArray();
                    if (endpoints.Length > 0) TriggerGalaxyEvent(world, kind, endpoints[(int)(hash % (uint)endpoints.Length)]);
                    break;
                }
                case "trade_fair":
                {
                    var eligible = world.Stations.Where(st => st.Demands.Count > 0 && !world.GetFirm(st.OwnerFirmId).Bankrupt).OrderBy(st => st.Id).ToArray();
                    if (eligible.Length > 0) TriggerGalaxyEvent(world, kind, eligible[(int)(hash % (uint)eligible.Length)].SystemId, eligible[(int)(hash % (uint)eligible.Length)].Id);
                    break;
                }
                default:
                {
                    var eligible = world.Stations.Where(st => st.Production.Count > 0).OrderBy(st => st.GetCapacity(Commodity.Supplies) > 0 ? (double)st.GetStock(Commodity.Supplies) / st.GetCapacity(Commodity.Supplies) : 0.0).ThenBy(st => st.Id).ToArray();
                    if (eligible.Length > 0) TriggerGalaxyEvent(world, kind, eligible[(int)(hash % (uint)eligible.Length)].SystemId, eligible[(int)(hash % (uint)eligible.Length)].Id);
                    break;
                }
            }
        }
    }

    public static GalaxyEvent? TriggerGalaxyEvent(EconomyWorld world, string kind, int systemId, int stationId = -1)
    {
        if (!GalaxyEventKinds.Contains(kind)) return null;
        Station? station = stationId >= 0 ? world.Stations.FirstOrDefault(s => s.Id == stationId) : null;
        if (kind == "trade_fair")
        {
            station ??= world.Stations.Where(st => st.SystemId == systemId && st.Demands.Count > 0 && !world.GetFirm(st.OwnerFirmId).Bankrupt).OrderBy(st => st.Id).FirstOrDefault();
            if (station == null) return null;
            Commodity? best = null; double bestFill = double.MaxValue;
            foreach (var c in new[] { Commodity.Fuel, Commodity.Supplies, Commodity.Metal })
            {
                if (station.GetCapacity(c) <= 0 || station.AvailableSpace(c) <= 0) continue;
                double fill = (double)station.GetStock(c) / station.GetCapacity(c);
                if (fill < bestFill) { bestFill = fill; best = c; }
            }
            if (best == null) return null;
            int price = Pricing.ProcurementBasePrice(best.Value, ProcurementPriceMultiplier);
            long budget = Math.Min(Math.Min(world.LaborPoolCredits / 8, ProcurementMaxBudget), (long)ProcurementMaxQuantity * price);
            int qty = (int)Math.Min(Math.Min(ProcurementMaxQuantity, station.AvailableSpace(best.Value)), budget / Math.Max(1, price));
            if (qty <= 0) return null;
            if (!TryTransfer(world, EconomyWorld.LaborPoolAccountId, station.OwnerFirmId, (long)qty * price, $"Trade fair procurement budget for {station.Name}")) return null;
            int nextId = world.ProcurementOrders.Count == 0 ? 0 : world.ProcurementOrders.Max(o => o.Id) + 1;
            world.ProcurementOrders.Add(new ProcurementOrder { Id = nextId, StationId = station.Id, Commodity = best.Value, QuantityRequested = qty, PriceMultiplier = ProcurementPriceMultiplier, UnitPrice = price, IssuedTick = world.Tick, ExpiryTick = world.Tick + ProcurementLifetimeTicks });
            world.ProcurementOrdersIssued++;
            systemId = station.SystemId;
        }
        else if (kind == "industrial_strike" && station == null)
        {
            station = world.Stations.Where(st => st.Production.Count > 0).OrderBy(st => st.GetCapacity(Commodity.Supplies) > 0 ? (double)st.GetStock(Commodity.Supplies) / st.GetCapacity(Commodity.Supplies) : 0.0).ThenBy(st => st.Id).FirstOrDefault();
            if (station != null) systemId = station.SystemId;
        }
        else if (kind == "pirate_surge")
        {
            var lanes = world.Map.Lanes.Where(l => l.A == systemId || l.B == systemId).OrderBy(l => l.A).ThenBy(l => l.B).ToArray();
            if (lanes.Length > 0)
            {
                var lane = lanes[(int)(GalaxyEventHash(world.Seed, world.Tick) % (uint)lanes.Length)];
                AddDisruption(world, lane.A, lane.B, world.Tick, world.Tick + GalaxyEventDuration(kind), "Pirate surge");
            }
        }
        var ev = new GalaxyEvent { Id = world.GalaxyEventsTriggered, Kind = kind, SystemId = systemId, StationId = station?.Id ?? -1, StartTick = world.Tick, EndTick = world.Tick + GalaxyEventDuration(kind), Detail = kind switch { "resource_boom" => $"Resource boom in system {systemId}", "pirate_surge" => $"Pirate surge near system {systemId}", "trade_fair" => $"Trade fair at station {station?.Id ?? -1}", _ => $"Industrial strike at station {station?.Id ?? -1}" } };
        world.ActiveGalaxyEvents.Add(ev);
        world.GalaxyEventsTriggered++;
        world.Events.Add(new SimEvent(world.Tick, "galaxy_event", $"Galaxy event {ev.Id} ({kind}) started in system {ev.SystemId} station {ev.StationId} until t={ev.EndTick}: {ev.Detail}"));
        return ev;
    }

    static void StepCommissionStipend(EconomyWorld world)
    {
        var p = world.Player;
        if (p?.CommissionFactionId is not int cid || cid <= 0) return;
        if (world.Tick - p.LastStipendTick < 100) return;
        long stipend = Math.Min(world.LaborPoolCredits, 250);
        if (stipend <= 0) return;
        if (!TryTransfer(world, EconomyWorld.LaborPoolAccountId, p.FirmId, stipend, "commission_stipend")) return;
        p.LastStipendTick = world.Tick;
        p.TotalStipendsReceived += stipend;
        p.AddLog(world.Tick, $"Commission stipend +{stipend} cr from faction {cid}.");
        world.Events.Add(new SimEvent(world.Tick, "commission_stipend", $"{p.ShipName} received commission stipend of {stipend} cr from faction {cid}."));
    }

    // ---- Slice 5: dynamic diplomacy ----
    public const int DiplomacyIntervalTicks = 120;

    static uint DiplomacyHash(int seed, int tick, int factionA, int factionB)
    {
        uint h = (uint)(seed * 374761393 + tick * 668265263 + factionA * 974634211 + factionB * 2654435761);
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return h;
    }

    public static void StepDiplomacy(EconomyWorld world)
    {
        if (world.FactionRelations.Count == 0) return; // minimal / no-faction no-op
        foreach (var rel in world.FactionRelations.OrderBy(r => r.FactionAId).ThenBy(r => r.FactionBId).ToArray())
        {
            rel.LastDiplomacyTick = world.Tick;
            if (rel.Embargo)
            {
                // Détente only from a hostile embargo: a manually imposed
                // embargo at neutral standing persists until lifted.
                if (rel.Standing < -20)
                {
                    rel.Standing = Math.Clamp(rel.Standing + 8, -100, 100);
                    if (rel.Standing >= -20)
                    {
                        rel.Embargo = false;
                        rel.TariffBps = 500;
                        world.DiplomaticEventsCount++;
                        world.Events.Add(new SimEvent(world.Tick, "diplomacy_detente", $"Factions {rel.FactionAId} and {rel.FactionBId} reached détente (standing {rel.Standing}); embargo lifted, tariff reduced to 500 bps."));
                    }
                }
                continue;
            }
            // Economic rivalry / border friction: deterministic roll,
            // only when both factions field at least 2 stations.
            int stationsA = world.Stations.Count(st => world.GetFirm(st.OwnerFirmId).FactionId == rel.FactionAId);
            int stationsB = world.Stations.Count(st => world.GetFirm(st.OwnerFirmId).FactionId == rel.FactionBId);
            if (stationsA >= 2 && stationsB >= 2)
            {
                uint hash = DiplomacyHash(world.Seed, world.Tick, rel.FactionAId, rel.FactionBId);
                if (hash % 2 == 0)
                    rel.Standing = Math.Clamp(rel.Standing + (-15 + (int)(hash % 26)), -100, 100);
            }
            if (rel.Standing <= -60)
            {
                rel.Embargo = true;
                world.DiplomaticEventsCount++;
                world.Events.Add(new SimEvent(world.Tick, "diplomacy_embargo", $"Factions {rel.FactionAId} and {rel.FactionBId} embargoed each other (standing {rel.Standing})."));
            }
            else if (rel.Standing <= -30 && rel.TariffBps < 2500)
            {
                rel.TariffBps = Math.Min(2500, rel.TariffBps + 500);
                world.DiplomaticEventsCount++;
                world.Events.Add(new SimEvent(world.Tick, "diplomacy_tariff", $"Factions {rel.FactionAId} and {rel.FactionBId} raised tariff to {rel.TariffBps} bps (standing {rel.Standing})."));
            }
            else if (rel.Standing >= 25 && rel.TariffBps > 0)
            {
                rel.TariffBps = Math.Max(0, rel.TariffBps - 500);
                world.DiplomaticEventsCount++;
                world.Events.Add(new SimEvent(world.Tick, "diplomacy_treaty", $"Factions {rel.FactionAId} and {rel.FactionBId} signed a trade treaty; tariff reduced to {rel.TariffBps} bps (standing {rel.Standing})."));
            }
        }
    }

    // ---- Slice 3: government procurement ----
    public const int ProcurementIntervalTicks = 60;
    public const int ProcurementLifetimeTicks = 120;
    public const int ProcurementMaxQuantity = 20;
    public const long ProcurementMaxBudget = 2000;
    public const double ProcurementPriceMultiplier = 1.45;

    static void StepProcurement(EconomyWorld world)
    {
        foreach (var order in world.ProcurementOrders)
            if (!order.Completed && !order.Expired && world.Tick >= order.ExpiryTick)
            {
                order.Expired = true;
                world.Events.Add(new SimEvent(world.Tick, "procurement_expired", $"Procurement order {order.Id} for {order.QuantityRequested} {order.Commodity} at station {order.StationId} expired unfulfilled ({order.QuantityDelivered} delivered)."));
            }
        if (world.Tick % ProcurementIntervalTicks != 0 || world.LaborPoolCredits <= 0) return;
        var eligible = world.Stations.Where(st => st.Demands.Count > 0 && !world.GetFirm(st.OwnerFirmId).Bankrupt &&
            !world.ProcurementOrders.Any(o => o.StationId == st.Id && o.IsActive(world.Tick))).OrderBy(st => st.Id).ToArray();
        if (eligible.Length == 0) return;
        uint hash = LifecycleHash(world.Seed, world.Tick, ProcurementIntervalTicks);
        var st2 = eligible[(int)(hash % (uint)eligible.Length)];
        // Prefer the lowest-fill procurement commodity with free space.
        Commodity? best = null; double bestFill = double.MaxValue;
        foreach (var c in new[] { Commodity.Fuel, Commodity.Supplies, Commodity.Metal })
        {
            if (st2.GetCapacity(c) <= 0 || st2.AvailableSpace(c) <= 0) continue;
            double fill = (double)st2.GetStock(c) / st2.GetCapacity(c);
            if (fill < bestFill) { bestFill = fill; best = c; }
        }
        if (best == null) return;
        int price = Pricing.ProcurementBasePrice(best.Value, ProcurementPriceMultiplier);
        long budget = Math.Min(Math.Min(world.LaborPoolCredits / 8, ProcurementMaxBudget), (long)ProcurementMaxQuantity * price);
        int qty = (int)Math.Min(Math.Min(ProcurementMaxQuantity, st2.AvailableSpace(best.Value)), budget / Math.Max(1, price));
        if (qty <= 0) return;
        long amount = (long)qty * price;
        if (!TryTransfer(world, EconomyWorld.LaborPoolAccountId, st2.OwnerFirmId, amount, $"Civic procurement budget for {st2.Name}")) return;
        int nextId = world.ProcurementOrders.Count == 0 ? 0 : world.ProcurementOrders.Max(o => o.Id) + 1;
        world.ProcurementOrders.Add(new ProcurementOrder
        {
            Id = nextId, StationId = st2.Id, Commodity = best.Value, QuantityRequested = qty,
            PriceMultiplier = ProcurementPriceMultiplier, UnitPrice = price,
            IssuedTick = world.Tick, ExpiryTick = world.Tick + ProcurementLifetimeTicks
        });
        world.ProcurementOrdersIssued++;
        world.Events.Add(new SimEvent(world.Tick, "procurement_order", $"Procurement order {nextId}: {qty} {best.Value} at {st2.Name} at {price} cr ({ProcurementPriceMultiplier}x base), expires t={world.Tick + ProcurementLifetimeTicks}."));
    }

    // ---- Slice 2: firm expansion and recovery ----
    public const int ExpansionMetal = 4;
    public const int ExpansionHullParts = 2;
    public const long ExpansionCashCost = 800;
    public const int RecoveryThresholdTicks = 200;
    public const long BailoutGrant = 2000;
    public const long AuctionMinPrice = 100;

    static int ExpansionCap(string kind) => kind switch
    {
        "mining" => 24,
        "refining" => 24,
        "civic" => 24,
        "logistics" => 6,
        _ => 12
    };

    static void StepFirmLifecycle(EconomyWorld world)
    {
        foreach (var f in world.Firms)
            f.BankruptTicks = f.Bankrupt ? f.BankruptTicks + 1 : 0;
        foreach (var f in world.Firms.ToArray())
            if (f.Bankrupt && f.BankruptTicks >= RecoveryThresholdTicks)
                TryRecoverBankruptFirm(world, f);
        foreach (var f in world.Firms.ToArray())
            TryExpandFirm(world, f);
        foreach (var f in world.Firms.ToArray())
            TryUpgradeFirmStations(world, f);
    }

    static void TryUpgradeFirmStations(EconomyWorld world, Firm firm)
    {
        if (firm.Bankrupt || firm.StartingCredits <= 0) return;
        if (firm.Credits <= 2 * firm.StartingCredits) return;
        var owned = world.Stations.Where(s => s.OwnerFirmId == firm.Id).OrderBy(s => s.Id).ToArray();
        var candidates = new List<string> { "storage_bay", "production_wing", "solar_array" };
        if (world.PiracyRate > 0) candidates.Add("defense_turret");
        foreach (var st in owned)
            foreach (var moduleId in candidates)
                if (TryInstallStationModule(world, st, moduleId)) return;
    }

    public static bool TryInstallStationModule(EconomyWorld world, Station station, string moduleId)
    {
        var spec = StationModules.Find(moduleId);
        if (spec == null) return false;
        if (station.InstalledModules.Contains(moduleId)) return false;
        var owner = world.GetFirm(station.OwnerFirmId);
        if (owner.Bankrupt) return false;
        if (AvailableCash(world, owner.Id) < spec.CreditCost) return false;
        var owned = world.Stations.Where(s => s.OwnerFirmId == owner.Id).OrderBy(s => s.Id).ToArray();
        if (owned.Sum(s => s.AvailableToSell(Commodity.Metal)) < spec.MetalCost) return false;
        if (owned.Sum(s => s.AvailableToSell(Commodity.HullParts)) < spec.HullPartsCost) return false;
        if (owned.Sum(s => s.AvailableToSell(Commodity.Electronics)) < spec.ElectronicsCost) return false;
        if (!TryTransfer(world, owner.Id, EconomyWorld.LaborPoolAccountId, spec.CreditCost, "station_module_build")) return false;
        // Consume physical inputs across the firm's stations (mirrors TryExpandFirm).
        int metalLeft = spec.MetalCost, hullLeft = spec.HullPartsCost, elecLeft = spec.ElectronicsCost;
        foreach (var st in owned)
        {
            if (metalLeft > 0)
            {
                int take = Math.Min(metalLeft, st.AvailableToSell(Commodity.Metal));
                if (take > 0) { st.Stock[Commodity.Metal] = st.GetStock(Commodity.Metal) - take; world.Inventory.ConsumedByRecipe[Commodity.Metal] += take; metalLeft -= take; }
            }
            if (hullLeft > 0)
            {
                int take = Math.Min(hullLeft, st.AvailableToSell(Commodity.HullParts));
                if (take > 0) { st.Stock[Commodity.HullParts] = st.GetStock(Commodity.HullParts) - take; world.Inventory.ConsumedByRecipe[Commodity.HullParts] += take; hullLeft -= take; }
            }
            if (elecLeft > 0)
            {
                int take = Math.Min(elecLeft, st.AvailableToSell(Commodity.Electronics));
                if (take > 0) { st.Stock[Commodity.Electronics] = st.GetStock(Commodity.Electronics) - take; world.Inventory.ConsumedByRecipe[Commodity.Electronics] += take; elecLeft -= take; }
            }
            if (metalLeft <= 0 && hullLeft <= 0 && elecLeft <= 0) break;
        }
        if (metalLeft > 0 || hullLeft > 0 || elecLeft > 0) return false; // unreachable given pre-check
        station.InstalledModules.Add(moduleId);
        switch (moduleId)
        {
            case "storage_bay":
                foreach (var key in station.Capacity.Keys.ToArray())
                    station.Capacity[key] = station.Capacity[key] * 3 / 2;
                break;
            case "production_wing":
                foreach (var rule in station.Production)
                    rule.TicksPerCycle = Math.Max(2, rule.TicksPerCycle - 1);
                break;
            case "solar_array":
                foreach (var rule in station.Production)
                    rule.OperatingWage = Math.Max(1, rule.OperatingWage * 3 / 4);
                break;
        }
        world.StationModulesBuilt++;
        world.Events.Add(new SimEvent(world.Tick, "station_module_built", $"{owner.Name} installed {moduleId} on {station.Name}."));
        return true;
    }

    static HashSet<int> LargestComponent(EconomyWorld world)
    {
        var adj = new Dictionary<int, List<int>>();
        foreach (var lane in world.Map.Lanes)
        {
            if (!adj.TryGetValue(lane.A, out var a)) adj[lane.A] = a = [];
            if (!adj.TryGetValue(lane.B, out var b)) adj[lane.B] = b = [];
            a.Add(lane.B); b.Add(lane.A);
        }
        var best = new HashSet<int>();
        var seen = new HashSet<int>();
        foreach (var sys in world.Map.Systems.OrderBy(s => s.Id))
        {
            if (!seen.Add(sys.Id)) continue;
            var comp = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(sys.Id);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (!comp.Add(cur)) continue;
                if (adj.TryGetValue(cur, out var next))
                    foreach (int n in next) if (!comp.Contains(n)) queue.Enqueue(n);
            }
            if (comp.Count > best.Count) best = comp;
        }
        return best;
    }

    static uint LifecycleHash(int seed, int firmId, int tick)
    {
        uint h = (uint)(seed * 374761393 + firmId * 668265263 + tick * 974634211);
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return h;
    }

    public static bool TryExpandFirm(EconomyWorld world, Firm firm)
    {
        if (firm.Bankrupt || firm.StartingCredits <= 0) return false;
        if (firm.Credits <= 3 * firm.StartingCredits) return false;
        var owned = world.Stations.Where(s => s.OwnerFirmId == firm.Id).OrderBy(s => s.Id).ToArray();
        if (owned.Length >= ExpansionCap(firm.Kind)) return false;
        if (AvailableCash(world, firm.Id) < ExpansionCashCost) return false;
        int metalAvail = owned.Sum(s => s.AvailableToSell(Commodity.Metal));
        int hullAvail = owned.Sum(s => s.AvailableToSell(Commodity.HullParts));
        if (metalAvail < ExpansionMetal || hullAvail < ExpansionHullParts) return false;
        var component = LargestComponent(world);
        if (component.Count == 0) return false;
        var occupied = world.Stations.Select(s => s.SystemId).ToHashSet();
        var firmSystems = owned.Select(s => s.SystemId).ToHashSet();
        List<int> tier;
        if (firm.Kind == "mining")
        {
            tier = component.Where(id => !occupied.Contains(id) &&
                (world.GetReserve(id, Commodity.Ore)?.Remaining > 0 || world.GetReserve(id, Commodity.RareOre)?.Remaining > 0)).OrderBy(id => id).ToList();
            if (tier.Count == 0) tier = component.Where(id => !occupied.Contains(id)).OrderBy(id => id).ToList();
        }
        else
        {
            tier = component.Where(id => !occupied.Contains(id)).OrderBy(id => id).ToList();
        }
        if (tier.Count == 0) tier = component.Where(id => !firmSystems.Contains(id)).OrderBy(id => id).ToList();
        if (tier.Count == 0) tier = component.OrderBy(id => id).ToList();
        if (tier.Count == 0) return false;
        int systemId = tier[(int)(LifecycleHash(world.Seed, firm.Id, world.Tick) % (uint)tier.Count)];
        // Consume physical inputs across owned stations (mirrors TryBuildHauler).
        int metalLeft = ExpansionMetal, hullLeft = ExpansionHullParts;
        foreach (var st in owned)
        {
            if (metalLeft > 0)
            {
                int take = Math.Min(metalLeft, st.AvailableToSell(Commodity.Metal));
                if (take > 0) { st.Stock[Commodity.Metal] = st.GetStock(Commodity.Metal) - take; world.Inventory.ConsumedByRecipe[Commodity.Metal] += take; metalLeft -= take; }
            }
            if (hullLeft > 0)
            {
                int take = Math.Min(hullLeft, st.AvailableToSell(Commodity.HullParts));
                if (take > 0) { st.Stock[Commodity.HullParts] = st.GetStock(Commodity.HullParts) - take; world.Inventory.ConsumedByRecipe[Commodity.HullParts] += take; hullLeft -= take; }
            }
            if (metalLeft <= 0 && hullLeft <= 0) break;
        }
        if (metalLeft > 0 || hullLeft > 0) return false; // unreachable given pre-check; no partial build
        if (!TryTransfer(world, firm.Id, EconomyWorld.LaborPoolAccountId, ExpansionCashCost, $"{firm.Name} station construction")) return false;
        var sys = world.Map.Systems.First(s => s.Id == systemId);
        string label = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        int nextId = world.Stations.Count == 0 ? 0 : world.Stations.Max(s => s.Id) + 1;
        var st2 = new Station { Id = nextId, Name = $"{label} Expansion", SystemId = systemId, OwnerFirmId = firm.Id, Role = firm.Kind switch { "mining" => "mine", "refining" => "refinery", "logistics" => "depot", "civic" => "buyer", _ => "station" }, Population = firm.Kind == "civic" ? 40 : 10 };
        switch (firm.Kind)
        {
            case "mining":
                st2.Capacity[Commodity.Ore] = 160; st2.Capacity[Commodity.RareOre] = 140;
                bool rare = (world.GetReserve(systemId, Commodity.RareOre)?.Remaining ?? 0) >= (world.GetReserve(systemId, Commodity.Ore)?.Remaining ?? 0) && (world.GetReserve(systemId, Commodity.RareOre)?.Remaining ?? 0) > 0;
                st2.Production.Add(Recipes.Create(rare ? "Rare Mineral Mining" : "Deep Ore Extraction"));
                break;
            case "refining":
                st2.Capacity[Commodity.Ore] = 160; st2.Capacity[Commodity.Fuel] = 120; st2.Capacity[Commodity.Metal] = 140;
                st2.Production.Add(Recipes.Create("Industrial Smelting"));
                break;
            case "logistics":
                st2.Capacity[Commodity.Fuel] = 120;
                st2.Demands.Add(new DemandRule { Commodity = Commodity.Fuel, TargetStock = 60, ConsumePerCycle = 2, TicksPerCycle = 7 });
                break;
            case "civic":
                st2.Capacity[Commodity.Metal] = 100; st2.Capacity[Commodity.Fuel] = 140; st2.Capacity[Commodity.Supplies] = 100;
                st2.Demands.Add(new DemandRule { Commodity = Commodity.Metal, TargetStock = 45, ConsumePerCycle = 2, TicksPerCycle = 6 });
                st2.Demands.Add(new DemandRule { Commodity = Commodity.Fuel, TargetStock = 70, ConsumePerCycle = 2, TicksPerCycle = 7 });
                st2.Demands.Add(new DemandRule { Commodity = Commodity.Supplies, TargetStock = 50, ConsumePerCycle = 2, TicksPerCycle = 5 });
                break;
            default:
                st2.Capacity[Commodity.Supplies] = 100;
                st2.Demands.Add(new DemandRule { Commodity = Commodity.Supplies, TargetStock = 50, ConsumePerCycle = 2, TicksPerCycle = 5 });
                break;
        }
        bool wasUnclaimed = GetSystemOwnerFactionId(world, systemId) == 0;
        world.Stations.Add(st2);
        world.Expansions++;
        world.Events.Add(new SimEvent(world.Tick, "firm_expansion", $"{firm.Name} built {st2.Name} in system {systemId} ({st2.Role})."));
        if (wasUnclaimed && firm.FactionId > 0 && GetSystemOwnerFactionId(world, systemId) == firm.FactionId)
        {
            world.SystemsClaimed++;
            world.Events.Add(new SimEvent(world.Tick, "system_claimed", $"{firm.Name} claimed system {systemId} for faction {firm.FactionId} with {st2.Name}."));
        }
        return true;
    }

    public static bool TryRecoverBankruptFirm(EconomyWorld world, Firm firm)
    {
        if (!firm.Bankrupt || firm.BankruptTicks < RecoveryThresholdTicks) return false;
        var owned = world.Stations.Where(s => s.OwnerFirmId == firm.Id).OrderBy(s => s.Id).ToArray();
        long stockValue = owned.Sum(st => st.Stock.Sum(kv => (long)kv.Value * CommodityCatalog.BasePrice(kv.Key)));
        long price = Math.Max(AuctionMinPrice, stockValue / 2);
        var buyer = world.Firms.Where(f => f.Id != firm.Id && f.Kind == firm.Kind && !f.Bankrupt && AvailableCash(world, f.Id) >= price)
            .OrderByDescending(f => f.Credits).ThenBy(f => f.Id).FirstOrDefault();
        if (buyer != null && TryTransfer(world, buyer.Id, firm.Id, price, $"{buyer.Name} auction purchase of {firm.Name} stations"))
        {
            foreach (var st in owned) st.OwnerFirmId = buyer.Id;
            firm.Bankrupt = false; firm.BankruptTicks = 0; firm.CashStarvedTicks = 0;
            world.Auctions++;
            world.Events.Add(new SimEvent(world.Tick, "firm_auction", $"{buyer.Name} bought {owned.Length} station(s) from {firm.Name} for {price} cr."));
            return true;
        }
        long grant = Math.Min(BailoutGrant, world.LaborPoolCredits);
        if (grant <= 0) return false;
        if (!TryTransfer(world, EconomyWorld.LaborPoolAccountId, firm.Id, grant, $"LaborPool bailout for {firm.Name}")) return false;
        firm.Bankrupt = false; firm.BankruptTicks = 0; firm.CashStarvedTicks = 0;
        world.Bailouts++;
        world.Events.Add(new SimEvent(world.Tick, "firm_bailout", $"LaborPool bailed out {firm.Name} with {grant} cr."));
        return true;
    }

    // Shipyard construction recipe (physical inputs + firm credits).
    public const int ShipyardHaulerHullParts = 2;
    public const int ShipyardHaulerElectronics = 1;
    public const int ShipyardHaulerMetal = 2;
    public const long ShipyardHaulerCreditCost = 400;

    // Build one hauler at a shipyard station, only when every physical
    // input and the credit cost are available. Consumed parts are booked
    // to ConsumedByRecipe (destroyed into the hull). New haulers launch
    // dry (Fuel=0): Fuel deliveries to the yard were ~zero (marginal
    // margins lose to other buyers), so requiring 40 Fuel starved the
    // loop. Dry launches use the existing refuel-trip path instead.
    // Returns false with no state change when any input is short.
    public static bool TryBuildHauler(EconomyWorld world, Station shipyard)
    {
        if (shipyard.Role != "shipyard") return false;
        if (shipyard.AvailableToSell(Commodity.HullParts) < ShipyardHaulerHullParts) return false;
        if (shipyard.AvailableToSell(Commodity.Electronics) < ShipyardHaulerElectronics) return false;
        if (shipyard.AvailableToSell(Commodity.Metal) < ShipyardHaulerMetal) return false;
        if (AvailableCash(world, shipyard.OwnerFirmId) < ShipyardHaulerCreditCost) return false;
        if (!TryTransfer(world, shipyard.OwnerFirmId, EconomyWorld.LaborPoolAccountId, ShipyardHaulerCreditCost, $"{shipyard.Name} ship construction", isWage: true)) return false;

        shipyard.Stock[Commodity.HullParts] = shipyard.GetStock(Commodity.HullParts) - ShipyardHaulerHullParts;
        shipyard.Stock[Commodity.Electronics] = shipyard.GetStock(Commodity.Electronics) - ShipyardHaulerElectronics;
        shipyard.Stock[Commodity.Metal] = shipyard.GetStock(Commodity.Metal) - ShipyardHaulerMetal;
        world.Inventory.ConsumedByRecipe[Commodity.HullParts] += ShipyardHaulerHullParts;
        world.Inventory.ConsumedByRecipe[Commodity.Electronics] += ShipyardHaulerElectronics;
        world.Inventory.ConsumedByRecipe[Commodity.Metal] += ShipyardHaulerMetal;

        int nextId = world.Haulers.Count == 0 ? 0 : world.Haulers.Max(h => h.Id) + 1;
        var h = new Hauler
        {
            Id = nextId,
            Name = $"SY-{nextId}",
            OwnerFirmId = shipyard.OwnerFirmId,
            CurrentSystemId = shipyard.SystemId,
            CargoCapacity = 18,
            Fuel = 0,
            FuelCapacity = 90,
            Speed = 20.0,
            WagePerTick = 2,
            MaintenancePerTick = 1
        };
        world.Haulers.Add(h);
        world.ShipsBuilt++;
        world.Events.Add(new SimEvent(world.Tick, "ShipBuilt", $"{shipyard.Name} launched {h.Name} (hauler)."));
        return true;
    }

    public const int PatrolMetal = 4;
    public const int PatrolHullParts = 3;
    public const int PatrolElectronics = 2;
    public const int PatrolFuel = 20;
    public const long PatrolCreditCost = 400;
    public const long PatrolMinCredits = 600;
    public const int PatrolCapPerShipyard = 2;

    public static bool TryBuildPatrol(EconomyWorld world, Station shipyard)
    {
        if (shipyard.Role != "shipyard") return false;
        var owner = world.GetFirm(shipyard.OwnerFirmId);
        if (owner.Bankrupt) return false;
        if (AvailableCash(world, shipyard.OwnerFirmId) < PatrolMinCredits) return false;
        int existing = world.Patrols.Count(p => p.HomeSystemId == shipyard.SystemId && p.OwnerFirmId == shipyard.OwnerFirmId);
        if (existing >= PatrolCapPerShipyard) return false;
        if (shipyard.AvailableToSell(Commodity.Metal) < PatrolMetal) return false;
        if (shipyard.AvailableToSell(Commodity.HullParts) < PatrolHullParts) return false;
        if (shipyard.AvailableToSell(Commodity.Electronics) < PatrolElectronics) return false;
        if (shipyard.AvailableToSell(Commodity.Fuel) < PatrolFuel) return false;
        if (!TryTransfer(world, shipyard.OwnerFirmId, EconomyWorld.LaborPoolAccountId, PatrolCreditCost, $"{shipyard.Name} patrol construction", isWage: true)) return false;
        shipyard.Stock[Commodity.Metal] = shipyard.GetStock(Commodity.Metal) - PatrolMetal;
        shipyard.Stock[Commodity.HullParts] = shipyard.GetStock(Commodity.HullParts) - PatrolHullParts;
        shipyard.Stock[Commodity.Electronics] = shipyard.GetStock(Commodity.Electronics) - PatrolElectronics;
        world.Inventory.ConsumedByRecipe[Commodity.Metal] += PatrolMetal;
        world.Inventory.ConsumedByRecipe[Commodity.HullParts] += PatrolHullParts;
        world.Inventory.ConsumedByRecipe[Commodity.Electronics] += PatrolElectronics;
        // Physical fuel transfer into the patrol tank (not consumed).
        shipyard.Stock[Commodity.Fuel] = shipyard.GetStock(Commodity.Fuel) - PatrolFuel;
        int nextId = world.Patrols.Count == 0 ? 0 : world.Patrols.Max(p => p.Id) + 1;
        var patrol = new PatrolShip
        {
            Id = nextId, Name = $"PAT-{nextId}", OwnerFirmId = shipyard.OwnerFirmId,
            FactionId = owner.FactionId, HomeSystemId = shipyard.SystemId,
            CurrentSystemId = shipyard.SystemId, TargetSystemId = shipyard.SystemId,
            Fuel = PatrolFuel, FuelCapacity = 60, Speed = 25.0, WagePerTick = 2
        };
        world.Patrols.Add(patrol);
        world.PatrolsBuilt++;
        world.Events.Add(new SimEvent(world.Tick, "patrol_built", $"{shipyard.Name} launched {patrol.Name} (patrol corvette)."));
        return true;
    }

    static void StepShipyards(EconomyWorld world)
    {
        foreach (var st in world.Stations.OrderBy(s => s.Id))
        {
            if (st.Role != "shipyard") continue;
            if (world.PiracyRate > 0) TryBuildPatrol(world, st);
            if (world.ShipyardDemand <= 0) continue;
            for (int launch = 0; launch < 2 && world.ShipyardDemand > 0; launch++)
            {
                if (!TryBuildHauler(world, st)) break;
                world.ShipyardDemand--;
                world.ShipyardCycles++;
            }
        }
    }

    // Slice 10: consume 1 cargo Supplies to restore +0.20 player CR.
    public static bool RecoverPlayerReadiness(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null) return false;
        if (p.CombatReadiness < 1.0 && p.GetCargo(Commodity.Supplies) > 0)
        {
            p.Cargo[Commodity.Supplies] = p.GetCargo(Commodity.Supplies) - 1;
            if (p.Cargo[Commodity.Supplies] == 0) p.Cargo.Remove(Commodity.Supplies);
            world.Inventory.ConsumedByDemand[Commodity.Supplies] += 1;
            p.CombatReadiness = Math.Clamp(p.CombatReadiness + 0.20, 0.0, 1.0);
            return true;
        }
        // Slice 16: restore one depleted escort with 1 Supplies.
        var escort = p.Escorts.FirstOrDefault(e => e.CombatReadiness < 1.0);
        if (escort != null && p.GetCargo(Commodity.Supplies) > 0)
        {
            p.Cargo[Commodity.Supplies] = p.GetCargo(Commodity.Supplies) - 1;
            if (p.Cargo[Commodity.Supplies] == 0) p.Cargo.Remove(Commodity.Supplies);
            world.Inventory.ConsumedByDemand[Commodity.Supplies] += 1;
            escort.CombatReadiness = Math.Clamp(escort.CombatReadiness + 0.20, 0.0, 1.0);
            return true;
        }
        return false;
    }

    public static void StepPatrols(EconomyWorld world)
    {
        foreach (var patrol in world.Patrols.OrderBy(p => p.Id).ToArray())
        {
            RecoverPatrolReadiness(world, patrol);
            var owner = world.GetFirm(patrol.OwnerFirmId);
            if (!owner.Bankrupt)
            {
                long wage = Math.Min(patrol.WagePerTick, AvailableCash(world, patrol.OwnerFirmId));
                if (wage > 0)
                    TryTransfer(world, patrol.OwnerFirmId, EconomyWorld.LaborPoolAccountId, wage, $"{patrol.Name} crew wages", isWage: true);
            }
            if (patrol.Fuel < 10) TryRefuelPatrol(world, patrol);
            if (owner.Bankrupt || patrol.Fuel <= 0) { ClearBlockadesAt(world, patrol); continue; }
            if (patrol.CurrentSystemId == patrol.TargetSystemId)
            {
                ChoosePatrolTarget(world, patrol);
                if (patrol.CurrentSystemId == patrol.TargetSystemId) { ClearBlockadesAt(world, patrol); continue; }
            }
            else ClearBlockadesAt(world, patrol);
            if (patrol.TargetSystemId == patrol.CurrentSystemId || !IsAdjacent(world, patrol.CurrentSystemId, patrol.TargetSystemId)) continue;
            patrol.Fuel--;
            world.Inventory.ConsumedByDemand[Commodity.Fuel] += 1;
            patrol.CurrentSystemId = patrol.TargetSystemId;
            patrol.LegProgress = 0;
            patrol.PatrolsCompleted++;
            ClearBlockadesAt(world, patrol);
        }
    }

    // Slice 21: smart patrol targeting. Priority: (1) active disruption
    // adjacent to current system -> its other endpoint; (2) recent piracy
    // hotspot (<=120 ticks) via a safe path -> next hop; (3) busiest
    // adjacent lane by LaneTransitLog traffic in last 100 ticks;
    // (4) deterministic hash fallback. All tie-breaks hash (Seed, Tick,
    // patrol.Id) so replay is exact.
    static void ChoosePatrolTarget(EconomyWorld world, PatrolShip patrol)
    {
        int cur = patrol.CurrentSystemId;
        foreach (var d in world.Disruptions)
        {
            if (!d.IsActiveAt(world.Tick)) continue;
            if (d.SystemA != cur && d.SystemB != cur) continue;
            int other = d.SystemA == cur ? d.SystemB : d.SystemA;
            if (IsAdjacent(world, cur, other)) { patrol.TargetSystemId = other; return; }
        }
        if (world.LastPiracySystemId >= 0 && world.LastPiracySystemId != cur
            && world.Tick - world.LastPiracyTick <= 120)
        {
            var path = Pathfinding.ShortestSafePath(world, cur, world.LastPiracySystemId);
            if (path != null && path.Systems.Length >= 2) { patrol.TargetSystemId = path.Systems[1]; return; }
        }
        var neighbors = AdjacentSystems(world, cur);
        if (neighbors.Count == 0) return;
        int bestCount = 0;
        foreach (int n in neighbors)
        {
            int count = 0;
            foreach (var e in world.LaneTransitLog)
                if (world.Tick - e.Tick <= 100 && ((e.From == cur && e.To == n) || (e.From == n && e.To == cur))) count++;
            if (count > bestCount) bestCount = count;
        }
        if (bestCount > 0)
        {
            var tied = new List<int>();
            foreach (int n in neighbors)
            {
                int count = 0;
                foreach (var e in world.LaneTransitLog)
                    if (world.Tick - e.Tick <= 100 && ((e.From == cur && e.To == n) || (e.From == n && e.To == cur))) count++;
                if (count == bestCount) tied.Add(n);
            }
            patrol.TargetSystemId = tied.Count == 1 ? tied[0]
                : tied[(int)(PatrolTargetHash(world, patrol.Id) % (uint)tied.Count)];
            return;
        }
        patrol.TargetSystemId = neighbors[(int)(PatrolTargetHash(world, patrol.Id) % (uint)neighbors.Count)];
    }

    static uint PatrolTargetHash(EconomyWorld world, int patrolId)
    {
        uint h = (uint)(world.Seed * 374761393 + world.Tick * 668265263 + patrolId * 974634211);
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return h;
    }

    static List<int> AdjacentSystems(EconomyWorld world, int systemId)
    {
        var set = new SortedSet<int>();
        foreach (var lane in world.Map.Lanes)
        {
            if (lane.A == systemId) set.Add(lane.B);
            else if (lane.B == systemId) set.Add(lane.A);
        }
        return set.ToList();
    }

    static bool IsAdjacent(EconomyWorld world, int a, int b) => world.Map.Lanes.Any(l => (l.A == a && l.B == b) || (l.A == b && l.B == a));

    // Slice 10: at a station in the patrol's current system, consume 1
    // Supplies to restore +0.20 CR. Foreign stations are paid at the
    // sell price; own-firm stations supply without a credit transfer.
    static void RecoverPatrolReadiness(EconomyWorld world, PatrolShip patrol)
    {
        if (patrol.CombatReadiness >= 1.0) return;
        var depot = world.Stations.Where(st => st.SystemId == patrol.CurrentSystemId && st.AvailableToSell(Commodity.Supplies) > 0).OrderBy(st => st.Id).FirstOrDefault();
        if (depot == null) return;
        if (depot.OwnerFirmId != patrol.OwnerFirmId)
        {
            int price = Pricing.SellPrice(Commodity.Supplies, depot.GetStock(Commodity.Supplies), depot.GetCapacity(Commodity.Supplies));
            if (!TryTransfer(world, patrol.OwnerFirmId, depot.OwnerFirmId, price, $"{patrol.Name} CR resupply at {depot.Name}")) return;
        }
        depot.Stock[Commodity.Supplies] = depot.GetStock(Commodity.Supplies) - 1;
        world.Inventory.ConsumedByDemand[Commodity.Supplies] += 1;
        patrol.CombatReadiness = Math.Clamp(patrol.CombatReadiness + 0.20, 0.0, 1.0);
    }

    static void TryRefuelPatrol(EconomyWorld world, PatrolShip patrol)
    {
        int needed = patrol.FuelCapacity - patrol.Fuel;
        if (needed <= 0) return;
        var depot = world.Stations.Where(st => st.SystemId == patrol.CurrentSystemId && st.AvailableToSell(Commodity.Fuel) > 0).OrderBy(st => st.Id).FirstOrDefault();
        if (depot == null) return;
        int price = Pricing.SellPrice(Commodity.Fuel, depot.GetStock(Commodity.Fuel), depot.GetCapacity(Commodity.Fuel));
        int affordable = depot.OwnerFirmId == patrol.OwnerFirmId ? needed : (int)Math.Min(needed, AvailableCash(world, patrol.OwnerFirmId) / Math.Max(1, price));
        int qty = Math.Min(needed, Math.Min(depot.AvailableToSell(Commodity.Fuel), affordable));
        if (qty <= 0) return;
        if (depot.OwnerFirmId != patrol.OwnerFirmId && !TryTransfer(world, patrol.OwnerFirmId, depot.OwnerFirmId, (long)qty * price, $"{patrol.Name} refuel at {depot.Name}")) return;
        depot.Stock[Commodity.Fuel] = depot.GetStock(Commodity.Fuel) - qty;
        patrol.Fuel += qty;
    }

    static void ClearBlockadesAt(EconomyWorld world, PatrolShip patrol)
    {
        for (int i = 0; i < world.Disruptions.Count; i++)
        {
            var d = world.Disruptions[i];
            if (!d.IsActiveAt(world.Tick)) continue;
            if (d.SystemA != patrol.CurrentSystemId && d.SystemB != patrol.CurrentSystemId) continue;
            int other = d.SystemA == patrol.CurrentSystemId ? d.SystemB : d.SystemA;
            if (!IsAdjacent(world, patrol.CurrentSystemId, other)) continue;
            world.Disruptions[i] = d with { EndTick = world.Tick };
            patrol.BlockadesCleared++; world.BlockadesCleared++;
            world.Events.Add(new SimEvent(world.Tick, "patrol_cleared_blockade", $"{patrol.Name} cleared blockade on lane {d.SystemA}-{d.SystemB}."));
        }
    }

    static uint PiracyHash(int seed, int tick, int haulerId, int fromSys, int toSys)
    {
        uint h = (uint)(seed * 374761393 + tick * 668265263 + haulerId * 974634211 + fromSys * 2654435761 + toSys * 40503);
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return h;
    }

    static void RollPiracy(EconomyWorld world, Hauler h, int fromSys, int toSys)
    {
        if (world.PiracyRate <= 0) return;
        if (PiracyHash(world.Seed, world.Tick, h.Id, fromSys, toSys) / (double)uint.MaxValue >= world.PiracyRate) return;
        var guard = world.Patrols.Where(p => p.Fuel > 0 && (p.CurrentSystemId == fromSys || p.CurrentSystemId == toSys)).OrderBy(p => p.Id).FirstOrDefault();
        if (guard != null)
        {
            guard.RaidsPrevented++; world.RaidsPrevented++;
            world.Events.Add(new SimEvent(world.Tick, "patrol_prevented_raid", $"{guard.Name} prevented a piracy raid on {h.Name} crossing lane {fromSys}-{toSys}."));
            return;
        }
        if (world.Stations.Any(st => (st.SystemId == fromSys || st.SystemId == toSys) && st.InstalledModules.Contains("defense_turret")))
        {
            world.RaidsPrevented++;
            world.Events.Add(new SimEvent(world.Tick, "turret_prevented_raid", $"Station defense turret prevented a piracy raid on {h.Name} crossing lane {fromSys}-{toSys}."));
            return;
        }
        int idx = world.Haulers.IndexOf(h);
        if (idx < 0) return;
        world.LastPiracySystemId = toSys;
        world.LastPiracyTick = world.Tick;
        world.PiracyIncidents++;
        InterceptHauler(world, idx, "Piracy raid");
    }

    static bool AttritionHit(int seed, int tick, int shipId, double rate)
    {
        uint h = (uint)(seed * 374761393 + tick * 668265263 + shipId * 974634211);
        h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
        return (h / (double)uint.MaxValue) < rate;
    }

    static void StepAttrition(EconomyWorld world)
    {
        if (world.AttritionRate <= 0) return;
        // Haulers only: miners are intra-system belt workers, and the
        // shipyard replaces haulers. Counting miner losses as demand
        // the yard cannot fulfil created an unfillable backlog.
        foreach (var h in world.Haulers.ToArray())
            if (AttritionHit(world.Seed, world.Tick, h.Id, world.AttritionRate))
                DestroyHauler(world, h, "Raider attrition");
    }

    // Destroy a hauler: cargo and fuel go to DestroyedInTransit, contract
    // reservations are released exactly, replacement demand is raised.
    public static void DestroyHauler(EconomyWorld world, Hauler h, string reason)
    {
        var c = h.ActiveContract;
        if (c != null)
        {
            var dst = world.GetStation(c.DestStationId);
            if (c.PickedUp)
            {
                dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - c.Quantity);
                dst.ReservedCash = Math.Max(0, dst.ReservedCash - c.DestReservedCash);
            }
            else
            {
                var src = world.GetStation(c.SourceStationId);
                RemovePendingPickup(world, h.OwnerFirmId, (long)c.Quantity * c.BuyUnitPrice);
                src.ReservedOut[c.Commodity] = Math.Max(0, src.GetReservedOut(c.Commodity) - c.Quantity);
                dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - c.Quantity);
                dst.ReservedCash = Math.Max(0, dst.ReservedCash - c.DestReservedCash);
            }
        }
        if (h.CargoKind is Commodity kind && h.CargoQty > 0)
            world.Inventory.DestroyedInTransit[kind] += h.CargoQty;
        if (h.Fuel > 0)
            world.Inventory.DestroyedInTransit[Commodity.Fuel] += h.Fuel;
        world.Haulers.Remove(h);
        world.ShipsDestroyed++;
        world.ShipyardDemand++;
        world.Events.Add(new SimEvent(world.Tick, "ShipDestroyed", $"{h.Name} destroyed ({reason})."));
    }

    public static void DestroyMiner(EconomyWorld world, Miner m, string reason)
    {
        if (m.CargoKind is Commodity kind && m.CargoQty > 0)
            world.Inventory.DestroyedInTransit[kind] += m.CargoQty;
        if (m.Fuel > 0)
            world.Inventory.DestroyedInTransit[Commodity.Fuel] += m.Fuel;
        world.Miners.Remove(m);
        world.ShipsDestroyed++;
        world.ShipyardDemand++;
        world.Events.Add(new SimEvent(world.Tick, "ShipDestroyed", $"{m.Name} destroyed ({reason})."));
    }

    public static void Run(EconomyWorld world, int ticks, bool verifyEveryTick = true, int checkpointInterval = 0)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step(world);
            if (verifyEveryTick) EconomyChecks.Reconcile(world);
            if (checkpointInterval > 0 && (world.Tick % checkpointInterval == 0 || i == ticks - 1))
                world.Checkpoints.Add(CaptureCheckpoint(world));
        }
    }

    public static EconomyCheckpoint CaptureCheckpoint(EconomyWorld world)
    {
        int shortageStations = world.Stations.Count(st =>
            st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal)) ||
            st.Production.Any(p => p.Status.StartsWith("Missing", StringComparison.Ordinal)));
        int activeDisruptions = world.Disruptions.Count(d => d.IsActiveAt(world.Tick));
        int idle = world.Haulers.Count(h => h.State == HaulerState.Idle) + world.HaulerPools.Sum(p => p.Count);
        int stranded = world.Haulers.Count(h => h.State == HaulerState.Stranded);

        var prices = new Dictionary<string, double>();
        var stocks = new Dictionary<string, int>();
        foreach (var c in CommodityCatalog.All)
        {
            var buyQuotes = world.Stations.SelectMany(st => st.Quotes).Where(q => !q.IsSell && q.Commodity == c).ToArray();
            if (buyQuotes.Length > 0)
                prices[c.ToString()] = Math.Round(buyQuotes.Average(q => q.UnitPrice), 2);
            int total = world.Stations.Sum(st => st.GetStock(c)) + world.Haulers.Sum(h => h.CargoKind == c ? h.CargoQty : 0)
                + world.Miners.Sum(m => m.CargoKind == c ? m.CargoQty : 0);
            if (c == Commodity.Fuel) total += world.Haulers.Sum(h => h.Fuel) + world.Miners.Sum(m => m.Fuel);
            if (total > 0 || buyQuotes.Length > 0) stocks[c.ToString()] = total;
        }
        return new EconomyCheckpoint(world.Tick, world.TotalDeliveries, shortageStations, activeDisruptions, idle, stranded, prices, stocks);
    }

    static void StepProduction(EconomyWorld world)
    {
        foreach (var st in world.Stations)
        {
            foreach (var rule in st.Production)
            {
                // Insolvent owners shut down: no production, no wages.
                if (world.GetFirm(st.OwnerFirmId).Bankrupt)
                {
                    rule.Status = "Paused: Owner insolvent";
                    continue;
                }
                // Slice 13: industrial strike halves output (skip odd ticks).
                if (world.Tick % 2 == 1 && world.ActiveGalaxyEvents.Any(ev => ev.Kind == "industrial_strike" && ev.StationId == st.Id && ev.IsActiveAt(world.Tick)))
                {
                    rule.Status = "Paused: Industrial strike";
                    continue;
                }
                // Verify room for outputs
                bool hasSpace = true;
                foreach (var o in rule.Outputs)
                {
                    if (st.GetStock(o.Commodity) + st.GetReservedIn(o.Commodity) + o.Quantity > st.GetCapacity(o.Commodity))
                    {
                        hasSpace = false;
                        break;
                    }
                }
                if (!hasSpace)
                {
                    rule.OutputFullTicks++;
                    rule.Status = "Paused: Output storage full";
                    continue;
                }

                // Extraction draws finite reserves: pause cleanly at zero
                // instead of conjuring output from nothing.
                if (rule.IsExtraction)
                {
                    bool depleted = rule.Outputs.Any(o =>
                        Reserves.GetOrCreate(world, st.SystemId, o.Commodity).Remaining <= 0);
                    if (depleted)
                    {
                        rule.StarvedTicks++;
                        rule.Status = "Paused: Reserve depleted";
                        continue;
                    }
                }

                // Verify inputs available (cannot consume stock reserved for outbound pickup)
                Commodity? missing = null;
                foreach (var inp in rule.Inputs)
                {
                    if (st.AvailableToSell(inp.Commodity) < inp.Quantity)
                    {
                        missing = inp.Commodity;
                        break;
                    }
                }
                if (missing.HasValue)
                {
                    rule.StarvedTicks++;
                    rule.Status = $"Missing input: {missing.Value}";
                    continue;
                }

                rule.Status = "Active";
                rule.ProgressTicks++;
                if (rule.ProgressTicks < rule.TicksPerCycle) continue;
                rule.ProgressTicks = 0;

                // Pay operating wage from available cash if able (closed-loop wage flow)
                long availCash = AvailableCash(world, st.OwnerFirmId);
                long wage = Math.Min(rule.OperatingWage, availCash);
                if (wage > 0)
                    TryTransfer(world, st.OwnerFirmId, EconomyWorld.LaborPoolAccountId, wage, $"{st.Name} operating wages", isWage: true);

                // Consume inputs and emit outputs. Extraction draws each
                // output from its reserve, scaled by the scarcest reserve
                // fraction, and counts only actually-drawn output.
                foreach (var inp in rule.Inputs)
                {
                    st.Stock[inp.Commodity] = st.GetStock(inp.Commodity) - inp.Quantity;
                    world.Inventory.ConsumedByRecipe[inp.Commodity] += inp.Quantity;
                }
                if (rule.IsExtraction)
                {
                    double minFraction = rule.Outputs.Min(o =>
                        Reserves.GetOrCreate(world, st.SystemId, o.Commodity).Fraction);
                    double scale = 0.25 + 0.75 * minFraction;
                    foreach (var o in rule.Outputs)
                    {
                        var reserve = Reserves.GetOrCreate(world, st.SystemId, o.Commodity);
                        int wanted = Math.Max(1, (int)Math.Round(o.Quantity * scale));
                        int drawn = reserve.Draw(wanted);
                        if (drawn <= 0) continue;
                        st.Stock[o.Commodity] = st.GetStock(o.Commodity) + drawn;
                        world.Inventory.Extracted[o.Commodity] += drawn;
                    }
                }
                else
                {
                    foreach (var o in rule.Outputs)
                    {
                        st.Stock[o.Commodity] = st.GetStock(o.Commodity) + o.Quantity;
                        world.Inventory.Produced[o.Commodity] += o.Quantity;
                    }
                }
                rule.CyclesCompleted++;
            }
        }
    }

    static void StepDemandAndCivicFlow(EconomyWorld world)
    {
        // Household spending from LaborPool, weighted by station
        // population (closed loop): populated colonies spend more.
        var popByFirm = new Dictionary<int, int>();
        foreach (var st in world.Stations)
            if (st.Demands.Count > 0)
                popByFirm[st.OwnerFirmId] = popByFirm.GetValueOrDefault(st.OwnerFirmId) + Math.Max(1, st.Population);
        if (popByFirm.Count > 0 && world.LaborPoolCredits > 0)
        {
            long spendTotal = Math.Max(1, world.LaborPoolCredits / 8);
            int totalPop = popByFirm.Values.Sum();
            foreach (var (fid, pop) in popByFirm.OrderBy(kv => kv.Key))
            {
                long share = spendTotal * pop / Math.Max(1, totalPop);
                if (share > 0)
                    TryTransfer(world, EconomyWorld.LaborPoolAccountId, fid, share, "Household civic spending");
            }
        }
        // Slice 27: emergency rationing for colony stations (stations
        // with demands). Refreshed every tick, independent of the
        // 10-tick population step below; population formulas unchanged.
        foreach (var st in world.Stations)
            if (st.Demands.Count > 0)
                st.RationingActive = st.GetStock(Commodity.Supplies) == 0 || st.GetStock(Commodity.Fuel) == 0;
        // Population dynamics: grow when Supplies and Fuel are stocked,
        // shrink on shortage. One step per 10 ticks, capped at 100.
        if (world.Tick % 10 == 0)
        foreach (var st in world.Stations)
        {
            // Only colonies (stations with demands) have population
            // dynamics; industrial sites never hold Supplies/Fuel.
            if (st.Demands.Count == 0) continue;
            bool fed = st.GetStock(Commodity.Supplies) >= 5 && st.GetStock(Commodity.Fuel) >= 5;
            if (fed) st.Population = Math.Min(100, st.Population + 1);
            else if (st.GetStock(Commodity.Supplies) == 0 && st.GetStock(Commodity.Fuel) == 0)
                if (st.Population > 0) st.Population--;
        }

        foreach (var st in world.Stations)
        {
            foreach (var dem in st.Demands)
            {
                dem.ProgressTicks++;
                if (dem.ProgressTicks < dem.TicksPerCycle) continue;
                dem.ProgressTicks = 0;

                if (dem.AccumulateOnly)
                {
                    // Accumulate-only: never consume; report Shortage
                    // below target so buy quotes stay starved-priced.
                    int stock = st.GetStock(dem.Commodity);
                    if (stock >= dem.TargetStock) dem.Status = "Supplied";
                    else { dem.ShortageTicks++; dem.Status = $"Shortage: {dem.Commodity} (stock {stock}/{dem.TargetStock})"; }
                    continue;
                }

                int avail = st.AvailableToSell(dem.Commodity);
                if (avail >= dem.ConsumePerCycle)
                {
                    st.Stock[dem.Commodity] = st.GetStock(dem.Commodity) - dem.ConsumePerCycle;
                    world.Inventory.ConsumedByDemand[dem.Commodity] += dem.ConsumePerCycle;
                    dem.TotalConsumed += dem.ConsumePerCycle;
                    dem.Status = "Supplied";
                }
                else
                {
                    dem.ShortageTicks++;
                    dem.Status = $"Shortage: {dem.Commodity} (stock {avail}/{dem.ConsumePerCycle})";
                }
            }
        }
    }

    // Intra-system miner loop: station -> belt -> station, no lane travel.
    // Loading draws the (system, commodity) reserve through the same path
    // as station extraction; unloading adds to station stock directly and
    // is counted in the Extracted ledger at load time, so Reconcile holds.
    const double MinerLegLength = 30.0;

    static void StepMiners(EconomyWorld world)
    {
        // Commodities refined by at least one station per system, built
        // once per tick instead of rescanned per miner per commodity.
        var refiningBySystem = new Dictionary<int, HashSet<Commodity>>();
        foreach (var st in world.Stations)
            foreach (var rule in st.Production)
                foreach (var inp in rule.Inputs)
                {
                    if (!refiningBySystem.TryGetValue(st.SystemId, out var set))
                        refiningBySystem[st.SystemId] = set = [];
                    set.Add(inp.Commodity);
                }
        foreach (var m in world.Miners)
        {
            // Wages only while working (mirrors haulers): idle miners
            // paying every tick bankrupted mining firms at 500-system
            // scale before any delivery could earn revenue back.
            if (m.State != MinerState.Idle)
            {
                long opCost = Math.Min(m.WagePerTick + m.MaintenancePerTick, AvailableCash(world, m.OwnerFirmId));
                if (opCost > 0)
                    TryTransfer(world, m.OwnerFirmId, EconomyWorld.LaborPoolAccountId, opCost, $"{m.Name} crew wages & upkeep", isWage: true);
            }

            switch (m.State)
            {
                case MinerState.Idle:
                    if (m.CargoQty > 0) { m.State = MinerState.ToStation; m.LegProgress = 0; }
                    else if (TryDispatchMiner(world, m, refiningBySystem)) { /* dispatched */ }
                    else { m.IdleTicks++; if (m.StatusReason != "Idle: no belt reserve with a refining buyer in this system.") m.RecordDecision(world.Tick, "Idle: no belt reserve with a refining buyer in this system."); }
                    break;
                case MinerState.ToBelt:
                {
                    var (s, np, nf) = ShipTravel.AdvanceLeg(world, MinerLegLength, m.LegProgress, m.Speed, m.Fuel);
                    m.LegProgress = np; m.Fuel = nf;
                    if (s == ShipTravel.LegStatus.Blocked) { m.BlockedTicks++; m.RecordDecision(world.Tick, "Holding: insufficient fuel for belt leg."); }
                    else if (s == ShipTravel.LegStatus.Arrived) { m.State = MinerState.Loading; m.LegProgress = 0; }
                    break;
                }
                case MinerState.Loading:
                    MinerLoad(world, m);
                    break;
                case MinerState.ToStation:
                {
                    var (s, np, nf) = ShipTravel.AdvanceLeg(world, MinerLegLength, m.LegProgress, m.Speed, m.Fuel);
                    m.LegProgress = np; m.Fuel = nf;
                    if (s == ShipTravel.LegStatus.Blocked) { m.BlockedTicks++; m.RecordDecision(world.Tick, "Holding: insufficient fuel for station leg."); }
                    else if (s == ShipTravel.LegStatus.Arrived) { m.State = MinerState.Unloading; m.LegProgress = 0; }
                    break;
                }
                case MinerState.Unloading:
                    MinerUnload(world, m);
                    break;
            }
        }
    }

    static bool TryDispatchMiner(EconomyWorld world, Miner m, Dictionary<int, HashSet<Commodity>> refiningBySystem)
    {
        // Only commodities a station in this system refines (a production
        // rule consuming it) and whose reserve is non-empty are eligible.
        Commodity? best = null; int bestRemaining = 0;
        foreach (var c in CommodityCatalog.All)
        {
            var reserve = world.GetReserve(m.CurrentSystemId, c);
            if (reserve == null || reserve.Remaining <= 0) continue;
            bool refinedHere = refiningBySystem.TryGetValue(m.CurrentSystemId, out var refined) && refined.Contains(c);
            if (refinedHere && reserve.Remaining > bestRemaining) { best = c; bestRemaining = reserve.Remaining; }
        }
        if (best == null) return false;
        m.CargoKind = best; m.CargoQty = 0; m.State = MinerState.ToBelt; m.LegProgress = 0;
        m.RecordDecision(world.Tick, $"Heading to belt for {best} in system {m.CurrentSystemId}.");
        return true;
    }

    static void MinerLoad(EconomyWorld world, Miner m)
    {
        if (m.CargoKind is not Commodity c) { m.State = MinerState.Idle; return; }
        var reserve = world.GetReserve(m.CurrentSystemId, c);
        if (reserve == null || reserve.Remaining <= 0)
        {
            m.CargoKind = null; m.State = MinerState.Idle; m.BlockedTicks++;
            m.RecordDecision(world.Tick, "Belt reserve depleted before loading; returning idle.");
            return;
        }
        int qty = Math.Min(m.CargoCapacity, reserve.Draw(m.CargoCapacity));
        if (qty <= 0) { m.CargoKind = null; m.State = MinerState.Idle; return; }
        m.CargoQty = qty;
        world.Inventory.Extracted[c] += qty;
        m.State = MinerState.ToStation; m.LegProgress = 0;
        m.RecordDecision(world.Tick, $"Loaded {qty} {c} from belt reserve.");
    }

    static void MinerUnload(EconomyWorld world, Miner m)
    {
        if (m.CargoKind is not Commodity c || m.CargoQty <= 0) { m.State = MinerState.Idle; return; }
        var dest = world.Stations.Where(st => st.SystemId == m.CurrentSystemId &&
                st.Production.Any(r => r.Inputs.Any(i => i.Commodity == c)) && st.AvailableSpace(c) > 0)
            .OrderBy(st => st.Id).FirstOrDefault();
        if (dest == null) { m.BlockedTicks++; m.RecordDecision(world.Tick, "No refining station with space in this system; holding cargo."); return; }
        int delivered = Math.Min(m.CargoQty, dest.AvailableSpace(c));
        dest.Stock[c] = dest.GetStock(c) + delivered;
        m.CargoQty -= delivered; m.UnitsDelivered += delivered; m.DeliveriesCompleted++;
        if (m.CargoQty <= 0) { m.CargoKind = null; m.State = MinerState.Idle; }
        else m.State = MinerState.ToStation;
        m.LegProgress = 0;
        m.RecordDecision(world.Tick, $"Delivered {delivered} {c} to {dest.Name}.");
    }

    // Diagnostics for the once-per-tick candidate pass: pair evaluations
    // (sell x buy, with leg2 path lookup) happen only in BuildCandidates,
    // never per hauler. Assignment scans the ranked list arithmetically.
    public static int LastTickCandidatePairEvaluations { get; private set; }
    public static int LastTickCandidateCount { get; private set; }

    sealed record CandidateContract(int SourceStationId, int DestStationId, Commodity Commodity,
        int BuyUnitPrice, int SellUnitPrice, PathResult Leg2, int OptimisticMargin);

    static void StepHaulers(EconomyWorld world)
    {
        // Quote index is maintained incrementally by Pricing.RefreshQuotes
        // (Fix 4); dispatch reads it directly instead of re-GroupBy-ing
        // all quotes every tick.
        var sells = world.QuoteIndex.Sells;
        var buysByCommodity = world.QuoteIndex.BuysByCommodity;
        // Single market-matching pass per tick: ranked candidate contracts
        // (sell, buy, leg2 route, optimistic margin). Haulers are assigned
        // afterwards; only the hauler-specific leg1 route is computed per
        // hauler, from the per-tick PathCache.
        var (candidates, anyLeg2Disrupted) = BuildCandidates(world, sells, buysByCommodity);
        // Firm cash snapshot for this tick's dispatch decisions, built
        // once (not per hauler): assignment itself transfers no money,
        // and TryAssignCandidate debits the dest firm's entry on lock.
        var firmCash = world.Firms.ToDictionary(f => f.Id, f => AvailableCash(world, f.Id));
        int dispatchesThisTick = 0;
        void StepOneHauler(Hauler h)
        {
            // Crew wage and maintenance paid to LaborPool from available
            // cash, but only while the hauler is actually working. Idle
            // reserves cost nothing: charging every idle hauler every tick
            // drained logistics firms to zero before any delivery could
            // earn revenue back (the >80-ship collapse), because freight
            // firms own no stations and can only earn from deliveries.
            if (h.State is not (HaulerState.Idle or HaulerState.Stranded))
            {
                long opCost = Math.Min(h.WagePerTick + h.MaintenancePerTick, AvailableCash(world, h.OwnerFirmId));
                if (opCost > 0)
                    TryTransfer(world, h.OwnerFirmId, EconomyWorld.LaborPoolAccountId, opCost, $"{h.Name} crew wages & upkeep", isWage: true);
            }

            if (h.State is HaulerState.Idle or HaulerState.Stranded)
            {
                // Insolvent owners lay their fleet up: no dispatch.
                if (world.GetFirm(h.OwnerFirmId).Bankrupt)
                {
                    h.IdleTicks++;
                    if (h.StatusReason != "Idle: Owner insolvent.") h.RecordDecision(world.Tick, "Idle: Owner insolvent.");
                    return;
                }
                // No unconditional top-up: refuelling every idle hauler to
                // full each tick bankrupted logistics firms on tick 1
                // (200 haulers x ~400cr >> starting capital). Refuel only
                // on the low-fuel path below or when dispatch is
                // fuel-blocked (TryDispatchRefuelTrip -> TryRefuelLocally).
                if (h.Fuel < Math.Max(6, h.FuelCapacity / 3))
                {
                    if (TryDispatchRefuelTrip(world, h)) return;
                }
                // Dispatch office processes a bounded batch per tick; the
                // rest wait idle rather than re-scanning the whole market.
                if (dispatchesThisTick < 24)
                {
                    dispatchesThisTick++;
                    bool fuelBlocked = false;
                    if (!TryAssignCandidate(world, h, candidates, anyLeg2Disrupted, firmCash, out fuelBlocked))
                    {
                        // Fuel-starved, not market-starved: a candidate was
                        // reachable and stocked but needed more fuel than
                        // carried. Refuel proactively instead of idling
                        // forever at 70/90 fuel (the >80-ship collapse).
                        if (fuelBlocked && h.Fuel < h.FuelCapacity)
                            TryDispatchRefuelTrip(world, h);
                    }
                }
                return;
            }

            if (h.State == HaulerState.Refueling)
            {
                AdvanceRefuelTrip(world, h);
                return;
            }

            AdvanceContract(world, h);
        }
        // Fix 3: rotate the dispatch budget across ticks. The start
        // Id advances by the batch size each tick, so every hauler
        // gets first crack at candidates in turn instead of the lowest
        // Ids monopolizing the 16/tick cap. Deterministic: a pure
        // function of Tick and hauler count. Hauler Ids are assigned
        // sequentially and never removed (AddHauler / pool
        // materialization), so Ids are contiguous 0..N-1 and two
        // Id-threshold passes give rotated Id order in O(N) with no
        // allocation, independent of list order.
        int haulerCount = world.Haulers.Count;
        int startId = haulerCount == 0 ? 0 : (int)((long)world.Tick * 24 % haulerCount);
        foreach (var h in world.Haulers) if (h.Id >= startId) StepOneHauler(h);
        foreach (var h in world.Haulers) if (h.Id < startId) StepOneHauler(h);
        StepHaulerPools(world, candidates, anyLeg2Disrupted, firmCash, ref dispatchesThisTick);
    }

    // Fleet aggregates: one aggregate wage transfer and at most one
    // dispatch attempt per pool per tick, sharing the 16/tick dispatch
    // cap with individual haulers. A pooled ship materializes into an
    // individual Hauler only when it takes a contract; pooled ships
    // never refuel-trip (they are idle reserves at their home system).
    static void StepHaulerPools(EconomyWorld world, List<CandidateContract> candidates, bool anyLeg2Disrupted, Dictionary<int, long> firmCash, ref int dispatchesThisTick)
    {
        foreach (var pool in world.HaulerPools.OrderBy(p => p.Id).ToArray())
        {
            if (pool.Count <= 0) continue;
            long opCost = Math.Min((long)pool.Count * (pool.WagePerTick + pool.MaintenancePerTick), AvailableCash(world, pool.OwnerFirmId));
            if (opCost > 0)
                TryTransfer(world, pool.OwnerFirmId, EconomyWorld.LaborPoolAccountId, opCost, $"{pool.Name} pool wages & upkeep", isWage: true);
            if (dispatchesThisTick >= 16) continue;
            int perShipFuel = pool.AggregateFuel / pool.Count;
            if (perShipFuel < Math.Max(6, pool.FuelCapacity / 3)) { pool.IdleTicks++; continue; }
            dispatchesThisTick++;
            int nextId = world.Haulers.Count == 0 ? 0 : world.Haulers.Max(h => h.Id) + 1;
            var candidate = new Hauler
            {
                Id = nextId,
                Name = $"{pool.Name}-{nextId}",
                OwnerFirmId = pool.OwnerFirmId,
                CurrentSystemId = pool.HomeSystemId,
                CargoCapacity = pool.CargoCapacity,
                Fuel = perShipFuel,
                FuelCapacity = pool.FuelCapacity,
                Speed = pool.Speed,
                WagePerTick = pool.WagePerTick,
                MaintenancePerTick = pool.MaintenancePerTick
            };
            TryAssignCandidate(world, candidate, candidates, anyLeg2Disrupted, firmCash, out _);
            if (candidate.ActiveContract != null)
            {
                pool.Count--;
                pool.AggregateFuel -= perShipFuel;
                world.Haulers.Add(candidate);
            }
            else pool.IdleTicks++;
        }
        world.HaulerPools.RemoveAll(p => p.Count <= 0);
    }

    static bool TryRefuelLocally(EconomyWorld world, Hauler h)
    {
        int needed = h.FuelCapacity - h.Fuel;
        if (needed <= 0) return false;
        // Shipyards hold construction Fuel, not depot stock: refuelling
        // from them drained the build recipe dry.
        var depot = world.Stations.FirstOrDefault(st => st.SystemId == h.CurrentSystemId && st.Role != "shipyard" && st.AvailableToSell(Commodity.Fuel) > 0);
        if (depot == null) return false;

        int price = Pricing.SellPrice(Commodity.Fuel, depot.GetStock(Commodity.Fuel), depot.GetCapacity(Commodity.Fuel));
        long availCash = AvailableCash(world, h.OwnerFirmId);
        int affordable = depot.OwnerFirmId == h.OwnerFirmId ? needed : (int)Math.Min(needed, availCash / Math.Max(1, price));
        int qty = Math.Min(needed, Math.Min(depot.AvailableToSell(Commodity.Fuel), affordable));
        if (qty <= 0) return false;

        if (depot.OwnerFirmId != h.OwnerFirmId)
            TryTransfer(world, h.OwnerFirmId, depot.OwnerFirmId, (long)qty * price, $"{h.Name} refuel at {depot.Name}");
        depot.Stock[Commodity.Fuel] = depot.GetStock(Commodity.Fuel) - qty;
        h.Fuel += qty;
        if (h.State == HaulerState.Stranded)
        {
            h.State = HaulerState.Idle;
            h.RecordDecision(world.Tick, $"Refueled {qty} Fuel at {depot.Name}; resuming operations.");
        }
        return true;
    }

    static bool TryDispatchRefuelTrip(EconomyWorld world, Hauler h)
    {
        // Nearest-first by straight-line distance (a lower bound on any
        // route), stopping at the first reachable depot. Scanning every
        // station with Dijkstra per hauler was O(haulers x stations)
        // path computations per tick.
        var depots = new List<(Station St, double Straight)>();
        foreach (var st in world.Stations)
        {
            if (st.Role == "shipyard" || st.AvailableToSell(Commodity.Fuel) <= 0) continue;
            depots.Add((st, Pathfinding.Distance(world.Map, h.CurrentSystemId, st.SystemId)));
        }
        depots.Sort((x, y) => x.Straight.CompareTo(y.Straight));
        PathResult? bestPath = null;
        Station? bestDepot = null;
        foreach (var (st, _) in depots)
        {
            var path = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, st.SystemId);
            if (path == null) continue;
            if (EstimateFuel(world, path.TotalDistance) > h.Fuel) continue;
            bestPath = path;
            bestDepot = st;
            break;
        }
        if (bestDepot == null || bestPath == null)
        {
            if (h.Fuel <= 3)
            {
                h.State = HaulerState.Stranded;
                h.BlockedTicks++;
                h.RecordDecision(world.Tick, $"Stranded at system {h.CurrentSystemId}: out of fuel and no reachable fuel depot.");
                return true;
            }
            return false;
        }
        if (bestDepot.SystemId == h.CurrentSystemId)
            return TryRefuelLocally(world, h);

        h.ActiveContract = new TradeContract
        {
            SourceStationId = bestDepot.Id,
            DestStationId = bestDepot.Id,
            Commodity = Commodity.Fuel,
            Quantity = 0,
            Route = bestPath.Systems,
            RouteStep = 0,
            LegProgress = 0,
            CreatedTick = world.Tick
        };
        h.State = HaulerState.Refueling;
        h.RecordDecision(world.Tick, $"Low fuel ({h.Fuel}/{h.FuelCapacity}); heading to {bestDepot.Name} to refuel.");
        return true;
    }

    static void AdvanceRefuelTrip(EconomyWorld world, Hauler h)
    {
        var c = h.ActiveContract;
        if (c == null) { h.State = HaulerState.Idle; return; }
        var move = AdvanceAlongRoute(world, h, c);
        if (move == MoveStatus.Blocked)
        {
            var reroute = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, world.GetStation(c.SourceStationId).SystemId);
            if (reroute != null && EstimateFuel(world, reroute.TotalDistance) <= h.Fuel)
            {
                c.Route = reroute.Systems;
                c.RouteStep = 0;
                c.LegProgress = 0;
                h.RecordDecision(world.Tick, "Rerouted around disrupted lane while heading to refuel.");
                return;
            }
            h.ActiveContract = null;
            h.State = HaulerState.Idle;
            h.BlockedTicks++;
            h.RecordDecision(world.Tick, "Aborted refuel trip: route disrupted.");
            return;
        }
        if (move == MoveStatus.Arrived && h.ActiveContract != null)
        {
            h.ActiveContract = null;
            h.State = HaulerState.Idle;
            TryRefuelLocally(world, h);
        }
    }

    // O(pairs) market-matching pass, once per tick. No hauler state is
    // consulted here: leg2 routes come from the per-tick PathCache and
    // margins are optimistic upper bounds (no capacity/fuel/cash limits),
    // so assignment can only reject or reduce a candidate, never invent
    // a better one. Order is fully deterministic: optimistic margin
    // descending, then source/dest station Id, then commodity.
    static (List<CandidateContract> Candidates, bool AnyLeg2Disrupted) BuildCandidates(EconomyWorld world, MarketQuote[] sells, Dictionary<Commodity, MarketQuote[]> buysByCommodity)
    {
        int evaluations = 0;
        bool anyLeg2Disrupted = false;
        var candidates = new List<CandidateContract>();
        int fuelBaseCost = CommodityCatalog.BasePrice(Commodity.Fuel);
        // First pass (arithmetic only): straight-line distance is a lower
        // bound on any route, so rank pairs by that optimistic bound and
        // only run Dijkstra for the most promising ones. This preserves
        // the original per-hauler distance prune, once per tick.
        var ranked = new List<(MarketQuote Sell, MarketQuote Buy, int QtyUpper, int OptimisticStraight)>();
        foreach (var sq in sells)
        {
            var src = world.GetStation(sq.StationId);
            int srcAvail = src.AvailableToSell(sq.Commodity);
            if (srcAvail <= 0) continue;
            if (!buysByCommodity.TryGetValue(sq.Commodity, out var buys) || buys.Length == 0 || buys[0].UnitPrice <= sq.UnitPrice) continue;
            int considered = 0;
            foreach (var bq in buys)
            {
                if (++considered > 4) break;
                if (bq.StationId == sq.StationId) continue;
                var dst = world.GetStation(bq.StationId);
                int dstSpace = dst.AvailableSpace(bq.Commodity);
                if (dstSpace <= 0) continue;
                int qtyUpper = Math.Min(srcAvail, dstSpace);
                int optimisticStraight = qtyUpper * (bq.UnitPrice - sq.UnitPrice)
                    - EstimateFuel(world, Pathfinding.Distance(world.Map, src.SystemId, dst.SystemId)) * fuelBaseCost;
                if (optimisticStraight > 0) ranked.Add((sq, bq, qtyUpper, optimisticStraight));
            }
        }
        ranked.Sort((x, y) =>
        {
            int c = y.OptimisticStraight.CompareTo(x.OptimisticStraight);
            if (c != 0) return c;
            c = x.Sell.StationId.CompareTo(y.Sell.StationId);
            if (c != 0) return c;
            c = x.Buy.StationId.CompareTo(y.Buy.StationId);
            if (c != 0) return c;
            return x.Sell.Commodity.CompareTo(y.Sell.Commodity);
        });
        const int MaxCandidates = 128;
        foreach (var (sq, bq, qtyUpper, _) in ranked)
        {
            if (candidates.Count >= MaxCandidates) break;
            evaluations++;
            var leg2 = Pathfinding.ShortestSafePath(world, world.GetStation(sq.StationId).SystemId, world.GetStation(bq.StationId).SystemId);
            if (leg2 == null) { anyLeg2Disrupted = true; continue; }
            int optimistic = qtyUpper * (bq.UnitPrice - sq.UnitPrice) - EstimateFuel(world, leg2.TotalDistance) * fuelBaseCost;
            int factionSrc = FactionOfStation(world, sq.StationId);
            int factionDst = FactionOfStation(world, bq.StationId);
            if (IsCrossFaction(factionSrc, factionDst))
            {
                var rel = world.GetRelation(factionSrc, factionDst);
                if (rel.Embargo) { world.EmbargoBlockedContracts++; continue; }
                if (rel.TariffBps > 0)
                    optimistic -= qtyUpper * (int)((long)bq.UnitPrice * rel.TariffBps / 10000);
            }
            if (optimistic <= 0) continue;
            candidates.Add(new CandidateContract(sq.StationId, bq.StationId, sq.Commodity, sq.UnitPrice, bq.UnitPrice, leg2, optimistic));
        }
        candidates.Sort((x, y) =>
        {
            int c = y.OptimisticMargin.CompareTo(x.OptimisticMargin);
            if (c != 0) return c;
            c = x.SourceStationId.CompareTo(y.SourceStationId);
            if (c != 0) return c;
            c = x.DestStationId.CompareTo(y.DestStationId);
            if (c != 0) return c;
            return x.Commodity.CompareTo(y.Commodity);
        });
        LastTickCandidatePairEvaluations = evaluations;
        LastTickCandidateCount = candidates.Count;
        return (candidates, anyLeg2Disrupted);
    }

    // Assign one idle hauler to the best candidate it can actually serve.
    // Only the hauler-specific leg1 route is computed here (PathCache).
    // Fuel, cash, capacity and current reservations are re-checked per
    // candidate, and reservations are locked atomically on acceptance,
    // so a candidate can never be double-assigned or over-reserved.
    static bool TryAssignCandidate(EconomyWorld world, Hauler h, List<CandidateContract> candidates, bool anyLeg2Disrupted, Dictionary<int, long> firmCash, out bool fuelBlocked)
    {
        fuelBlocked = false;
        int fuelBaseCost = CommodityCatalog.BasePrice(Commodity.Fuel);
        long haulerAvailCash = firmCash[h.OwnerFirmId];
        TradeContract? best = null;
        string? blockedReason = null;
        foreach (var cand in candidates)
        {
            // Optimistic margin is an upper bound on any exact margin for
            // this candidate; skip once it cannot beat the current best.
            if (best != null && cand.OptimisticMargin <= best.ExpectedMargin) continue;
            // Slice 23 standing orders: commodity allow-list.
            if (h.AllowedCommodities.Count > 0 && !h.AllowedCommodities.Contains(cand.Commodity)) continue;
            var src = world.GetStation(cand.SourceStationId);
            var dst = world.GetStation(cand.DestStationId);
            // Slice 23 standing orders: jump radius from home system.
            // Both endpoints must be reachable within MaxJumpRange hops.
            if (h.HomeSystemId.HasValue && h.MaxJumpRange > 0)
            {
                var toSrc = Pathfinding.ShortestSafePath(world, h.HomeSystemId.Value, src.SystemId);
                var toDst = Pathfinding.ShortestSafePath(world, h.HomeSystemId.Value, dst.SystemId);
                if (toSrc == null || toDst == null || toSrc.Systems.Length - 1 > h.MaxJumpRange || toDst.Systems.Length - 1 > h.MaxJumpRange) continue;
            }
            int srcAvail = src.AvailableToSell(cand.Commodity);
            if (srcAvail <= 0) continue;
            int dstSpace = dst.AvailableSpace(cand.Commodity);
            if (dstSpace <= 0) continue;
            var leg1 = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, src.SystemId);
            if (leg1 == null)
            {
                blockedReason ??= $"No safe route to pickup at {src.Name} (lane disrupted).";
                continue;
            }
            double totalDist = leg1.TotalDistance + cand.Leg2.TotalDistance;
            int fuelNeeded = EstimateFuel(world, totalDist);
            if (fuelNeeded > h.Fuel)
            {
                fuelBlocked = true;
                blockedReason ??= $"Insufficient fuel ({h.Fuel}) for {cand.Commodity} run {src.Name} -> {dst.Name} (needs {fuelNeeded}).";
                continue;
            }
            long dstAvailCash = firmCash[dst.OwnerFirmId];
            int dstAfford = dst.OwnerFirmId == h.OwnerFirmId ? dstSpace : (int)Math.Min(dstSpace, dstAvailCash / Math.Max(1, cand.SellUnitPrice));
            int haulerAfford = src.OwnerFirmId == h.OwnerFirmId ? srcAvail : (int)Math.Min(srcAvail, haulerAvailCash / Math.Max(1, cand.BuyUnitPrice));
            int qty = Math.Min(h.CargoCapacity, Math.Min(Math.Min(srcAvail, dstSpace), Math.Min(dstAfford, haulerAfford)));
            if (qty <= 0) continue;
            int estTicks = Math.Max(1, (int)Math.Ceiling(totalDist / h.Speed)) + 1;
            int tripCost = fuelNeeded * fuelBaseCost + estTicks * (h.WagePerTick + h.MaintenancePerTick);
            int netMargin = qty * (cand.SellUnitPrice - cand.BuyUnitPrice) - tripCost;
            int factionSrc = FactionOfStation(world, cand.SourceStationId);
            int factionDst = FactionOfStation(world, cand.DestStationId);
            if (IsCrossFaction(factionSrc, factionDst))
            {
                var rel = world.GetRelation(factionSrc, factionDst);
                if (rel.Embargo) continue;
                if (rel.TariffBps > 0)
                    netMargin -= qty * (int)((long)cand.SellUnitPrice * rel.TariffBps / 10000);
            }
            if (netMargin <= 0) continue;
            if (best == null || netMargin > best.ExpectedMargin ||
                (netMargin == best.ExpectedMargin && (cand.SourceStationId < best.SourceStationId ||
                (cand.SourceStationId == best.SourceStationId && cand.DestStationId < best.DestStationId))))
            {
                best = new TradeContract
                {
                    SourceStationId = src.Id,
                    DestStationId = dst.Id,
                    Commodity = cand.Commodity,
                    Quantity = qty,
                    BuyUnitPrice = cand.BuyUnitPrice,
                    SellUnitPrice = cand.SellUnitPrice,
                    DestReservedCash = dst.OwnerFirmId == h.OwnerFirmId ? 0 : (long)qty * cand.SellUnitPrice,
                    Route = leg1.Systems,
                    RouteStep = 0,
                    LegProgress = 0,
                    PickedUp = false,
                    CreatedTick = world.Tick,
                    ExpectedMargin = netMargin
                };
            }
        }
        if (best == null)
        {
            h.IdleTicks++;
            blockedReason ??= anyLeg2Disrupted ? "No safe route for candidate contract (lane disrupted)." : null;
            if (blockedReason != null)
            {
                h.BlockedTicks++;
                if (h.StatusReason != blockedReason) h.RecordDecision(world.Tick, blockedReason);
            }
            else
            {
                const string idleMsg = "Idle: No profitable trade route after fuel, wages and upkeep.";
                if (h.StatusReason != idleMsg) h.RecordDecision(world.Tick, idleMsg);
            }
            return false;
        }
        // Lock reservations atomically to prevent duplicate promises.
        var pickStation = world.GetStation(best.SourceStationId);
        var dropStation = world.GetStation(best.DestStationId);
        pickStation.ReservedOut[best.Commodity] = pickStation.GetReservedOut(best.Commodity) + best.Quantity;
        dropStation.ReservedIn[best.Commodity] = dropStation.GetReservedIn(best.Commodity) + best.Quantity;
        dropStation.ReservedCash += best.DestReservedCash;
        firmCash[dropStation.OwnerFirmId] -= best.DestReservedCash;
        AddPendingPickup(world, h.OwnerFirmId, (long)best.Quantity * best.BuyUnitPrice);
        h.ActiveContract = best;
        h.State = HaulerState.HeadingToPickup;
        string summary = $"{best.Quantity} {best.Commodity}: {pickStation.Name} -> {dropStation.Name} (margin +{best.ExpectedMargin} cr)";
        h.LastOrderSummary = summary;
        h.RecordDecision(world.Tick, $"Accepted contract {summary}");
        if (h.CurrentSystemId == pickStation.SystemId)
            CompletePickup(world, h);
        return true;
    }

    static void AdvanceContract(EconomyWorld world, Hauler h)
    {
        var c = h.ActiveContract;
        if (c == null) { h.State = HaulerState.Idle; return; }

        if (h.State == HaulerState.HeadingToPickup)
        {
            var src = world.GetStation(c.SourceStationId);
            var move = AdvanceAlongRoute(world, h, c);
            if (move == MoveStatus.Blocked)
            {
                var reroute = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, src.SystemId);
                if (reroute != null && EstimateFuel(world, reroute.TotalDistance) <= h.Fuel)
                {
                    c.Route = reroute.Systems;
                    c.RouteStep = 0;
                    c.LegProgress = 0;
                    h.RecordDecision(world.Tick, $"Rerouted around disrupted lane to pickup at {src.Name}.");
                    return;
                }
                CancelUnpickedContract(world, h, $"Cancelled pickup at {src.Name}: route disrupted.");
                return;
            }
            if (move == MoveStatus.Arrived && h.ActiveContract != null)
                CompletePickup(world, h);
            return;
        }

        if (h.State == HaulerState.HeadingToDropoff)
        {
            var dst = world.GetStation(c.DestStationId);
            if (c.Route.Length == 0 || c.Route[^1] != dst.SystemId)
            {
                var retryPath = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, dst.SystemId);
                if (retryPath == null)
                {
                    h.BlockedTicks++;
                    string msg = $"Blocked: No safe route to {dst.Name} (carrying {h.CargoQty} {h.CargoKind}). Waiting for route restoration.";
                    if (h.StatusReason != msg) h.RecordDecision(world.Tick, msg);
                    return;
                }
                c.Route = retryPath.Systems;
                c.RouteStep = 0;
                c.LegProgress = 0;
                h.RecordDecision(world.Tick, $"Route to {dst.Name} restored; resuming delivery.");
            }

            var move = AdvanceAlongRoute(world, h, c);
            if (move == MoveStatus.Blocked)
            {
                var reroute = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, dst.SystemId);
                if (reroute != null && EstimateFuel(world, reroute.TotalDistance) <= h.Fuel)
                {
                    c.Route = reroute.Systems;
                    c.RouteStep = 0;
                    c.LegProgress = 0;
                    h.RecordDecision(world.Tick, $"Rerouted around disrupted lane to deliver to {dst.Name}.");
                    return;
                }
                c.Route = [];
                h.BlockedTicks++;
                h.RecordDecision(world.Tick, $"Blocked: Route to {dst.Name} disrupted mid-voyage. Holding with {h.CargoQty} {h.CargoKind}.");
                return;
            }
            if (move == MoveStatus.Arrived && h.ActiveContract != null)
                CompleteDropoff(world, h);
        }
    }

    static void CompletePickup(EconomyWorld world, Hauler h)
    {
        var c = h.ActiveContract!;
        RemovePendingPickup(world, h.OwnerFirmId, (long)c.Quantity * c.BuyUnitPrice);
        var src = world.GetStation(c.SourceStationId);
        var dst = world.GetStation(c.DestStationId);

        // Release pickup reservation
        src.ReservedOut[c.Commodity] = Math.Max(0, src.GetReservedOut(c.Commodity) - c.Quantity);

        int stockAvail = src.GetStock(c.Commodity);
        long haulerCash = AvailableCash(world, h.OwnerFirmId, h.Id);
        int afford = src.OwnerFirmId == h.OwnerFirmId ? stockAvail : (int)Math.Min(stockAvail, haulerCash / Math.Max(1, c.BuyUnitPrice));
        int actual = Math.Min(c.Quantity, Math.Min(stockAvail, afford));

        if (actual <= 0)
        {
            dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - c.Quantity);
            dst.ReservedCash = Math.Max(0, dst.ReservedCash - c.DestReservedCash);
            h.ActiveContract = null;
            h.State = HaulerState.Idle;
            world.CancelledContracts++;
            h.RecordDecision(world.Tick, $"Cancelled at {src.Name}: insufficient stock or funds at loading.");
            return;
        }

        if (actual < c.Quantity)
        {
            int diff = c.Quantity - actual;
            dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - diff);
            long newEscrow = dst.OwnerFirmId == h.OwnerFirmId ? 0 : (long)actual * c.SellUnitPrice;
            dst.ReservedCash = Math.Max(0, dst.ReservedCash - (c.DestReservedCash - newEscrow));
            c.DestReservedCash = newEscrow;
            c.Quantity = actual;
        }

        if (src.OwnerFirmId != h.OwnerFirmId)
            TryTransfer(world, h.OwnerFirmId, src.OwnerFirmId, (long)actual * c.BuyUnitPrice, $"{h.Name} loaded {actual} {c.Commodity} at {src.Name}");

        src.Stock[c.Commodity] = src.GetStock(c.Commodity) - actual;
        h.CargoKind = c.Commodity;
        h.CargoQty = actual;
        c.PickedUp = true;
        h.State = HaulerState.HeadingToDropoff;

        var leg2 = Pathfinding.ShortestSafePath(world, h.CurrentSystemId, dst.SystemId);
        if (leg2 == null || EstimateFuel(world, leg2.TotalDistance) > h.Fuel)
        {
            c.Route = [];
            h.BlockedTicks++;
            h.RecordDecision(world.Tick, $"Loaded {actual} {c.Commodity}, but route to {dst.Name} is disrupted or unaffordable on fuel. Holding.");
            return;
        }
        c.Route = leg2.Systems;
        c.RouteStep = 0;
        c.LegProgress = 0;
        h.RecordDecision(world.Tick, $"Loaded {actual} {c.Commodity} at {src.Name}; en route to {dst.Name}.");

        if (h.CurrentSystemId == dst.SystemId)
            CompleteDropoff(world, h);
    }

    static void CompleteDropoff(EconomyWorld world, Hauler h)
    {
        var c = h.ActiveContract!;
        var dst = world.GetStation(c.DestStationId);

        // Pay escrow first, before releasing reservations or clearing cargo, so a
        // failed transfer holds the delivery instead of corrupting state mid-Step.
        if (dst.OwnerFirmId != h.OwnerFirmId)
        {
            bool paid = TryTransfer(world, dst.OwnerFirmId, h.OwnerFirmId, c.DestReservedCash, $"{h.Name} delivered {c.Quantity} {c.Commodity} to {dst.Name}");
            if (!paid)
            {
                h.BlockedTicks++;
                h.RecordDecision(world.Tick, $"Delivery to {dst.Name} held: escrow payment failed; cargo and reservations retained.");
                return;
            }
        }

        dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - c.Quantity);
        dst.ReservedCash = Math.Max(0, dst.ReservedCash - c.DestReservedCash);

        dst.Stock[c.Commodity] = dst.GetStock(c.Commodity) + h.CargoQty;
        int delivered = h.CargoQty;
        // Faction accounting: in-flight contracts finish cleanly even if
        // an embargo was imposed after pickup; only new dispatch is blocked.
        int factionSrc = FactionOfStation(world, c.SourceStationId);
        int factionDst = FactionOfStation(world, c.DestStationId);
        if (IsCrossFaction(factionSrc, factionDst))
        {
            world.CrossFactionDeliveries++;
            var rel = world.FactionRelations.FirstOrDefault(r => r.FactionAId == Math.Min(factionSrc, factionDst) && r.FactionBId == Math.Max(factionSrc, factionDst))
                ?? new FactionRelation { FactionAId = Math.Min(factionSrc, factionDst), FactionBId = Math.Max(factionSrc, factionDst) };
            if (!world.FactionRelations.Contains(rel)) world.FactionRelations.Add(rel);
            rel.DeliveriesCompleted++;
            if (rel.DeliveriesCompleted % 10 == 0)
                rel.Standing = Math.Clamp(rel.Standing + 1, -100, 100);
            if (rel.TariffBps > 0)
            {
                int tariffPerUnit = (int)((long)c.SellUnitPrice * rel.TariffBps / 10000);
                long tariffTotal = Math.Min(world.GetFirm(h.OwnerFirmId).Credits, (long)tariffPerUnit * delivered);
                if (tariffTotal > 0 && TryTransfer(world, h.OwnerFirmId, EconomyWorld.LaborPoolAccountId, tariffTotal, "faction_tariff"))
                    world.TariffCreditsCollected += tariffTotal;
            }
        }
        else world.SameFactionDeliveries++;
        // Procurement accounting on the standard delivery path: the
        // escrow payment above already moved the money via
        // TryTransfer; this only records fulfilment against an active
        // order for this station/commodity.
        var order = world.ProcurementOrders.FirstOrDefault(o => o.StationId == dst.Id && o.Commodity == c.Commodity && o.IsActive(world.Tick));
        if (order != null)
        {
            int credited = Math.Min(order.Remaining, delivered);
            order.QuantityDelivered += credited;
            world.ProcurementDeliveries++;
            world.ProcurementUnitsDelivered += credited;
            world.ProcurementCreditsSpent += (long)credited * c.SellUnitPrice;
            if (order.QuantityDelivered >= order.QuantityRequested)
            {
                order.Completed = true;
                world.Events.Add(new SimEvent(world.Tick, "procurement_fulfilled", $"Procurement order {order.Id} fulfilled: {order.QuantityDelivered} {order.Commodity} delivered to {dst.Name}."));
            }
        }
        h.CargoQty = 0;
        h.CargoKind = null;
        h.ActiveContract = null;
        h.State = HaulerState.Idle;
        h.NetProfitEarned += (long)(c.SellUnitPrice - c.BuyUnitPrice) * delivered;
        h.DeliveriesCompleted++;
        h.UnitsDelivered += delivered;
        world.TotalDeliveries++;
        h.RecordDecision(world.Tick, $"Delivered {delivered} {c.Commodity} to {dst.Name} for {c.DestReservedCash} cr.");
    }

    static void CancelUnpickedContract(EconomyWorld world, Hauler h, string reason)
    {
        var c = h.ActiveContract!;
        RemovePendingPickup(world, h.OwnerFirmId, (long)c.Quantity * c.BuyUnitPrice);
        var src = world.GetStation(c.SourceStationId);
        var dst = world.GetStation(c.DestStationId);
        src.ReservedOut[c.Commodity] = Math.Max(0, src.GetReservedOut(c.Commodity) - c.Quantity);
        dst.ReservedIn[c.Commodity] = Math.Max(0, dst.GetReservedIn(c.Commodity) - c.Quantity);
        dst.ReservedCash = Math.Max(0, dst.ReservedCash - c.DestReservedCash);
        h.ActiveContract = null;
        h.State = HaulerState.Idle;
        h.BlockedTicks++;
        world.CancelledContracts++;
        h.RecordDecision(world.Tick, reason);
    }

    public enum MoveStatus { Moving, Arrived, Blocked }

    static MoveStatus AdvanceAlongRoute(EconomyWorld world, Hauler h, TradeContract c)
    {
        int logBefore = world.LaneTransitLog.Count;
        var (status, fuel, sys) = ShipTravel.AdvanceAlongRoute(world, h.CurrentSystemId, h.Speed, h.Fuel, c);
        h.Fuel = fuel; h.CurrentSystemId = sys;
        for (int i = logBefore; i < world.LaneTransitLog.Count; i++)
        {
            var entry = world.LaneTransitLog[i];
            if (entry.Tick == world.Tick) RollPiracy(world, h, entry.From, entry.To);
        }
        return status;
    }

    static bool IsCrossFaction(int factionSrc, int factionDst) =>
        factionSrc > 0 && factionDst > 0 && factionSrc != factionDst;

    static int FactionOfStation(EconomyWorld world, int stationId) =>
        world.GetFirm(world.GetStation(stationId).OwnerFirmId).FactionId;

    static int EstimateFuel(EconomyWorld world, double distance) =>
        Math.Max(0, (int)Math.Ceiling(distance * world.FuelUnitsPerDistance));
}

namespace Voidwright.Economy;

public static class EconomyChecks
{
    public static void Reconcile(EconomyWorld world)
    {
        // 1. Strict closed-loop monetary conservation
        if (world.LaborPoolCredits < 0)
            throw new InvalidDataException($"Negative LaborPool balance: {world.LaborPoolCredits}.");

        long totalCredits = world.LaborPoolCredits;
        foreach (var f in world.Firms)
        {
            if (f.Credits < 0)
                throw new InvalidDataException($"Negative firm balance for {f.Name}: {f.Credits}.");
            // Exact scan: the per-tick ReservedCashByFirm cache is
            // tick-start state and must not weaken this check.
            long reservedForFirm = 0;
            foreach (var st in world.Stations)
                if (st.OwnerFirmId == f.Id) reservedForFirm += st.ReservedCash;
            if (reservedForFirm < 0 || reservedForFirm > f.Credits)
                throw new InvalidDataException($"Firm {f.Name} reserved cash {reservedForFirm} exceeds balance {f.Credits}.");
            totalCredits += f.Credits;
        }
        if (totalCredits != world.InitialTotalCredits)
            throw new InvalidDataException($"Monetary conservation violated at tick {world.Tick}: expected {world.InitialTotalCredits}, got {totalCredits}.");

        // 2. Reservation exactness against active contracts
        var expectedOut = new Dictionary<(int StationId, Commodity), int>();
        var expectedIn = new Dictionary<(int StationId, Commodity), int>();
        var expectedCash = new Dictionary<int, long>();
        foreach (var h in world.Haulers)
        {
            if (h.CargoQty < 0 || h.CargoQty > h.CargoCapacity)
                throw new InvalidDataException($"Invalid cargo quantity on {h.Name}: {h.CargoQty}.");
            if (h.Fuel < 0 || h.Fuel > h.FuelCapacity)
                throw new InvalidDataException($"Invalid fuel on {h.Name}: {h.Fuel}.");
            var c = h.ActiveContract;
            if (c == null || c.Quantity <= 0) continue;
            if (!c.PickedUp)
            {
                var kOut = (c.SourceStationId, c.Commodity);
                expectedOut[kOut] = expectedOut.GetValueOrDefault(kOut) + c.Quantity;
            }
            var kIn = (c.DestStationId, c.Commodity);
            expectedIn[kIn] = expectedIn.GetValueOrDefault(kIn) + c.Quantity;
            expectedCash[c.DestStationId] = expectedCash.GetValueOrDefault(c.DestStationId) + c.DestReservedCash;
        }

        foreach (var st in world.Stations)
        {
            if (st.ReservedCash != expectedCash.GetValueOrDefault(st.Id))
                throw new InvalidDataException($"Station {st.Name} ReservedCash mismatch: {st.ReservedCash} vs {expectedCash.GetValueOrDefault(st.Id)}.");

            foreach (var com in CommodityCatalog.All)
            {
                int stock = st.GetStock(com);
                int cap = st.GetCapacity(com);
                int resOut = st.GetReservedOut(com);
                int resIn = st.GetReservedIn(com);
                if (stock < 0 || stock > cap)
                    throw new InvalidDataException($"Station {st.Name} invalid stock for {com}: {stock}/{cap}.");
                if (resOut < 0 || resOut > stock)
                    throw new InvalidDataException($"Station {st.Name} invalid ReservedOut for {com}: {resOut} > {stock}.");
                if (resIn < 0 || stock + resIn > cap)
                    throw new InvalidDataException($"Station {st.Name} invalid ReservedIn for {com}: {stock}+{resIn} > {cap}.");
                if (resOut != expectedOut.GetValueOrDefault((st.Id, com)))
                    throw new InvalidDataException($"Station {st.Name} ReservedOut mismatch for {com}.");
                if (resIn != expectedIn.GetValueOrDefault((st.Id, com)))
                    throw new InvalidDataException($"Station {st.Name} ReservedIn mismatch for {com}.");
            }
        }

        // 3. Strict physical mass-balance conservation per commodity
        foreach (var com in CommodityCatalog.All)
        {
            long onHand = 0;
            foreach (var st in world.Stations) onHand += st.GetStock(com);
            foreach (var h in world.Haulers)
            {
                if (h.CargoKind == com) onHand += h.CargoQty;
                if (com == Commodity.Fuel) onHand += h.Fuel;
            }
            foreach (var p in world.HaulerPools)
            {
                if (p.Count < 0 || p.AggregateFuel < 0 || p.AggregateFuel > p.Count * p.FuelCapacity)
                    throw new InvalidDataException($"Invalid hauler pool {p.Name}: Count={p.Count}, AggregateFuel={p.AggregateFuel}, FuelCapacity={p.FuelCapacity}.");
                if (com == Commodity.Fuel) onHand += p.AggregateFuel;
            }
            foreach (var m in world.Miners)
            {
                if (m.CargoKind == com) onHand += m.CargoQty;
                if (com == Commodity.Fuel) onHand += m.Fuel;
            }
            foreach (var p in world.Patrols)
            {
                if (p.Fuel < 0 || p.Fuel > p.FuelCapacity)
                    throw new InvalidDataException($"Invalid fuel on {p.Name}: {p.Fuel}/{p.FuelCapacity}.");
                if (com == Commodity.Fuel) onHand += p.Fuel;
            }
            if (world.Player != null)
            {
                int pQty = world.Player.GetCargo(com);
                if (pQty < 0)
                    throw new InvalidDataException($"Negative player cargo for {com}: {pQty}.");
                onHand += pQty;
                if (com == Commodity.Fuel)
                {
                    if (world.Player.Fuel < 0 || world.Player.Fuel > world.Player.FuelCapacity)
                        throw new InvalidDataException($"Invalid player fuel: {world.Player.Fuel}/{world.Player.FuelCapacity}.");
                    onHand += world.Player.Fuel;
                }
            }
            long expected = world.Inventory.Founding[com]
                + world.Inventory.Extracted[com]
                + world.Inventory.Produced[com]
                + world.Inventory.Salvaged[com]
                - world.Inventory.ConsumedByRecipe[com]
                - world.Inventory.ConsumedByDemand[com]
                - world.Inventory.DestroyedInTransit[com];
            if (onHand != expected)
                throw new InvalidDataException($"Physical inventory conservation violated for {com} at tick {world.Tick}: onHand={onHand}, expected={expected}.");
        }
    }
}

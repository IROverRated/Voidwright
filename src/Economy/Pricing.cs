namespace Voidwright.Economy;

public static class Pricing
{
    public static int SellPrice(Commodity commodity, int stock, int capacity)
    {
        int basePrice = CommodityCatalog.BasePrice(commodity);
        if (capacity <= 0) return basePrice;
        double fill = Math.Clamp((double)stock / capacity, 0.0, 1.0);
        // Full storage discounts to SellMinMultiplier; scarce storage rises to SellMaxMultiplier.
        double mult = CommodityCatalog.SellMaxMultiplier - (CommodityCatalog.SellMaxMultiplier - CommodityCatalog.SellMinMultiplier) * fill;
        return Math.Max(1, (int)Math.Round(basePrice * mult));
    }

    public static int BuyPrice(Commodity commodity, int stock, int target, bool starved)
    {
        int basePrice = CommodityCatalog.BasePrice(commodity);
        if (target <= 0) return basePrice;
        double fill = Math.Clamp((double)stock / target, 0.0, 1.0);
        // Abundant stock pays BuyMinMultiplier; empty spikes to BuyMaxMultiplier
        // (BuyStarvedMaxMultiplier when actively starved).
        double mult = CommodityCatalog.BuyMaxMultiplier - (CommodityCatalog.BuyMaxMultiplier - CommodityCatalog.BuyMinMultiplier) * fill;
        if (starved) mult = CommodityCatalog.BuyStarvedMaxMultiplier - (CommodityCatalog.BuyStarvedMaxMultiplier - CommodityCatalog.BuyMinMultiplier) * fill;
        return Math.Max(1, (int)Math.Round(basePrice * mult));
    }

    // Base-price premium used at issuance for budget sizing; the live
    // quote is boosted above the dearest normal buy quote (see below).
    public static int ProcurementBasePrice(Commodity commodity, double multiplier = 1.45) =>
        Math.Max(1, (int)Math.Round(CommodityCatalog.BasePrice(commodity) * multiplier));

    public static void RefreshQuotes(EconomyWorld world)
    {
        foreach (var st in world.Stations)
        {
            st.Quotes.Clear();
            // Insolvent owners publish no quotes: their stations are dark.
            if (world.GetFirm(st.OwnerFirmId).Bankrupt) continue;

            // Sell quotes for commodities this station extracts or produces.
            var sellable = new HashSet<Commodity>();
            foreach (var rule in st.Production)
                foreach (var o in rule.Outputs)
                    sellable.Add(o.Commodity);
            if (st.Role == "fuel_depot") sellable.Add(Commodity.Fuel);

            foreach (var c in sellable.OrderBy(x => x))
            {
                int avail = st.AvailableToSell(c);
                if (avail <= 0) continue;
                int price = SellPrice(c, st.GetStock(c), st.GetCapacity(c));
                st.Quotes.Add(new MarketQuote(st.Id, st.SystemId, c, IsSell: true, price, avail, world.Tick, world.QuoteMaxAgeTicks));
            }

            // Buy quotes for recipe inputs and final demands.
            var buyTargets = new Dictionary<Commodity, (int Target, bool Starved)>();
            foreach (var rule in st.Production)
            {
                bool isStarved = rule.Status.StartsWith("Missing", StringComparison.Ordinal);
                foreach (var inp in rule.Inputs)
                {
                    int target = Math.Max(inp.Quantity * 8, st.GetCapacity(inp.Commodity) / 2);
                    if (!buyTargets.TryGetValue(inp.Commodity, out var cur))
                        buyTargets[inp.Commodity] = (target, isStarved);
                    else
                        buyTargets[inp.Commodity] = (Math.Max(cur.Target, target), cur.Starved || isStarved);
                }
            }
            foreach (var dem in st.Demands)
            {
                bool isShort = dem.Status.StartsWith("Shortage", StringComparison.Ordinal);
                if (!buyTargets.TryGetValue(dem.Commodity, out var cur))
                    buyTargets[dem.Commodity] = (dem.TargetStock, isShort);
                else
                    buyTargets[dem.Commodity] = (Math.Max(cur.Target, dem.TargetStock), cur.Starved || isShort);
            }

            foreach (var (c, (target, starved)) in buyTargets.OrderBy(kv => kv.Key))
            {
                int space = st.AvailableSpace(c);
                if (space <= 0) continue;
                int desired = Math.Min(space, Math.Max(0, target - st.GetStock(c) - st.GetReservedIn(c)));
                // Still accept top-ups up to capacity when space exists and stock is below capacity.
                if (desired <= 0 && st.GetStock(c) + st.GetReservedIn(c) < st.GetCapacity(c))
                    desired = Math.Min(space, Math.Max(1, target / 4));
                if (desired <= 0) continue;

                int price = BuyPrice(c, st.GetStock(c), target, starved);
                st.Quotes.Add(new MarketQuote(st.Id, st.SystemId, c, IsSell: false, price, desired, world.Tick, world.QuoteMaxAgeTicks));
                RecordPrice(world, c, price);
            }
        }
        BoostProcurementQuotes(world);
        BuildQuoteIndex(world);
    }

    // Publish/boost a buy quote at the procurement premium for every
    // active order. Uses the ordinary MarketQuote path: dispatch,
    // reservations, escrow (ReservedCash) and TransferCredits are
    // unchanged. Price is at least 1.45x base and strictly above the
    // dearest normal buy quote for the commodity, so procurement
    // outbids normal demand. Gated on free space and owner cash.
    static void BoostProcurementQuotes(EconomyWorld world)
    {
        var globalMaxBuy = new Dictionary<Commodity, int>();
        foreach (var st in world.Stations)
            foreach (var q in st.Quotes)
                if (!q.IsSell)
                    globalMaxBuy[q.Commodity] = Math.Max(globalMaxBuy.GetValueOrDefault(q.Commodity), q.UnitPrice);
        foreach (var order in world.ProcurementOrders.OrderBy(o => o.Id))
        {
            if (!order.IsActive(world.Tick)) continue;
            var st = world.GetStation(order.StationId);
            if (world.GetFirm(st.OwnerFirmId).Bankrupt) continue;
            int space = st.AvailableSpace(order.Commodity);
            if (space <= 0) continue;
            int price = Math.Max(ProcurementBasePrice(order.Commodity, order.PriceMultiplier),
                globalMaxBuy.TryGetValue(order.Commodity, out var maxBuy) ? (int)Math.Round(maxBuy * 1.1) : 0);
            price = Math.Max(price, globalMaxBuy.GetValueOrDefault(order.Commodity) + 1);
            order.UnitPrice = price;
            long availCash = Simulator.AvailableCash(world, st.OwnerFirmId);
            int affordable = (int)Math.Min(space, availCash / Math.Max(1, price));
            int qty = Math.Min(order.Remaining, affordable);
            if (qty <= 0) continue;
            var existing = st.Quotes.FirstOrDefault(q => !q.IsSell && q.Commodity == order.Commodity);
            if (existing != null)
            {
                int idx = st.Quotes.IndexOf(existing);
                st.Quotes[idx] = existing with { UnitPrice = Math.Max(existing.UnitPrice, price), AvailableQty = Math.Max(existing.AvailableQty, qty) };
            }
            else
            {
                st.Quotes.Add(new MarketQuote(st.Id, st.SystemId, order.Commodity, IsSell: false, price, qty, world.Tick, world.QuoteMaxAgeTicks));
            }
            RecordPrice(world, order.Commodity, price);
        }
    }

    // One quote per (commodity, system): cheapest sell / dearest buy.
    // Stations in the same system share a route, so the rest are
    // dominated. Buys are price-sorted per commodity for the dispatch
    // upper-bound prune. Built once per RefreshQuotes, not per hauler.
    static void BuildQuoteIndex(EconomyWorld world)
    {
        var allQuotes = world.Stations.SelectMany(st => st.Quotes)
            .Where(q => world.Tick - q.IssuedTick <= q.MaxAgeTicks)
            .ToArray();
        world.QuoteIndex = new QuoteIndexData
        {
            Sells = allQuotes.Where(q => q.IsSell)
                .GroupBy(q => (q.Commodity, q.SystemId))
                .Select(g => g.OrderBy(q => q.UnitPrice).ThenBy(q => q.StationId).First())
                .OrderBy(q => q.UnitPrice).ThenBy(q => q.StationId).ToArray(),
            BuysByCommodity = allQuotes.Where(q => !q.IsSell)
                .GroupBy(q => (q.Commodity, q.SystemId))
                .Select(g => g.OrderByDescending(q => q.UnitPrice).ThenBy(q => q.StationId).First())
                .GroupBy(q => q.Commodity)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(q => q.UnitPrice).ThenBy(q => q.StationId).ToArray())
        };
    }

    static void RecordPrice(EconomyWorld world, Commodity c, int price)
    {
        if (!world.PriceStats.TryGetValue(c, out var st))
            world.PriceStats[c] = new PriceStat(price, price, price, 1);
        else
            world.PriceStats[c] = new PriceStat(Math.Min(st.Min, price), Math.Max(st.Max, price), st.Sum + price, st.Count + 1);
    }
}

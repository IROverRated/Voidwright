namespace Voidwright.Economy;

// Finite, slowly regenerating reserve for one (system, commodity) pair.
// Lives in EconomyWorld only: never in Galaxy generation, so placement
// streams and save format are untouched. Remaining is mutable sim state;
// Max and RegrowPerTick are fixed at derivation.
public sealed class ReserveState
{
    public int SystemId { get; init; }
    public Commodity Commodity { get; init; }
    public int Remaining { get; set; }
    public int Max { get; set; }
    public int RegrowPerTick { get; set; }

    public double Fraction => Max <= 0 ? 0.0 : Math.Clamp((double)Remaining / Max, 0.0, 1.0);
    public bool Depleted => Remaining <= 0;

    // Draw up to qty from the reserve. Returns the amount actually drawn
    // (0..qty, never negative, never more than Remaining).
    public int Draw(int qty)
    {
        if (qty <= 0 || Remaining <= 0) return 0;
        int drawn = Math.Min(qty, Remaining);
        Remaining -= drawn;
        return drawn;
    }

    public void Regrow()
    {
        if (Remaining < Max)
            Remaining = Math.Min(Max, Remaining + Math.Max(0, RegrowPerTick));
    }
}

public static class Reserves
{
    // Deterministic derivation from existing galaxy data only.
    // Belt bodies: Metals -> Ore, RareMinerals -> RareOre, Organics -> Supplies.
    // Gas bodies: Hydrogen -> Fuel. Falls back to SystemResources, then to
    // StarSystem.Ore / a fixed default when a system has no bodies.
    public static void Derive(EconomyWorld world)
    {
        world.Reserves.Clear();
        world.ReserveIndex.Clear();
        foreach (var sys in world.Map.Systems)
        {
            var sums = new Dictionary<Commodity, int>();
            bool hasBodies = sys.Bodies is { Length: > 0 };
            if (hasBodies)
            {
                foreach (var body in sys.Bodies!)
                {
                    if (body.Kind == "belt")
                    {
                        sums[Commodity.Ore] = sums.GetValueOrDefault(Commodity.Ore) + body.Deposits.Metals;
                        sums[Commodity.RareOre] = sums.GetValueOrDefault(Commodity.RareOre) + body.Deposits.RareMinerals;
                        sums[Commodity.Supplies] = sums.GetValueOrDefault(Commodity.Supplies) + body.Deposits.Organics;
                    }
                    else if (body.Kind == "gas")
                    {
                        sums[Commodity.Fuel] = sums.GetValueOrDefault(Commodity.Fuel) + body.Deposits.Hydrogen;
                    }
                }
            }
            foreach (var c in CommodityCatalog.All)
            {
                int max;
                if (sums.TryGetValue(c, out int depositSum) && depositSum > 0)
                    max = 40 + 4 * depositSum;
                else if (sys.Resources != null)
                    max = ResourceMax(sys.Resources, c);
                else if (c == Commodity.Ore)
                    max = 40 + 4 * Math.Max(0, sys.Ore);
                else
                    max = 200;
                if (max <= 0) max = 1;
                var state = new ReserveState
                {
                    SystemId = sys.Id,
                    Commodity = c,
                    Remaining = max,
                    Max = max,
                    RegrowPerTick = Math.Max(1, max / 200)
                };
                world.Reserves.Add(state);
                world.ReserveIndex[(sys.Id, c)] = state;
            }
        }
    }

    static int ResourceMax(SystemResources res, Commodity c) => c switch
    {
        Commodity.Ore => 40 + 4 * res.Metals,
        Commodity.Fuel => 40 + 4 * res.Hydrogen,
        Commodity.RareOre => 40 + 4 * res.RareMinerals,
        Commodity.Supplies => 40 + 4 * res.Organics,
        _ => 200
    };

    // Get-or-create for worlds built by hand in tests (no Derive call).
    // Default max is deterministic and generous enough for unit tests.
    public static ReserveState GetOrCreate(EconomyWorld world, int systemId, Commodity commodity)
    {
        var existing = world.GetReserve(systemId, commodity);
        if (existing != null) return existing;
        var created = new ReserveState
        {
            SystemId = systemId,
            Commodity = commodity,
            Remaining = 200,
            Max = 200,
            RegrowPerTick = 1
        };
        world.Reserves.Add(created);
        world.ReserveIndex[(systemId, commodity)] = created;
        return created;
    }

    public static void RegrowAll(EconomyWorld world)
    {
        foreach (var r in world.Reserves) r.Regrow();
    }
}

namespace Voidwright.Economy;

public enum Commodity
{
    Ore,
    Metal,
    Fuel,
    RareOre,
    Electronics,
    HullParts,
    Supplies
}

public static class CommodityCatalog
{
    public static readonly Commodity[] All = Enum.GetValues<Commodity>();

    public static int BasePrice(Commodity c) => c switch
    {
        Commodity.Ore => 10,
        Commodity.Fuel => 16,
        Commodity.Supplies => 18,
        Commodity.RareOre => 24,
        Commodity.Metal => 34,
        Commodity.HullParts => 78,
        Commodity.Electronics => 88,
        _ => 10
    };

    // Explicit price bands (data, not switch-case magic numbers in Pricing).
    // Sell: full storage -> SellMinMultiplier, empty -> SellMaxMultiplier.
    // Buy:  abundant stock -> BuyMinMultiplier, empty -> BuyMaxMultiplier,
    //       actively starved -> BuyStarvedMaxMultiplier.
    public const double SellMinMultiplier = 0.70;
    public const double SellMaxMultiplier = 1.45;
    public const double BuyMinMultiplier = 0.85;
    public const double BuyMaxMultiplier = 2.10;
    public const double BuyStarvedMaxMultiplier = 2.40;

    public static int SellMinPrice(Commodity c) => Math.Max(1, (int)Math.Round(BasePrice(c) * SellMinMultiplier));
    public static int SellMaxPrice(Commodity c) => Math.Max(1, (int)Math.Round(BasePrice(c) * SellMaxMultiplier));
    public static int BuyMinPrice(Commodity c) => Math.Max(1, (int)Math.Round(BasePrice(c) * BuyMinMultiplier));
    public static int BuyMaxPrice(Commodity c) => Math.Max(1, (int)Math.Round(BasePrice(c) * BuyMaxMultiplier));
    public static int BuyStarvedMaxPrice(Commodity c) => Math.Max(1, (int)Math.Round(BasePrice(c) * BuyStarvedMaxMultiplier));
}

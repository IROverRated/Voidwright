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
}

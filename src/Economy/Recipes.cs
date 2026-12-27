namespace Voidwright.Economy;

public enum RecipeKind
{
    Extraction,
    Manufacturing
}

// Data-driven recipe definition. Adding a ware/recipe later is a row here,
// not new code. ProductionRule remains the mutable runtime instance.
public sealed record RecipeDefinition(
    string Name,
    CommodityAmount[] Inputs,
    CommodityAmount[] Outputs,
    int TicksPerCycle,
    int OperatingWage,
    RecipeKind Kind,
    Commodity? SourceCommodity = null);

public static class Recipes
{
    public static readonly RecipeDefinition[] All =
    [
        new("Ore Extraction", [], [new(Commodity.Ore, 4)], 3, 7, RecipeKind.Extraction, Commodity.Ore),
        new("Deep Ore Extraction", [], [new(Commodity.Ore, 5)], 3, 7, RecipeKind.Extraction, Commodity.Ore),
        new("Rare Mineral Mining", [], [new(Commodity.RareOre, 3), new(Commodity.Ore, 2)], 4, 9, RecipeKind.Extraction, Commodity.RareOre),
        new("Hydrogen Refining", [], [new(Commodity.Fuel, 6)], 3, 6, RecipeKind.Extraction, Commodity.Fuel),
        new("Hydrogen Cracking", [], [new(Commodity.Fuel, 3)], 4, 4, RecipeKind.Extraction, Commodity.Fuel),
        new("Hydroponics Harvest", [], [new(Commodity.Supplies, 4)], 4, 6, RecipeKind.Extraction, Commodity.Supplies),
        new("Ore Smelting", [new(Commodity.Ore, 2)], [new(Commodity.Metal, 1)], 3, 8, RecipeKind.Manufacturing),
        new("Industrial Smelting", [new(Commodity.Ore, 2), new(Commodity.Fuel, 1)], [new(Commodity.Metal, 2)], 4, 10, RecipeKind.Manufacturing),
        new("Hull Assembly", [new(Commodity.Metal, 2), new(Commodity.Fuel, 1)], [new(Commodity.HullParts, 1)], 5, 12, RecipeKind.Manufacturing),
        new("Electronics Fab", [new(Commodity.RareOre, 1), new(Commodity.Metal, 1)], [new(Commodity.Electronics, 1)], 5, 14, RecipeKind.Manufacturing),
    ];

    public static RecipeDefinition Get(string name) =>
        All.FirstOrDefault(r => r.Name == name)
        ?? throw new ArgumentException($"Unknown recipe '{name}'. Known: {string.Join(", ", All.Select(r => r.Name))}.");

    public static ProductionRule Create(string name)
    {
        var d = Get(name);
        return new ProductionRule
        {
            Name = d.Name,
            Inputs = d.Inputs.ToArray(),
            Outputs = d.Outputs.ToArray(),
            TicksPerCycle = d.TicksPerCycle,
            OperatingWage = d.OperatingWage,
            SourceCommodity = d.SourceCommodity
        };
    }
}

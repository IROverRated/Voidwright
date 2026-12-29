namespace Voidwright.Economy;

public sealed record StationModuleSpec(
    string Id,
    int MetalCost,
    int HullPartsCost,
    int ElectronicsCost,
    long CreditCost);

public static class StationModules
{
    public static readonly StationModuleSpec[] All =
    [
        new("storage_bay", 4, 2, 0, 300),
        new("production_wing", 6, 3, 2, 500),
        new("solar_array", 4, 0, 2, 400),
        new("defense_turret", 4, 4, 2, 500),
    ];

    public static StationModuleSpec? Find(string moduleId) =>
        All.FirstOrDefault(m => m.Id == moduleId);
}

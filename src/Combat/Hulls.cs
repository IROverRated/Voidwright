namespace Voidwright.Combat;

public sealed record HardpointDef(
    string Name,
    double LocalX,
    double LocalY,
    double NeutralAngle,
    double TraverseLimitRad,
    string WeaponKind, // "ballistic", "energy", "missile", "pd"
    double Damage,
    double Range,
    double ProjectileSpeed,
    int CooldownTicks,
    double HeatCost,
    DamageType DamageType = DamageType.Energy);

public sealed record HullDef(
    string Id,
    string DisplayName,
    string Role,
    double Radius,
    double MaxSpeed,
    double Accel,
    double TurnRate,
    double MaxShield,
    double ShieldRechargePerTick,
    double MaxArmor,
    double MaxHull,
    double MaxHeat,
    double HeatDissipationPerTick,
    double MaxFlux,
    double FluxDissipation,
    double ShieldEfficiency,
    double ShieldUpkeep,
    HardpointDef[] Hardpoints,
    ShipSystemKind ShipSystem = ShipSystemKind.None,
    int SystemDurationTicks = 60,
    int SystemCooldownTicks = 200,
    double SystemFluxCost = 15.0);

public static class HullCatalog
{
    public static readonly HullDef Interceptor = new(
        Id: "interceptor",
        DisplayName: "Dart Interceptor",
        Role: "fighter",
        Radius: 10,
        MaxSpeed: 215,
        Accel: 290,
        TurnRate: 4.2,
        MaxShield: 45,
        ShieldRechargePerTick: 0.35,
        MaxArmor: 35,
        MaxHull: 70,
        MaxHeat: 60,
        HeatDissipationPerTick: 0.75,
        MaxFlux: 120,
        FluxDissipation: 18,
        ShieldEfficiency: 0.9,
        ShieldUpkeep: 2.0,
        Hardpoints:
        [
            new("Port Autocannon", 8, -5, 0, 0.35, "ballistic", 11, 320, 560, 8, 5, DamageType.Kinetic),
            new("Starboard Autocannon", 8, 5, 0, 0.35, "ballistic", 11, 320, 560, 8, 5, DamageType.Kinetic)
        ],
        ShipSystem: ShipSystemKind.PhaseCloak, SystemDurationTicks: 60, SystemCooldownTicks: 180, SystemFluxCost: 12.0);

    public static readonly HullDef PatrolFrigate = new(
        Id: "patrol_frigate",
        DisplayName: "Aegis Patrol Frigate",
        Role: "frigate",
        Radius: 17,
        MaxSpeed: 155,
        Accel: 175,
        TurnRate: 2.5,
        MaxShield: 140,
        ShieldRechargePerTick: 0.75,
        MaxArmor: 110,
        MaxHull: 190,
        MaxHeat: 110,
        HeatDissipationPerTick: 1.2,
        MaxFlux: 220,
        FluxDissipation: 30,
        ShieldEfficiency: 1.0,
        ShieldUpkeep: 4.0,
        Hardpoints:
        [
            new("Dorsal Rail Turret", 4, 0, 0, Math.PI, "energy", 22, 460, 680, 14, 11, DamageType.Kinetic),
            new("Forward Pulse", 14, 0, 0, 0.45, "ballistic", 15, 370, 580, 10, 7, DamageType.Kinetic),
            new("Point-Defense Laser", -6, 0, Math.PI, Math.PI, "pd", 12, 230, 900, 6, 3, DamageType.Fragmentation)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 18.0);

    public static readonly HullDef KestrelFreighter = new(
        Id: "kestrel_freighter",
        DisplayName: "Kestrel Light Freighter",
        Role: "freighter",
        Radius: 21,
        MaxSpeed: 115,
        Accel: 110,
        TurnRate: 1.7,
        MaxShield: 95,
        ShieldRechargePerTick: 0.45,
        MaxArmor: 120,
        MaxHull: 240,
        MaxHeat: 75,
        HeatDissipationPerTick: 0.9,
        MaxFlux: 160,
        FluxDissipation: 22,
        ShieldEfficiency: 0.85,
        ShieldUpkeep: 3.0,
        Hardpoints:
        [
            new("Defense PD Turret", -4, 0, Math.PI, Math.PI, "pd", 10, 210, 880, 8, 3, DamageType.Fragmentation),
            new("Light Escort Gun", 10, 0, 0, 1.4, "ballistic", 9, 280, 500, 14, 5, DamageType.Kinetic)
        ],
        ShipSystem: ShipSystemKind.BurnDrive, SystemDurationTicks: 60, SystemCooldownTicks: 200, SystemFluxCost: 15.0);

    public static readonly HullDef RaiderCorvette = new(
        Id: "raider_corvette",
        DisplayName: "Corsair Raider Corvette",
        Role: "corvette",
        Radius: 18,
        MaxSpeed: 165,
        Accel: 190,
        TurnRate: 2.7,
        MaxShield: 120,
        ShieldRechargePerTick: 0.65,
        MaxArmor: 95,
        MaxHull: 175,
        MaxHeat: 120,
        HeatDissipationPerTick: 1.15,
        MaxFlux: 240,
        FluxDissipation: 32,
        ShieldEfficiency: 1.05,
        ShieldUpkeep: 4.5,
        Hardpoints:
        [
            new("Plasma Lance", 14, 0, 0, 0.40, "energy", 26, 440, 640, 17, 14, DamageType.Energy),
            new("Salvo Missile Pod", 2, 10, 0, 1.1, "missile", 36, 560, 290, 42, 12, DamageType.HighExplosive),
            new("Flank Repeater", -2, -9, -0.5, 1.9, "ballistic", 12, 340, 540, 10, 6, DamageType.Kinetic)
        ],
        ShipSystem: ShipSystemKind.FlareLauncher, SystemDurationTicks: 60, SystemCooldownTicks: 180, SystemFluxCost: 10.0);

    public static HullDef Get(string id) => id switch
    {
        "interceptor" => Interceptor,
        "patrol_frigate" => PatrolFrigate,
        "kestrel_freighter" => KestrelFreighter,
        "raider_corvette" => RaiderCorvette,
        _ => throw new ArgumentException($"Unknown hull '{id}'.")
    };
}

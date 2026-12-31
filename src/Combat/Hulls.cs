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
    DamageType DamageType = DamageType.Energy,
    WeaponArchetype Archetype = WeaponArchetype.Autocannon,
    int BurstCount = 1,
    int BurstIntervalTicks = 2,
    double SpreadRad = 0.0,
    double SplashRadius = 0.0,
    int BeamDurationTicks = 0)
{
    /// <summary>Swap in a catalog weapon's stats while preserving mount geometry.</summary>
    public HardpointDef WithWeapon(WeaponDef w) => this with
    {
        Name = w.Name,
        WeaponKind = w.WeaponKind,
        Damage = w.Damage,
        Range = w.Range,
        ProjectileSpeed = w.ProjectileSpeed,
        CooldownTicks = w.CooldownTicks,
        HeatCost = w.HeatCost,
        DamageType = w.DamageType,
        Archetype = w.Archetype,
        BurstCount = w.BurstCount,
        BurstIntervalTicks = w.BurstIntervalTicks,
        SpreadRad = w.SpreadRad,
        SplashRadius = w.SplashRadius,
        BeamDurationTicks = w.BeamDurationTicks
    };
}

public sealed record WeaponDef(
    string Id,
    string Name,
    string WeaponKind,
    WeaponArchetype Archetype,
    DamageType DamageType,
    double Damage,
    double Range,
    double ProjectileSpeed,
    int CooldownTicks,
    double HeatCost,
    int BurstCount,
    int BurstIntervalTicks,
    double SpreadRad,
    double SplashRadius,
    int BeamDurationTicks,
    long CreditCost,
    string Summary);

public static class WeaponCatalog
{
    public static readonly WeaponDef[] All =
    [
        new("light_autocannon", "Twin Vulcan Autocannon", "ballistic", WeaponArchetype.Autocannon, DamageType.Kinetic, 7, 330, 580, 12, 5, 3, 2, 0.06, 0, 0, 220, "Rapid-fire kinetic burst for close-range suppression."),
        new("railgun_mk1", "Coilgun Rail Turret", "ballistic", WeaponArchetype.Railgun, DamageType.Kinetic, 28, 490, 720, 16, 12, 1, 2, 0.0, 0, 0, 420, "Long-range kinetic slug with heavy shield damage."),
        new("pulse_laser", "Rapid Pulse Laser", "energy", WeaponArchetype.PulseLaser, DamageType.Energy, 10, 390, 620, 11, 7, 2, 2, 0.03, 0, 0, 300, "Fast energy pulses for reliable mid-range fire."),
        new("plasma_lance", "Focused Plasma Lance", "energy", WeaponArchetype.BeamLance, DamageType.Energy, 26, 450, 680, 18, 14, 1, 2, 0.0, 0, 9, 520, "Sustained beam lance for concentrated energy damage."),
        new("plasma_cannon", "Heavy Plasma Cannon", "energy", WeaponArchetype.PlasmaCannon, DamageType.HighExplosive, 34, 400, 480, 20, 13, 1, 2, 0.0, 18, 0, 480, "Explosive plasma shell with area splash damage."),
        new("missile_salvo", "Viper Salvo Pod", "missile", WeaponArchetype.MissileSalvo, DamageType.HighExplosive, 22, 560, 295, 44, 12, 2, 4, 0.16, 26, 0, 460, "Homing missile salvo with splash damage."),
        new("pd_laser", "Sentinel PD Laser", "pd", WeaponArchetype.PointDefense, DamageType.Fragmentation, 12, 250, 920, 6, 3, 1, 2, 0.0, 0, 4, 180, "Point-defense beam for intercepting incoming missiles."),
        new("flak_cannon", "Aegis Flak Cannon", "pd", WeaponArchetype.FlakCannon, DamageType.Fragmentation, 14, 320, 640, 10, 6, 1, 2, 0.0, 36, 0, 340, "Area-denial flak for point-defense coverage."),
        new("siege_torpedo", "Hammerhead Torpedo Pod", "missile", WeaponArchetype.MissileSalvo, DamageType.HighExplosive, 68, 640, 235, 60, 18, 1, 1, 0.02, 48, 0, 620, "Heavy anti-capital siege torpedo with massive 48u blast radius."),
        new("tachyon_lance", "Tachyon Heavy Lance", "energy", WeaponArchetype.BeamLance, DamageType.Energy, 42, 580, 760, 26, 19, 1, 1, 0.0, 0, 12, 680, "Long-range high-energy piercing lance that shreds shields and armor."),
        new("scatter_cannon", "Broadsword Scattergun", "ballistic", WeaponArchetype.Autocannon, DamageType.Kinetic, 6, 270, 540, 14, 8, 4, 1, 0.16, 0, 0, 280, "Close-quarters 4-round kinetic shredder ideal for stripping shields."),
        new("ion_cannon", "Ion Disruptor Cannon", "energy", WeaponArchetype.IonDisruptor, DamageType.Energy, 16, 420, 540, 18, 13, 1, 1, 0.02, 0, 0, 490, "EMP ion orb dealing +32 bonus shield flux and stalling enemy turret cooldowns."),
        new("heavy_flak", "Bastion Flak Battery", "pd", WeaponArchetype.FlakCannon, DamageType.Fragmentation, 12, 340, 660, 14, 7, 2, 3, 0.08, 42, 0, 440, "Twin-burst heavy flak screen that shreds missiles and fighter swarms.")
    ];

    public static WeaponDef? TryGet(string? id) => All.FirstOrDefault(w => w.Id == id);
}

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
    double SystemFluxCost = 15.0,
    double Mass = 100.0,
    double TurnAccel = 4.0);

public static class HullCatalog
{
    public static readonly HullDef Interceptor = new(
        Id: "interceptor",
        DisplayName: "Dart Interceptor",
        Role: "fighter",
        Radius: 10,
        MaxSpeed: 235,
        Accel: 340,
        TurnRate: 4.8,
        MaxShield: 35,
        ShieldRechargePerTick: 0.35,
        MaxArmor: 25,
        MaxHull: 55,
        MaxHeat: 60,
        HeatDissipationPerTick: 0.75,
        MaxFlux: 110,
        FluxDissipation: 18,
        ShieldEfficiency: 0.9,
        ShieldUpkeep: 2.0,
        Hardpoints:
        [
            new("Port Autocannon", 8, -5, 0, 0.35, "ballistic", 7, 320, 560, 10, 5, DamageType.Kinetic, WeaponArchetype.Autocannon, BurstCount: 2, BurstIntervalTicks: 2, SpreadRad: 0.05),
            new("Starboard Autocannon", 8, 5, 0, 0.35, "ballistic", 7, 320, 560, 10, 5, DamageType.Kinetic, WeaponArchetype.Autocannon, BurstCount: 2, BurstIntervalTicks: 2, SpreadRad: 0.05)
        ],
        ShipSystem: ShipSystemKind.PhaseCloak, SystemDurationTicks: 60, SystemCooldownTicks: 180, SystemFluxCost: 12.0, Mass: 15, TurnAccel: 14.0);

    public static readonly HullDef PatrolFrigate = new(
        Id: "patrol_frigate",
        DisplayName: "Aegis Patrol Frigate",
        Role: "frigate",
        Radius: 16,
        MaxSpeed: 175,
        Accel: 220,
        TurnRate: 3.1,
        MaxShield: 95,
        ShieldRechargePerTick: 0.75,
        MaxArmor: 70,
        MaxHull: 130,
        MaxHeat: 110,
        HeatDissipationPerTick: 1.2,
        MaxFlux: 200,
        FluxDissipation: 28,
        ShieldEfficiency: 1.0,
        ShieldUpkeep: 4.0,
        Hardpoints:
        [
            new("Dorsal Rail Turret", 4, 0, 0, Math.PI, "energy", 22, 460, 680, 14, 11, DamageType.Kinetic, WeaponArchetype.Railgun),
            new("Forward Pulse", 14, 0, 0, 0.45, "ballistic", 9, 370, 580, 12, 7, DamageType.Kinetic, WeaponArchetype.PulseLaser, BurstCount: 2, BurstIntervalTicks: 2, SpreadRad: 0.03),
            new("Point-Defense Laser", -6, 0, Math.PI, Math.PI, "pd", 12, 230, 900, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 18.0, Mass: 45, TurnAccel: 7.5);

    public static readonly HullDef KestrelFreighter = new(
        Id: "kestrel_freighter",
        DisplayName: "Kestrel Light Freighter",
        Role: "freighter",
        Radius: 21,
        MaxSpeed: 95,
        Accel: 85,
        TurnRate: 1.3,
        MaxShield: 90,
        ShieldRechargePerTick: 0.45,
        MaxArmor: 115,
        MaxHull: 240,
        MaxHeat: 75,
        HeatDissipationPerTick: 0.9,
        MaxFlux: 160,
        FluxDissipation: 22,
        ShieldEfficiency: 0.85,
        ShieldUpkeep: 3.0,
        Hardpoints:
        [
            new("Defense PD Turret", -4, 0, Math.PI, Math.PI, "pd", 10, 210, 880, 8, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4),
            new("Light Escort Gun", 10, 0, 0, 1.4, "ballistic", 5, 280, 500, 14, 5, DamageType.Kinetic, WeaponArchetype.Autocannon, BurstCount: 2, BurstIntervalTicks: 3, SpreadRad: 0.05)
        ],
        ShipSystem: ShipSystemKind.BurnDrive, SystemDurationTicks: 60, SystemCooldownTicks: 200, SystemFluxCost: 15.0, Mass: 130, TurnAccel: 2.6);

    public static readonly HullDef RaiderCorvette = new(
        Id: "raider_corvette",
        DisplayName: "Corsair Raider Corvette",
        Role: "corvette",
        Radius: 17,
        MaxSpeed: 185,
        Accel: 235,
        TurnRate: 3.2,
        MaxShield: 90,
        ShieldRechargePerTick: 0.65,
        MaxArmor: 65,
        MaxHull: 125,
        MaxHeat: 120,
        HeatDissipationPerTick: 1.15,
        MaxFlux: 210,
        FluxDissipation: 30,
        ShieldEfficiency: 1.05,
        ShieldUpkeep: 4.5,
        Hardpoints:
        [
            new("Plasma Lance", 14, 0, 0, 0.40, "energy", 26, 440, 640, 17, 14, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 8),
            new("Salvo Missile Pod", 2, 10, 0, 1.1, "missile", 22, 560, 290, 44, 12, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 2, BurstIntervalTicks: 4, SpreadRad: 0.16, SplashRadius: 24),
            new("Flank Repeater", -2, -9, -0.5, 1.9, "ballistic", 6, 340, 540, 10, 6, DamageType.Kinetic, WeaponArchetype.Autocannon, BurstCount: 2, BurstIntervalTicks: 2, SpreadRad: 0.05)
        ],
        ShipSystem: ShipSystemKind.FlareLauncher, SystemDurationTicks: 60, SystemCooldownTicks: 180, SystemFluxCost: 10.0, Mass: 55, TurnAccel: 8.0);

    public static readonly HullDef HeavyCruiser = new(
        Id: "cruiser_heavy",
        DisplayName: "Vanguard Heavy Cruiser",
        Role: "cruiser",
        Radius: 30,
        MaxSpeed: 64,
        Accel: 42,
        TurnRate: 0.65,
        MaxShield: 460,
        ShieldRechargePerTick: 1.5,
        MaxArmor: 380,
        MaxHull: 680,
        MaxHeat: 160,
        HeatDissipationPerTick: 1.4,
        MaxFlux: 640,
        FluxDissipation: 62,
        ShieldEfficiency: 0.95,
        ShieldUpkeep: 8.0,
        Hardpoints:
        [
            new("Forward Railgun", 20, 0, 0, 0.35, "ballistic", 38, 520, 720, 18, 12, DamageType.Kinetic, WeaponArchetype.Railgun),
            new("Heavy Missile Launcher", 4, 16, 0, 1.1, "missile", 22, 620, 300, 50, 14, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 3, BurstIntervalTicks: 4, SpreadRad: 0.20, SplashRadius: 32),
            new("Arc Beam", 12, -10, 0, 0.5, "energy", 30, 460, 680, 16, 13, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 10),
            new("Point-Defense Turret", -10, 0, Math.PI, Math.PI, "pd", 14, 260, 920, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 20.0, Mass: 480, TurnAccel: 1.15);

    public static readonly HullDef LancerDestroyer = new(
        Id: "destroyer_lancer",
        DisplayName: "Lancer Strike Destroyer",
        Role: "destroyer",
        Radius: 22,
        MaxSpeed: 120,
        Accel: 115,
        TurnRate: 1.65,
        MaxShield: 220,
        ShieldRechargePerTick: 0.8,
        MaxArmor: 180,
        MaxHull: 330,
        MaxHeat: 120,
        HeatDissipationPerTick: 1.2,
        MaxFlux: 340,
        FluxDissipation: 42,
        ShieldEfficiency: 0.95,
        ShieldUpkeep: 5.5,
        Hardpoints:
        [
            new("Port Railgun", 14, -8, 0, 0.45, "ballistic", 34, 540, 720, 16, 12, DamageType.Kinetic, WeaponArchetype.Railgun),
            new("Starboard Railgun", 14, 8, 0, 0.45, "ballistic", 34, 540, 720, 16, 12, DamageType.Kinetic, WeaponArchetype.Railgun),
            new("HE Missile Launcher", 2, 12, 0, 1.1, "missile", 26, 600, 300, 46, 13, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 2, BurstIntervalTicks: 4, SpreadRad: 0.16, SplashRadius: 28),
            new("Point-Defense Turret", -8, 0, Math.PI, Math.PI, "pd", 13, 250, 920, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.BurnDrive, SystemDurationTicks: 60, SystemCooldownTicks: 200, SystemFluxCost: 15.0, Mass: 165, TurnAccel: 3.4);

    public static readonly HullDef BastionCarrier = new(
        Id: "carrier_bastion",
        DisplayName: "Bastion Fleet Carrier",
        Role: "carrier",
        Radius: 36,
        MaxSpeed: 46,
        Accel: 28,
        TurnRate: 0.42,
        MaxShield: 620,
        ShieldRechargePerTick: 1.8,
        MaxArmor: 480,
        MaxHull: 920,
        MaxHeat: 160,
        HeatDissipationPerTick: 1.4,
        MaxFlux: 780,
        FluxDissipation: 72,
        ShieldEfficiency: 0.90,
        ShieldUpkeep: 9.0,
        Hardpoints:
        [
            new("Port Energy Beam", 16, -12, 0, 0.5, "energy", 32, 520, 680, 16, 13, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 10),
            new("Starboard Energy Beam", 16, 12, 0, 0.5, "energy", 32, 520, 680, 16, 13, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 10),
            new("HE Missile Battery", 4, 18, 0, 1.1, "missile", 24, 640, 300, 50, 14, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 3, BurstIntervalTicks: 4, SpreadRad: 0.20, SplashRadius: 32),
            new("Point-Defense Turret", -12, 0, Math.PI, Math.PI, "pd", 15, 260, 920, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 20.0, Mass: 850, TurnAccel: 0.72);

    public static HullDef Get(string id) => id switch
    {
        "interceptor" => Interceptor,
        "patrol_frigate" => PatrolFrigate,
        "kestrel_freighter" => KestrelFreighter,
        "raider_corvette" => RaiderCorvette,
        "cruiser_heavy" => HeavyCruiser,
        "destroyer_lancer" => LancerDestroyer,
        "carrier_bastion" => BastionCarrier,
        _ => throw new ArgumentException($"Unknown hull '{id}'.")
    };
}

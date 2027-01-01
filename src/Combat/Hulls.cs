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
    /// <summary>Concise battlefield-role doctrine tagline for a hull.</summary>
    public static string RoleDoctrine(HullDef hull) => hull.Role switch
    {
        "carrier" => "Backline capital anchor · Heavy siege artillery, 3× PD umbrella & 3-fighter wing",
        "cruiser" => "Heavy line-of-battle warship · Spinal railgun, broadside lance & dual PD",
        "destroyer" => "Mid-weight strike anchor · Twin railguns & salvo missiles for escort hunting",
        "frigate" => "Fast fragile skirmisher · High-speed screen with fortress shield",
        "corvette" => "Hit-and-run flanker · Sweeps behind capital arcs for +25% flank crits",
        "fighter" => "Ultra-agile glass-cannon interceptor · High-speed dogfight swarm",
        "freighter" => "Armored cargo hauler · Cautious standoff with burn drive",
        _ => ""
    };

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
        MaxSpeed: 165,
        Accel: 205,
        TurnRate: 2.9,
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
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 18.0, Mass: 45, TurnAccel: 7.0);

    public static readonly HullDef KestrelFreighter = new(
        Id: "kestrel_freighter",
        DisplayName: "Kestrel Light Freighter",
        Role: "freighter",
        Radius: 21,
        MaxSpeed: 85,
        Accel: 75,
        TurnRate: 1.15,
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
        ShipSystem: ShipSystemKind.BurnDrive, SystemDurationTicks: 60, SystemCooldownTicks: 200, SystemFluxCost: 15.0, Mass: 130, TurnAccel: 2.2);

    public static readonly HullDef RaiderCorvette = new(
        Id: "raider_corvette",
        DisplayName: "Corsair Raider Corvette",
        Role: "corvette",
        Radius: 17,
        MaxSpeed: 175,
        Accel: 220,
        TurnRate: 3.0,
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
        ShipSystem: ShipSystemKind.FlareLauncher, SystemDurationTicks: 60, SystemCooldownTicks: 180, SystemFluxCost: 10.0, Mass: 55, TurnAccel: 7.4);

    public static readonly HullDef HeavyCruiser = new(
        Id: "cruiser_heavy",
        DisplayName: "Vanguard Heavy Cruiser",
        Role: "cruiser",
        Radius: 30,
        MaxSpeed: 58,
        Accel: 38,
        TurnRate: 0.55,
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
            new("Spinal Siege Railgun", 24, 0, 0, 0.30, "ballistic", 85, 680, 840, 48, 26, DamageType.Kinetic, WeaponArchetype.Railgun),
            new("Heavy Broadside Lance", 10, -14, 0, 0.65, "energy", 64, 600, 720, 42, 22, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 14),
            new("Heavy Salvo Launcher", 4, 16, 0, 1.1, "missile", 34, 680, 280, 75, 18, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 3, BurstIntervalTicks: 5, SpreadRad: 0.22, SplashRadius: 34),
            new("Fore Flak Battery", 12, 8, 0, 2.2, "pd", 13, 300, 640, 12, 5, DamageType.Fragmentation, WeaponArchetype.FlakCannon, SplashRadius: 36),
            new("Aft Sentinel PD", -14, 0, Math.PI, Math.PI, "pd", 14, 270, 920, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 20.0, Mass: 480, TurnAccel: 0.95);

    public static readonly HullDef LancerDestroyer = new(
        Id: "destroyer_lancer",
        DisplayName: "Lancer Strike Destroyer",
        Role: "destroyer",
        Radius: 22,
        MaxSpeed: 108,
        Accel: 100,
        TurnRate: 1.5,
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
        ShipSystem: ShipSystemKind.BurnDrive, SystemDurationTicks: 60, SystemCooldownTicks: 200, SystemFluxCost: 15.0, Mass: 165, TurnAccel: 3.0);

    public static readonly HullDef BastionCarrier = new(
        Id: "carrier_bastion",
        DisplayName: "Bastion Fleet Carrier",
        Role: "carrier",
        Radius: 36,
        MaxSpeed: 38,
        Accel: 22,
        TurnRate: 0.36,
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
            new("Port Siege Tachyon Lance", 18, -14, 0, 0.55, "energy", 78, 720, 760, 54, 28, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 18),
            new("Starboard Siege Tachyon Lance", 18, 14, 0, 0.55, "energy", 78, 720, 760, 54, 28, DamageType.Energy, WeaponArchetype.BeamLance, BeamDurationTicks: 18),
            new("Dorsal Siege Torpedo Battery", 4, 0, 0, 1.2, "missile", 62, 780, 245, 90, 26, DamageType.HighExplosive, WeaponArchetype.MissileSalvo, BurstCount: 3, BurstIntervalTicks: 6, SpreadRad: 0.22, SplashRadius: 42),
            new("Fore Flak Screen", 14, 0, 0, 2.2, "pd", 14, 320, 660, 12, 5, DamageType.Fragmentation, WeaponArchetype.FlakCannon, BurstCount: 2, BurstIntervalTicks: 3, SpreadRad: 0.08, SplashRadius: 40),
            new("Port Sentinel PD", -8, -18, -Math.PI / 2, 2.4, "pd", 15, 280, 940, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4),
            new("Starboard Sentinel PD", -8, 18, Math.PI / 2, 2.4, "pd", 15, 280, 940, 6, 3, DamageType.Fragmentation, WeaponArchetype.PointDefense, BeamDurationTicks: 4)
        ],
        ShipSystem: ShipSystemKind.FortressShield, SystemDurationTicks: 75, SystemCooldownTicks: 210, SystemFluxCost: 20.0, Mass: 850, TurnAccel: 0.58);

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

using Voidwright.Economy;

namespace Voidwright.Combat;

public enum CombatMode
{
    Continuous, // Option C: continuous 2D space with strategic zoom & seamless arrival/retreat
    Arena       // Option A: bounded tactical arena box
}

public enum ShieldFocus
{
    Balanced,
    Front,
    Rear
}

public enum DamageType
{
    Energy,
    Kinetic,
    HighExplosive,
    Fragmentation
}

public enum WeaponArchetype
{
    Autocannon,
    Railgun,
    PulseLaser,
    BeamLance,
    PlasmaCannon,
    MissileSalvo,
    PointDefense,
    FlakCannon,
    IonDisruptor
}

public enum FleetFormation
{
    Wedge,
    Line,
    Screen
}

public enum FleetOrder
{
    Attack,
    Escort,
    Retreat,
    Hold,
    Flank,
    Intercept
}

/// <summary>Per-ship AI temperament. Modulates standoff range, target
/// preference and willingness to break off / retreat. Assigned
/// deterministically by scenario builders; Balanced preserves the
/// historical role-only doctrine.</summary>
public enum AiDoctrine
{
    Balanced,
    Aggressive, // closes to ~75% of normal standoff, prefers nearest, rarely breaks off
    Cautious,   // holds ~125% standoff, breaks off early, prefers damaged targets
    Flanker,    // orbits tangentially to hit rear arcs, prefers isolated targets
    Sniper      // holds at max weapon range, prefers capital hulls
}

public enum ShipSystemKind
{
    None,
    BurnDrive,
    FortressShield,
    PhaseCloak,
    FlareLauncher
}

public sealed class OfficerSkills
{
    int _gunnery;
    int _shields;
    int _helm;
    public int Gunnery { get => _gunnery; set => _gunnery = Math.Clamp(value, 0, 3); }
    public int Shields { get => _shields; set => _shields = Math.Clamp(value, 0, 3); }
    public int Helm { get => _helm; set => _helm = Math.Clamp(value, 0, 3); }
}

public sealed class TurretState
{
    public HardpointDef Def { get; init; } = null!;
    public double MaxHp { get; set; }
    public double Hp { get; set; }
    public bool Disabled => Hp <= 0;
    public double AimAngle { get; set; }
    public int Cooldown { get; set; }
    public int BurstRemaining { get; set; }
    public int BurstTimer { get; set; }
    public bool HoldFire { get; set; }
}

public sealed class CombatShip
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public int Team { get; init; } // 0 = Convoy/Player, 1 = Raiders
    public HullDef Hull { get; set; } = null!;
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double Angle { get; set; }
    public double AngularVel { get; set; }
    public double FrontShield { get; set; }
    public double RearShield { get; set; }
    public ShieldFocus ShieldFocus { get; set; } = ShieldFocus.Balanced;
    public double Armor { get; set; }
    // Slice 10: 4-quadrant directional armor. Armor is kept synced as
    // Fore+Port+Starboard+Aft for backwards compatibility.
    public double ForeArmor { get; set; }
    public double PortArmor { get; set; }
    public double StarboardArmor { get; set; }
    public double AftArmor { get; set; }
    public double ForeArmorMax { get; set; }
    public double PortArmorMax { get; set; }
    public double StarboardArmorMax { get; set; }
    public double AftArmorMax { get; set; }
    public double HullHp { get; set; }
    public double EngineMaxHp { get; set; }
    public double EngineHp { get; set; }
    public double EngineIntegrity => EngineMaxHp > 0 ? Math.Clamp(EngineHp / EngineMaxHp, 0.0, 1.0) : 1.0;
    public bool EnginesDisabled => EngineHp <= 0;
    public double ReactorMaxHp { get; set; }
    public double ReactorHp { get; set; }
    public double ReactorIntegrity => ReactorMaxHp > 0 ? Math.Clamp(ReactorHp / ReactorMaxHp, 0.0, 1.0) : 1.0;
    public bool ReactorDamaged => ReactorIntegrity < 0.75;
    public bool ReactorDisabled => ReactorHp <= 0;
    public double ShieldGenMaxHp { get; set; }
    public double ShieldGenHp { get; set; }
    public double ShieldGenIntegrity => ShieldGenMaxHp > 0 ? Math.Clamp(ShieldGenHp / ShieldGenMaxHp, 0.0, 1.0) : 1.0;
    public bool ShieldGenDisabled => ShieldGenMaxHp > 0 && ShieldGenHp <= 0;
    public int LastHullHitTick { get; set; }
    public double Heat { get; set; }
    public bool Overheated { get; set; }
    public double SoftFlux { get; set; }
    public double HardFlux { get; set; }
    public double TotalFlux => SoftFlux + HardFlux;
    public bool ShieldsUp { get; set; } = true;
    public bool Venting { get; set; }
    public int OverloadTicks { get; set; }
    public bool IsOverloaded => OverloadTicks > 0;
    public bool Alive { get; set; } = true;
    public int BattleKills { get; set; }
    public double BattleDamageDealt { get; set; }
    public bool Retreated { get; set; }
    public FleetOrder Order { get; set; } = FleetOrder.Attack;
    public AiDoctrine Doctrine { get; set; } = AiDoctrine.Balanced;
    /// <summary>Hysteresis for break-offs: while Tick &lt; this, a ship that
    /// broke off keeps disengaging instead of re-engaging on a flicker.</summary>
    public int BreakOffUntilTick { get; set; }
    /// <summary>Current AI target (Slice 2 stickiness): retained across
    /// ticks so PickTarget can prefer it unless a clearly better threat
    /// appears. Cleared implicitly when the target dies/leaves range.</summary>
    public int? AiTargetId { get; set; }
    /// <summary>Hysteresis latch for heavy-hull standoff bands: once a
    /// carrier/cruiser enters its broadside band it holds until the
    /// target leaves the wider exit band, preventing thrust oscillation.</summary>
    public bool InStandoffBand { get; set; }
    /// <summary>Slice 11: broadside side presented in standoff band.
    /// +1 = starboard, -1 = port, 0 = unset (chosen from armor state).
    /// Flips only when the fresh broadside beats the exposed one by
    /// at least 20% of max armor (hysteresis).</summary>
    public int BroadsideSide { get; set; }
    /// <summary>Hull fraction at last break-off; a new break-off only
    /// re-triggers if hull dropped a further 10% since then, so a hurt
    /// ship cannot enter a stable break-off/chase loop with a pursuer.</summary>
    public double LastBreakOffHullFrac { get; set; } = 1.0;
    public int FormationSlotIndex { get; set; } = -1;
    public int? EscortTargetId { get; set; }
    public OfficerSkills Skills { get; init; } = new();
    public bool IsPlayerControlled { get; set; }
    public int? LockedTargetId { get; set; }
    public bool AutofireEnabled { get; set; } = true;
    public int FighterWingCooldown { get; set; }
    public int? CarrierParentId { get; init; }
    public List<string> InstalledHullMods { get; } = new();
    public bool Thrusting { get; set; }
    public int SystemActiveTicks { get; set; }
    public int SystemCooldownRemaining { get; set; }
    public bool IsSystemActive => SystemActiveTicks > 0;
    public bool IsCrippled => Hull.MaxHull > 0 && HullHp < Hull.MaxHull * 0.30;
    public TurretState[] Turrets { get; set; } = [];

    // Optional economy link for continuity handoff
    public int? LinkedHaulerId { get; init; }
    public int? LinkedPatrolId { get; init; }
    public int? LinkedPlayerEscortId { get; init; }
    public Commodity? CargoKind { get; set; }
    public int CargoQty { get; set; }
}

public sealed class Projectile
{
    public int Id { get; init; }
    public int Team { get; init; }
    public int SourceShipId { get; init; }
    public string Kind { get; init; } = "ballistic";
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public double Damage { get; init; }
    public DamageType DamageType { get; init; } = DamageType.Energy;
    public double Radius { get; init; } = 3.0;
    public int RemainingTicks { get; set; }
    public int? TargetShipId { get; init; }
    public bool IsHoming => TargetShipId.HasValue; // homing guidance only engages for targeted (missile) projectiles
    public bool Active { get; set; } = true;
    public WeaponArchetype Archetype { get; init; } = WeaponArchetype.Autocannon;
    public double SplashRadius { get; init; }
    public double BaseSpeed { get; init; }
    public int AgeTicks { get; set; }
}

public sealed class ActiveBeam
{
    public int SourceShipId { get; init; }
    public int TurretIndex { get; init; }
    public int Team { get; init; }
    public double StartX { get; set; }
    public double StartY { get; set; }
    public double EndX { get; set; }
    public double EndY { get; set; }
    public DamageType DamageType { get; init; }
    public WeaponArchetype Archetype { get; init; }
    public int RemainingTicks { get; set; }
    public int MaxTicks { get; init; }
    public double Width { get; init; } = 3.0;
    public bool HitTarget { get; init; }
}

public sealed class CombatImpact
{
    public double X { get; init; }
    public double Y { get; init; }
    public double Angle { get; init; }
    public string Kind { get; init; } = "hull";
    public DamageType DamageType { get; init; }
    public double Radius { get; init; } = 12.0;
    public int RemainingTicks { get; set; }
    public int MaxTicks { get; init; } = 10;
    public int? TargetShipId { get; init; }
}

public sealed record ReinforcementWave(
    int ArrivalTick,
    int Team,
    string HullId,
    int Count,
    double SpawnX,
    double SpawnY,
    FleetOrder Order,
    string Prefix)
{
    public bool Deployed { get; set; }
}

public sealed record CombatEvent(int Tick, string Kind, string Detail);

public sealed record PlayerFlightInput(bool Thrust, bool Brake, bool TurnLeft, bool TurnRight, bool Fire, bool Vent = false, bool ToggleShield = false, bool ActivateSystem = false, bool Autofire = false);

public sealed record CombatOutcome(
    string Scenario,
    string Mode,
    int Seed,
    int Ticks,
    int Team0Started,
    int Team1Started,
    int Team0Alive,
    int Team1Alive,
    int Team0Lost,
    int Team1Lost,
    int Team0Retreated,
    int Team1Retreated,
    int ShotsFired,
    int MissilesIntercepted,
    double TotalDamageDealt,
    int CargoLostUnits,
    int ReinforcementsArrived,
    bool IsOver,
    string OutcomeHash);

public sealed class CombatObstacle
{
    public int Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Radius { get; init; }
    public int Seed { get; init; }
    public string Kind { get; init; } = "asteroid";
    public double MaxHp { get; init; } = 220.0;
    public double Hp { get; set; } = 220.0;
    public bool Destroyed => Hp <= 0;
}

public sealed class CombatWorld
{
    public const double Dt = 1.0 / 30.0;

    public string ScenarioName { get; init; } = "";
    public CombatMode Mode { get; init; }
    public int Seed { get; init; }
    public double BoundaryRadius { get; init; } = 1600;
    public int Tick { get; set; }
    public List<CombatShip> Ships { get; } = new();
    public List<CombatObstacle> Obstacles { get; } = new();
    public List<Projectile> Projectiles { get; } = new();
    public List<ActiveBeam> Beams { get; } = new();
    public List<CombatImpact> Impacts { get; } = new();
    public List<ReinforcementWave> Reinforcements { get; } = new();
    public List<CombatEvent> Events { get; } = new();
    public FleetFormation Team0Formation { get; set; } = FleetFormation.Wedge;
    public int? Team0FocusTargetId { get; set; }
    public double? Team0RallyX { get; set; }
    public double? Team0RallyY { get; set; }
    public int NextShipId { get; set; }
    public int NextProjectileId { get; set; }
    public int Team0Started { get; set; }
    public int Team1Started { get; set; }
    public int ShotsFired { get; set; }
    public int MissilesIntercepted { get; set; }
    public double TotalDamageDealt { get; set; }
    public int ReinforcementsArrived { get; set; }
    public int OverloadsTriggered { get; set; }
    public int VentsPerformed { get; set; }
    public int SystemsActivated { get; set; }
    public int FlankCrits { get; set; }
    public int SubsystemsDisabledCount { get; set; }
    public int SubsystemsRepairedCount { get; set; }
    public bool Team0QrfCalled { get; set; }
    public bool Team0AutoRetreatCrippled { get; set; }
    public bool OutcomeAppliedToEconomy { get; set; }
    public List<string> PromotedEscorts { get; } = new();
    public Dictionary<long, int> LastRamTick { get; } = new(); // Slice 14: per-pair ram cooldown (key = packed ship ids)
    public ulong RngState { get; set; }

    public double NextRand()
    {
        ulong v = RngState += 0x9E3779B97F4A7C15UL;
        v = (v ^ (v >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return ((v ^ (v >> 31)) >> 11) / 9007199254740992d;
    }
}

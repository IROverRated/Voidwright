using System.Security.Cryptography;
using System.Text;
using Voidwright.Economy;

namespace Voidwright.Combat;

public static class CombatEngine
{
    public static double EngineMaxHpFor(HullDef hull) => Math.Max(10.0, Math.Round(hull.MaxHull * 0.40));
    public static double ReactorMaxHpFor(HullDef hull) => Math.Max(10.0, Math.Round(hull.MaxHull * 0.45));
    public static double ShieldGenMaxHpFor(HullDef hull) => hull.MaxShield > 0 ? Math.Max(10.0, Math.Round(hull.MaxHull * 0.35)) : 0.0;
    public static double TurretMaxHpFor(HardpointDef hp) => Math.Max(20.0, Math.Round(15.0 + hp.Damage * 0.8));
    static double EngineSpeedFactor(CombatShip s) => 0.25 + 0.75 * s.EngineIntegrity;
    static double EngineTurnFactor(CombatShip s) => 0.35 + 0.65 * s.EngineIntegrity;

    public static CombatShip SpawnShip(
        CombatWorld world,
        string name,
        int team,
        string hullId,
        double x,
        double y,
        double angle,
        FleetOrder order = FleetOrder.Attack,
        bool isPlayer = false,
        int? escortTargetId = null,
        int? linkedHaulerId = null,
        Commodity? cargoKind = null,
        int cargoQty = 0,
        int? linkedPatrolId = null,
        int? linkedPlayerEscortId = null,
        int? carrierParentId = null)
    {
        var hull = HullCatalog.Get(hullId);
        var ship = new CombatShip
        {
            Id = world.NextShipId++,
            Name = name,
            Team = team,
            Hull = hull,
            X = x,
            Y = y,
            Angle = angle,
            FrontShield = hull.MaxShield * 0.5,
            RearShield = hull.MaxShield * 0.5,
            ForeArmorMax = hull.MaxArmor * 0.32,
            PortArmorMax = hull.MaxArmor * 0.26,
            StarboardArmorMax = hull.MaxArmor * 0.26,
            AftArmorMax = hull.MaxArmor * 0.16,
            ForeArmor = hull.MaxArmor * 0.32,
            PortArmor = hull.MaxArmor * 0.26,
            StarboardArmor = hull.MaxArmor * 0.26,
            AftArmor = hull.MaxArmor * 0.16,
            Armor = hull.MaxArmor,
            HullHp = hull.MaxHull,
            EngineMaxHp = EngineMaxHpFor(hull),
            EngineHp = EngineMaxHpFor(hull),
            ReactorMaxHp = ReactorMaxHpFor(hull),
            ReactorHp = ReactorMaxHpFor(hull),
            ShieldGenMaxHp = ShieldGenMaxHpFor(hull),
            ShieldGenHp = ShieldGenMaxHpFor(hull),
            Order = order,
            IsPlayerControlled = isPlayer,
            EscortTargetId = escortTargetId,
            LinkedHaulerId = linkedHaulerId,
            LinkedPatrolId = linkedPatrolId,
            LinkedPlayerEscortId = linkedPlayerEscortId,
            CarrierParentId = carrierParentId,
            CargoKind = cargoKind,
            CargoQty = cargoQty,
            Turrets = BuildInitialTurrets(hull, angle)
        };
        world.Ships.Add(ship);
        if (team == 0) world.Team0Started++;
        else world.Team1Started++;
        return ship;
    }

    /// <summary>Slice 8: initial turret states with a deterministic broadside
    /// stagger. Non-PD turrets (in hardpoint order) start with cooldown
    /// offsets of 0, 3, 6, 9, 9, ... ticks so a multi-turret broadside
    /// ripples in rolling thunder instead of firing on one tick. PD turrets
    /// stay at 0 so point-defense remains instant.</summary>
    static TurretState[] BuildInitialTurrets(HullDef hull, double angle)
    {
        var turrets = new TurretState[hull.Hardpoints.Length];
        int nonPdIndex = 0;
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            var hp = hull.Hardpoints[i];
            int stagger = hp.WeaponKind == "pd" ? 0 : Math.Min(9, nonPdIndex * 3);
            if (hp.WeaponKind != "pd") nonPdIndex++;
            turrets[i] = new TurretState
            {
                Def = hp,
                MaxHp = TurretMaxHpFor(hp),
                Hp = TurretMaxHpFor(hp),
                AimAngle = angle + hp.NeutralAngle,
                Cooldown = stagger
            };
        }
        return turrets;
    }

    /// <summary>True when <paramref name="attacker"/> sits in <paramref name="target"/>'s
    /// rear flank arc, using exactly the damage-time flank test: the cosine of
    /// (bearing from target to attacker − target heading) must be &lt; −0.35
    /// (i.e. the bearing is more than acos(−0.35) ≈ 1.93 rad / 0.614π from
    /// dead ahead). Shared by HUD telemetry and the +25% flank damage bonus.</summary>
    public static bool IsInRearFlankArc(CombatShip attacker, CombatShip target)
    {
        if (ReferenceEquals(attacker, target)) return false;
        double bearing = Math.Atan2(attacker.Y - target.Y, attacker.X - target.X);
        return Math.Cos(bearing - target.Angle) < -0.35;
    }

    /// <summary>Slice 10: armor quadrant struck by a hit arriving at
    /// <paramref name="hitWorldAngle"/> (world bearing of the hit point
    /// relative to the target). 0=Fore (|rel|&lt;=45°), 1=Starboard
    /// (45°&lt;rel&lt;=135°), 2=Port (-135°&lt;=rel&lt;-45°), 3=Aft (|rel|&gt;135°).</summary>
    public static int GetArmorQuadrant(CombatShip target, double hitWorldAngle)
    {
        double rel = WrapAngle(hitWorldAngle - target.Angle);
        double q = Math.PI / 4.0;
        if (rel >= -q && rel <= q) return 0;
        if (rel > q && rel <= 3.0 * q) return 1;
        if (rel >= -3.0 * q && rel < -q) return 2;
        return 3;
    }

    public static void SyncArmorTotal(CombatShip s) => s.Armor = s.ForeArmor + s.PortArmor + s.StarboardArmor + s.AftArmor;

    /// <summary>Slice 11: choose which broadside a heavy hull presents in
    /// its standoff band. +1 = starboard, -1 = port. Unset ships take the
    /// fresher side (parity tie-break, preserving the historical Id-based
    /// side). Once set, the side only flips when the fresh broadside is
    /// at least 20% of max armor fresher than the exposed one, so a
    /// stripped side is abandoned without flicker.</summary>
    public static int ChooseBroadsideSide(CombatShip s)
    {
        double portFrac = s.PortArmorMax > 0 ? s.PortArmor / s.PortArmorMax : 1.0;
        double starFrac = s.StarboardArmorMax > 0 ? s.StarboardArmor / s.StarboardArmorMax : 1.0;
        if (s.BroadsideSide == 0)
            s.BroadsideSide = starFrac > portFrac ? 1 : starFrac < portFrac ? -1 : (s.Id % 2 == 0 ? -1 : 1);
        else
        {
            double current = s.BroadsideSide > 0 ? starFrac : portFrac;
            double fresh = s.BroadsideSide > 0 ? portFrac : starFrac;
            if (fresh - current >= 0.20) s.BroadsideSide = -s.BroadsideSide;
        }
        return s.BroadsideSide;
    }

    static bool IsCapitalTarget(CombatShip enemy) => enemy.Hull.Role is "cruiser" or "carrier";
    static void SteerToSternPoint(CombatWorld world, CombatShip s, CombatShip enemy, double dist = 210.0)
    {
        double sternX = enemy.X - Math.Cos(enemy.Angle) * dist;
        double sternY = enemy.Y - Math.Sin(enemy.Angle) * dist;
        SteerTowardsAngle(world, s, Math.Atan2(sternY - s.Y, sternX - s.X), thrust: true);
    }

    static void ReconcileQuadrantsFromTotal(CombatShip s)
    {
        double sum = s.ForeArmor + s.PortArmor + s.StarboardArmor + s.AftArmor;
        if (Math.Abs(sum - s.Armor) <= 1e-9) return;
        if (sum > 1e-9)
        {
            double scale = s.Armor / sum;
            s.ForeArmor *= scale; s.PortArmor *= scale; s.StarboardArmor *= scale; s.AftArmor *= scale;
        }
        else
        {
            s.ForeArmor = s.Armor * 0.32; s.PortArmor = s.Armor * 0.26;
            s.StarboardArmor = s.Armor * 0.26; s.AftArmor = s.Armor * 0.16;
        }
    }

    public static double FrontShieldCap(CombatShip s) => s.ShieldFocus switch
    {
        ShieldFocus.Front => s.Hull.MaxShield * 0.70,
        ShieldFocus.Rear => s.Hull.MaxShield * 0.30,
        _ => s.Hull.MaxShield * 0.50,
    };

    public static double RearShieldCap(CombatShip s) => s.Hull.MaxShield - FrontShieldCap(s);

    public static void CycleShieldFocus(CombatShip ship)
    {
        ship.ShieldFocus = ship.ShieldFocus switch
        {
            ShieldFocus.Balanced => ShieldFocus.Front,
            ShieldFocus.Front => ShieldFocus.Rear,
            _ => ShieldFocus.Balanced,
        };
        double total = Math.Clamp(ship.FrontShield + ship.RearShield, 0.0, ship.Hull.MaxShield);
        double frontFrac = ship.ShieldFocus switch { ShieldFocus.Front => 0.70, ShieldFocus.Rear => 0.30, _ => 0.50 };
        double front = Math.Min(FrontShieldCap(ship), total * frontFrac);
        double rear = Math.Min(RearShieldCap(ship), total - front);
        // Preserve total exactly (within caps): any remainder from clamping goes to the other hemisphere.
        if (front + rear < total) front = Math.Min(FrontShieldCap(ship), total - rear);
        if (front + rear < total) rear = Math.Min(RearShieldCap(ship), total - front);
        ship.FrontShield = front;
        ship.RearShield = rear;
    }

    public static void ApplyFittedWeapons(CombatShip ship, IReadOnlyDictionary<int, string> fittedWeapons)
    {
        if (fittedWeapons == null) return;
        foreach (var (idx, weaponId) in fittedWeapons)
        {
            if (idx < 0 || idx >= ship.Turrets.Length) continue;
            var w = WeaponCatalog.TryGet(weaponId);
            if (w == null) continue;
            ship.Turrets[idx] = new TurretState { Def = ship.Turrets[idx].Def.WithWeapon(w), MaxHp = ship.Turrets[idx].MaxHp, Hp = ship.Turrets[idx].Hp, AimAngle = ship.Turrets[idx].AimAngle, HoldFire = ship.Turrets[idx].HoldFire, Cooldown = ship.Turrets[idx].Cooldown, BurstRemaining = ship.Turrets[idx].BurstRemaining, BurstTimer = ship.Turrets[idx].BurstTimer };
        }
    }

    public static void ApplyHullModsToShip(CombatShip ship, IEnumerable<string> mods)
    {
        ship.InstalledHullMods.Clear();
        ship.InstalledHullMods.AddRange(mods);
        if (ship.InstalledHullMods.Contains("heavy_armor"))
        {
            ship.Armor *= 1.35;
            ship.ForeArmor *= 1.35; ship.PortArmor *= 1.35; ship.StarboardArmor *= 1.35; ship.AftArmor *= 1.35;
            ship.ForeArmorMax *= 1.35; ship.PortArmorMax *= 1.35; ship.StarboardArmorMax *= 1.35; ship.AftArmorMax *= 1.35;
        }
    }

    static bool HasHullMod(CombatShip s, string id) => s.InstalledHullMods.Contains(id);
    static double EffectiveHardpointRange(CombatShip s, HardpointDef hp) => hp.Range * (hp.WeaponKind != "pd" && HasHullMod(s, "targeting_core") ? 1.15 : 1.0);
    static int EffectiveBurstCount(CombatShip s, HardpointDef hp) => hp.BurstCount + (hp.WeaponKind == "missile" && HasHullMod(s, "missile_racks") ? 1 : 0);
    static double ThrustMultiplier(CombatShip s) => (HasHullMod(s, "auxiliary_thrusters") ? 1.20 : 1.0) * (HasHullMod(s, "heavy_armor") ? 0.90 : 1.0);
    static double TurnMultiplier(CombatShip s) => HasHullMod(s, "auxiliary_thrusters") ? 1.20 : 1.0;
    static double CoastDrag(CombatShip s) => s.Hull.Mass >= 400 ? 0.985 : 0.95;
    /// <summary>Slice 3: gentle continuous space-drag, mass-scaled. Heavy
    /// hulls barely bleed speed; light hulls bleed noticeably, so coasting
    /// feels inertial rather than arcade-instant. Applied every tick in
    /// Step() regardless of thrust state.</summary>
    static double SpaceDrag(CombatShip s) => s.Hull.Mass >= 400 ? 0.9992 : s.Hull.Mass >= 100 ? 0.9988 : 0.9982;
    /// <summary>Slice 3: rotational damping applied to AngularVel after
    /// steering each tick, so heavy hulls carry momentum into the next
    /// tick while fighters settle quickly.</summary>
    static double AngularDrag(CombatShip s) => s.Hull.Mass >= 400 ? 0.998 : s.Hull.Mass >= 100 ? 0.997 : 0.995;

    public static (double OffsetX, double OffsetY) ComputeFormationOffset(FleetFormation formation, int slotIndex, double wardHeading)
    {
        int side = (slotIndex % 2 == 0) ? -1 : 1;
        int rank = (slotIndex / 2) + 1;
        double localX, localY;
        switch (formation)
        {
            case FleetFormation.Line:
                localX = 0;
                localY = side * 110 * rank;
                break;
            case FleetFormation.Screen:
                localX = 85 - 20 * rank;
                localY = side * 95 * rank;
                break;
            default: // Wedge
                localX = -85 * rank;
                localY = side * 100 * rank;
                break;
        }
        double cos = Math.Cos(wardHeading), sin = Math.Sin(wardHeading);
        return (localX * cos - localY * sin, localX * sin + localY * cos);
    }

    public static void SpawnPlayerEscorts(CombatWorld combat, EconomyWorld economy, CombatShip flagship)
    {
        var player = economy.Player;
        if (player == null) return;
        combat.Team0Formation = Enum.TryParse<FleetFormation>(player.FleetFormation, ignoreCase: true, out var formation) ? formation : FleetFormation.Wedge;
        var escorts = player.Escorts.ToArray();
        for (int i = 0; i < escorts.Length; i++)
        {
            var escort = escorts[i];
            HullDef hull;
            try { hull = HullCatalog.Get(escort.HullId); }
            catch (ArgumentException) { hull = HullCatalog.PatrolFrigate; }
            var (offX, offY) = ComputeFormationOffset(combat.Team0Formation, i, flagship.Angle);
            var parsed = Enum.TryParse<FleetOrder>(escort.DefaultOrder, ignoreCase: true, out var order) ? order : FleetOrder.Escort;
            var ship = SpawnShip(combat, escort.Name, 0, hull.Id, flagship.X + offX, flagship.Y + offY, flagship.Angle,
                parsed, escortTargetId: flagship.Id, linkedPlayerEscortId: escort.Id);
            ship.FormationSlotIndex = i;
            ship.Skills.Gunnery = escort.VeteranRank;
            ship.Skills.Shields = escort.VeteranRank;
            ship.Skills.Helm = escort.VeteranRank;
            ApplyFittedWeapons(ship, escort.FittedWeapons);
            ship.HullHp = Math.Max(1.0, hull.MaxHull * escort.HullFraction);
        }
    }

    public static bool SwitchPlayerShip(CombatWorld world, int shipId)
    {
        var target = world.Ships.FirstOrDefault(s => s.Id == shipId && s.Alive && !s.Retreated && s.Team == 0);
        if (target == null) return false;
        foreach (var s in world.Ships) s.IsPlayerControlled = false;
        target.IsPlayerControlled = true;
        world.Events.Add(new CombatEvent(world.Tick, "ControlSwitch", $"Switched pilot control to {target.Name}."));
        return true;
    }

    public static void SetTeamFocusTarget(CombatWorld world, int team, int? targetShipId)
    {
        if (team != 0) return;
        if (targetShipId == null)
        {
            world.Team0FocusTargetId = null;
            world.Events.Add(new CombatEvent(world.Tick, "focus_target", "Team 0 focus-fire target cleared."));
            return;
        }
        var target = world.Ships.FirstOrDefault(s => s.Id == targetShipId.Value && s.Alive && !s.Retreated && s.Team != 0);
        if (target == null) return;
        world.Team0FocusTargetId = target.Id;
        world.Events.Add(new CombatEvent(world.Tick, "focus_target", $"Team 0 focus-fire target set to {target.Name}."));
    }

    public static void SetTeamRallyPoint(CombatWorld world, int team, double? x, double? y)
    {
        if (team != 0) return;
        if (!x.HasValue || !y.HasValue)
        {
            world.Team0RallyX = null;
            world.Team0RallyY = null;
            return;
        }
        world.Team0RallyX = x.Value;
        world.Team0RallyY = y.Value;
        foreach (var s in world.Ships)
        {
            if (s.Team != 0 || !s.Alive || s.Retreated || s.IsPlayerControlled) continue;
            if (s.Hull.Role == "freighter") continue;
            s.Order = FleetOrder.Hold;
        }
        world.Events.Add(new CombatEvent(world.Tick, "rally_point", $"Team 0 rally point set to ({x.Value:0},{y.Value:0})."));
    }

    public static void IssueTeamOrder(CombatWorld world, int team, FleetOrder order, bool includeFreighters = false)
    {
        if (team == 0 && order != FleetOrder.Hold)
        {
            world.Team0RallyX = null;
            world.Team0RallyY = null;
        }
        foreach (var s in world.Ships)
        {
            if (s.Team != team || !s.Alive || s.Retreated || s.IsPlayerControlled) continue;
            if (!includeFreighters && s.Hull.Role == "freighter") continue;
            s.Order = order;
        }
        world.Events.Add(new CombatEvent(world.Tick, "FleetOrder", $"Team {team} escorts ordered to {order}."));
    }

    public static bool TryCallPlayerQrf(CombatWorld world)
    {
        if (world.Team0QrfCalled || IsBattleOver(world)) return false;
        world.Team0QrfCalled = true;
        CallReinforcements(world, 0, hullId: "interceptor", count: 2, delayTicks: 45);
        return true;
    }

    public static void CallReinforcements(CombatWorld world, int team, string hullId = "interceptor", int count = 2, int delayTicks = 45)
    {
        double spawnX = team == 0 ? -world.BoundaryRadius * 0.72 : world.BoundaryRadius * 0.72;
        double spawnY = (world.NextRand() - 0.5) * 420;
        world.Reinforcements.Add(new ReinforcementWave(
            world.Tick + delayTicks, team, hullId, count, spawnX, spawnY, FleetOrder.Attack,
            team == 0 ? "QRF" : "Raider-Wing"));
        world.Events.Add(new CombatEvent(world.Tick, "ReinforcementsCalled", $"Team {team} called {count}x {hullId} arriving at t={world.Tick + delayTicks}."));
    }

    public static void Step(CombatWorld world, PlayerFlightInput? playerInput = null)
    {
        world.Tick++;

        // 1. Deploy scheduled reinforcement waves
        for (int i = 0; i < world.Reinforcements.Count; i++)
        {
            var wave = world.Reinforcements[i];
            if (wave.Deployed || world.Tick < wave.ArrivalTick) continue;
            wave.Deployed = true;
            double heading = wave.Team == 0 ? 0.0 : Math.PI;
            for (int k = 0; k < wave.Count; k++)
            {
                double offsetY = (k - (wave.Count - 1) * 0.5) * 55;
                SpawnShip(world, $"{wave.Prefix}-{world.NextShipId}", wave.Team, wave.HullId,
                    wave.SpawnX, wave.SpawnY + offsetY, heading, wave.Order);
                world.ReinforcementsArrived++;
            }
            world.Events.Add(new CombatEvent(world.Tick, "ReinforcementsArrived", $"Team {wave.Team} {wave.Count}x {wave.HullId} entered the sector."));
        }

        // 2. Ship movement, shield recharge, heat dissipation, AI & turret firing
        for (int i = 0; i < world.Ships.Count; i++)
        {
            var s = world.Ships[i];
            if (!s.Alive || s.Retreated) continue;

            StepFlux(world, s, s.IsPlayerControlled ? playerInput : null);
            TickSystem(world, s);

            // Recharge directional shields only while raised (not venting/overloaded)
            if (s.ShieldsUp && !s.Venting && !s.IsOverloaded && !s.ShieldGenDisabled)
            {
                double shieldGenFactor = 0.30 + 0.70 * s.ShieldGenIntegrity;
                double frontMult = s.ShieldFocus switch { ShieldFocus.Front => 1.4, ShieldFocus.Rear => 0.6, _ => 1.0 };
                double rearMult = s.ShieldFocus switch { ShieldFocus.Rear => 1.4, ShieldFocus.Front => 0.6, _ => 1.0 };
                s.FrontShield = Math.Min(FrontShieldCap(s), s.FrontShield + s.Hull.ShieldRechargePerTick * shieldGenFactor * frontMult);
                s.RearShield = Math.Min(RearShieldCap(s), s.RearShield + s.Hull.ShieldRechargePerTick * shieldGenFactor * rearMult);
            }
            EmergencyDamageControl(world, s);

            if (s.IsPlayerControlled && playerInput != null)
                StepPlayerShip(world, s, playerInput);
            else
                StepAiShip(world, s);
            // Slice 3: continuous mass-scaled drag (linear + rotational).
            double drag = SpaceDrag(s);
            s.Vx *= drag; s.Vy *= drag;
            s.AngularVel *= AngularDrag(s);
            CheckOverload(world, s);
            SyncHeat(s);

            // Integrate inertial position
            double speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
            double maxSpeed = (s.IsCrippled ? s.Hull.MaxSpeed * 0.80 : s.Hull.MaxSpeed) * EngineSpeedFactor(s);
            if (speed > maxSpeed)
            {
                double scale = maxSpeed / speed;
                s.Vx *= scale;
                s.Vy *= scale;
            }
            s.X += s.Vx * CombatWorld.Dt;
            s.Y += s.Vy * CombatWorld.Dt;

            // Asteroid deflection: push overlapping ships cleanly outside
            // the obstacle and damp/reflect the inward velocity component.
            foreach (var obs in world.Obstacles)
            {
                if (obs.Destroyed) continue;
                double dx = s.X - obs.X, dy = s.Y - obs.Y;
                double minDist = obs.Radius + s.Hull.Radius;
                double d2 = dx * dx + dy * dy;
                if (d2 >= minDist * minDist) continue;
                double d = Math.Sqrt(d2);
                double nx = d > 1e-9 ? dx / d : 1.0;
                double ny = d > 1e-9 ? dy / d : 0.0;
                s.X = obs.X + nx * minDist;
                s.Y = obs.Y + ny * minDist;
                double vn = s.Vx * nx + s.Vy * ny;
                if (vn < 0) { s.Vx -= 1.4 * vn * nx; s.Vy -= 1.4 * vn * ny; }
            }

            // Boundary / Retreat extraction handling
            double distOrigin = Math.Sqrt(s.X * s.X + s.Y * s.Y);
            if (s.Order == FleetOrder.Retreat && distOrigin >= world.BoundaryRadius * 0.88)
            {
                s.Retreated = true;
                world.Events.Add(new CombatEvent(world.Tick, "Retreat", $"{s.Name} extracted safely from the engagement."));
                continue;
            }
            if (world.Mode == CombatMode.Arena && distOrigin > world.BoundaryRadius)
            {
                // Bounded arena softly clamps non-retreating ships back inside the perimeter
                double nx = s.X / distOrigin, ny = s.Y / distOrigin;
                s.X = nx * world.BoundaryRadius;
                s.Y = ny * world.BoundaryRadius;
                s.Vx *= 0.5;
                s.Vy *= 0.5;
            }
        }

        ResolveShipCollisions(world);

        // 2b. Carrier strike-craft launching (max 3 active wings per carrier).
        foreach (var carrier in world.Ships.ToArray())
        {
            if (!carrier.Alive || carrier.Retreated || carrier.Hull.Role != "carrier") continue;
            if (carrier.FighterWingCooldown > 0) { carrier.FighterWingCooldown--; continue; }
            int activeWings = world.Ships.Count(s => s.CarrierParentId == carrier.Id && s.Alive && !s.Retreated);
            if (activeWings >= 3) continue;
            if (!world.Ships.Any(s => s.Team != carrier.Team && s.Alive && !s.Retreated)) continue;
            double flankX = carrier.X - Math.Sin(carrier.Angle) * 40.0;
            double flankY = carrier.Y + Math.Cos(carrier.Angle) * 40.0;
            var wing = SpawnShip(world, $"{carrier.Name} Wing-{activeWings + 1}", carrier.Team, "interceptor",
                flankX, flankY, carrier.Angle, FleetOrder.Intercept, carrierParentId: carrier.Id);
            carrier.FighterWingCooldown = 180;
            world.Events.Add(new CombatEvent(world.Tick, "carrier_launch", $"{carrier.Name} launched {wing.Name}."));
        }

        // 3. Advance projectiles & resolve collisions
        StepProjectiles(world);

        // 4. Age transient beams / impacts (bounded pools)
        for (int i = world.Beams.Count - 1; i >= 0; i--)
        {
            // Turret-anchored tracking: keep continuous beams attached to
            // the firing ship's moving turret barrel.
            var beam = world.Beams[i];
            var source = world.Ships.FirstOrDefault(s => s.Id == beam.SourceShipId && s.Alive && !s.Retreated);
            if (source != null && beam.TurretIndex >= 0 && beam.TurretIndex < source.Turrets.Length)
            {
                var hp = source.Turrets[beam.TurretIndex].Def;
                double cos = Math.Cos(source.Angle), sin = Math.Sin(source.Angle);
                beam.StartX = source.X + hp.LocalX * cos - hp.LocalY * sin;
                beam.StartY = source.Y + hp.LocalX * sin + hp.LocalY * cos;
            }
            beam.RemainingTicks--;
            if (beam.RemainingTicks <= 0) world.Beams.RemoveAt(i);
        }
        for (int i = world.Impacts.Count - 1; i >= 0; i--)
        {
            world.Impacts[i].RemainingTicks--;
            if (world.Impacts[i].RemainingTicks <= 0) world.Impacts.RemoveAt(i);
        }
        while (world.Impacts.Count > 64) world.Impacts.RemoveAt(0);
    }

    static void ResolveShipCollisions(CombatWorld world)
    {
        for (int i = 0; i < world.Ships.Count; i++)
        {
            var a = world.Ships[i];
            if (!a.Alive || a.Retreated) continue;
            for (int j = i + 1; j < world.Ships.Count; j++)
            {
                var b = world.Ships[j];
                if (!b.Alive || b.Retreated) continue;
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double minDist = a.Hull.Radius + b.Hull.Radius;
                double d2 = dx * dx + dy * dy;
                if (d2 >= minDist * minDist || d2 < 1e-12) continue;
                double d = Math.Sqrt(d2);
                double nx = dx / d, ny = dy / d;
                double overlap = minDist - d;
                double invMassA = 1.0 / Math.Max(1.0, a.Hull.Mass);
                double invMassB = 1.0 / Math.Max(1.0, b.Hull.Mass);
                double invSum = invMassA + invMassB;
                a.X -= nx * overlap * (invMassA / invSum);
                a.Y -= ny * overlap * (invMassA / invSum);
                b.X += nx * overlap * (invMassB / invSum);
                b.Y += ny * overlap * (invMassB / invSum);
                double relVn = (b.Vx - a.Vx) * nx + (b.Vy - a.Vy) * ny;
                // Slice 14: mass-scaled kinetic ramming. Hostile ships only,
                // and only above a closing-speed threshold, so gentle
                // jostling never causes friendly fire. Damage to each ship
                // scales with the *other* ship's share of the combined mass:
                // a cruiser crushes a frigate while taking a glancing scrape.
                double closingSpeed = -relVn;
                long ramKey = ((long)Math.Min(a.Id, b.Id) << 32) | (uint)Math.Max(a.Id, b.Id);
                if (a.Team != b.Team && double.IsFinite(closingSpeed) && closingSpeed > 25.0
                    && (!world.LastRamTick.TryGetValue(ramKey, out int lastRam) || world.Tick - lastRam >= 90))
                {
                    world.LastRamTick[ramKey] = world.Tick;
                    double massA = Math.Max(1.0, a.Hull.Mass), massB = Math.Max(1.0, b.Hull.Mass);
                    double dmgToA = Math.Min(40.0, closingSpeed * 0.55 * (massB / (massA + massB)));
                    double dmgToB = Math.Min(40.0, closingSpeed * 0.55 * (massA / (massA + massB)));
                    double contactX = a.X + nx * a.Hull.Radius;
                    double contactY = a.Y + ny * a.Hull.Radius;
                    ApplyDamageAt(world, a, dmgToA, DamageType.Kinetic, contactX, contactY, WeaponArchetype.Autocannon, b.Id, b.Vx - a.Vx, b.Vy - a.Vy);
                    ApplyDamageAt(world, b, dmgToB, DamageType.Kinetic, contactX, contactY, WeaponArchetype.Autocannon, a.Id, a.Vx - b.Vx, a.Vy - b.Vy);
                    var heavy = massA >= massB ? a : b;
                    var light = ReferenceEquals(heavy, a) ? b : a;
                    AddImpact(world, new CombatImpact
                    {
                        X = contactX, Y = contactY, Angle = Math.Atan2(ny, nx),
                        Kind = "ram_impact", DamageType = DamageType.Kinetic,
                        Radius = Math.Max(a.Hull.Radius, b.Hull.Radius), RemainingTicks = 14, MaxTicks = 14,
                        TargetShipId = light.Id
                    });
                    if (Math.Max(dmgToA, dmgToB) >= 12.0)
                        world.Events.Add(new CombatEvent(world.Tick, "ram_impact", $"{heavy.Name} rammed {light.Name}!"));
                }
                if (relVn < 0)
                {
                    double impulse = -relVn * 1.4;
                    a.Vx -= impulse * invMassA / invSum * nx;
                    a.Vy -= impulse * invMassA / invSum * ny;
                    b.Vx += impulse * invMassB / invSum * nx;
                    b.Vy += impulse * invMassB / invSum * ny;
                }
            }
        }
    }

    static void AddImpact(CombatWorld world, CombatImpact impact)
    {
        world.Impacts.Add(impact);
        while (world.Impacts.Count > 64) world.Impacts.RemoveAt(0);
    }

    static void DamageObstacle(CombatWorld world, CombatObstacle obs, double damage, DamageType damageType, double hitX, double hitY)
    {
        if (obs.Destroyed) return;
        obs.Hp -= damage;
        if (obs.Hp > 0) return;
        AddImpact(world, new CombatImpact
        {
            X = obs.X, Y = obs.Y, Angle = Math.Atan2(hitY - obs.Y, hitX - obs.X),
            Kind = "asteroid_shatter", DamageType = damageType, Radius = obs.Radius * 1.4,
            RemainingTicks = 14, MaxTicks = 14
        });
        world.Events.Add(new CombatEvent(world.Tick, "asteroid_shattered", $"Asteroid {obs.Id} shattered."));
    }

    public static CombatOutcome Run(CombatWorld world, int maxTicks)
    {
        for (int i = 0; i < maxTicks; i++)
        {
            Step(world);
            if (IsBattleOver(world) && world.Reinforcements.All(r => r.Deployed))
                break;
        }
        return BuildOutcome(world);
    }

    public static bool IsBattleOver(CombatWorld world)
    {
        bool t0 = world.Ships.Any(s => s.Team == 0 && s.Alive && !s.Retreated);
        bool t1 = world.Ships.Any(s => s.Team == 1 && s.Alive && !s.Retreated);
        return !t0 || !t1;
    }

    // Continuity handoff: apply real destroyed convoy cargo & losses back to EconomyWorld!
    public static int ApplyOutcomeToEconomy(CombatWorld battle, EconomyWorld economy)
    {
        if (battle.OutcomeAppliedToEconomy) return 0;
        int totalDestroyed = 0;
        foreach (var s in battle.Ships)
        {
            if (s.Alive || s.CargoQty <= 0 || !s.CargoKind.HasValue) continue;
            int intercepted = 0;
            if (s.LinkedHaulerId is int hid && hid >= 0 && hid < economy.Haulers.Count)
                intercepted = Simulator.InterceptHauler(economy, hid, $"Destroyed in combat ({battle.ScenarioName})");
            // InterceptHauler returns 0 when the linked hauler had no cargo yet
            // (e.g. still HeadingToPickup) or is unlinked. That combat cargo was
            // never part of the economy ledger, so it must NOT enter
            // DestroyedInTransit (Reconcile would break); record it as an event
            // instead so the loss is visible rather than silently dropped.
            if (intercepted < s.CargoQty)
                economy.Events.Add(new SimEvent(economy.Tick, "CombatCargoLost",
                    $"{s.Name} destroyed with {s.CargoQty - intercepted} {s.CargoKind.Value} not held by any economy hauler."));
            totalDestroyed += Math.Max(intercepted, s.CargoQty);
        }
        // Patrol handoff: destroyed linked patrols leave the economy
        // fleet (fuel conserved in DestroyedInTransit); damaged survivors
        // pay conserved hull-repair credits to the LaborPool.
        foreach (var s in battle.Ships)
        {
            if (!s.LinkedPatrolId.HasValue) continue;
            int pid = s.LinkedPatrolId.Value;
            var patrol = economy.Patrols.FirstOrDefault(p => p.Id == pid)
                ?? (pid >= 0 && pid < economy.Patrols.Count ? economy.Patrols[pid] : null);
            if (patrol == null) continue;
            if (s.Alive)
                patrol.CombatReadiness = Math.Clamp(patrol.CombatReadiness - 0.12, 0.0, 1.0);
            if (!s.Alive && !s.Retreated)
            {
                economy.Inventory.DestroyedInTransit[Commodity.Fuel] += patrol.Fuel;
                economy.Patrols.Remove(patrol);
                economy.PatrolsLost++;
                economy.Events.Add(new SimEvent(economy.Tick, "patrol_lost_in_combat",
                    $"{patrol.Name} ({s.Name}) lost in combat; {patrol.Fuel} Fuel destroyed in transit."));
            }
            else if (s.Alive && s.Hull.MaxHull > 0 && s.HullHp < s.Hull.MaxHull)
            {
                long repairCost = Math.Max(1, (long)Math.Ceiling((1.0 - s.HullHp / s.Hull.MaxHull) * 150.0));
                if (patrol.OwnerFirmId < 0 || patrol.OwnerFirmId >= economy.Firms.Count) continue;
                long amount = Math.Min(economy.GetFirm(patrol.OwnerFirmId).Credits, repairCost);
                if (Simulator.TryTransfer(economy, patrol.OwnerFirmId, EconomyWorld.LaborPoolAccountId, amount, "combat_hull_repair"))
                {
                    economy.CombatRepairCreditsSpent += amount;
                    economy.Events.Add(new SimEvent(economy.Tick, "patrol_repaired",
                        $"{patrol.Name} ({s.Name}) repaired for {amount} cr (hull {s.HullHp}/{s.Hull.MaxHull})."));
                }
            }
        }
        // Slice 16: sync player escort hull/CR back to the economy fleet.
        if (economy.Player != null)
        {
            foreach (var s in battle.Ships)
            {
                if (!s.LinkedPlayerEscortId.HasValue) continue;
                var escort = economy.Player.Escorts.FirstOrDefault(e => e.Id == s.LinkedPlayerEscortId.Value);
                if (escort == null) continue;
                if (!s.Alive && !s.Retreated)
                {
                    economy.Player.Escorts.Remove(escort);
                    economy.Events.Add(new SimEvent(economy.Tick, "player_escort_lost",
                        $"Escort {escort.Name} ({s.Name}) lost in combat."));
                }
                else if (s.Alive)
                {
                    int rankBefore = escort.VeteranRank;
                    escort.Kills += s.BattleKills;
                    escort.BattlesSurvived++;
                    if (escort.VeteranRank > rankBefore)
                    {
                        economy.Events.Add(new SimEvent(economy.Tick, "escort_promoted",
                            $"Escort {escort.Name} promoted to {escort.VeteranLabel} ({escort.Kills} kills, {escort.BattlesSurvived} battles survived)."));
                        string promo = $"{escort.Name} → {escort.VeteranLabel}";
                        if (!battle.PromotedEscorts.Contains(promo))
                            battle.PromotedEscorts.Add(promo);
                    }
                    escort.HullFraction = Math.Clamp(s.Hull.MaxHull > 0 ? s.HullHp / s.Hull.MaxHull : 1.0, 0.05, 1.0);
                    escort.CombatReadiness = Math.Max(0.0, escort.CombatReadiness - 0.12);
                }
            }
        }
        // Slice 10: player CR decay and conserved post-battle salvage.
        if (battle.Ships.Any(s => s.IsPlayerControlled) && economy.Player != null)
        {
            var player = economy.Player;
            int destroyedEnemies = battle.Ships.Count(s => s.Team == 1 && !s.Alive && !s.Retreated);
            player.EnemiesDestroyed += destroyedEnemies;
            if (destroyedEnemies > 0 && battle.Ships.Any(s => s.Team == 0 && s.Alive && !s.Retreated) && !battle.Ships.Any(s => s.Team == 1 && s.Alive && !s.Retreated))
                player.BattlesWon++;
            if (destroyedEnemies > 0)
            {
                player.CombatXp += destroyedEnemies * 50;
                int earned = player.CombatXp / 100;
                if (earned > player.TotalSkillPointsEarned)
                {
                    int delta = earned - player.TotalSkillPointsEarned;
                    player.UnspentSkillPoints += delta;
                    player.TotalSkillPointsEarned = earned;
                    economy.Events.Add(new SimEvent(economy.Tick, "captain_level_up",
                        $"Captain earned {delta} skill point(s) at {player.CombatXp} combat XP ({player.UnspentSkillPoints} unspent)."));
                }
            }
            player.CombatReadiness = Math.Clamp(player.CombatReadiness - 0.15, 0.0, 1.0);
            foreach (var s in battle.Ships)
            {
                if (s.Team != 1 || s.Alive || s.Retreated) continue;
                // Deterministic per-wreck yield, bounded by free cargo
                // space (Fuel by tank room). Only units actually taken
                // enter the hold and the Salvaged ledger, so Reconcile
                // stays exact; overflow is lost, never conjured.
                int metal = Math.Min(2, player.CargoFree);
                if (metal > 0)
                {
                    player.Cargo[Commodity.Metal] = player.GetCargo(Commodity.Metal) + metal;
                    economy.Inventory.Salvaged[Commodity.Metal] += metal;
                    economy.TotalSalvageUnitsRecovered += metal;
                }
                int fuel = Math.Min(2, player.FuelCapacity - player.Fuel);
                if (fuel > 0)
                {
                    player.Fuel += fuel;
                    economy.Inventory.Salvaged[Commodity.Fuel] += fuel;
                    economy.TotalSalvageUnitsRecovered += fuel;
                }
                int supplies = Math.Min(1, player.CargoFree);
                if (supplies > 0)
                {
                    player.Cargo[Commodity.Supplies] = player.GetCargo(Commodity.Supplies) + supplies;
                    economy.Inventory.Salvaged[Commodity.Supplies] += supplies;
                    economy.TotalSalvageUnitsRecovered += supplies;
                }
                economy.Events.Add(new SimEvent(economy.Tick, "salvage_recovered",
                    $"Salvaged {s.Name}: {metal} Metal, {fuel} Fuel, {supplies} Supplies."));
            }
        }
        EconomyChecks.Reconcile(economy);
        battle.OutcomeAppliedToEconomy = true;
        return totalDestroyed;
    }

    public static CombatOutcome BuildOutcome(CombatWorld world)
    {
        int t0Alive = world.Ships.Count(s => s.Team == 0 && s.Alive && !s.Retreated);
        int t1Alive = world.Ships.Count(s => s.Team == 1 && s.Alive && !s.Retreated);
        int t0Ret = world.Ships.Count(s => s.Team == 0 && s.Retreated);
        int t1Ret = world.Ships.Count(s => s.Team == 1 && s.Retreated);
        int t0Lost = world.Ships.Count(s => s.Team == 0 && !s.Alive);
        int t1Lost = world.Ships.Count(s => s.Team == 1 && !s.Alive);
        int cargoLost = world.Ships.Where(s => !s.Alive).Sum(s => s.CargoQty);

        var hashInput = new StringBuilder();
        hashInput.Append($"{world.Tick}|{t0Alive}|{t1Alive}|{t0Lost}|{t1Lost}|{t0Ret}|{t1Ret}|{world.ShotsFired}|{world.MissilesIntercepted}|");
        foreach (var s in world.Ships)
            hashInput.Append($"{s.Id}:{s.Alive}:{s.Retreated}:{(int)Math.Round(s.X)}:{(int)Math.Round(s.Y)}:{(int)Math.Round(s.HullHp)};");
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashInput.ToString())))[..12];

        return new CombatOutcome(
            Scenario: world.ScenarioName,
            Mode: world.Mode.ToString(),
            Seed: world.Seed,
            Ticks: world.Tick,
            Team0Started: world.Team0Started,
            Team1Started: world.Team1Started,
            Team0Alive: t0Alive,
            Team1Alive: t1Alive,
            Team0Lost: t0Lost,
            Team1Lost: t1Lost,
            Team0Retreated: t0Ret,
            Team1Retreated: t1Ret,
            ShotsFired: world.ShotsFired,
            MissilesIntercepted: world.MissilesIntercepted,
            TotalDamageDealt: Math.Round(world.TotalDamageDealt, 1),
            CargoLostUnits: cargoLost,
            ReinforcementsArrived: world.ReinforcementsArrived,
            IsOver: IsBattleOver(world),
            OutcomeHash: hash);
    }

    public static bool TryActivateSystem(CombatWorld world, CombatShip ship)
    {
        if (ship.Hull.ShipSystem == ShipSystemKind.None || ship.IsSystemActive
            || ship.SystemCooldownRemaining > 0 || ship.IsOverloaded || ship.Venting)
            return false;
        ship.SystemActiveTicks = ship.Hull.SystemDurationTicks;
        ship.SystemCooldownRemaining = ship.Hull.SystemDurationTicks + ship.Hull.SystemCooldownTicks;
        ship.SoftFlux += ship.Hull.SystemFluxCost;
        world.SystemsActivated++;
        world.Events.Add(new CombatEvent(world.Tick, "ship_system", $"{ship.Name} activated {ship.Hull.ShipSystem}."));
        if (ship.Hull.ShipSystem == ShipSystemKind.FlareLauncher)
        {
            AddImpact(world, new CombatImpact
            {
                X = ship.X, Y = ship.Y, Angle = ship.Angle,
                Kind = "flare_burst", DamageType = DamageType.Fragmentation,
                Radius = 26, RemainingTicks = 12, MaxTicks = 12, TargetShipId = ship.Id
            });
            int intercepted = 0;
            foreach (var pr in world.Projectiles)
            {
                if (intercepted >= 3 || !pr.Active || pr.Team == ship.Team || pr.Kind != "missile") continue;
                double dx = pr.X - ship.X, dy = pr.Y - ship.Y;
                if (dx * dx + dy * dy <= 260.0 * 260.0)
                {
                    pr.Active = false;
                    world.MissilesIntercepted++;
                    intercepted++;
                }
            }
        }
        return true;
    }

    static void TickSystem(CombatWorld world, CombatShip s)
    {
        if (s.IsOverloaded) s.SystemActiveTicks = 0;
        if (s.SystemActiveTicks > 0) s.SystemActiveTicks--;
        if (s.SystemCooldownRemaining > 0) s.SystemCooldownRemaining--;
        if (s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.PhaseCloak)
            s.ShieldsUp = false;
    }

    static bool ShouldAiActivateSystem(CombatWorld world, CombatShip s)
    {
        return s.Hull.ShipSystem switch
        {
            ShipSystemKind.FlareLauncher => HasHostileProjectileWithin(world, s, 220, "missile"),
            ShipSystemKind.FortressShield => s.ShieldsUp && s.TotalFlux > 0.35 * s.Hull.MaxFlux && HasCloseProjectile(world, s, 150),
            ShipSystemKind.PhaseCloak => s.TotalFlux < 0.70 * s.Hull.MaxFlux && HasCloseProjectile(world, s, 80),
            ShipSystemKind.BurnDrive => s.Order == FleetOrder.Retreat || (FindNearestEnemy(world, s) is { } e && Dist(s.X, s.Y, e.X, e.Y) > 450),
            _ => false
        };
    }

    static bool HasHostileProjectileWithin(CombatWorld world, CombatShip s, double range, string? kind)
    {
        foreach (var pr in world.Projectiles)
        {
            if (!pr.Active || pr.Team == s.Team || (kind != null && pr.Kind != kind)) continue;
            double dx = pr.X - s.X, dy = pr.Y - s.Y;
            if (dx * dx + dy * dy <= range * range) return true;
        }
        return false;
    }

    static void StartVent(CombatWorld world, CombatShip s)
    {
        s.Venting = true;
        s.ShieldsUp = false;
        world.VentsPerformed++;
    }

    static void CheckOverload(CombatWorld world, CombatShip s)
    {
        if (s.IsOverloaded || s.TotalFlux < s.Hull.MaxFlux) return;
        s.OverloadTicks = 90;
        s.ShieldsUp = false;
        s.Venting = false;
        world.OverloadsTriggered++;
        world.Events.Add(new CombatEvent(world.Tick, "overload", $"{s.Name} overloaded at {Math.Round(s.TotalFlux, 1)}/{s.Hull.MaxFlux} flux."));
        // Phase 42: proximity EMP discharge on overload entry only (guard above).
        const double empRadius = 95.0;
        foreach (var other in world.Ships)
        {
            if (ReferenceEquals(other, s) || !other.Alive || other.Retreated || other.IsOverloaded) continue;
            if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
            double dx = other.X - s.X, dy = other.Y - s.Y;
            if (dx * dx + dy * dy > empRadius * empRadius) continue;
            other.SoftFlux += 18.0;
        }
        AddImpact(world, new CombatImpact
        {
            X = s.X, Y = s.Y, Angle = s.Angle,
            Kind = "emp_discharge", DamageType = DamageType.Energy,
            Radius = empRadius, RemainingTicks = 12, MaxTicks = 12, TargetShipId = s.Id
        });
        SyncHeat(s);
    }

    static void SyncHeat(CombatShip s)
    {
        s.Heat = s.Hull.MaxFlux > 0 ? (s.TotalFlux / s.Hull.MaxFlux) * s.Hull.MaxHeat : 0;
        s.Overheated = s.IsOverloaded;
    }

    static bool HasCloseProjectile(CombatWorld world, CombatShip s, double range)
    {
        foreach (var pr in world.Projectiles)
        {
            if (!pr.Active || pr.Team == s.Team) continue;
            double dx = pr.X - s.X, dy = pr.Y - s.Y;
            if (dx * dx + dy * dy <= range * range) return true;
        }
        return false;
    }

    static void StepFlux(CombatWorld world, CombatShip s, PlayerFlightInput? playerInput)
    {
        // Player vent / shield toggle
        if (playerInput != null)
        {
            if (playerInput.Vent && s.TotalFlux > 0 && !s.IsOverloaded && !s.Venting)
                StartVent(world, s);
            if (playerInput.ToggleShield && !s.Venting && !s.IsOverloaded)
                s.ShieldsUp = !s.ShieldsUp;
        }
        else if (!s.IsPlayerControlled)
        {
            // AI flux management
            if (!s.Venting && !s.IsOverloaded && s.TotalFlux >= 0.80 * s.Hull.MaxFlux)
                StartVent(world, s);
            else if (!s.Venting && !s.IsOverloaded && s.ShieldsUp && s.HardFlux >= 0.65 * s.Hull.MaxFlux && !HasCloseProjectile(world, s, 120))
                s.ShieldsUp = false;
            else if (!s.Venting && !s.IsOverloaded && !s.ShieldsUp && s.HardFlux < 0.30 * s.Hull.MaxFlux)
                s.ShieldsUp = true;
        }

        if (s.IsOverloaded)
        {
            s.OverloadTicks--;
            // Shields forced down; bleed both flux types at normal rate so recovery is possible.
            double amount = EffectiveFluxDissipation(s) * CombatWorld.Dt;
            double fromHard = Math.Min(s.HardFlux, amount);
            s.HardFlux -= fromHard;
            s.SoftFlux = Math.Max(0, s.SoftFlux - (amount - fromHard));
            if (s.OverloadTicks <= 0)
            {
                s.OverloadTicks = 0;
                s.ShieldsUp = true;
            }
            SyncHeat(s);
            return;
        }

        if (s.Venting)
        {
            double amount = 2.0 * EffectiveFluxDissipation(s) * CombatWorld.Dt;
            double fromHard = Math.Min(s.HardFlux, amount);
            s.HardFlux -= fromHard;
            s.SoftFlux = Math.Max(0, s.SoftFlux - (amount - fromHard));
            if (s.TotalFlux <= 0)
            {
                s.Venting = false;
                s.ShieldsUp = true;
                if (!s.ShieldGenDisabled)
                {
                    // Phase 74: vent-complete shield recovery reward (+15% of MaxShield, split by focus, clamped to caps).
                    double frontFrac = s.ShieldFocus switch { ShieldFocus.Front => 0.70, ShieldFocus.Rear => 0.30, _ => 0.50 };
                    double bonus = s.Hull.MaxShield * 0.15;
                    s.FrontShield = Math.Min(FrontShieldCap(s), s.FrontShield + bonus * frontFrac);
                    s.RearShield = Math.Min(RearShieldCap(s), s.RearShield + bonus * (1.0 - frontFrac));
                }
            }
            SyncHeat(s);
            return;
        }

        if (s.ShieldsUp) s.SoftFlux += s.Hull.ShieldUpkeep * CombatWorld.Dt;
        double diss = EffectiveFluxDissipation(s) * CombatWorld.Dt;
        s.SoftFlux = Math.Max(0, s.SoftFlux - diss);
        if (!s.ShieldsUp) s.HardFlux = Math.Max(0, s.HardFlux - diss);
        CheckOverload(world, s);
        SyncHeat(s);
    }

    static double EffectiveFluxDissipation(CombatShip s) =>
        s.Hull.FluxDissipation * (1.0 + 0.10 * Math.Clamp(s.Skills.Shields, 0, 3)) * (HasHullMod(s, "flux_distributor") ? 1.20 : 1.0) * (0.40 + 0.60 * s.ReactorIntegrity);

    static void EmergencyDamageControl(CombatWorld world, CombatShip s)
    {
        if (!s.Alive || s.Retreated) return;
        bool quiet = world.Tick - s.LastHullHitTick >= 90;
        if (!quiet && !s.Venting) return;
        double ratePerTick = (s.Venting ? 0.04 : 0.02) / 30.0; // ~2%/s, 2x while venting
        if (s.EngineHp < s.EngineMaxHp)
        {
            double prev = s.EngineHp;
            s.EngineHp = Math.Min(s.EngineMaxHp, s.EngineHp + ratePerTick * s.EngineMaxHp);
            if (prev <= 0.25 * s.EngineMaxHp && s.EngineHp > 0.25 * s.EngineMaxHp)
            { world.SubsystemsRepairedCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_repaired", $"{s.Name}: Engines restored!")); }
        }
        if (s.ReactorMaxHp > 0 && s.ReactorHp < s.ReactorMaxHp)
        {
            double prev = s.ReactorHp;
            s.ReactorHp = Math.Min(s.ReactorMaxHp, s.ReactorHp + ratePerTick * s.ReactorMaxHp);
            if (prev <= 0.25 * s.ReactorMaxHp && s.ReactorHp > 0.25 * s.ReactorMaxHp)
            { world.SubsystemsRepairedCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_repaired", $"{s.Name}: Reactor restored!")); }
        }
        if (s.ShieldGenMaxHp > 0 && s.ShieldGenHp < s.ShieldGenMaxHp)
        {
            double prev = s.ShieldGenHp;
            s.ShieldGenHp = Math.Min(s.ShieldGenMaxHp, s.ShieldGenHp + ratePerTick * s.ShieldGenMaxHp);
            if (prev <= 0.25 * s.ShieldGenMaxHp && s.ShieldGenHp > 0.25 * s.ShieldGenMaxHp)
            { world.SubsystemsRepairedCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_repaired", $"{s.Name}: Shield generator restored!")); }
        }
        foreach (var t in s.Turrets)
        {
            if (t.Hp >= t.MaxHp) continue;
            double prev = t.Hp;
            t.Hp = Math.Min(t.MaxHp, t.Hp + ratePerTick * t.MaxHp);
            if (prev <= 0.25 * t.MaxHp && t.Hp > 0.25 * t.MaxHp)
            { world.SubsystemsRepairedCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_repaired", $"{t.Def.Name} back online!")); }
        }
    }

    static void StepPlayerShip(CombatWorld world, CombatShip s, PlayerFlightInput inp)
    {
        if (inp.ActivateSystem) TryActivateSystem(world, s);
        double helmFactor = 1.0 + 0.10 * Math.Clamp(s.Skills.Helm, 0, 3);
        double maxTurnRate = s.Hull.TurnRate * helmFactor * TurnMultiplier(s) * EngineTurnFactor(s);
        double turnAccel = s.Hull.TurnAccel * helmFactor * TurnMultiplier(s) * EngineTurnFactor(s);
        if (inp.TurnLeft || inp.TurnRight)
        {
            double desired = (inp.TurnLeft ? -1.0 : 1.0) * maxTurnRate;
            s.AngularVel = Math.Clamp(s.AngularVel + Math.Sign(desired - s.AngularVel) * turnAccel * CombatWorld.Dt, -maxTurnRate, maxTurnRate);
            if (Math.Abs(desired - s.AngularVel) <= turnAccel * CombatWorld.Dt) s.AngularVel = desired;
        }
        else
        {
            double step = turnAccel * CombatWorld.Dt;
            s.AngularVel = Math.Abs(s.AngularVel) <= step ? 0.0 : s.AngularVel - Math.Sign(s.AngularVel) * step;
        }
        s.Angle = WrapAngle(s.Angle + s.AngularVel * CombatWorld.Dt);
        s.Thrusting = inp.Thrust;
        if (inp.Thrust)
        {
            double accel = s.Hull.Accel * helmFactor * ThrustMultiplier(s) * (s.IsOverloaded ? 0.5 : 1.0) * (s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive ? 2.2 : 1.0) * (s.IsCrippled ? 0.80 : 1.0) * EngineSpeedFactor(s);
            s.Vx += Math.Cos(s.Angle) * accel * CombatWorld.Dt;
            s.Vy += Math.Sin(s.Angle) * accel * CombatWorld.Dt;
        }
        if (inp.Brake)
        {
            s.Vx *= 0.90;
            s.Vy *= 0.90;
        }

        CombatShip? target = null;
        if (s.LockedTargetId is int lid)
        {
            var locked = world.Ships.FirstOrDefault(x => x.Id == lid && x.Alive && !x.Retreated && x.Team != s.Team);
            if (locked != null) target = locked;
        }
        target ??= FindNearestEnemy(world, s);
        FireTurrets(world, s, target, manualPrimaryFire: inp.Fire, autofire: inp.Autofire);
    }

    static void StepAiShip(CombatWorld world, CombatShip s)
    {
        if (world.Team0AutoRetreatCrippled && s.Team == 0 && !s.IsPlayerControlled && s.Order != FleetOrder.Retreat && s.Hull.MaxHull > 0 && s.HullHp < s.Hull.MaxHull * 0.20)
        {
            s.Order = FleetOrder.Retreat;
            world.Events.Add(new CombatEvent(world.Tick, "emergency_retreat", $"{s.Name} disengaging at critical hull ({Math.Round(s.HullHp / s.Hull.MaxHull * 100)}%)."));
        }
        if (ShouldAiActivateSystem(world, s)) TryActivateSystem(world, s);
        s.Thrusting = false;
        var enemy = FindNearestEnemy(world, s);
        bool hasNonPd = s.Turrets.Any(t => t.Def.WeaponKind != "pd");
        if (hasNonPd && s.Turrets.Where(t => t.Def.WeaponKind != "pd").All(t => t.Disabled) && s.Order != FleetOrder.Retreat)
        {
            s.Order = FleetOrder.Retreat;
            world.Events.Add(new CombatEvent(world.Tick, "emergency_retreat", $"{s.Name} disengaging: all non-PD turrets offline."));
        }
        if (s.EnginesDisabled && s.Order != FleetOrder.Retreat)
        {
            var lastStandTarget = PickTarget(world, s) ?? enemy;
            if (lastStandTarget != null)
                SteerTowardsAngle(world, s, Math.Atan2(lastStandTarget.Y - s.Y, lastStandTarget.X - s.X), thrust: false);
            FireTurrets(world, s, lastStandTarget, manualPrimaryFire: null);
            return;
        }

        if (s.Order == FleetOrder.Retreat)
        {
            double escapeAngle = s.Team == 0 ? Math.PI : 0.0;
            if (Math.Abs(s.X) + Math.Abs(s.Y) > 20) escapeAngle = Math.Atan2(s.Y, s.X);
            SteerTowardsAngle(world, s, escapeAngle, thrust: true);
            FireTurrets(world, s, enemy, manualPrimaryFire: null);
            return;
        }

        if (s.Order == FleetOrder.Escort && s.EscortTargetId is int eid)
        {
            var ward = world.Ships.FirstOrDefault(x => x.Id == eid && x.Alive && !x.Retreated);
            if (ward != null && s.Team == 0 && s.FormationSlotIndex >= 0)
            {
                var (offX, offY) = ComputeFormationOffset(world.Team0Formation, s.FormationSlotIndex, ward.Angle);
                double slotX = ward.X + offX, slotY = ward.Y + offY;
                if (Dist(s.X, s.Y, slotX, slotY) > 45.0)
                {
                    SteerTowardsAngle(world, s, Math.Atan2(slotY - s.Y, slotX - s.X), thrust: true);
                }
                else if (enemy != null && Dist(s.X, s.Y, enemy.X, enemy.Y) < 520)
                {
                    SteerTowardsAngle(world, s, Math.Atan2(enemy.Y - s.Y, enemy.X - s.X), thrust: false);
                }
                else
                {
                    SteerTowardsAngle(world, s, ward.Angle, thrust: false);
                    s.Vx *= CoastDrag(s);
                    s.Vy *= CoastDrag(s);
                }
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }
            if (ward != null)
            {
                double distWard = Dist(s.X, s.Y, ward.X, ward.Y);
                if (distWard > 150)
                {
                    SteerTowardsAngle(world, s, Math.Atan2(ward.Y - s.Y, ward.X - s.X), thrust: true);
                }
                else if (enemy != null && Dist(s.X, s.Y, enemy.X, enemy.Y) < 520)
                {
                    SteerTowardsAngle(world, s, Math.Atan2(enemy.Y - s.Y, enemy.X - s.X), thrust: Dist(s.X, s.Y, enemy.X, enemy.Y) > 190);
                }
                else
                {
                    s.Vx *= CoastDrag(s);
                    s.Vy *= CoastDrag(s);
                }
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }
        }

        if (s.Order == FleetOrder.Hold)
        {
            if (s.Team == 0 && world.Team0RallyX is double rx && world.Team0RallyY is double ry)
            {
                double dx = rx - s.X, dy = ry - s.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > 110.0)
                    SteerTowardsAngle(world, s, Math.Atan2(dy, dx), thrust: true);
                else
                {
                    s.Vx *= 0.92;
                    s.Vy *= 0.92;
                    if (enemy != null) SteerTowardsAngle(world, s, Math.Atan2(enemy.Y - s.Y, enemy.X - s.X), thrust: false);
                }
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }
            s.Vx *= 0.92;
            s.Vy *= 0.92;
            if (enemy != null) SteerTowardsAngle(world, s, Math.Atan2(enemy.Y - s.Y, enemy.X - s.X), thrust: false);
            FireTurrets(world, s, enemy, manualPrimaryFire: null);
            return;
        }

        if (s.Order == FleetOrder.Flank)
        {
            var flankTarget = PickTarget(world, s);
            if (flankTarget != null && IsCapitalTarget(flankTarget))
            {
                // Slice 11: hunt the stern / aft quadrant of capital hulls.
                SteerToSternPoint(world, s, flankTarget);
            }
            else if (flankTarget != null)
            {
                double dx = flankTarget.X - s.X, dy = flankTarget.Y - s.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                double desired = 0.70 * EffectiveWeaponRange(s);
                if (d < 1e-6)
                {
                    SteerTowardsAngle(world, s, Math.PI / 2, thrust: true);
                }
                else
                {
                    double rx = dx / d, ry = dy / d; // unit vector ship -> target
                    // Tangential (CCW) orbital vector plus radial distance maintenance:
                    // too far -> steer inward, too close -> steer outward.
                    double tx = ry, ty = -rx; // CCW tangential vector
                    double radialCorrection = Math.Clamp((d - desired) / Math.Max(desired, 1.0), -1.0, 1.0);
                    double heading = Math.Atan2(ty + ry * radialCorrection, tx + rx * radialCorrection);
                    SteerTowardsAngle(world, s, heading, thrust: true);
                }
            }
            else { s.Vx *= CoastDrag(s); s.Vy *= CoastDrag(s); }
            FireTurrets(world, s, flankTarget, manualPrimaryFire: null);
            return;
        }

        if (s.Order == FleetOrder.Intercept)
        {
            var interceptTarget = PickTarget(world, s);
            if (interceptTarget != null)
                SteerTowardsAngle(world, s, Math.Atan2(interceptTarget.Y - s.Y, interceptTarget.X - s.X), thrust: true);
            else { s.Vx *= CoastDrag(s); s.Vy *= CoastDrag(s); }
            FireTurrets(world, s, interceptTarget, manualPrimaryFire: null);
            return;
        }

        // Default Attack AI: role-separated naval doctrine (Phase W3).
        // Primary target from role-based PickTarget; nearest threat drives
        // defensive kiting for carriers and frigates.
        var threat = FindNearestEnemy(world, s);
        double nearestThreatDist = threat == null ? double.PositiveInfinity : Dist(s.X, s.Y, threat.X, threat.Y);
        enemy = PickTarget(world, s);
        if (enemy != null)
        {
            double dx = enemy.X - s.X, dy = enemy.Y - s.Y;
            double rawD = Math.Sqrt(dx * dx + dy * dy);
            double toEnemy = Math.Atan2(dy, dx);
            double side = (s.Id % 2 == 0) ? 1.0 : -1.0;
            if (s.Doctrine == AiDoctrine.Flanker) side = -side;

            // Self-preservation: break off when hurt, flux-heavy, or locally
            // outnumbered (Aggressive ships press on regardless). Hysteresis
            // via BreakOffUntilTick prevents re-engage flicker. Critical
            // hull (<15%) converts to a full Retreat order.
            bool breakingOff = world.Tick < s.BreakOffUntilTick;
            if (!breakingOff && s.Doctrine != AiDoctrine.Aggressive && s.Hull.MaxHull > 0)
            {
                double hullFrac = s.HullHp / s.Hull.MaxHull;
                double shieldFrac = s.Hull.MaxShield > 0 ? (s.FrontShield + s.RearShield) / s.Hull.MaxShield : 1.0;
                int foesNear = 0, alliesNear = 0;
                foreach (var o in world.Ships)
                {
                    if (!o.Alive || o.Retreated) continue;
                    if (Dist(s.X, s.Y, o.X, o.Y) > 520) continue;
                    if (o.Team == s.Team) alliesNear++; else foesNear++;
                }
                bool outnumbered = foesNear > alliesNear * 1.5;
                bool hurt = s.Doctrine == AiDoctrine.Cautious
                    ? hullFrac < 0.85 || shieldFrac < 0.55 || s.HardFlux > s.Hull.MaxFlux * 0.55
                    : hullFrac < 0.70 || shieldFrac < 0.40 || s.HardFlux > s.Hull.MaxFlux * 0.70;
                if (((hurt && threat != null && nearestThreatDist < 420) || (outnumbered && hurt))
                    && hullFrac < s.LastBreakOffHullFrac - 0.10)
                {
                    s.LastBreakOffHullFrac = hullFrac;
                    s.BreakOffUntilTick = world.Tick + (s.Doctrine == AiDoctrine.Cautious ? 150 : 90);
                    breakingOff = true;
                    world.Events.Add(new CombatEvent(world.Tick, "break_off", $"{s.Name} ({s.Doctrine}) breaking off to recover."));
                }
            }
            if (s.Doctrine == AiDoctrine.Cautious && s.Hull.MaxHull > 0 && s.HullHp < s.Hull.MaxHull * 0.15 && s.Order != FleetOrder.Retreat)
            {
                s.Order = FleetOrder.Retreat;
                world.Events.Add(new CombatEvent(world.Tick, "emergency_retreat", $"{s.Name} disengaging at critical hull ({Math.Round(s.HullHp / s.Hull.MaxHull * 100)}%)."));
                SteerTowardsAngle(world, s, Math.Atan2(s.Y, s.X), thrust: true);
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }
            if (breakingOff && threat != null)
            {
                // Near the arena rim, fleeing radially outward would clamp
                // and stall; break off tangentially instead so the ship
                // recovers inside the arena. SteerTowardsAngle still
                // biases around asteroids on the chosen heading.
                double rimDist = Math.Sqrt(s.X * s.X + s.Y * s.Y);
                if (world.Mode == CombatMode.Arena && rimDist > world.BoundaryRadius * 0.80)
                    SteerTowardsAngle(world, s, Math.Atan2(s.Y, s.X) + Math.PI * 0.5 * side, thrust: true);
                else
                    SteerTowardsAngle(world, s, Math.Atan2(s.Y - threat.Y, s.X - threat.X), thrust: true);
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }

            // Slice 11: flankers hunt the stern / aft quadrant of capital
            // hulls (behind enemy.Angle + PI) instead of circling blindly.
            if (s.Doctrine == AiDoctrine.Flanker && IsCapitalTarget(enemy))
            {
                SteerToSternPoint(world, s, enemy);
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }

            // Opening approach (first 5s): angle toward the enemy centroid
            // instead of charging head-on, so fleets meet at an angle and
            // flankers/snipers take up their geometry before weapons range.
            if (world.Tick < 150 && rawD > EffectiveWeaponRange(s) * 0.9)
            {
                double cx = 0, cy = 0; int n = 0;
                foreach (var o in world.Ships)
                    if (o.Alive && !o.Retreated && o.Team != s.Team) { cx += o.X; cy += o.Y; n++; }
                if (n > 0)
                {
                    double baseAngle = Math.Atan2(cy / n - s.Y, cx / n - s.X);
                    double lateral = s.Doctrine switch { AiDoctrine.Aggressive => 0.15, AiDoctrine.Cautious => 0.50, AiDoctrine.Flanker => 0.85, AiDoctrine.Sniper => 0.25, _ => 0.35 };
                    SteerTowardsAngle(world, s, baseAngle + lateral * side, thrust: true);
                    FireTurrets(world, s, enemy, manualPrimaryFire: null);
                    return;
                }
            }

            // Sniper: hold at max weapon range, never close inside 55% of it.
            if (s.Doctrine == AiDoctrine.Sniper)
            {
                double maxRange = EffectiveWeaponRange(s);
                if (rawD > maxRange * 0.92) SteerTowardsAngle(world, s, toEnemy, thrust: true);
                else if (rawD < maxRange * 0.55) SteerTowardsAngle(world, s, toEnemy + Math.PI * 0.85 * side, thrust: true);
                else { SteerTowardsAngle(world, s, toEnemy, thrust: false); s.Vx *= CoastDrag(s); s.Vy *= CoastDrag(s); }
                FireTurrets(world, s, enemy, manualPrimaryFire: null);
                return;
            }

            // Doctrine standoff scaling: Aggressive closes to ~75% of the
            // role band, Cautious holds ~125%, Flanker ~90%.
            double d = rawD * (s.Doctrine switch { AiDoctrine.Aggressive => 1.33, AiDoctrine.Cautious => 0.80, AiDoctrine.Flanker => 1.11, _ => 1.0 });
            switch (s.Hull.Role)
            {
                case "carrier":
                    // Backline flagship anchor: broadside band 500u..680u
                    // (exit >760u, hysteresis via InStandoffBand). Kite
                    // slowly away from any threat inside 400u, advance
                    // deliberately beyond the band, otherwise hold the
                    // line at a broadside angle with gentle coasting drag.
                    if (threat != null && nearestThreatDist < 400)
                    {
                        s.InStandoffBand = false;
                        SteerTowardsAngle(world, s, Math.Atan2(s.Y - threat.Y, s.X - threat.X), thrust: true);
                    }
                    else if (!s.InStandoffBand && d <= 680) s.InStandoffBand = true;
                    else if (s.InStandoffBand && d > 760) s.InStandoffBand = false;
                    if (s.InStandoffBand)
                    {
                        // Slice 11: present the fresher broadside (starboard
                        // = enemy bearing +45..135deg relative to heading).
                        SteerTowardsAngle(world, s, toEnemy - 1.15 * ChooseBroadsideSide(s), thrust: false);
                        s.Vx *= CoastDrag(s);
                        s.Vy *= CoastDrag(s);
                    }
                    else
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    break;
                case "cruiser":
                    // Heavy artillery line-of-battle: broadside band
                    // 360u..580u (exit <320u or >620u, hysteresis via
                    // InStandoffBand). Advance beyond the band, angled
                    // withdrawal inside it, otherwise hold the line at a
                    // broadside angle with gentle coasting drag.
                    if (!s.InStandoffBand && d >= 360 && d <= 580) s.InStandoffBand = true;
                    else if (s.InStandoffBand && (d < 320 || d > 620)) s.InStandoffBand = false;
                    if (s.InStandoffBand)
                    {
                        // Slice 11: present the fresher broadside.
                        SteerTowardsAngle(world, s, toEnemy - 1.05 * ChooseBroadsideSide(s), thrust: false);
                        s.Vx *= CoastDrag(s);
                        s.Vy *= CoastDrag(s);
                    }
                    else if (d < 320)
                        SteerTowardsAngle(world, s, toEnemy + Math.PI * 0.72 * side, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    break;
                case "destroyer":
                    // Aggressive mid-range striker: standoff 280u..420u.
                    if (d > 380)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy + 0.35 * side, thrust: true);
                    break;
                case "frigate":
                    // Fast screen/skirmisher: disengage to recover when
                    // shields are low or flux is high, else orbit 230u..350u.
                    if ((s.FrontShield + s.RearShield < s.Hull.MaxShield * 0.25 || s.HardFlux > s.Hull.MaxFlux * 0.65) && threat != null && nearestThreatDist < 350)
                        SteerTowardsAngle(world, s, Math.Atan2(-(threat.Y - s.Y), -(threat.X - s.X)), thrust: true);
                    else if (d > 350)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else if (d < 220)
                        SteerTowardsAngle(world, s, toEnemy + 1.05 * side, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy + 0.65 * side, thrust: true);
                    break;
                case "corvette":
                    // Hit-and-run rear-arc flanker against heavier hulls.
                    if (enemy.Hull.Role is "cruiser" or "carrier" or "destroyer" or "freighter")
                    {
                        double rearX = enemy.X - Math.Cos(enemy.Angle) * 210;
                        double rearY = enemy.Y - Math.Sin(enemy.Angle) * 210;
                        SteerTowardsAngle(world, s, Math.Atan2(rearY - s.Y, rearX - s.X), thrust: true);
                    }
                    else if (d > 280)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy + 0.55 * side, thrust: true);
                    break;
                case "fighter":
                    // High-speed interceptor swarm: slashing passes 110u..240u.
                    if (d > 220)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy + 0.90, thrust: true);
                    break;
                case "freighter":
                    // Cautious support hull: standoff 360u..480u.
                    if (d < 320)
                        SteerTowardsAngle(world, s, Math.Atan2(-dy, -dx), thrust: true);
                    else if (d > 480)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else
                    {
                        SteerTowardsAngle(world, s, toEnemy, thrust: false);
                        s.Vx *= CoastDrag(s);
                        s.Vy *= CoastDrag(s);
                    }
                    break;
                default:
                    if (d > 280)
                        SteerTowardsAngle(world, s, toEnemy, thrust: true);
                    else
                        SteerTowardsAngle(world, s, toEnemy + 0.55 * side, thrust: true);
                    break;
            }
        }
        else
        {
            s.Vx *= CoastDrag(s);
            s.Vy *= CoastDrag(s);
        }

        FireTurrets(world, s, enemy, manualPrimaryFire: null);
    }

    /// <summary>Turret traverse speed (rad/s) by weapon weight: PD CIWS snaps
    /// rapidly, massive capital siege batteries traverse slowly, medium
    /// turrets are intermediate, light mounts are agile.</summary>
    public static double TurretSlewRate(HardpointDef hp) => hp.WeaponKind == "pd" ? 12.0
        : hp.Damage >= 55 ? 1.4
        : hp.Damage >= 25 ? 3.2
        : 6.0;

    static void SlewTurret(CombatShip s, TurretState turret, HardpointDef hp, double desired)
    {
        double aimDiff = WrapAngle(desired - turret.AimAngle);
        double maxSlew = TurretSlewRate(hp) * CombatWorld.Dt;
        turret.AimAngle = ClampToTraverse(s.Angle + hp.NeutralAngle, WrapAngle(turret.AimAngle + Math.Clamp(aimDiff, -maxSlew, maxSlew)), hp.TraverseLimitRad);
    }

    static void FireTurrets(CombatWorld world, CombatShip s, CombatShip? enemy, bool? manualPrimaryFire, bool autofire = false)
    {
        if (s.Venting || s.IsOverloaded || (s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.PhaseCloak))
        {
            foreach (var t in s.Turrets) { t.BurstRemaining = 0; t.BurstTimer = 0; }
            return;
        }
        double cos = Math.Cos(s.Angle), sin = Math.Sin(s.Angle);
        for (int ti = 0; ti < s.Turrets.Length; ti++)
        {
            var turret = s.Turrets[ti];
            if (turret.Disabled) { turret.BurstRemaining = 0; turret.BurstTimer = 0; continue; }
            if (turret.Cooldown > 0) turret.Cooldown--;
            // Per-turret fire control: HOLD suppresses autofire/AI fire, but
            // an explicit manual primary fire (Fire held) overrides it.
            if (turret.HoldFire && manualPrimaryFire != true)
            {
                turret.BurstRemaining = 0;
                turret.BurstTimer = 0;
                continue;
            }
            var hp = turret.Def;
            double wx = s.X + hp.LocalX * cos - hp.LocalY * sin;
            double wy = s.Y + hp.LocalX * sin + hp.LocalY * cos;

            // Point-defense (Fragmentation) automatically targets incoming
            // enemy missiles. FireTurrets' early returns already enforce
            // !Venting && !IsOverloaded && !PhaseCloak for the ship.
            if (hp.DamageType == DamageType.Fragmentation)
            {
                var missile = FindNearestHostileMissile(world, s.Team, wx, wy, hp.Range);
                if (missile != null)
                {
                    double aim = Math.Atan2(missile.Y - wy, missile.X - wx);
                    double pdClamped = ClampToTraverse(s.Angle + hp.NeutralAngle, aim, hp.TraverseLimitRad);
                    SlewTurret(s, turret, hp, pdClamped);
                    if (turret.Cooldown == 0 && !s.IsOverloaded && Math.Abs(WrapAngle(aim - turret.AimAngle)) <= 0.45)
                    {
                        turret.Cooldown = Math.Max(2, hp.CooldownTicks - Math.Clamp(s.Skills.Gunnery, 0, 3));
                        s.SoftFlux += hp.Damage * 0.55 * (1.0 - 0.08 * Math.Clamp(s.Skills.Gunnery, 0, 3));
                        world.Beams.Add(new ActiveBeam
                        {
                            SourceShipId = s.Id, TurretIndex = ti, Team = s.Team,
                            StartX = wx, StartY = wy, EndX = missile.X, EndY = missile.Y,
                            DamageType = hp.DamageType, Archetype = WeaponArchetype.PointDefense,
                            RemainingTicks = 4, MaxTicks = 4, Width = 1.8, HitTarget = true
                        });
                        AddImpact(world, new CombatImpact
                        {
                            X = missile.X, Y = missile.Y, Angle = Math.Atan2(missile.Y - wy, missile.X - wx),
                            Kind = "pd_intercept", DamageType = hp.DamageType, Radius = 14, RemainingTicks = 8, MaxTicks = 8
                        });
                        missile.Active = false;
                        world.MissilesIntercepted++;
                        world.ShotsFired++;
                    }
                    // A missile in range consumes this turret's tick: never
                    // fall through to ship targeting while one threatens.
                    continue;
                }
                // Anti-fighter flak screen: with no missile in range, a
                // FlakCannon engages the nearest hostile fighter in range
                // and traverse, firing a real projectile burst at it.
                if (hp.Archetype == WeaponArchetype.FlakCannon)
                {
                    CombatShip? fighter = null;
                    double bestD2 = double.PositiveInfinity;
                    foreach (var other in world.Ships)
                    {
                        if (!other.Alive || other.Retreated || other.Team == s.Team || other.Hull.Role != "fighter") continue;
                        double dx = other.X - wx, dy = other.Y - wy;
                        double d2 = dx * dx + dy * dy;
                        if (d2 > hp.Range * hp.Range || d2 >= bestD2) continue;
                        double aim = Math.Atan2(dy, dx);
                        double flakClamped = ClampToTraverse(s.Angle + hp.NeutralAngle, aim, hp.TraverseLimitRad);
                        if (Math.Abs(WrapAngle(aim - flakClamped)) > 0.25) continue;
                        bestD2 = d2; fighter = other;
                    }
                    if (fighter != null)
                    {
                        double aim = Math.Atan2(fighter.Y - wy, fighter.X - wx);
                        double flakClamped = ClampToTraverse(s.Angle + hp.NeutralAngle, aim, hp.TraverseLimitRad);
                        SlewTurret(s, turret, hp, flakClamped);
                        if (turret.Cooldown == 0 && !s.IsOverloaded && Math.Abs(WrapAngle(aim - turret.AimAngle)) <= 0.22)
                        {
                            turret.Cooldown = Math.Max(2, hp.CooldownTicks - Math.Clamp(s.Skills.Gunnery, 0, 3));
                            s.SoftFlux += hp.Damage * 0.55 * (1.0 - 0.08 * Math.Clamp(s.Skills.Gunnery, 0, 3));
                            FireProjectile(world, s, hp, wx, wy, turret.AimAngle, fighter);
                            int flakBurstCount = EffectiveBurstCount(s, hp);
                            if (flakBurstCount > 1)
                            {
                                turret.BurstRemaining = flakBurstCount - 1;
                                turret.BurstTimer = hp.BurstIntervalTicks;
                            }
                        }
                        // A fighter in range consumes this turret's tick,
                        // unless a burst is pending (fall through to the
                        // burst-continuation block below).
                        if (turret.BurstRemaining == 0) continue;
                    }
                }
            }

            // Burst continuation: fire remaining rounds on BurstTimer without
            // resetting the main cooldown.
            if (turret.BurstRemaining > 0)
            {
                turret.BurstTimer--;
                if (turret.BurstTimer <= 0 && enemy != null && !s.IsOverloaded)
                {
                    double ba = LeadAngle(wx, wy, enemy.X, enemy.Y, enemy.Vx, enemy.Vy, hp.ProjectileSpeed);
                    double bc = ClampToTraverse(s.Angle + hp.NeutralAngle, ba, hp.TraverseLimitRad);
                    SlewTurret(s, turret, hp, bc);
                    if (Dist(wx, wy, enemy.X, enemy.Y) <= EffectiveHardpointRange(s, hp))
                    {
                        FireProjectile(world, s, hp, wx, wy, turret.AimAngle, enemy);
                        turret.BurstRemaining--;
                        if (turret.BurstRemaining > 0) turret.BurstTimer = hp.BurstIntervalTicks;
                    }
                    else turret.BurstRemaining = 0;
                }
                continue;
            }

            if (enemy == null && manualPrimaryFire != true) continue;

            double targetAngle = enemy != null
                ? LeadAngle(wx, wy, enemy.X, enemy.Y, enemy.Vx, enemy.Vy, hp.ProjectileSpeed)
                : s.Angle + hp.NeutralAngle;

            double clamped = ClampToTraverse(s.Angle + hp.NeutralAngle, targetAngle, hp.TraverseLimitRad);
            SlewTurret(s, turret, hp, clamped);

            if (turret.Cooldown > 0 || s.IsOverloaded) continue;

            bool shouldFire = manualPrimaryFire.HasValue
                ? manualPrimaryFire.Value && hp.WeaponKind != "pd"
                : (enemy != null
                   && Dist(wx, wy, enemy.X, enemy.Y) <= EffectiveHardpointRange(s, hp)
                   && Math.Abs(WrapAngle(targetAngle - turret.AimAngle)) <= 0.22);
            if (manualPrimaryFire.HasValue && !manualPrimaryFire.Value && autofire && hp.WeaponKind != "pd")
                shouldFire = enemy != null
                    && Dist(wx, wy, enemy.X, enemy.Y) <= EffectiveHardpointRange(s, hp)
                    && Math.Abs(WrapAngle(targetAngle - turret.AimAngle)) <= 0.22;

            if (!shouldFire) continue;

            turret.Cooldown = Math.Max(2, hp.CooldownTicks - Math.Clamp(s.Skills.Gunnery, 0, 3));
            s.SoftFlux += hp.Damage * 0.55 * (1.0 - 0.08 * Math.Clamp(s.Skills.Gunnery, 0, 3));

            if (hp.BeamDurationTicks > 0 && hp.WeaponKind != "pd")
            {
                FireBeam(world, s, hp, wx, wy, turret.AimAngle, ti);
                continue;
            }

            FireProjectile(world, s, hp, wx, wy, turret.AimAngle, enemy);
            int burstCount = EffectiveBurstCount(s, hp);
            if (burstCount > 1)
            {
                turret.BurstRemaining = burstCount - 1;
                turret.BurstTimer = hp.BurstIntervalTicks;
            }
        }
    }

    static void FireProjectile(CombatWorld world, CombatShip s, HardpointDef hp, double wx, double wy, double clamped, CombatShip? enemy)
    {
        double angle = clamped + (world.NextRand() - 0.5) * hp.SpreadRad;
        if (hp.Damage >= 55)
        {
            double kick = (hp.Damage * 0.45) / Math.Max(40.0, s.Hull.Mass);
            s.Vx -= Math.Cos(angle) * kick;
            s.Vy -= Math.Sin(angle) * kick;
        }
        bool isMissile = hp.WeaponKind == "missile";
        double speed = isMissile ? 0.45 * hp.ProjectileSpeed : hp.ProjectileSpeed;
        int lifeTicks = Math.Max(8, (int)Math.Ceiling((EffectiveHardpointRange(s, hp) / hp.ProjectileSpeed) / CombatWorld.Dt));
        world.Projectiles.Add(new Projectile
        {
            Id = world.NextProjectileId++,
            Team = s.Team,
            SourceShipId = s.Id,
            Kind = hp.WeaponKind,
            X = wx,
            Y = wy,
            Vx = Math.Cos(angle) * speed + s.Vx * 0.25,
            Vy = Math.Sin(angle) * speed + s.Vy * 0.25,
            Damage = hp.Damage,
            DamageType = hp.DamageType,
            Radius = isMissile ? 4.5 : 2.8,
            RemainingTicks = lifeTicks,
            TargetShipId = isMissile ? enemy?.Id : null,
            Archetype = hp.Archetype,
            SplashRadius = hp.SplashRadius,
            BaseSpeed = hp.ProjectileSpeed
        });
        world.ShotsFired++;
    }

    static void FireBeam(CombatWorld world, CombatShip s, HardpointDef hp, double wx, double wy, double clamped, int turretIndex)
    {
        if (hp.Damage >= 55)
        {
            double kick = (hp.Damage * 0.45) / Math.Max(40.0, s.Hull.Mass);
            s.Vx -= Math.Cos(clamped) * kick;
            s.Vy -= Math.Sin(clamped) * kick;
        }
        double dx = Math.Cos(clamped), dy = Math.Sin(clamped);
        double maxRange = EffectiveHardpointRange(s, hp);
        CombatShip? best = null;
        double bestT = maxRange;
        double hitX = wx + dx * maxRange, hitY = wy + dy * maxRange;
        // Nearest asteroid along the ray blocks the beam before any ship.
        double obsBestT = double.PositiveInfinity;
        CombatObstacle? hitObs = null;
        foreach (var obs in world.Obstacles)
        {
            if (obs.Destroyed) continue;
            double ocx = obs.X - wx, ocy = obs.Y - wy;
            double tca = ocx * dx + ocy * dy;
            if (tca < 0) continue;
            double d2 = ocx * ocx + ocy * ocy - tca * tca;
            if (d2 > obs.Radius * obs.Radius) continue;
            double t = tca - Math.Sqrt(Math.Max(0, obs.Radius * obs.Radius - d2));
            if (t < 0 || t >= obsBestT) continue;
            obsBestT = t; hitObs = obs;
        }
        bool obsBlocked = obsBestT <= maxRange;
        foreach (var other in world.Ships)
        {
            if (!other.Alive || other.Retreated || other.Team == s.Team) continue;
            if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
            double ocx = other.X - wx, ocy = other.Y - wy;
            double tca = ocx * dx + ocy * dy;
            if (tca < 0) continue;
            double d2 = ocx * ocx + ocy * ocy - tca * tca;
            double r = other.Hull.Radius;
            if (d2 > r * r) continue;
            double t = tca - Math.Sqrt(Math.Max(0, r * r - d2));
            if (t < 0 || t > bestT || t > obsBestT) continue;
            bestT = t; best = other;
            hitX = wx + dx * t; hitY = wy + dy * t;
        }
        if (obsBlocked && best == null)
        {
            hitX = wx + dx * obsBestT; hitY = wy + dy * obsBestT;
            AddImpact(world, new CombatImpact
            {
                X = hitX, Y = hitY, Angle = clamped,
                Kind = "asteroid_hit", DamageType = hp.DamageType, Radius = 10, RemainingTicks = 8, MaxTicks = 8
            });
            if (hitObs != null) DamageObstacle(world, hitObs, hp.Damage, hp.DamageType, hitX, hitY);
        }
        else if (best != null) ApplyDamageAt(world, best, hp.Damage, hp.DamageType, hitX, hitY, hp.Archetype, s.Id);
        world.Beams.Add(new ActiveBeam
        {
            SourceShipId = s.Id, TurretIndex = turretIndex, Team = s.Team,
            StartX = wx, StartY = wy, EndX = hitX, EndY = hitY,
            DamageType = hp.DamageType, Archetype = hp.Archetype,
            RemainingTicks = hp.BeamDurationTicks, MaxTicks = hp.BeamDurationTicks,
            Width = hp.Archetype == WeaponArchetype.BeamLance ? Math.Clamp(2.2 + hp.Damage / 18.0, 2.5, 7.0) : 3.2, HitTarget = best != null
        });
    }

    static void StepProjectiles(CombatWorld world)
    {
        for (int i = world.Projectiles.Count - 1; i >= 0; i--)
        {
            var pr = world.Projectiles[i];
            if (!pr.Active) { world.Projectiles.RemoveAt(i); continue; }
            pr.RemainingTicks--;
            if (pr.RemainingTicks <= 0) { world.Projectiles.RemoveAt(i); continue; }

            // Gentle homing guidance for missiles, accelerating from
            // 0.45x to 1.15x BaseSpeed over the first 14 ticks.
            if (pr.Kind == "missile")
            {
                pr.AgeTicks++;
                if (pr.TargetShipId is int tid)
                {
                    var tgt = world.Ships.FirstOrDefault(s => s.Id == tid && s.Alive && !s.Retreated);
                    if (tgt != null)
                    {
                        double desired = Math.Atan2(tgt.Y - pr.Y, tgt.X - pr.X);
                        double cur = Math.Atan2(pr.Vy, pr.Vx);
                        double nextAng = cur + Math.Clamp(WrapAngle(desired - cur), -0.10, 0.10);
                        double spd = pr.BaseSpeed > 0
                            ? pr.BaseSpeed * (0.45 + 0.70 * Math.Min(pr.AgeTicks, 14) / 14.0)
                            : Math.Sqrt(pr.Vx * pr.Vx + pr.Vy * pr.Vy);
                        pr.Vx = Math.Cos(nextAng) * spd;
                        pr.Vy = Math.Sin(nextAng) * spd;
                    }
                }
                else if (pr.BaseSpeed > 0)
                {
                    double spd = pr.BaseSpeed * (0.45 + 0.70 * Math.Min(pr.AgeTicks, 14) / 14.0);
                    double cur = Math.Atan2(pr.Vy, pr.Vx);
                    pr.Vx = Math.Cos(cur) * spd;
                    pr.Vy = Math.Sin(cur) * spd;
                }
            }

            pr.X += pr.Vx * CombatWorld.Dt;
            pr.Y += pr.Vy * CombatWorld.Dt;

            // Asteroids block projectiles before any ship hit check.
            bool asteroidHit = false;
            foreach (var obs in world.Obstacles)
            {
                if (obs.Destroyed) continue;
                double dx = pr.X - obs.X, dy = pr.Y - obs.Y;
                double hitR = obs.Radius + pr.Radius;
                if (dx * dx + dy * dy <= hitR * hitR)
                {
                    AddImpact(world, new CombatImpact
                    {
                        X = pr.X, Y = pr.Y, Angle = Math.Atan2(pr.Vy, pr.Vx),
                        Kind = "asteroid_hit", DamageType = pr.DamageType, Radius = 10, RemainingTicks = 8, MaxTicks = 8
                    });
                    DamageObstacle(world, obs, pr.Damage, pr.DamageType, pr.X, pr.Y);
                    pr.Active = false;
                    asteroidHit = true;
                    break;
                }
            }
            if (asteroidHit) { world.Projectiles.RemoveAt(i); continue; }

            // Proximity-detonating flak airbursts.
            if (pr.Archetype == WeaponArchetype.FlakCannon)
            {
                double triggerRadius = Math.Max(26.0, pr.SplashRadius * 0.75);
                bool triggered = pr.RemainingTicks <= 1;
                if (!triggered)
                {
                    foreach (var other in world.Projectiles)
                    {
                        if (!other.Active || other.Team == pr.Team || other.Kind != "missile") continue;
                        double dx = other.X - pr.X, dy = other.Y - pr.Y;
                        if (dx * dx + dy * dy <= triggerRadius * triggerRadius) { triggered = true; break; }
                    }
                }
                if (!triggered)
                {
                    foreach (var ship in world.Ships)
                    {
                        if (!ship.Alive || ship.Retreated || ship.Team == pr.Team) continue;
                        if (ship.IsSystemActive && ship.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
                        double dx = ship.X - pr.X, dy = ship.Y - pr.Y;
                        if (dx * dx + dy * dy <= triggerRadius * triggerRadius) { triggered = true; break; }
                    }
                }
                if (triggered)
                {
                    AddImpact(world, new CombatImpact
                    {
                        X = pr.X, Y = pr.Y, Angle = Math.Atan2(pr.Vy, pr.Vx),
                        Kind = "flak_burst", DamageType = DamageType.Fragmentation,
                        Radius = Math.Max(32.0, pr.SplashRadius), RemainingTicks = 10, MaxTicks = 10
                    });
                    foreach (var missile in world.Projectiles)
                    {
                        if (!missile.Active || missile.Team == pr.Team || missile.Kind != "missile") continue;
                        double dx = missile.X - pr.X, dy = missile.Y - pr.Y;
                        if (dx * dx + dy * dy <= pr.SplashRadius * pr.SplashRadius)
                        {
                            missile.Active = false;
                            world.MissilesIntercepted++;
                        }
                    }
                    foreach (var ship in world.Ships)
                    {
                        if (!ship.Alive || ship.Retreated || ship.Team == pr.Team) continue;
                        if (ship.IsSystemActive && ship.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
                        double dx = ship.X - pr.X, dy = ship.Y - pr.Y;
                        if (dx * dx + dy * dy <= pr.SplashRadius * pr.SplashRadius)
                            ApplyDamageAt(world, ship, pr.Damage * 0.65, DamageType.Fragmentation, pr.X, pr.Y, WeaponArchetype.FlakCannon, pr.SourceShipId);
                    }
                    pr.Active = false;
                    world.Projectiles.RemoveAt(i);
                    continue;
                }
            }

            // Check hits against opposing ships
            for (int j = 0; j < world.Ships.Count; j++)
            {
                var ship = world.Ships[j];
                if (!ship.Alive || ship.Retreated || ship.Team == pr.Team) continue;
                if (ship.IsSystemActive && ship.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
                double hitR = ship.Hull.Radius + pr.Radius;
                double dx = pr.X - ship.X, dy = pr.Y - ship.Y;
                if (dx * dx + dy * dy <= hitR * hitR)
                {
                    ApplyDamage(world, ship, pr);
                    if (pr.SplashRadius > 0)
                    {
                        AddImpact(world, new CombatImpact
                        {
                            X = pr.X, Y = pr.Y, Angle = Math.Atan2(pr.Y - ship.Y, pr.X - ship.X),
                            Kind = pr.Archetype == WeaponArchetype.PlasmaCannon ? "plasma_splash" : "missile_blast", DamageType = pr.DamageType, Radius = pr.SplashRadius,
                            RemainingTicks = 12, MaxTicks = 12, TargetShipId = ship.Id
                        });
                        foreach (var other in world.Ships)
                        {
                            if (other.Id == ship.Id || !other.Alive || other.Retreated || other.Team == pr.Team) continue;
                            if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
                            double odx = other.X - pr.X, ody = other.Y - pr.Y;
                            if (odx * odx + ody * ody <= pr.SplashRadius * pr.SplashRadius)
                                ApplyDamageAt(world, other, pr.Damage * 0.35, pr.DamageType, pr.X, pr.Y, pr.Archetype, pr.SourceShipId);
                        }
                    }
                    pr.Active = false;
                    world.Projectiles.RemoveAt(i);
                    break;
                }
            }
        }
    }

    public static double ShieldMultiplier(DamageType type) => type switch
    {
        DamageType.Kinetic => 2.0,
        DamageType.HighExplosive => 0.5,
        DamageType.Fragmentation => 0.25,
        _ => 1.0 // Energy
    };

    public static double ArmorMultiplier(DamageType type) => type switch
    {
        DamageType.Kinetic => 0.5,
        DamageType.HighExplosive => 2.0,
        DamageType.Fragmentation => 0.25,
        _ => 1.0 // Energy
    };

    static void ApplyDamage(CombatWorld world, CombatShip ship, Projectile pr) =>
        ApplyDamageAt(world, ship, pr.Damage, pr.DamageType, pr.X, pr.Y, pr.Archetype, pr.SourceShipId, pr.Vx, pr.Vy);

    static void ApplyDamageAt(CombatWorld world, CombatShip ship, double dmg, DamageType damageType, double hitX, double hitY, WeaponArchetype archetype = WeaponArchetype.Autocannon, int sourceShipId = -1, double impactVx = 0, double impactVy = 0)
    {
        double totalApplied = dmg;
        world.TotalDamageDealt += dmg;
        // Phase 68: attribute the raw incoming damage (the same amount added
        // to TotalDamageDealt above) to the firing ship, so per-ship totals
        // sum exactly to world.TotalDamageDealt.
        if (totalApplied > 0 && sourceShipId >= 0)
        {
            var attacker = world.Ships.FirstOrDefault(s => s.Id == sourceShipId);
            if (attacker != null) attacker.BattleDamageDealt += totalApplied;
        }
        double fx = Math.Cos(ship.Angle), fy = Math.Sin(ship.Angle);
        double ix = hitX - ship.X, iy = hitY - ship.Y;
        bool hitsFront = (ix * fx + iy * fy) >= 0;
        bool shieldAbsorbed = false, armorAbsorbed = false;

        if (ship.ShieldsUp && !ship.Venting && !ship.IsOverloaded)
        {
            double shieldDmg = dmg * ShieldMultiplier(damageType);
            double fluxMult = ship.IsSystemActive && ship.Hull.ShipSystem == ShipSystemKind.FortressShield ? 0.5 : 1.0;
            if (archetype == WeaponArchetype.BeamLance) fluxMult *= 1.20; // Beam Lance hard-flux pressure
            if (hitsFront)
            {
                double absorbed = Math.Min(ship.FrontShield, shieldDmg);
                if (absorbed > 0) shieldAbsorbed = true;
                ship.FrontShield -= absorbed;
                ship.HardFlux += absorbed * ship.Hull.ShieldEfficiency * fluxMult * (1.0 - 0.08 * Math.Clamp(ship.Skills.Shields, 0, 3)) * (HasHullMod(ship, "hardened_shields") ? 0.85 : 1.0);
                dmg = Math.Max(0, shieldDmg - absorbed);
            }
            else
            {
                double absorbed = Math.Min(ship.RearShield, shieldDmg);
                if (absorbed > 0) shieldAbsorbed = true;
                ship.RearShield -= absorbed;
                ship.HardFlux += absorbed * ship.Hull.ShieldEfficiency * fluxMult * (1.0 - 0.08 * Math.Clamp(ship.Skills.Shields, 0, 3)) * (HasHullMod(ship, "hardened_shields") ? 0.85 : 1.0);
                dmg = Math.Max(0, shieldDmg - absorbed);
            }
        }

        bool flankCrit = false;
        if (dmg > 0)
        {
            double impactAngle = Math.Atan2(hitY - ship.Y, hitX - ship.X);
            double relCos = Math.Cos(impactAngle - ship.Angle);
            if (relCos < -0.35)
            {
                dmg *= 1.25;
                world.FlankCrits++;
                flankCrit = true;
            }
        }

        bool armorRicochet = false;
        if (dmg > 0 && ship.Armor > 0)
        {
            ReconcileQuadrantsFromTotal(ship);
            int quadrant = GetArmorQuadrant(ship, Math.Atan2(hitY - ship.Y, hitX - ship.X));
            double quadrantArmor = quadrant switch { 0 => ship.ForeArmor, 1 => ship.StarboardArmor, 2 => ship.PortArmor, _ => ship.AftArmor };
            double typedDamage = dmg * ArmorMultiplier(damageType);
            double penRatio = typedDamage / (typedDamage + Math.Max(1.0, ship.Armor * 0.15));
            double effective = typedDamage * penRatio;
            double armorLoss = Math.Min(quadrantArmor, effective);
            if (armorLoss > 0) armorAbsorbed = true;
            if (armorLoss > 0 && penRatio < 0.35) armorRicochet = true; // light weapons bouncing off heavy armor
            switch (quadrant)
            {
                case 0: ship.ForeArmor = Math.Max(0, ship.ForeArmor - armorLoss); break;
                case 1: ship.StarboardArmor = Math.Max(0, ship.StarboardArmor - armorLoss); break;
                case 2: ship.PortArmor = Math.Max(0, ship.PortArmor - armorLoss); break;
                default: ship.AftArmor = Math.Max(0, ship.AftArmor - armorLoss); break;
            }
            SyncArmorTotal(ship);
            dmg = effective - armorLoss; // overflow past depleted quadrant penetrates to hull/sub-systems
        }

        bool hullBelow75Before = ship.Hull.MaxHull > 0 && ship.HullHp < ship.Hull.MaxHull * 0.75;
        if (dmg > 0)
        {
            ship.HullHp = Math.Max(0, ship.HullHp - dmg);
            if (ship.HullHp <= 0)
            {
                ship.Alive = false;
                if (sourceShipId >= 0 && sourceShipId != ship.Id)
                {
                    var killer = world.Ships.FirstOrDefault(k => k.Id == sourceShipId);
                    if (killer != null) killer.BattleKills++;
                }
                string cargoMsg = ship.CargoQty > 0 ? $" (lost {ship.CargoQty} {ship.CargoKind})" : "";
                world.Events.Add(new CombatEvent(world.Tick, "ShipDestroyed", $"{ship.Name} destroyed{cargoMsg}."));
            }
        }

        // Slice 5: directional sub-system damage, only on hull penetration
        // (dmg > 0 after shields/armor). Stern hits damage engines; other
        // hits damage the nearest live turret on the struck side/arc.
        if (dmg > 0 && ship.Alive)
        {
            ship.LastHullHitTick = world.Tick;
            double relAngle = WrapAngle(Math.Atan2(hitY - ship.Y, hitX - ship.X) - ship.Angle);
            bool coreHit = hullBelow75Before || flankCrit;
            if (Math.Abs(relAngle) > 125.0 * Math.PI / 180.0)
            {
                bool wasDisabled = ship.EnginesDisabled;
                ship.EngineHp = Math.Max(0, ship.EngineHp - dmg * 0.60);
                if (!wasDisabled && ship.EnginesDisabled)
                { world.SubsystemsDisabledCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_disabled", $"{ship.Name}: Engines disabled!")); }
            }
            else if (coreHit)
            {
                bool wasRDisabled = ship.ReactorDisabled;
                ship.ReactorHp = Math.Max(0, ship.ReactorHp - dmg * 0.45);
                if (!wasRDisabled && ship.ReactorDisabled)
                { world.SubsystemsDisabledCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_disabled", $"{ship.Name}: Reactor disabled!")); }
                if (ship.ShieldGenMaxHp > 0)
                {
                    bool wasSDisabled = ship.ShieldGenDisabled;
                    ship.ShieldGenHp = Math.Max(0, ship.ShieldGenHp - dmg * 0.45);
                    if (!wasSDisabled && ship.ShieldGenDisabled)
                    { world.SubsystemsDisabledCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_disabled", $"{ship.Name}: Shield generator disabled!")); }
                }
            }
            else
            {
                TurretState? nearest = null; double bestD2 = double.PositiveInfinity;
                double cosA = Math.Cos(ship.Angle), sinA = Math.Sin(ship.Angle);
                foreach (var t in ship.Turrets)
                {
                    if (t.Disabled) continue;
                    double wx = ship.X + t.Def.LocalX * cosA - t.Def.LocalY * sinA;
                    double wy = ship.Y + t.Def.LocalX * sinA + t.Def.LocalY * cosA;
                    double d2 = (wx - hitX) * (wx - hitX) + (wy - hitY) * (wy - hitY);
                    if (d2 < bestD2) { bestD2 = d2; nearest = t; }
                }
                if (nearest != null)
                {
                    bool wasDisabled = nearest.Disabled;
                    nearest.Hp = Math.Max(0, nearest.Hp - dmg * 0.50);
                    if (!wasDisabled && nearest.Disabled)
                    { world.SubsystemsDisabledCount++; world.Events.Add(new CombatEvent(world.Tick, "subsystem_disabled", $"{ship.Name}: {nearest.Def.Name} offline!")); }
                }
            }
        }

        // Slice 3: kinetic impact impulse. Heavy ordnance shoves the
        // target by impulse/mass along the projectile's travel direction;
        // shield-only hits impart ~35%, armor hits ~70%, hull penetration
        // full impulse. Guarded against non-finite inputs and capped.
        {
            double heavyFactor = archetype is WeaponArchetype.Railgun or WeaponArchetype.MissileSalvo or WeaponArchetype.BeamLance or WeaponArchetype.PlasmaCannon ? 1.0 : 0.35;
            double penFactor = dmg > 0 ? 1.0 : armorAbsorbed ? 0.7 : shieldAbsorbed ? 0.35 : 0.5;
            double impulse = totalApplied * heavyFactor * penFactor * 6.0;
            double mass = Math.Max(1.0, ship.Hull.Mass);
            double dv = impulse / mass;
            double dirX, dirY;
            double spd2 = impactVx * impactVx + impactVy * impactVy;
            if (double.IsFinite(impactVx) && double.IsFinite(impactVy) && spd2 > 1e-9)
            { double inv = 1.0 / Math.Sqrt(spd2); dirX = impactVx * inv; dirY = impactVy * inv; }
            else { double dx = ship.X - hitX, dy = ship.Y - hitY; double d = Math.Sqrt(dx * dx + dy * dy); if (d < 1e-9) { dirX = 1.0; dirY = 0.0; } else { dirX = dx / d; dirY = dy / d; } }
            dv = Math.Clamp(dv, 0.0, 18.0);
            if (double.IsFinite(dv) && dv > 0 && ship.Alive)
            { ship.Vx += dirX * dv; ship.Vy += dirY * dv; }
        }

        if (archetype == WeaponArchetype.IonDisruptor)
        {
            ship.SoftFlux += 32.0;
            foreach (var turret in ship.Turrets) turret.Cooldown += 6;
            if (!flankCrit)
                AddImpact(world, new CombatImpact
                {
                    X = hitX, Y = hitY, Angle = Math.Atan2(iy, ix),
                    Kind = "ion_hit", DamageType = damageType, Radius = 12, RemainingTicks = 10, MaxTicks = 10,
                    TargetShipId = ship.Id
                });
        }

        AddImpact(world, new CombatImpact
        {
            X = hitX, Y = hitY, Angle = Math.Atan2(iy, ix),
            Kind = flankCrit ? "flank_crit" : shieldAbsorbed ? "shield" : armorRicochet ? "armor_ricochet" : armorAbsorbed ? "armor" : "hull",
            DamageType = damageType, Radius = 12, RemainingTicks = 10, MaxTicks = 10,
            TargetShipId = ship.Id
        });
    }

    /// <summary>Weapon-role-aware AI target selection. Intercept picks the
    /// lightest hull (MaxHull, then distance, then Id); other orders score
    /// by effective distance with HighExplosive/Kinetic role bonuses,
    /// tie-broken by lowest enemy Id.</summary>
    public static CombatShip? PickTarget(CombatWorld world, CombatShip self)
    {
        if (self.Team == 0 && !self.IsPlayerControlled && world.Team0FocusTargetId is int fid)
        {
            var focus = world.Ships.FirstOrDefault(x => x.Id == fid && x.Alive && !x.Retreated && x.Team != self.Team);
            if (focus != null) { self.AiTargetId = focus.Id; return focus; }
            world.Team0FocusTargetId = null;
        }
        // Slice 2 stickiness: retain the current target while it is alive,
        // uncloaked and within 125% of weapon range. The -90 bonus below
        // only delays a switch; a role-priority or much closer threat
        // (score better by >90) still wins immediately.
        int? stickyId = null;
        if (self.AiTargetId is int aid)
        {
            var cur = world.Ships.FirstOrDefault(x => x.Id == aid && x.Alive && !x.Retreated && x.Team != self.Team
                && !(x.IsSystemActive && x.Hull.ShipSystem == ShipSystemKind.PhaseCloak));
            if (cur != null && Dist(self.X, self.Y, cur.X, cur.Y) <= EffectiveWeaponRange(self) * 1.25) stickyId = aid;
        }
        if (self.Order == FleetOrder.Intercept)
        {
            CombatShip? best = null;
            foreach (var other in world.Ships)
            {
                if (!other.Alive || other.Retreated || other.Team == self.Team) continue;
                if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
                if (best == null
                    || other.Hull.MaxHull < best.Hull.MaxHull
                    || (other.Hull.MaxHull == best.Hull.MaxHull && Dist(self.X, self.Y, other.X, other.Y) < Dist(self.X, self.Y, best.X, best.Y) - 1e-9)
                    || (other.Hull.MaxHull == best.Hull.MaxHull && Math.Abs(Dist(self.X, self.Y, other.X, other.Y) - Dist(self.X, self.Y, best.X, best.Y)) <= 1e-9 && other.Id < best.Id))
                    best = other;
            }
            self.AiTargetId = best?.Id;
            return best;
        }

        DamageType? dominant = DominantDamageType(self);
        CombatShip? bestTarget = null;
        double bestScore = double.PositiveInfinity;
        foreach (var other in world.Ships)
        {
            if (!other.Alive || other.Retreated || other.Team == self.Team) continue;
            if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
            double score = Dist(self.X, self.Y, other.X, other.Y);
            if (dominant == DamageType.HighExplosive && (other.IsOverloaded || other.Venting || !other.ShieldsUp))
                score *= 0.65;
            else if (dominant == DamageType.Kinetic && other.ShieldsUp && !other.IsOverloaded && !other.Venting)
                score *= 0.75;
            if (other.EnginesDisabled) score -= 60;
            // Doctrine target preference.
            switch (self.Doctrine)
            {
                case AiDoctrine.Aggressive:
                    break; // raw distance already prefers nearest
                case AiDoctrine.Cautious:
                    if (other.IsOverloaded || other.Venting || other.HullHp < other.Hull.MaxHull * 0.6) score *= 0.70;
                    break;
                case AiDoctrine.Sniper:
                    if (other.Hull.Role is "carrier" or "cruiser") score -= 150;
                    break;
                case AiDoctrine.Flanker:
                    // Prefer targets whose own side is thin nearby (isolated).
                    int alliesNear = 0;
                    foreach (var o in world.Ships)
                        if (o.Alive && !o.Retreated && o.Team == other.Team && Dist(other.X, other.Y, o.X, o.Y) < 300) alliesNear++;
                    if (alliesNear <= 1) score -= 90;
                    break;
            }
            // Hunters (destroyers/frigates/corvettes/fighters) prefer
            // damaged hulls; capitals keep their capital-first priority.
            if (self.Hull.Role is "destroyer" or "frigate" or "corvette" or "fighter"
                && other.Hull.MaxHull > 0 && other.HullHp < other.Hull.MaxHull * 0.60) score *= 0.85;
            // Phase W3 role-based target priority: effectiveScore =
            // distance - roleBonus, where roleBonus = -RoleScoreDelta.
            // Negative deltas prefer the target, positive deltas deprioritize it.
            score += RoleScoreDelta(self.Hull.Role, other.Hull.Role);
            if (stickyId == other.Id) score -= 90;
            if (bestTarget == null || score < bestScore - 1e-9
                || (Math.Abs(score - bestScore) <= 1e-9 && other.Id < bestTarget.Id))
            { bestScore = score; bestTarget = other; }
        }
        self.AiTargetId = bestTarget?.Id;
        return bestTarget;
    }

    /// <summary>Phase W3 role-based target-priority delta added to distance
    /// (negative = preferred, positive = deprioritized). Equivalent to
    /// effectiveScore = distance - roleBonus with roleBonus = -delta.</summary>
    static double RoleScoreDelta(string selfRole, string targetRole) => (selfRole, targetRole) switch
    {
        ("carrier", "carrier") or ("cruiser", "carrier") => -240,
        ("carrier", "cruiser") or ("cruiser", "cruiser") => -220,
        ("carrier", "destroyer") or ("cruiser", "destroyer") => -140,
        ("carrier", "freighter") or ("cruiser", "freighter") => -80,
        ("carrier", "fighter") or ("cruiser", "fighter") => 220,
        ("destroyer", "corvette") or ("destroyer", "frigate") or ("destroyer", "destroyer")
            or ("frigate", "corvette") or ("frigate", "frigate") or ("frigate", "destroyer") => -100,
        ("destroyer", "fighter") or ("frigate", "fighter") => -60,
        ("corvette", "carrier") or ("corvette", "cruiser") or ("corvette", "freighter") => -140,
        ("fighter", "fighter") => -120,
        ("fighter", "corvette") => -100,
        ("fighter", "carrier") or ("fighter", "freighter") => -80,
        _ => 0,
    };

    static DamageType? DominantDamageType(CombatShip s)
    {
        var counts = new Dictionary<DamageType, int>();
        int total = 0;
        foreach (var t in s.Turrets)
        {
            if (t.Def.WeaponKind == "pd") continue;
            counts[t.Def.DamageType] = counts.GetValueOrDefault(t.Def.DamageType) + 1;
            total++;
        }
        foreach (var kv in counts)
            if (kv.Value * 2 > total) return kv.Key;
        return null;
    }

    static double EffectiveWeaponRange(CombatShip s)
    {
        double max = 0;
        foreach (var t in s.Turrets) max = Math.Max(max, EffectiveHardpointRange(s, t.Def));
        return max > 0 ? max : 280;
    }

    static CombatShip? FindNearestEnemy(CombatWorld world, CombatShip self)
    {
        CombatShip? best = null;
        double bestD2 = double.PositiveInfinity;
        for (int i = 0; i < world.Ships.Count; i++)
        {
            var other = world.Ships[i];
            if (!other.Alive || other.Retreated || other.Team == self.Team) continue;
            if (other.IsSystemActive && other.Hull.ShipSystem == ShipSystemKind.PhaseCloak) continue;
            double dx = other.X - self.X, dy = other.Y - self.Y;
            double d2 = dx * dx + dy * dy;
            if (d2 < bestD2) { bestD2 = d2; best = other; }
        }
        return best;
    }

    static Projectile? FindNearestHostileMissile(CombatWorld world, int myTeam, double x, double y, double range)
    {
        Projectile? best = null;
        double bestD2 = double.PositiveInfinity;
        for (int i = 0; i < world.Projectiles.Count; i++)
        {
            var pr = world.Projectiles[i];
            if (!pr.Active || pr.Team == myTeam || pr.Kind != "missile") continue;
            double dx = pr.X - x, dy = pr.Y - y;
            double d2 = dx * dx + dy * dy;
            if (d2 > range * range) continue;
            if (best == null || d2 < bestD2 || (d2 == bestD2 && pr.Id < best.Id)) { bestD2 = d2; best = pr; }
        }
        return best;
    }

    static void SteerTowardsAngle(CombatWorld world, CombatShip s, double targetAngle, bool thrust)
    {
        // Arena rim: non-retreating ships heading outward near the rim
        // steer tangentially instead of clamping/stalling at the boundary.
        // Retreat is exempt: it must reach the 0.88 extraction radius.
        if (world.Mode == CombatMode.Arena && s.Order != FleetOrder.Retreat)
        {
            double rimDist = Math.Sqrt(s.X * s.X + s.Y * s.Y);
            if (rimDist > world.BoundaryRadius * 0.85 && rimDist > 1e-9)
            {
                double radial = Math.Atan2(s.Y, s.X);
                if (Math.Cos(targetAngle - radial) > 0.3)
                    targetAngle = radial + Math.PI * 0.5 * (Math.Sin(targetAngle - radial) >= 0 ? 1.0 : -1.0);
            }
        }
        // Gentle asteroid avoidance: bias around the nearest obstacle that
        // lies directly ahead of the desired heading, on the closer side.
        CombatObstacle? threat = null;
        double threatDist = double.PositiveInfinity;
        double hx = Math.Cos(targetAngle), hy = Math.Sin(targetAngle);
        foreach (var obs in world.Obstacles)
        {
            if (obs.Destroyed) continue;
            double ox = obs.X - s.X, oy = obs.Y - s.Y;
            double dist = Math.Sqrt(ox * ox + oy * oy);
            if (dist < 1e-9 || dist > obs.Radius + s.Hull.Radius + 55.0) continue;
            if ((ox * hx + oy * hy) / dist <= 0.5) continue;
            if (dist < threatDist) { threat = obs; threatDist = dist; }
        }
        if (threat != null)
        {
            double ox = threat.X - s.X, oy = threat.Y - s.Y;
            // Cross product: obstacle left of heading -> steer right, and vice versa.
            double side = hx * oy - hy * ox >= 0 ? -1.0 : 1.0;
            double clearance = threatDist - (threat.Radius + s.Hull.Radius);
            double proximity = Math.Clamp(1.0 - clearance / 55.0, 0.0, 1.0);
            targetAngle += side * (0.45 + 0.45 * proximity);
        }
        double helmFactor = 1.0 + 0.10 * Math.Clamp(s.Skills.Helm, 0, 3);
        double diff = WrapAngle(targetAngle - s.Angle);
        double maxTurnRate = s.Hull.TurnRate * helmFactor * TurnMultiplier(s) * EngineTurnFactor(s);
        double turnAccel = s.Hull.TurnAccel * helmFactor * TurnMultiplier(s) * EngineTurnFactor(s);
        double stopDist = (s.AngularVel * s.AngularVel) / Math.Max(0.1, 2.0 * turnAccel);
        double desiredVel = Math.Abs(diff) <= stopDist
            ? Math.Sign(diff) * Math.Min(maxTurnRate, Math.Sqrt(Math.Max(0.0, 2.0 * turnAccel * Math.Abs(diff))))
            : Math.Sign(diff) * maxTurnRate;
        double accelStep = turnAccel * CombatWorld.Dt;
        s.AngularVel = Math.Abs(desiredVel - s.AngularVel) <= accelStep ? desiredVel
            : s.AngularVel + Math.Sign(desiredVel - s.AngularVel) * accelStep;
        s.AngularVel = Math.Clamp(s.AngularVel, -maxTurnRate, maxTurnRate);
        s.Angle = WrapAngle(s.Angle + s.AngularVel * CombatWorld.Dt);
        if (thrust && Math.Abs(diff) < 1.35)
        {
            s.Thrusting = true;
            double accel = s.Hull.Accel * helmFactor * ThrustMultiplier(s) * (s.IsOverloaded ? 0.5 : 1.0) * (s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive ? 2.2 : 1.0) * (s.IsCrippled ? 0.80 : 1.0) * EngineSpeedFactor(s);
            s.Vx += Math.Cos(s.Angle) * accel * CombatWorld.Dt;
            s.Vy += Math.Sin(s.Angle) * accel * CombatWorld.Dt;
        }
    }

    static double LeadAngle(double sx, double sy, double tx, double ty, double tvx, double tvy, double projSpeed)
    {
        double dx = tx - sx, dy = ty - sy;
        double t = Math.Min(1.5, Math.Sqrt(dx * dx + dy * dy) / Math.Max(1.0, projSpeed));
        return Math.Atan2(dy + tvy * t, dx + tvx * t);
    }

    static double ClampToTraverse(double neutral, double desired, double limit)
    {
        if (limit >= Math.PI - 0.01) return desired;
        double diff = WrapAngle(desired - neutral);
        return WrapAngle(neutral + Math.Clamp(diff, -limit, limit));
    }

    static double WrapAngle(double a)
    {
        while (a > Math.PI) a -= Math.Tau;
        while (a < -Math.PI) a += Math.Tau;
        return a;
    }

    static double Dist(double x1, double y1, double x2, double y2) =>
        Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
}

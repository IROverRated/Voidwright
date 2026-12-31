using Godot;
using Voidwright.Combat;

public partial class Atlas
{
    // ---- Client-side combat VFX (Visual Slice 5) ----
    // Purely presentational: never reads/writes simulation state except
    // observing it during _Draw. Capped, ring-reused, reset per combat.
    const int MaxExplosions = 32;
    const int MaxSparks = 200;
    const int MaxMuzzleFlashes = 64;
    const int MaxFloaters = 48;
    const int MaxSmoke = 128; // Visual Slice 18: capped hull-damage smoke/ember pool
    const int MaxDamageSmoke = 64; // Phase 85: capped crippled-ship charcoal/amber smoke pool
    const int MaxDebris = 48; // Phase 2: capped drifting wreckage debris pool
    const int MaxEmpFx = 16; // Phase 12: capped overload EMP shockwave pool
    const int MaxWrecks = 16; // Phase 48: capped drifting charred wreck pool
    const int MaxKillFeed = 5; // Phase 23: capped top-left combat event feed
    const float KillFeedLifetime = 5.5f; // Phase 23: seconds per event-feed entry
    float shakeIntensity;
    float hullHitFlash;
    float fxHitMarkerTimer; // Phase 92: locked-target hit-marker flash countdown
    Color fxHitMarkerColor; // Phase 92: hit-marker tint by impact kind
    int _lastLockedTargetId = -1; // Phase 63: last seen player LockedTargetId
    float _lockPulseTimer = 0f; // Phase 63: lock-on acquisition pulse countdown
    Vector2 shakeOffset;
    const int TrailPoints = 10;
    CombatWorld? fxWorld;
    ulong fxLastMsec;
    ulong fxRngState = 0x9E3779B97F4A7C15UL;
    readonly List<ExplosionFx> fxExplosions = new(MaxExplosions);
    readonly List<SparkFx> fxSparks = new(MaxSparks);
    readonly List<MuzzleFx> fxMuzzles = new(MaxMuzzleFlashes);
    readonly List<FloaterFx> fxFloaters = new(MaxFloaters);
    readonly List<SmokeFx> fxSmoke = new(MaxSmoke);
    readonly List<DamageSmokeFx> fxDamageSmoke = new(MaxDamageSmoke);
    readonly List<DebrisFx> fxDebris = new(MaxDebris);
    readonly List<EmpFx> fxEmp = new(MaxEmpFx);
    readonly List<WreckFx> fxWrecks = new(MaxWrecks);
    readonly List<KillFeedEntry> fxKillFeed = new(MaxKillFeed);
    struct KillFeedEntry { public string Name; public int Team; public float Age; public string Kind; } // Kind: KILL/LOST/OVL/WING
    bool fxInitialized; // Phase 49: false until first UpdateCombatFx pass completes; gates new-ship warp-in announcements
    readonly Dictionary<int, ShipFxState> fxShips = new();
    readonly HashSet<string> fxSeenImpactFx = new();
    readonly Dictionary<int, List<Vector2>> fxMissileTrails = new(); // Phase 7: capped curved missile smoke ribbons (world coords, max 12 pts)

    struct ExplosionFx { public double X, Y, Age, Life, Radius; }
    struct SparkFx { public double X, Y, Vx, Vy, Age, Life; public Color Color; }
    struct SmokeFx { public double X, Y, Vx, Vy, Age, Life, Radius; public bool Ember; }
    struct DamageSmokeFx { public double X, Y, Vx, Vy, Age, Life, Radius; public bool Amber; }
    struct MuzzleFx { public double X, Y, Age, Life, Angle; public WeaponArchetype Archetype; public float HeavyScale; }
    struct DebrisFx { public double X, Y, Vx, Vy, Angle, Spin, Age, Life, Size; }
    struct EmpFx { public double X, Y, Age, Life, Radius; }
    struct WreckFx { public string HullId; public double X, Y, Vx, Vy, Angle, Spin, Radius, Age, Life; public float SmokeTimer; }
    struct FloaterFx { public double X, Y, Age, Life; public string Text; public Color Color; }
    sealed class ShipFxState
    {
        public bool Seen;
        public bool PrevAlive = true;
        public bool PrevOverloaded, PrevVenting, PrevCrippled, PrevSystemActive;
        public FleetOrder PrevOrder = FleetOrder.Attack;
        public double PrevFront, PrevRear, PrevArmor, PrevHullHp;
        public float FrontFlash, RearFlash; // seconds remaining
        public int[] PrevCooldowns = [];
        public float SmokeTimer; // Visual Slice 18: hull-damage smoke accumulator (seconds)
        public float BrakeRcsTimer; // Phase W11: bow retro-braking RCS accumulator (seconds)
        public float DamageSmokeTimer; // Phase 85: crippled-ship smoke accumulator (seconds)
        public float ArcTimer; // Phase 85: crippled-ship electrical-arc accumulator (seconds)
        public double PrevAngle; // Phase 12: previous frame angle for RCS puff detection
        public double RcsDelta; // Phase 12: wrapped angle delta since previous frame
        public readonly Vector2[] Trail = new Vector2[TrailPoints]; // world coords, oldest at Head
        public int TrailHead, TrailCount;
    }

    double FxRand() // visual-only LCG; never touches CombatWorld.RngState
    {
        fxRngState += 0x9E3779B97F4A7C15UL;
        ulong v = (fxRngState ^ (fxRngState >> 30)) * 0xBF58476D1CE4E5B9UL;
        v = (v ^ (v >> 27)) * 0x94D049BB133111EBUL;
        return ((v ^ (v >> 31)) >> 11) / 9007199254740992.0;
    }

    void ResetCombatFx()
    {
        fxExplosions.Clear(); fxSparks.Clear(); fxMuzzles.Clear(); fxShips.Clear(); fxFloaters.Clear(); fxSmoke.Clear(); fxDamageSmoke.Clear(); fxKillFeed.Clear(); fxDebris.Clear(); fxMissileTrails.Clear(); fxEmp.Clear(); fxSeenImpactFx.Clear(); fxWrecks.Clear();
        shakeIntensity = 0f; hullHitFlash = 0f; shakeOffset = Vector2.Zero;
        fxHitMarkerTimer = 0f; fxHitMarkerColor = new Color(1f, 1f, 1f);
        _lastLockedTargetId = -1; _lockPulseTimer = 0f;
        fxInitialized = false;
        fxRngState = 0x9E3779B97F4A7C15UL;
    }

    void CycleTargetLock()
    {
        if (combatWorld == null) return;
        var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        var hostiles = combatWorld.Ships
            .Where(s => s.Team != player.Team && s.Alive && !s.Retreated)
            .OrderBy(s => (s.X - player.X) * (s.X - player.X) + (s.Y - player.Y) * (s.Y - player.Y))
            .ToList();
        if (hostiles.Count == 0) return;
        int idx = hostiles.FindIndex(s => s.Id == player.LockedTargetId);
        var next = hostiles[(idx + 1) % hostiles.Count];
        player.LockedTargetId = next.Id;
        SpawnFloater(next.X, next.Y, $"LOCK: {next.Name}", cyan);
    }

    void LockTargetAtScreen(Vector2 screenPos)
    {
        if (combatWorld == null) return;
        var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        CombatShip? best = null; float bestD = float.MaxValue;
        foreach (var s in combatWorld.Ships)
        {
            if (s.Team == player.Team || !s.Alive || s.Retreated) continue;
            float hitR = Math.Max(20f, (float)s.Hull.Radius * combatZoom + 10f);
            float d = CombatToScreen(s.X, s.Y).DistanceTo(screenPos);
            if (d <= hitR && d < bestD) { bestD = d; best = s; }
        }
        if (best == null) return;
        player.LockedTargetId = best.Id;
        SpawnFloater(best.X, best.Y, $"LOCK: {best.Name}", cyan);
    }

    void FocusFireAtScreen(Vector2 screenPos)
    {
        if (combatWorld == null) return;
        var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        CombatShip? best = null; float bestD = float.MaxValue;
        foreach (var s in combatWorld.Ships)
        {
            if (s.Team == player.Team || !s.Alive || s.Retreated) continue;
            float hitR = Math.Max(20f, (float)s.Hull.Radius * combatZoom + 10f);
            float d = CombatToScreen(s.X, s.Y).DistanceTo(screenPos);
            if (d <= hitR && d < bestD) { bestD = d; best = s; }
        }
        if (best != null)
        {
            CombatEngine.SetTeamFocusTarget(combatWorld, 0, best.Id);
            if (combatWorld.Team0FocusTargetId == best.Id)
                SpawnFloater(best.X, best.Y, "FOCUS FIRE!", amber);
        }
        else if (combatZoom < 0.70f || _combatPaused)
        {
            Vector2 worldPos = (screenPos - Center - shakeOffset) / combatZoom + combatCamPos;
            CombatEngine.SetTeamRallyPoint(combatWorld, 0, worldPos.X, worldPos.Y);
            _activeFleetOrder = FleetOrder.Hold;
            SpawnFloater(worldPos.X, worldPos.Y, "RALLY POINT", mint);
        }
        else if (combatWorld.Team0FocusTargetId != null)
        {
            combatWorld.Team0FocusTargetId = null;
            SpawnFloater(player.X, player.Y, "FOCUS CLEARED", dim);
        }
    }

    void SpawnFloater(double x, double y, string text, Color color)
    {
        if (fxFloaters.Count >= MaxFloaters) fxFloaters.RemoveAt(0);
        fxFloaters.Add(new FloaterFx { X = x, Y = y, Age = 0, Life = 1.2, Text = text, Color = color });
    }

    // Visual Slice 29: [TAB] cycles control to the next alive Team 0 ship
    // (ordered by Id, wrapping). Reuses the combat floater pool for the
    // cyan "CONTROL: <ShipName>" callout on the newly controlled ship.
    void CycleCombatShip()
    {
        if (combatWorld == null) return;
        var candidates = combatWorld.Ships
            .Where(s => s.Team == 0 && s.Alive && !s.Retreated)
            .OrderBy(s => s.Id).ToList();
        if (candidates.Count <= 1) return;
        int curIdx = candidates.FindIndex(s => s.IsPlayerControlled);
        var next = candidates[(curIdx + 1) % candidates.Count];
        if (!CombatEngine.SwitchPlayerShip(combatWorld, next.Id)) return;
        SpawnFloater(next.X, next.Y, $"CONTROL: {next.Name}", cyan);
    }

    void SpawnExplosion(double x, double y, double radius, bool isCapital = false)
    {
        if (fxExplosions.Count >= MaxExplosions) fxExplosions.RemoveAt(0);
        fxExplosions.Add(new ExplosionFx { X = x, Y = y, Age = 0, Life = 0.8, Radius = radius });
        if (isCapital) // Phase 23: delayed/wider secondary shockwave ring.
        {
            if (fxExplosions.Count >= MaxExplosions) fxExplosions.RemoveAt(0);
            fxExplosions.Add(new ExplosionFx { X = x, Y = y, Age = 0, Life = 1.15, Radius = radius * 1.6 });
        }
        int count = isCapital ? 24 : 12 + (int)(FxRand() * 5); // capital: 24 plasma/gold sparks
        for (int i = 0; i < count; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = isCapital ? 80 + FxRand() * 280 : 60 + FxRand() * 220;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Age = 0, Life = 0.5 + FxRand() * 0.3,
                Color = isCapital && FxRand() < 0.45 ? new Color(0.75f, 0.45f, 1f) // plasma violet
                    : FxRand() < 0.4 ? new Color(1f, 0.95f, 0.8f) : new Color(1f, 0.55f, 0.2f)
            });
        }
    }

    // Phase 23: shield-hemisphere shatter burst. 10 electric sparks radiate
    // from the shattered hemisphere perimeter plus a crisp 0.38s ring
    // (reuses the capped EmpFx pool, max 16).
    void SpawnShieldShatter(CombatShip s, bool front)
    {
        Color col = front ? cyan : violet;
        double centerAngle = front ? s.Angle : s.Angle + Math.PI;
        double px = s.X + Math.Cos(centerAngle) * s.Hull.Radius * 0.9;
        double py = s.Y + Math.Sin(centerAngle) * s.Hull.Radius * 0.9;
        for (int i = 0; i < 10; i++)
        {
            double a = centerAngle + (FxRand() - 0.5) * 2.7; // fan across the hemisphere
            double speed = 120 + FxRand() * 220;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx
            {
                X = px, Y = py, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Age = 0, Life = 0.35 + FxRand() * 0.25, Color = col
            });
        }
        if (fxEmp.Count >= MaxEmpFx) fxEmp.RemoveAt(0);
        fxEmp.Add(new EmpFx { X = s.X, Y = s.Y, Age = 0, Life = 0.38, Radius = s.Hull.Radius });
        if (s.Hull.Role != "fighter") SpawnFloater(s.X, s.Y, "SHIELD DOWN", cyan);
    }

    void AddKillFeed(string kind, string name, int team)
    {
        if (fxKillFeed.Count >= MaxKillFeed) fxKillFeed.RemoveAt(0);
        fxKillFeed.Add(new KillFeedEntry { Name = name, Team = team, Age = 0f, Kind = kind });
    }

    // Visual Slice 18: one capped smoke puff or ember from a crippled hull.
    void SpawnSmoke(double x, double y, double vx, double vy, bool ember)
    {
        if (fxSmoke.Count >= MaxSmoke) fxSmoke.RemoveAt(0);
        fxSmoke.Add(new SmokeFx
        {
            X = x, Y = y, Vx = vx, Vy = vy, Age = 0,
            Life = ember ? 0.5 + FxRand() * 0.4 : 1.2 + FxRand() * 0.8,
            Radius = ember ? 1.5 : 4.0 + FxRand() * 3.0, Ember = ember
        });
    }

    // Phase 85: one capped slow-drifting charcoal/amber puff from a crippled hull.
    void SpawnDamageSmoke(double x, double y, double vx, double vy, bool amber)
    {
        if (fxDamageSmoke.Count >= MaxDamageSmoke) fxDamageSmoke.RemoveAt(0);
        fxDamageSmoke.Add(new DamageSmokeFx
        {
            X = x, Y = y, Vx = vx, Vy = vy, Age = 0,
            Life = 1.4 + FxRand() * 1.0, Radius = 3.5 + FxRand() * 3.0, Amber = amber
        });
    }

    // Phase 85: crisp short-lived blue-white electrical short-circuit burst
    // (2-3 tiny fast sparks) from a crippled hull, via the capped spark pool.
    void SpawnElectricalArc(double x, double y)
    {
        int count = 2 + (int)(FxRand() * 2.0); // 2-3 sparks
        for (int i = 0; i < count; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 120.0 + FxRand() * 160.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Age = 0, Life = 0.15 + FxRand() * 0.15,
                Color = FxRand() < 0.5 ? new Color(0.6f, 0.85f, 1f) : new Color(0.9f, 0.97f, 1f)
            });
        }
    }

    void SpawnMuzzle(double x, double y, double angle = 0, WeaponArchetype archetype = WeaponArchetype.Autocannon, float heavyScale = 1f)
    {
        if (fxMuzzles.Count >= MaxMuzzleFlashes) fxMuzzles.RemoveAt(0);
        fxMuzzles.Add(new MuzzleFx { X = x, Y = y, Age = 0, Life = 0.08, Angle = angle, Archetype = archetype, HeavyScale = heavyScale });
    }

    static double WrapAngleFx(double a) { while (a > Math.PI) a -= Math.Tau; while (a < -Math.PI) a += Math.Tau; return a; }

    void SpawnFlareBurst(double x, double y)
    {
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.Tau / 6.0 + FxRand() * 0.3;
            double speed = 55.0 + FxRand() * 45.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.9 + FxRand() * 0.5, Color = new Color(1f, 0.75f, 0.25f) });
            SpawnSmoke(x, y, Math.Cos(a) * 12.0, Math.Sin(a) * 12.0, false);
        }
    }

    void SpawnFlankCritFx(double x, double y)
    {
        // Phase 87: throttled gold floater (offset above the hit so it does
        // not collide with numeric damage floaters) + 4 extra gold-white
        // crit sparks. CombatImpact carries no Damage, so throttle on the
        // visual-only RNG and respect the floater pool cap.
        if (fxFloaters.Count < MaxFloaters && FxRand() < 0.45)
            SpawnFloater(x, y - 12, "FLANK!", new Color(1.0f, 0.85f, 0.25f));
        for (int i = 0; i < 4; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 100.0 + FxRand() * 160.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.35 + FxRand() * 0.3, Color = FxRand() < 0.5 ? new Color(1f, 0.95f, 0.8f) : new Color(1f, 0.85f, 0.3f) });
        }
    }

    void SpawnWarpInFlash(CombatShip s)
    {
        Color col = s.Team == 0 ? cyan : coral;
        SpawnEmp(s.X, s.Y, Math.Max(30.0, s.Hull.Radius * 2.5));
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.Tau / 8.0 + FxRand() * 0.3;
            double speed = 120.0 + FxRand() * 140.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = s.X, Y = s.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.45 + FxRand() * 0.3, Color = col });
        }
        AddKillFeed(s.Team == 0 ? "QRF" : "WAVE", s.Name, s.Team);
    }

    void SpawnEmp(double x, double y, double radius)
    {
        if (fxEmp.Count >= MaxEmpFx) fxEmp.RemoveAt(0);
        fxEmp.Add(new EmpFx { X = x, Y = y, Age = 0, Life = 0.55, Radius = radius });
    }

    void SpawnDebris(double x, double y, bool isCapital = false)
    {
        int count = isCapital ? 10 : 5 + (int)(FxRand() * 3); // capital: 10 shards, else 5-7
        for (int i = 0; i < count; i++)
        {
            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
            double a = FxRand() * Math.Tau;
            double speed = 20 + FxRand() * 70;
            fxDebris.Add(new DebrisFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Angle = FxRand() * Math.Tau, Spin = (FxRand() - 0.5) * 6.0,
                Age = 0, Life = 2.5 + FxRand() * 2.0, Size = 2.5 + FxRand() * 4.0
            });
        }
    }

    // Phase 48: charred hulk left drifting after a ship is destroyed.
    void SpawnWreck(CombatShip s)
    {
        if (fxWrecks.Count >= MaxWrecks) fxWrecks.RemoveAt(0);
        fxWrecks.Add(new WreckFx
        {
            HullId = s.Hull.Id, X = s.X, Y = s.Y,
            Vx = s.Vx * 0.45, Vy = s.Vy * 0.45,
            Angle = s.Angle, Spin = (FxRand() - 0.5) * 0.9,
            Radius = s.Hull.Radius, Age = 0, Life = 14.0, SmokeTimer = 0f
        });
    }

    // Detect transitions (death / shield drop / turret fire) and age all
    // effects. Called once per _Draw from DrawCombat.
    void UpdateCombatFx(CombatWorld w, float dt)
    {
        if (!ReferenceEquals(fxWorld, w)) { fxWorld = w; ResetCombatFx(); }
        _lockPulseTimer = Math.Max(0f, _lockPulseTimer - dt);
        // Phase 63: trigger acquisition pulse on change to a new valid hostile lock.
        {
            var lockPlayer = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
            int currentLockId = lockPlayer?.LockedTargetId ?? -1;
            if (currentLockId != _lastLockedTargetId)
            {
                _lastLockedTargetId = currentLockId;
                if (currentLockId >= 0 && lockPlayer != null)
                {
                    var lt = w.Ships.FirstOrDefault(s => s.Id == currentLockId && s.Alive && !s.Retreated && s.Team != lockPlayer.Team);
                    if (lt != null) _lockPulseTimer = 0.35f;
                }
            }
        }
        hullHitFlash = Math.Max(0f, hullHitFlash - dt * 3.5f);
        // Phase 92: locked-target hit-marker flash. Trigger once per fresh
        // impact (RemainingTicks == MaxTicks, as with flank/flare FX above)
        // on the player's locked target, then decay each frame.
        fxHitMarkerTimer = MathF.Max(0f, fxHitMarkerTimer - dt);
        {
            var hitPlayer = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
            CombatShip? lockedTarget = null;
            if (hitPlayer != null && hitPlayer.LockedTargetId is int lid)
                lockedTarget = w.Ships.FirstOrDefault(s => s.Id == lid && s.Alive && !s.Retreated && s.Team != hitPlayer.Team);
            if (lockedTarget != null)
            {
                foreach (var hit in w.Impacts)
                {
                    if (hit.RemainingTicks != hit.MaxTicks) continue;
                    bool onTarget = hit.TargetShipId == lockedTarget.Id
                        || Math.Sqrt((hit.X - lockedTarget.X) * (hit.X - lockedTarget.X) + (hit.Y - lockedTarget.Y) * (hit.Y - lockedTarget.Y)) <= lockedTarget.Hull.Radius + 10.0;
                    if (!onTarget) continue;
                    if (hit.Kind == "flank_crit") fxHitMarkerColor = new Color(1f, 0.85f, 0.25f); // #ffd940 gold
                    else if (hit.Kind == "shield") fxHitMarkerColor = new Color(0.36f, 0.90f, 1f); // #5ce6ff cyan
                    else if (hit.Kind == "armor_ricochet") fxHitMarkerColor = new Color(0.75f, 0.82f, 0.90f); // cool steel-silver
                    else if (hit.Kind == "armor") fxHitMarkerColor = new Color(1f, 0.67f, 0.23f); // #ffaa3b amber
                    else if (hit.Kind == "hull") fxHitMarkerColor = new Color(1f, 0.35f, 0.32f); // #ff5a52 coral
                    else continue;
                    fxHitMarkerTimer = 0.22f;
                }
            }
        }
        // Damped screen-shake: exponential decay, deterministic jitter.
        shakeIntensity *= MathF.Exp(-5f * dt);
        if (shakeIntensity <= 0.1f) { shakeIntensity = 0f; shakeOffset = Vector2.Zero; }
        else
        {
            double t = Time.GetTicksMsec() / 1000.0;
            shakeOffset = new Vector2((float)Math.Sin(t * 47.0), (float)Math.Cos(t * 53.0)) * shakeIntensity * 0.5f;
        }
        foreach (var s in w.Ships)
        {
            if (!fxShips.TryGetValue(s.Id, out var st))
            {
                st = new ShipFxState { PrevAlive = s.Alive, PrevFront = s.FrontShield, PrevRear = s.RearShield, PrevArmor = s.Armor, PrevHullHp = s.HullHp, PrevCooldowns = new int[s.Turrets.Length], PrevAngle = s.Angle, PrevCrippled = s.IsCrippled, PrevSystemActive = s.IsSystemActive, PrevOrder = s.Order };
                fxShips[s.Id] = st;
            }
            if (st.Seen)
            {
                if (st.PrevAlive && !s.Alive && !s.Retreated)
                {
                    bool isCapital = s.Hull.Radius >= 22; // cruiser/destroyer/carrier
                    bool isTrueCapital = s.Hull.Mass >= 400; // Phase W10: HeavyCruiser 480t / BastionCarrier 850t
                    if (isTrueCapital)
                    {
                        // Phase W10: capital-ship destruction drama — bold
                        // floater + highlighted kill-feed callout instead of
                        // the standard ship-loss line.
                        bool hostile = s.Team == 1;
                        Color capitalColor = hostile ? new Color(1f, 0.85f, 0.28f) : new Color(1f, 0.38f, 0.34f);
                        AddKillFeed(hostile ? "CAPSUNK" : "CAPLOST", s.Name, s.Team);
                        SpawnFloater(s.X, s.Y - 14.0, $"★ {s.Hull.Role.ToUpperInvariant()} DESTROYED!", capitalColor);
                        // 10 extra slow-drifting fiery hull-fragment sparks
                        // into the existing capped MaxSparks pool.
                        for (int i = 0; i < 10; i++)
                        {
                            double a = FxRand() * Math.Tau;
                            double speed = 15.0 + FxRand() * 45.0;
                            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                            fxSparks.Add(new SparkFx
                            {
                                X = s.X, Y = s.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                                Age = 0, Life = 1.2 + FxRand() * 1.0,
                                Color = FxRand() < 0.5 ? new Color(1f, 0.55f, 0.15f) : new Color(1f, 0.85f, 0.3f)
                            });
                        }
                    }
                    else
                    {
                        AddKillFeed(s.Team == 1 ? "KILL" : "LOST", s.Name, s.Team);
                        SpawnFloater(s.X, s.Y, "DESTROYED", new Color(1f, 0.45f, 0.2f));
                    }
                    SpawnExplosion(s.X, s.Y, s.Hull.Radius, isCapital);
                    SpawnDebris(s.X, s.Y, isCapital);
                    SpawnWreck(s);
                    shakeIntensity += (float)Math.Clamp(6.0 + s.Hull.Radius * 0.1, 6.0, 12.0);
                    if (isCapital) shakeIntensity += 14f; // Phase 23: capital-ship impulse
                }
                if (!st.PrevOverloaded && s.IsOverloaded)
                {
                    SpawnEmp(s.X, s.Y, s.Hull.Radius);
                    SpawnFloater(s.X, s.Y, "OVERLOAD!", new Color(1f, 0.35f, 0.1f));
                    if (s.IsPlayerControlled) shakeIntensity += 10f;
                    if (s.IsPlayerControlled || s.Hull.Role is "cruiser" or "carrier" or "destroyer" or "corvette")
                        AddKillFeed("OVL", s.Name, s.Team);
                }
                // Phase 23: shield-hemisphere shatter bursts.
                if (s.Alive && !s.Retreated && s.ShieldsUp)
                {
                    if (st.PrevFront > 1.0 && s.FrontShield <= 0.1) SpawnShieldShatter(s, front: true);
                    if (st.PrevRear > 1.0 && s.RearShield <= 0.1) SpawnShieldShatter(s, front: false);
                }
                if (!st.PrevVenting && s.Venting) SpawnFloater(s.X, s.Y, "VENTING", cyan);
                if (st.PrevVenting && !s.Venting && s.Alive && !s.IsOverloaded && s.TotalFlux <= 0.01) SpawnFloater(s.X, s.Y - 6.0, "FLUX CLEAR", emerald);
                if (!st.PrevCrippled && s.IsCrippled) SpawnFloater(s.X, s.Y, "CRIPPLED!", coral);
                if (st.PrevOrder != FleetOrder.Retreat && s.Order == FleetOrder.Retreat && s.Team == 0 && !s.IsPlayerControlled && s.Hull.MaxHull > 0 && s.HullHp < s.Hull.MaxHull * 0.20)
                    SpawnFloater(s.X, s.Y, "DISENGAGING!", amber);
                if (!st.PrevSystemActive && s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.FlareLauncher) SpawnFlareBurst(s.X, s.Y);
                if (s.IsPlayerControlled && s.HullHp < st.PrevHullHp - 0.5) hullHitFlash = 1.0f;
                if (s.FrontShield < st.PrevFront - 0.01) st.FrontFlash = 0.2f;
                if (s.RearShield < st.PrevRear - 0.01) st.RearFlash = 0.2f;
                // Visual Slice 37: crisp rising damage floaters (Pilot/Tactical only).
                if (combatZoom >= 0.28f)
                {
                    double shieldDmg = (st.PrevFront - s.FrontShield) + (st.PrevRear - s.RearShield);
                    if (shieldDmg >= 12.0) SpawnFloater(s.X, s.Y, $"-{Math.Round(shieldDmg)}", cyan);
                    double armorDmg = st.PrevArmor - s.Armor;
                    if (armorDmg >= 12.0) SpawnFloater(s.X, s.Y, $"-{Math.Round(armorDmg)}", amber);
                    double hullDmg = st.PrevHullHp - s.HullHp;
                    if (hullDmg >= 12.0) SpawnFloater(s.X, s.Y, $"-{Math.Round(hullDmg)}", coral);
                }
                for (int i = 0; i < s.Turrets.Length && i < st.PrevCooldowns.Length; i++)
                    if (s.Turrets[i].Cooldown > st.PrevCooldowns[i])
                    {
                        float heavyScale = s.Turrets[i].Def.Damage >= 55 ? (float)Math.Clamp(0.85 + s.Turrets[i].Def.Damage / 55.0, 0.9, 2.2) : 1f;
                        if (s.IsPlayerControlled && s.Turrets[i].Def.Damage >= 55)
                            shakeIntensity = MathF.Min(18f, shakeIntensity + 2.4f);
                        SpawnMuzzle(s.X + Math.Cos(s.Angle) * s.Turrets[i].Def.LocalX - Math.Sin(s.Angle) * s.Turrets[i].Def.LocalY,
                                    s.Y + Math.Sin(s.Angle) * s.Turrets[i].Def.LocalX + Math.Cos(s.Angle) * s.Turrets[i].Def.LocalY,
                                    s.Turrets[i].AimAngle, s.Turrets[i].Def.Archetype, heavyScale);
                    }
            }
            else if (!st.Seen && fxInitialized && w.Tick > 5 && s.CarrierParentId.HasValue) // Phase 23: new strike craft
            {
                AddKillFeed("WING", s.Name, s.Team);
                // Phase 73: carrier launch bay flash — crisp cyan muzzle burst
                // plus fast thrust sparks trailing opposite the launch heading.
                SpawnMuzzle(s.X, s.Y, s.Angle, WeaponArchetype.PulseLaser);
                for (int i = 0; i < 5; i++)
                {
                    double a = -s.Angle + (FxRand() - 0.5) * 0.4;
                    double speed = 180.0 + FxRand() * 140.0;
                    if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                    fxSparks.Add(new SparkFx { X = s.X, Y = s.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.35 + FxRand() * 0.25, Color = cyan });
                }
            }
            else if (!st.Seen && fxInitialized && w.Tick > 5 && !s.CarrierParentId.HasValue) // Phase 47: reinforcement wave warp-in
                SpawnWarpInFlash(s);
            st.RcsDelta = st.Seen ? WrapAngleFx(s.Angle - st.PrevAngle) : 0.0;
            st.Seen = true; st.PrevAlive = s.Alive; st.PrevOverloaded = s.IsOverloaded; st.PrevVenting = s.Venting; st.PrevCrippled = s.IsCrippled; st.PrevSystemActive = s.IsSystemActive; st.PrevFront = s.FrontShield; st.PrevRear = s.RearShield; st.PrevArmor = s.Armor; st.PrevHullHp = s.HullHp; st.PrevAngle = s.Angle; st.PrevOrder = s.Order;
            for (int i = 0; i < s.Turrets.Length && i < st.PrevCooldowns.Length; i++) st.PrevCooldowns[i] = s.Turrets[i].Cooldown;
            st.FrontFlash = Math.Max(0f, st.FrontFlash - dt); st.RearFlash = Math.Max(0f, st.RearFlash - dt);
            // Visual Slice 18: crippled hulls (<50% HP) trail smoke/embers.
            // Rate rises as hull falls; pool is capped, so this never grows unbounded.
            if (s.Alive && !s.Retreated && s.Hull.MaxHull > 0 && s.HullHp < s.Hull.MaxHull * 0.50)
            {
                double frac = s.HullHp / s.Hull.MaxHull; // 0..0.5
                st.SmokeTimer += dt;
                float interval = (float)(0.35 - 0.23 * (0.5 - frac) / 0.5); // 0.35s at 50% -> 0.12s at 0%
                while (st.SmokeTimer >= interval)
                {
                    st.SmokeTimer -= interval;
                    double a = FxRand() * Math.Tau;
                    double off = FxRand() * s.Hull.Radius * 0.5;
                    bool ember = FxRand() < 0.3;
                    double speed = ember ? 25.0 + FxRand() * 35.0 : 8.0 + FxRand() * 18.0;
                    SpawnSmoke(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off,
                        Math.Cos(a) * speed - s.Vx * 0.1, Math.Sin(a) * speed - s.Vy * 0.1, ember);
                }
            }
            else st.SmokeTimer = 0f;
            // Phase 85: crippled (<30% hull) ships smoke and arc when zoomed in.
            if (s.Alive && !s.Retreated && s.IsCrippled && (float)s.Hull.Radius * combatZoom >= 8f)
            {
                st.DamageSmokeTimer += dt;
                while (st.DamageSmokeTimer >= 0.18f)
                {
                    st.DamageSmokeTimer -= 0.18f;
                    double a = FxRand() * Math.Tau;
                    double off = FxRand() * s.Hull.Radius * 0.5;
                    SpawnDamageSmoke(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off,
                        (FxRand() - 0.5) * 14.0 - s.Vx * 0.05, (FxRand() - 0.5) * 14.0 - s.Vy * 0.05,
                        FxRand() < 0.35);
                }
                st.ArcTimer += dt;
                if (st.ArcTimer >= 0.35f + (float)FxRand() * 0.4f)
                {
                    st.ArcTimer = 0f;
                    double a = FxRand() * Math.Tau;
                    double off = FxRand() * s.Hull.Radius * 0.5;
                    SpawnElectricalArc(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off);
                }
            }
            else { st.DamageSmokeTimer = 0f; st.ArcTimer = 0f; }
            // Phase 37: occasional tiny cyan vent sparks from the flanks
            // while venting (screen-size gated like the drawn plumes).
            if (s.Venting && s.Alive && !s.Retreated && (float)s.Hull.Radius * combatZoom >= 10f && FxRand() < 0.5)
            {
                double side = FxRand() < 0.5 ? -1.0 : 1.0;
                double rx = -Math.Sin(s.Angle), ry = Math.Cos(s.Angle); // right vector
                double ox = s.X + rx * side * s.Hull.Radius * 1.45;
                double oy = s.Y + ry * side * s.Hull.Radius * 1.45;
                double speed = 40.0 + FxRand() * 70.0;
                if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                fxSparks.Add(new SparkFx
                {
                    X = ox, Y = oy, Vx = rx * side * speed + (FxRand() - 0.5) * 30.0,
                    Vy = ry * side * speed + (FxRand() - 0.5) * 30.0,
                    Age = 0, Life = 0.25 + FxRand() * 0.25,
                    Color = FxRand() < 0.5 ? new Color(0.36f, 0.9f, 1f) : new Color(0.85f, 0.98f, 1f)
                });
            }
            // Phase W11: heavy ships coasting forward fire bow retro RCS.
            if (s.Alive && !s.Retreated && !s.Thrusting && s.Hull.Mass >= 150 && (float)s.Hull.Radius * combatZoom >= 10f)
            {
                double speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
                double fwdDot = speed > 0 ? (s.Vx * Math.Cos(s.Angle) + s.Vy * Math.Sin(s.Angle)) / speed : 0.0;
                if (speed > 18.0 && fwdDot > 0.4)
                {
                    st.BrakeRcsTimer += dt;
                    while (st.BrakeRcsTimer >= 0.22f)
                    {
                        st.BrakeRcsTimer -= 0.22f;
                        double fx = Math.Cos(s.Angle), fy = Math.Sin(s.Angle);
                        double rx = -fy, ry = fx; // right vector
                        for (int side = -1; side <= 1; side += 2)
                        {
                            double a = s.Angle + side * 0.45;
                            double spd = 60.0 + FxRand() * 50.0;
                            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                            fxSparks.Add(new SparkFx
                            {
                                X = s.X + fx * s.Hull.Radius * 0.85 + rx * side * s.Hull.Radius * 0.35,
                                Y = s.Y + fy * s.Hull.Radius * 0.85 + ry * side * s.Hull.Radius * 0.35,
                                Vx = Math.Cos(a) * spd, Vy = Math.Sin(a) * spd,
                                Age = 0, Life = 0.25 + FxRand() * 0.15,
                                Color = new Color(0.85f, 0.93f, 1f) // cool-white
                            });
                        }
                    }
                }
                else st.BrakeRcsTimer = 0f;
            }
            else st.BrakeRcsTimer = 0f;
            // Engine trail: push while thrusting, drop oldest otherwise.
            if (s.Thrusting && s.Alive && !s.Retreated)
            {
                if (st.TrailCount < TrailPoints) { st.Trail[(st.TrailHead + st.TrailCount) % TrailPoints] = new Vector2((float)s.X, (float)s.Y); st.TrailCount++; }
                else { st.Trail[st.TrailHead] = new Vector2((float)s.X, (float)s.Y); st.TrailHead = (st.TrailHead + 1) % TrailPoints; }
            }
            else if (st.TrailCount > 0) { st.TrailHead = (st.TrailHead + 1) % TrailPoints; st.TrailCount--; }
        }
        // Phase 7: curved missile smoke ribbons, updated once per frame.
        {
            var liveIds = new HashSet<int>();
            foreach (var pr in w.Projectiles) if (pr.Kind == "missile" && pr.Active) liveIds.Add(pr.Id);
            foreach (var id in fxMissileTrails.Keys.Where(id => !liveIds.Contains(id)).ToList()) fxMissileTrails.Remove(id);
            foreach (var pr in w.Projectiles)
            {
                if (pr.Kind != "missile" || !pr.Active) continue;
                if (!fxMissileTrails.TryGetValue(pr.Id, out var trail))
                {
                    trail = new List<Vector2>(); fxMissileTrails[pr.Id] = trail; // empty: no uninitialized (0,0) entries
                }
                trail.Add(new Vector2((float)pr.X, (float)pr.Y));
                if (trail.Count > 12) trail.RemoveAt(0); // drop oldest
            }
        }
        foreach (var imp in w.Impacts)
        {
            if (imp.Kind != "flank_crit" && imp.Kind != "flare_burst" && imp.Kind != "armor_ricochet") continue;
            if (imp.RemainingTicks != imp.MaxTicks) continue;
            if (!fxSeenImpactFx.Add($"{w.Tick}|{imp.Kind}|{imp.X}|{imp.Y}")) continue;
            if (imp.Kind == "flank_crit") SpawnFlankCritFx(imp.X, imp.Y);
            else if (imp.Kind == "armor_ricochet")
            {
                // Phase W7: 3-4 fast glancing silver-white sparks deflected
                // roughly perpendicular to the impact normal.
                int count = 3 + (FxRand() < 0.5 ? 1 : 0);
                double side = FxRand() < 0.5 ? 1.0 : -1.0;
                for (int i = 0; i < count; i++)
                {
                    double a = imp.Angle + side * Math.PI / 2.0 + (FxRand() - 0.5) * 0.6;
                    double speed = 220.0 + FxRand() * 200.0;
                    if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                    fxSparks.Add(new SparkFx { X = imp.X, Y = imp.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.25 + FxRand() * 0.2, Color = new Color(0.88f, 0.93f, 1.0f) });
                }
            }
            else SpawnFlareBurst(imp.X, imp.Y);
        }
        // Phase 37: continuous BeamLance contact scorch sparks, 1-2 per
        // active hitting beam per frame, capped by the shared spark pool.
        foreach (var beam in w.Beams)
        {
            if (!beam.HitTarget || beam.Archetype != WeaponArchetype.BeamLance) continue;
            int count = FxRand() < 0.5 ? 1 : 2;
            for (int i = 0; i < count; i++)
            {
                double a = FxRand() * Math.Tau;
                double speed = 60.0 + FxRand() * 160.0;
                if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
                fxSparks.Add(new SparkFx
                {
                    X = beam.EndX, Y = beam.EndY, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                    Age = 0, Life = 0.25 + FxRand() * 0.25,
                    Color = FxRand() < 0.4 ? new Color(0.36f, 0.9f, 1f)
                        : FxRand() < 0.5 ? new Color(1f, 1f, 1f) : new Color(1f, 0.8f, 0.3f)
                });
            }
        }
        for (int i = fxExplosions.Count - 1; i >= 0; i--) { var e = fxExplosions[i]; e.Age += dt; if (e.Age >= e.Life) fxExplosions.RemoveAt(i); else fxExplosions[i] = e; }
        for (int i = fxSparks.Count - 1; i >= 0; i--) { var p = fxSparks[i]; p.Age += dt; if (p.Age >= p.Life) { fxSparks.RemoveAt(i); continue; } p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vx *= 0.92; p.Vy *= 0.92; fxSparks[i] = p; }
        for (int i = fxMuzzles.Count - 1; i >= 0; i--) { var m = fxMuzzles[i]; m.Age += dt; if (m.Age >= m.Life) fxMuzzles.RemoveAt(i); else fxMuzzles[i] = m; }
        for (int i = fxSmoke.Count - 1; i >= 0; i--) { var p = fxSmoke[i]; p.Age += dt; if (p.Age >= p.Life) { fxSmoke.RemoveAt(i); continue; } p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vx *= 0.98; p.Vy *= 0.98; fxSmoke[i] = p; }
        for (int i = fxDamageSmoke.Count - 1; i >= 0; i--) { var p = fxDamageSmoke[i]; p.Age += dt; if (p.Age >= p.Life) { fxDamageSmoke.RemoveAt(i); continue; } p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vx *= 0.98; p.Vy *= 0.98; fxDamageSmoke[i] = p; }
        for (int i = fxFloaters.Count - 1; i >= 0; i--) { var f = fxFloaters[i]; f.Age += dt; if (f.Age >= f.Life) fxFloaters.RemoveAt(i); else fxFloaters[i] = f; }
        for (int i = fxDebris.Count - 1; i >= 0; i--) { var d = fxDebris[i]; d.Age += dt; if (d.Age >= d.Life) { fxDebris.RemoveAt(i); continue; } d.X += d.Vx * dt; d.Y += d.Vy * dt; d.Vx *= 0.99; d.Vy *= 0.99; d.Angle += d.Spin * dt; fxDebris[i] = d; }
        for (int i = fxKillFeed.Count - 1; i >= 0; i--) { var k = fxKillFeed[i]; k.Age += dt; if (k.Age >= KillFeedLifetime) fxKillFeed.RemoveAt(i); else fxKillFeed[i] = k; }
        for (int i = fxEmp.Count - 1; i >= 0; i--) { var e = fxEmp[i]; e.Age += dt; if (e.Age >= e.Life) fxEmp.RemoveAt(i); else fxEmp[i] = e; }
        // Phase 48: drift charred hulks, damping velocity and slowly
        // rotating; emit dark smoke / orange embers while still burning.
        for (int i = fxWrecks.Count - 1; i >= 0; i--)
        {
            var wk = fxWrecks[i]; wk.Age += dt;
            if (wk.Age >= wk.Life) { fxWrecks.RemoveAt(i); continue; }
            wk.X += wk.Vx * dt; wk.Y += wk.Vy * dt;
            wk.Vx *= 0.992; wk.Vy *= 0.992;
            wk.Angle += wk.Spin * dt;
            if (wk.Age < wk.Life * 0.75)
            {
                wk.SmokeTimer += dt;
                float interval = 0.22f + (float)FxRand() * 0.18f;
                while (wk.SmokeTimer >= interval)
                {
                    wk.SmokeTimer -= interval;
                    double a = FxRand() * Math.Tau;
                    double off = FxRand() * wk.Radius * 0.5;
                    bool ember = FxRand() < 0.3;
                    double speed = ember ? 25.0 + FxRand() * 35.0 : 8.0 + FxRand() * 18.0;
                    SpawnSmoke(wk.X + Math.Cos(a) * off, wk.Y + Math.Sin(a) * off,
                        Math.Cos(a) * speed - wk.Vx * 0.1, Math.Sin(a) * speed - wk.Vy * 0.1, ember);
                }
            }
            fxWrecks[i] = wk;
        }
        fxInitialized = true; // Phase 49: first pass done; later new ships may announce warp-in
    }

    void DrawEngineTrail(ShipFxState st, CombatShip s)
    {
        if (st.TrailCount < 2) return;
        Color col = s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive ? new Color(1f, 0.72f, 0.25f)
            : s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.PhaseCloak ? violet
            : new Color(0.36f, 0.8f, 1f);
        // Tapered ribbon: two passes over one pre-sized buffer.
        Span<Vector2> pts = stackalloc Vector2[TrailPoints];
        for (int i = 0; i < st.TrailCount; i++) pts[i] = CombatToScreen(st.Trail[(st.TrailHead + i) % TrailPoints].X, st.Trail[(st.TrailHead + i) % TrailPoints].Y);
        DrawPolyline(pts[..st.TrailCount], new Color(col, 0.18f), 5f, true);
        DrawPolyline(pts[..st.TrailCount], new Color(col, 0.55f), 2.2f, true);
    }

    // Phase 85: faction-tinted dynamic exhaust plume behind moving ships.
    // Length scales with speed/maxSpeed; BurnDrive boosts 1.7x with a bloom
    // ring. Large hulls (Radius >= 18, cruiser/carrier/destroyer/freighter)
    // get twin rear nozzles; smaller hulls get one focused main plume.
    void DrawEngineExhaustPlume(CombatShip s, Vector2 sp, Vector2 fwd, Vector2 right, float r, int tick)
    {
        double speed = Math.Sqrt(s.Vx * s.Vx + s.Vy * s.Vy);
        if (speed <= 10.0 || s.Hull.MaxSpeed <= 0) return;
        // r is screen-space (Hull.Radius * combatZoom, zoom floor 0.14): below
        // ~2.5px the plume triangle collapses to sub-pixel vertices and Godot
        // rejects it ("Invalid polygon data, triangulation failed").
        if (r < 2.5f) return;
        bool burnDrive = s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive;
        float frac = (float)Math.Clamp(speed / s.Hull.MaxSpeed, 0.0, 1.5);
        // Phase W11: class-weighted plume geometry. Capitals: wider, slower
        // flicker (0.18). Light craft: longer, narrower, sharper flicker.
        bool capital = s.Hull.Mass >= 400;
        bool lightCraft = s.Hull.Mass <= 60;
        float flicker = capital ? 0.94f + 0.06f * MathF.Sin(tick * 0.18f + s.Id * 2.399f)
            : lightCraft ? 0.90f + 0.10f * MathF.Sin(tick * 1.6f + s.Id * 2.399f)
            : 0.92f + 0.08f * MathF.Sin(tick * 0.9f + s.Id * 2.399f);
        float plumeLen = r * (1.0f + 1.8f * frac) * flicker * (burnDrive ? 1.7f : 1f) * (lightCraft ? 1.18f : 1f);
        float plumeHalf = r * (0.22f + 0.12f * frac) * flicker * (capital ? 1.45f : lightCraft ? 0.7f : 1f);
        Color core = s.Team == 1 ? new Color(1f, 0.886f, 0.604f) : new Color(0.608f, 0.933f, 1f); // #ffe29a / #9beeff
        Color glow = s.Team == 1 ? new Color(1f, 0.353f, 0.133f) : new Color(0.149f, 0.47f, 1f); // #ff5a22 / #2678ff
        bool twin = s.Hull.Radius >= 18 && s.Hull.Role is "cruiser" or "carrier" or "destroyer" or "freighter";
        for (int nozzle = 0; nozzle < (twin ? 2 : 1); nozzle++)
        {
            float off = twin ? (nozzle == 0 ? -0.55f : 0.55f) : 0f;
            Vector2 nozzlePos = sp - fwd * (r * 0.8f) + right * (off * r);
            float half = plumeHalf * (twin ? 0.7f : 1f);
            // Inner layers shrink half/length further; skip any layer whose
            // base or tip separation is sub-pixel (degenerate triangle).
            void Layer(float halfScale, float lenScale, Color col)
            {
                float h = half * halfScale;
                float len = plumeLen * lenScale;
                if (h < 0.5f || len < 1.2f) return;
                DrawPolygon([nozzlePos + right * h, nozzlePos - right * h, sp - fwd * len + right * (off * r)], [col]);
            }
            Layer(1f, 1f, new Color(glow, burnDrive ? 0.85f : 0.65f));
            Layer(0.45f, 0.65f, new Color(core, 0.9f));
            Layer(0.2f, 0.4f, new Color(1f, 1f, 1f, 0.85f));
            if (twin) DrawCircle(nozzlePos, 2.5f, new Color(glow, 0.95f)); // crisp nozzle cap
        }
        if (burnDrive)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(tick * 0.12f + s.Id * 1.7f);
            DrawArc(sp - fwd * (r * 0.8f), r * 0.6f, 0, MathF.Tau, 24, new Color(core, 0.5f + 0.4f * pulse), 2.2f, true); // bloom ring
            foreach (float f in new[] { 0.55f, 0.82f }) // Mach shock ellipses
            {
                var center = sp - fwd * (plumeLen * f);
                float halfW = plumeHalf * (1f - f * 0.65f);
                var ellipse = new Vector2[13];
                for (int k = 0; k < 12; k++) { double a = k * Math.Tau / 12.0; ellipse[k] = center + fwd * (float)(Math.Cos(a) * r * 0.14f) + right * (float)(Math.Sin(a) * halfW); }
                ellipse[12] = ellipse[0];
                DrawPolyline(ellipse, new Color(1f, 0.85f, 0.45f, 0.45f + 0.35f * pulse), 1.6f, true);
            }
        }
    }

    void DrawOverloadArcs(Vector2 sp, float r, CombatShip s)
    {
        ulong seed = (ulong)Time.GetTicksMsec() * 2654435761UL ^ (ulong)(s.Id * 40503);
        for (int arc = 0; arc < 3; arc++)
        {
            var pts = new Vector2[5];
            double start = (seed % 628) / 100.0 + arc * 2.1;
            for (int i = 0; i < pts.Length; i++)
            {
                seed = seed * 6364136223846793005UL + 1442695040888963407UL;
                double a = start + i * 0.45;
                float rr = r + 4f + (float)((seed >> 33) % 100) / 100f * 7f;
                pts[i] = sp + new Vector2(MathF.Cos((float)a), MathF.Sin((float)a)) * rr;
            }
            DrawPolyline(pts, new Color(arc % 2 == 0 ? 0.4f : 1f, arc % 2 == 0 ? 0.9f : 0.45f, 1f, 0.85f), 1.4f, true);
        }
    }

    void DrawFloaters()
    {
        if (combatZoom < 0.28f) return; // skip at Fleet zoom
        var font = ThemeDB.FallbackFont;
        foreach (var f in fxFloaters)
        {
            float t = (float)(f.Age / f.Life);
            var p = CombatToScreen(f.X, f.Y) + new Vector2(0, -20f - (float)f.Age * 40f);
            float w = font.GetStringSize(f.Text, HorizontalAlignment.Left, -1, 13).X;
            DrawString(font, p - new Vector2(w / 2f, 0), f.Text, fontSize: 13, modulate: new Color(f.Color, 1f - t));
        }
    }

    void DrawTargetLockReticle(CombatWorld w)
    {
        if (combatZoom < 0.28f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        CombatShip? target = null; double best = double.MaxValue;
        if (player.LockedTargetId is int lid)
        {
            var lt = w.Ships.FirstOrDefault(s => s.Id == lid && s.Alive && !s.Retreated && s.Team != player.Team);
            if (lt != null) { target = lt; best = Math.Sqrt((lt.X - player.X) * (lt.X - player.X) + (lt.Y - player.Y) * (lt.Y - player.Y)); }
        }
        if (target == null)
        {
            foreach (var s in w.Ships)
            {
                if (!s.Alive || s.Retreated || s.Team == player.Team) continue;
                double d = Math.Sqrt((s.X - player.X) * (s.X - player.X) + (s.Y - player.Y) * (s.Y - player.Y));
                if (d < best) { best = d; target = s; }
            }
        }
        if (target == null) return;
        var c = CombatToScreen(target.X, target.Y);
        float half = Math.Max(18f, (float)target.Hull.Radius * combatZoom + 14f);
        float rot = (float)(Time.GetTicksMsec() / 1000.0) * 1.5f;
        var u = new Vector2(MathF.Cos(rot), MathF.Sin(rot));
        var v = new Vector2(-u.Y, u.X);
        var col = new Color(1f, 0.45f, 0.45f, 0.95f); // soft coral-red
        foreach (float sx in new[] { -1f, 1f }) foreach (float sy in new[] { -1f, 1f })
        {
            var corner = c + u * (sx * half) + v * (sy * half);
            DrawLine(corner, corner - u * (sx * 10f), col, 2f, true);
            DrawLine(corner, corner - v * (sy * 10f), col, 2f, true);
        }
        if (_lockPulseTimer > 0f) // Phase 63: contracting coral acquisition ring
        {
            float pulseFrac = _lockPulseTimer / 0.35f;
            DrawArc(c, half * (1.0f + pulseFrac * 1.1f), 0, MathF.Tau, 32, new Color(coral, pulseFrac * 0.85f), 2.0f, true);
        }
        var font = ThemeDB.FallbackFont;
        string label = $"{best:0}u";
        float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X;
        DrawString(font, c + new Vector2(-lw / 2f, half + 16f), label, fontSize: 11, modulate: col);

        // Visual Slice 44: target lead indicator pip. Intercept time from
        // the player's fastest non-PD turret (fallback 550.0), clamped.
        double primaryProjSpeed = 0.0; // fastest non-PD speed, else 550.0 fallback
        foreach (var t in player.Turrets)
            if (t.Def.WeaponKind != "pd")
                primaryProjSpeed = Math.Max(primaryProjSpeed, t.Def.ProjectileSpeed);
        if (primaryProjSpeed <= 0.0) primaryProjSpeed = 550.0;
        double tLead = Math.Clamp(best / primaryProjSpeed, 0.0, 2.5);
        double leadX = target.X + target.Vx * tLead;
        double leadY = target.Y + target.Vy * tLead;
        var lead = CombatToScreen(leadX, leadY);
        if (lead.DistanceTo(c) >= 4f)
        {
            // Faint dotted lead line: short dashes along target -> lead.
            var dashCol = new Color(0.55f, 0.85f, 0.95f, 0.35f);
            float total = lead.DistanceTo(c);
            for (float d = 0f; d < total; d += 7f)
                DrawLine(c + (lead - c) * (d / total), c + (lead - c) * (Math.Min(d + 3f, total) / total), dashCol, 1.2f, true);
            // Crisp hollow cyan-gold diamond pip at the predicted intercept.
            float hs = 7f;
            var diamond = new Vector2[] { lead + new Vector2(0, -hs), lead + new Vector2(hs, 0), lead + new Vector2(0, hs), lead + new Vector2(-hs, 0), lead + new Vector2(0, -hs) };
            DrawPolyline(diamond, new Color(0.36f, 0.78f, 1f, 0.95f), 1.6f, true);
            float is_ = 3.5f;
            var inner = new Vector2[] { lead + new Vector2(0, -is_), lead + new Vector2(is_, 0), lead + new Vector2(0, is_), lead + new Vector2(-is_, 0), lead + new Vector2(0, -is_) };
            DrawPolyline(inner, new Color(1f, 0.8f, 0.3f, 0.95f), 1.2f, true);
        }
    }

    void DrawFocusFireMarker(CombatWorld w)
    {
        if (w.Team0FocusTargetId is not int fid) return;
        var focus = w.Ships.FirstOrDefault(s => s.Id == fid && s.Alive && !s.Retreated && s.Team != 0);
        if (focus == null) return;
        var c = CombatToScreen(focus.X, focus.Y);
        float r = (float)focus.Hull.Radius * combatZoom;
        float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f);
        float ringR = r + 10f + 3f * pulse;
        var col = new Color(amber, 0.55f + 0.45f * pulse);
        DrawArc(c, ringR, 0, MathF.Tau, 32, col, 2f, true);
        float hs = ringR * 0.72f;
        var diamond = new Vector2[] { c + new Vector2(0, -hs), c + new Vector2(hs, 0), c + new Vector2(0, hs), c + new Vector2(-hs, 0), c + new Vector2(0, -hs) };
        DrawPolyline(diamond, col, 1.6f, true);
        var font = ThemeDB.FallbackFont;
        float tw = font.GetStringSize("FOCUS", HorizontalAlignment.Left, -1, 9).X;
        DrawString(font, c + new Vector2(-tw / 2f, -r - 14f), "FOCUS", fontSize: 9, modulate: col);
        if (combatZoom < 0.70f || _combatPaused)
        {
            foreach (var s in w.Ships)
            {
                if (s.Team != 0 || s.IsPlayerControlled || !s.Alive || s.Retreated) continue;
                DrawLine(CombatToScreen(s.X, s.Y), c, new Color(amber, 0.25f), 1.2f, true);
            }
        }
    }

    void DrawLockedThreatRing(CombatWorld w)
    {
        if (combatZoom < 0.28f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        CombatShip? target = null;
        if (player.LockedTargetId is int lid)
            target = w.Ships.FirstOrDefault(s => s.Id == lid && s.Alive && !s.Retreated && s.Team != player.Team);
        if (target == null)
        {
            double best = double.MaxValue;
            foreach (var s in w.Ships)
            {
                if (!s.Alive || s.Retreated || s.Team == player.Team) continue;
                double d = Math.Sqrt((s.X - player.X) * (s.X - player.X) + (s.Y - player.Y) * (s.Y - player.Y));
                if (d < best) { best = d; target = s; }
            }
        }
        if (target == null) return;
        double maxRange = 0;
        foreach (var t in target.Turrets)
            if (t.Def.WeaponKind != "pd") maxRange = Math.Max(maxRange, t.Def.Range);
        if (maxRange <= 0) return;
        var c = CombatToScreen(target.X, target.Y);
        float rr = (float)maxRange * combatZoom;
        var col = new Color(coral, 0.14f);
        for (float a = 0f; a < MathF.Tau; a += 0.30f)
            DrawArc(c, rr, a, a + 0.18f, 6, col, 1.1f, true);
    }

    void DrawCallsignTags(CombatWorld w)
    {
        if (combatZoom < 0.28f || !(combatZoom < 0.70f || _combatPaused)) return;
        var font = ThemeDB.FallbackFont;
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated) continue;
            var sp = CombatToScreen(s.X, s.Y);
            if (sp.X < LeftWidth - 20 || sp.X > Size.X - ActiveRightWidth + 20) continue;
            float r = (float)s.Hull.Radius * combatZoom;
            string label = $"{s.Name} [{s.Hull.Role}]";
            float tw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 9).X;
            Color col = s.Team == 0 ? new Color(cyan, 0.85f) : new Color(coral, 0.85f);
            DrawString(font, sp + new Vector2(-tw / 2f, r + 22f), label, fontSize: 9, modulate: col);
        }
    }

    // Visual Slice 44: subtle forward bore-sight from the player flagship's
    // prow (Pilot view only, alpha 0.10, ~120px).
    void DrawPlayerForwardBoresight(CombatWorld w)
    {
        if (combatZoom < 0.70f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        var sp = CombatToScreen(player.X, player.Y);
        var fwd = new Vector2((float)Math.Cos(player.Angle), (float)Math.Sin(player.Angle));
        float r = (float)player.Hull.Radius * combatZoom;
        var prow = sp + fwd * (r * 1.25f);
        DrawLine(prow, prow + fwd * 120f, new Color(cyan, 0.10f), 1.2f, true);
        // Phase 42: primary weapon cadence arc at prow + fwd * 22.
        var primary = player.Turrets.FirstOrDefault(t => t.Def.WeaponKind != "pd");
        if (primary != null)
        {
            var arcCenter = prow + fwd * 22f;
            bool fluxBlocked = player.IsOverloaded || player.Venting;
            int effectiveCooldown = Math.Max(2, primary.Def.CooldownTicks - Math.Clamp(player.Skills.Gunnery, 0, 3));
            float readyFraction = primary.Cooldown <= 0 ? 1f : Math.Clamp(1f - (float)primary.Cooldown / effectiveCooldown, 0f, 1f);
            DrawArc(arcCenter, 10f, 0, MathF.Tau, 24, new Color(cyan, 0.18f), 1.2f, true);
            if (fluxBlocked)
            {
                DrawArc(arcCenter, 10f, -MathF.PI / 2f, -MathF.PI / 2f + MathF.Tau, 24, new Color(amber, 0.9f), 2f, true);
                DrawCircle(arcCenter, 2.5f, new Color(amber, 0.95f));
            }
            else if (readyFraction >= 1f)
            {
                DrawArc(arcCenter, 10f, 0, MathF.Tau, 24, new Color(emerald, 0.9f), 2f, true);
                DrawCircle(arcCenter, 2.5f, new Color(emerald, 0.95f));
            }
            else
            {
                DrawArc(arcCenter, 10f, -MathF.PI / 2f, -MathF.PI / 2f + MathF.Tau * readyFraction, 24, new Color(cyan, 0.9f), 2f, true);
            }
        }
    }

    // Phase W9: Newtonian drift/velocity vector for the player flagship.
    // World-space only; zero per-frame allocations (locals + DrawLine only).
    void DrawPlayerDriftVector(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        double speed = Math.Sqrt(player.Vx * player.Vx + player.Vy * player.Vy);
        if (speed <= 12.0) return;
        var sp = CombatToScreen(player.X, player.Y);
        float r = (float)player.Hull.Radius * combatZoom;
        double angle = Math.Atan2(player.Vy, player.Vx);
        var dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
        float len = Math.Clamp((float)speed * 0.25f * combatZoom, 12f, 52f);
        var start = sp + dir * (r + 6f);
        var tip = start + dir * len;
        var col = new Color(0.40f, 0.88f, 0.78f, 0.45f);
        DrawLine(start, tip, col, 1.5f, true);
        // Tiny open chevron arrowhead at the tip.
        var perp = new Vector2(-dir.Y, dir.X);
        DrawLine(tip, tip - dir * 8f + perp * 4f, col, 1.5f, true);
        DrawLine(tip, tip - dir * 8f - perp * 4f, col, 1.5f, true);
    }

    string CombatViewTier => combatZoom >= 0.70f ? "PILOT" : combatZoom >= 0.28f ? "TACTICAL" : "FLEET";

    // Visual Slice 26: live fleet order vectors. Shown in Tactical/Fleet
    // view (zoom < 0.70) or whenever tactical pause is engaged.
    void DrawFleetOrderVectors(CombatWorld w)
    {
        if (combatZoom >= 0.70f && !_combatPaused) return;
        if (w.Team0RallyX is double rx && w.Team0RallyY is double ry)
        {
            var c = CombatToScreen(rx, ry);
            float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f);
            float r1 = 14f + 4f * pulse;
            DrawArc(c, r1, 0, MathF.Tau, 32, new Color(mint, 0.55f + 0.45f * pulse), 2f, true);
            DrawArc(c, r1 + 10f + 4f * pulse, 0, MathF.Tau, 32, new Color(mint, 0.35f), 1.2f, true);
            DrawLine(c + new Vector2(-r1, 0), c + new Vector2(r1, 0), new Color(mint, 0.8f), 1.6f, true);
            DrawLine(c + new Vector2(0, -r1), c + new Vector2(0, r1), new Color(mint, 0.8f), 1.6f, true);
            DrawCircle(c, 3f, new Color(mint, 0.9f));
            var font = ThemeDB.FallbackFont;
            DrawString(font, c + new Vector2(-18f, -r1 - 8f), "RALLY", fontSize: 11, modulate: mint);
            foreach (var s in w.Ships)
            {
                if (s.Team != 0 || s.IsPlayerControlled || !s.Alive || s.Retreated || s.Order != FleetOrder.Hold) continue;
                DrawLine(CombatToScreen(s.X, s.Y), c, new Color(mint, 0.25f), 1.2f, true);
            }
        }
        foreach (var s in w.Ships)
        {
            if (s.Team != 0 || s.IsPlayerControlled || !s.Alive || s.Retreated) continue;
            var from = CombatToScreen(s.X, s.Y);
            switch (s.Order)
            {
                case FleetOrder.Escort:
                {
                    var target = s.EscortTargetId is int id ? w.Ships.FirstOrDefault(t => t.Id == id && t.Alive && !t.Retreated) : null;
                    if (target == null) break;
                    var to = CombatToScreen(target.X, target.Y);
                    DrawLine(from, to, new Color(cyan, 0.55f), 1.4f, true);
                    DrawCircle(to, 4f, new Color(cyan, 0.7f));
                    break;
                }
                case FleetOrder.Attack:
                case FleetOrder.Flank:
                case FleetOrder.Intercept:
                {
                    var target = CombatEngine.PickTarget(w, s);
                    if (target == null) break;
                    var to = CombatToScreen(target.X, target.Y);
                    DrawLine(from, to, new Color(coral, 0.45f), 1.4f, true);
                    DrawCircle(to, 4f, new Color(coral, 0.6f));
                    break;
                }
                case FleetOrder.Retreat:
                {
                    double len = Math.Sqrt(s.X * s.X + s.Y * s.Y);
                    if (len < 1e-6) break;
                    var to = CombatToScreen(s.X + s.X / len * 200.0, s.Y + s.Y / len * 200.0);
                    DrawLine(from, to, new Color(amber, 0.6f), 1.4f, true);
                    DrawCircle(to, 4f, new Color(amber, 0.7f));
                    break;
                }
            }
        }
    }

    // Visual Slice 26: Pilot-view weapon range rings around the player ship.
    void DrawPlayerWeaponRangeRings(CombatWorld w)
    {
        if (combatZoom < 0.70f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || player.Turrets.Length == 0) return;
        double maxRange = 0, pdRange = 0;
        foreach (var t in player.Turrets)
        {
            double effectiveRange = t.Def.Range * (t.Def.WeaponKind != "pd" && player.InstalledHullMods.Contains("targeting_core") ? 1.15 : 1.0);
            maxRange = Math.Max(maxRange, effectiveRange);
            if (t.Def.WeaponKind == "pd" && (pdRange == 0 || t.Def.Range < pdRange)) pdRange = t.Def.Range;
        }
        if (pdRange == 0) foreach (var t in player.Turrets) pdRange = pdRange == 0 ? t.Def.Range : Math.Min(pdRange, t.Def.Range);
        var c = CombatToScreen(player.X, player.Y);
        if (maxRange > 0) DrawArc(c, (float)maxRange * combatZoom, 0, MathF.Tau, 64, new Color(cyan, 0.10f), 1.2f, true);
        if (pdRange > 0 && pdRange < maxRange) DrawArc(c, (float)pdRange * combatZoom, 0, MathF.Tau, 48, new Color(amber, 0.10f), 1.2f, true);
    }

    // Phase 78: toggleable [N] tactical weapon-range rings + target vector.
    void DrawTacticalRangeOverlay(CombatWorld w)
    {
        if (!_combatRangeOverlay) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || player.Turrets.Length == 0) return;
        var active = player.Turrets.Where(t => !t.HoldFire).ToList();
        if (active.Count == 0) active = player.Turrets.ToList();
        double EffectiveRange(TurretState t) => t.Def.Range * (t.Def.WeaponKind != "pd" && player.InstalledHullMods.Contains("targeting_core") ? 1.15 : 1.0);
        var distinct = active.Select(EffectiveRange).Distinct().OrderByDescending(r => r).ToList();
        if (distinct.Count == 0) return;
        double primary = distinct[0];
        double secondary = active.Where(t => t.Def.WeaponKind == "pd").Select(EffectiveRange).OrderByDescending(r => r).FirstOrDefault();
        if (secondary <= 0 || Math.Abs(secondary - primary) <= 30.0) secondary = distinct.FirstOrDefault(r => Math.Abs(r - primary) > 30.0);
        var c = CombatToScreen(player.X, player.Y);
        var font = ThemeDB.FallbackFont;
        if (secondary > 0 && Math.Abs(secondary - primary) > 30.0)
            DrawArc(c, (float)secondary * combatZoom, 0, MathF.Tau, 64, new Color(amber, 0.16f), 1.2f, true);
        DrawArc(c, (float)primary * combatZoom, 0, MathF.Tau, 64, new Color(cyan, 0.22f), 1.5f, true);
        string label = $"{primary:0}u";
        float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X;
        DrawString(font, c + new Vector2(-lw / 2f, -(float)primary * combatZoom + 4f), label, fontSize: 11, modulate: new Color(cyan, 0.85f));
        if (player.LockedTargetId is int lid)
        {
            var target = w.Ships.FirstOrDefault(s => s.Id == lid && s.Alive);
            if (target != null)
            {
                var tc = CombatToScreen(target.X, target.Y);
                double dist = Math.Sqrt((target.X - player.X) * (target.X - player.X) + (target.Y - player.Y) * (target.Y - player.Y));
                bool inRange = dist <= primary;
                Color vecCol = inRange ? emerald : coral;
                Vector2 delta = tc - c;
                float len = delta.Length();
                if (len > 1f)
                {
                    Vector2 dir = delta / len;
                    for (float d = 0f; d < len; d += 16f) DrawLine(c + dir * d, c + dir * Math.Min(d + 10f, len), new Color(vecCol, 0.55f), 1.2f, true);
                }
                string text = $"{dist:0}u · {(inRange ? "IN RANGE" : "OUT OF RANGE")}";
                float tw = font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X;
                var mid = (c + tc) / 2f + new Vector2(0f, -10f);
                DrawRect(new Rect2(mid - new Vector2(6f, 13f), new Vector2(tw + 12f, 17f)), new Color(0.04f, 0.07f, 0.13f, 0.85f));
                DrawString(font, mid + new Vector2(-tw / 2f, 1f), text, fontSize: 11, modulate: vecCol);
            }
        }
    }

    // Phase 18: firing-arc cone preview for the hovered weapon slot.
    // Alt in Pilot zoom shows every non-PD turret arc lightly.
    void DrawHoveredWeaponArc(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || player.Turrets.Length == 0) return;
        if (Input.IsKeyPressed(Key.Alt) && combatZoom >= 0.70f)
        {
            foreach (var t in player.Turrets)
                if (t.Def.WeaponKind != "pd") DrawTurretArc(player, t, light: true);
            return;
        }
        if (combatZoom < 0.45f) return;
        var mouse = GetViewport().GetMousePosition();
        for (int i = 0; i < _lastWeaponSlotRects.Length && i < player.Turrets.Length; i++)
            if (_lastWeaponSlotRects[i].HasPoint(mouse)) { DrawTurretArc(player, player.Turrets[i], light: false); return; }
    }

    void DrawTurretArc(CombatShip ship, TurretState turret, bool light)
    {
        var hp = turret.Def;
        double wx = ship.X + Math.Cos(ship.Angle) * hp.LocalX - Math.Sin(ship.Angle) * hp.LocalY;
        double wy = ship.Y + Math.Sin(ship.Angle) * hp.LocalX + Math.Cos(ship.Angle) * hp.LocalY;
        var origin = CombatToScreen(wx, wy);
        float rangePx = (float)hp.Range * combatZoom;
        if (rangePx <= 0f) return;
        double center = ship.Angle + hp.NeutralAngle;
        double start = center - hp.TraverseLimitRad;
        double end = center + hp.TraverseLimitRad;
        Color baseCol = hp.DamageType switch
        {
            DamageType.Kinetic => new Color(1f, 0.85f, 0.3f),
            DamageType.HighExplosive => new Color(1f, 0.35f, 0.15f),
            DamageType.Fragmentation => new Color(1f, 0.7f, 0.25f),
            _ => cyan,
        };
        float scale = light ? 0.5f : 1f;
        if (hp.TraverseLimitRad < Math.PI - 0.05)
        {
            var fan = new Vector2[18];
            fan[0] = origin;
            for (int k = 1; k < fan.Length; k++)
            {
                double a = start + (end - start) * (k - 1) / (fan.Length - 2);
                fan[k] = origin + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rangePx;
            }
            DrawColoredPolygon(fan, new Color(baseCol, 0.07f * scale));
        }
        DrawArc(origin, rangePx, (float)start, (float)end, 48, new Color(baseCol, 0.35f * scale), 1.4f, true);
        foreach (double a in new[] { start, end })
            DrawLine(origin, origin + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rangePx, new Color(baseCol, 0.28f * scale), 1.1f, true);
    }

    void DrawOffscreenHostileIndicators(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        var playable = new Rect2(new Vector2(LeftWidth + 24f, 74f), new Vector2(Size.X - ActiveRightWidth - 24f - (LeftWidth + 24f), Size.Y - 40f - 74f));
        if (playable.Size.X <= 0 || playable.Size.Y <= 0) return;
        var offscreen = new List<(CombatShip Ship, Vector2 Screen, double Dist)>();
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated || s.Team == player.Team) continue;
            var sp = CombatToScreen(s.X, s.Y);
            if (sp.X >= playable.Position.X && sp.X <= playable.Position.X + playable.Size.X && sp.Y >= playable.Position.Y && sp.Y <= playable.Position.Y + playable.Size.Y) continue;
            double dx = s.X - player.X, dy = s.Y - player.Y;
            offscreen.Add((s, sp, Math.Sqrt(dx * dx + dy * dy)));
        }
        offscreen.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        var font = ThemeDB.FallbackFont;
        foreach (var (ship, sp, dist) in offscreen.Take(6))
        {
            var dir = sp - Center;
            if (dir.LengthSquared() < 1e-6f) continue;
            dir = dir.Normalized();
            float tMax = float.MaxValue;
            if (dir.X > 1e-6f) tMax = Math.Min(tMax, (playable.Position.X + playable.Size.X - Center.X) / dir.X);
            else if (dir.X < -1e-6f) tMax = Math.Min(tMax, (playable.Position.X - Center.X) / dir.X);
            if (dir.Y > 1e-6f) tMax = Math.Min(tMax, (playable.Position.Y + playable.Size.Y - Center.Y) / dir.Y);
            else if (dir.Y < -1e-6f) tMax = Math.Min(tMax, (playable.Position.Y - Center.Y) / dir.Y);
            if (tMax <= 0 || float.IsInfinity(tMax)) continue;
            var edge = Center + dir * Math.Max(0f, tMax - 10f);
            var perp = new Vector2(-dir.Y, dir.X);
            var chevron = new Vector2[] { edge + dir * 8f, edge + perp * 6f - dir * 4f, edge - perp * 6f - dir * 4f };
            DrawColoredPolygon(chevron, new Color(coral, 0.9f));
            DrawPolyline([chevron[0], chevron[1], chevron[2], chevron[0]], new Color(1f, 0.85f, 0.8f, 0.95f), 1.2f, true);
            string label = $"{dist:0}u";
            float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 9).X;
            DrawString(font, edge + perp * 10f - new Vector2(lw / 2f, 3f), label, fontSize: 9, modulate: coral);
        }
    }

    // Phase 55: pulsing coral-amber dashed bearing lines from each active
    // hostile missile within 320u of the player ship, Pilot/Tactical only.
    void DrawIncomingMissileThreatLines(CombatWorld w)
    {
        if (combatZoom < 0.40f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        var playerScreen = CombatToScreen(player.X, player.Y);
        float pulse = 0.65f + 0.35f * (0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.012f));
        foreach (var pr in w.Projectiles)
        {
            if (!pr.Active || pr.Kind != "missile" || pr.Team == player.Team) continue;
            double dx = pr.X - player.X, dy = pr.Y - player.Y;
            if (dx * dx + dy * dy > 320.0 * 320.0) continue;
            var from = CombatToScreen(pr.X, pr.Y);
            var delta = playerScreen - from;
            float total = delta.Length();
            if (total < 1f) continue;
            var dir = delta / total;
            var col = new Color(1f, 0.62f, 0.35f, 0.35f * pulse); // coral-amber
            for (float d = 0f; d < total; d += 9f) // 3px dash, 6px gap
                DrawLine(from + dir * d, from + dir * Math.Min(d + 3f, total), col, 1.1f, true);
        }
    }

    // Phase 80: pulsing coral/amber chevron on a perimeter ring (r + 18px)
    // around the player ship, pointing toward the nearest inbound missile.
    void DrawMissileThreatChevron(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        var nearest = NearestInboundMissile(w, player, out _);
        if (nearest == null) return;
        var sp = CombatToScreen(player.X, player.Y);
        var delta = CombatToScreen(nearest.X, nearest.Y) - sp;
        if (delta.LengthSquared() < 1f) return;
        var dir = delta.Normalized();
        var perp = new Vector2(-dir.Y, dir.X);
        float pulse = 0.825f + 0.175f * MathF.Sin((float)w.Tick * 0.4f); // alpha 0.65..1.0
        float ringR = (float)player.Hull.Radius * combatZoom + 18f;
        var tip = sp + dir * (ringR + 8f);
        var baseL = sp + dir * (ringR - 4f) + perp * 6f;
        var baseR = sp + dir * (ringR - 4f) - perp * 6f;
        var chevron = new Vector2[] { tip, baseL, baseR };
        DrawColoredPolygon(chevron, new Color(1f, 0.55f, 0.25f, 0.9f * pulse));
        DrawPolyline([tip, baseL, baseR, tip], new Color(1f, 0.85f, 0.7f, pulse), 1.5f, true);
    }

    Vector2 CombatToScreen(double wx, double wy) =>
        Center + shakeOffset + (new Vector2((float)wx, (float)wy) - combatCamPos) * combatZoom;

    void DrawProjectile(Projectile pr)
    {
        var p = CombatToScreen(pr.X, pr.Y);
        if (p.X < LeftWidth || p.X > Size.X - ActiveRightWidth) return;
        double spd = Math.Sqrt(pr.Vx * pr.Vx + pr.Vy * pr.Vy);
        if (spd < 1e-6) return;
        var dir = new Vector2((float)(pr.Vx / spd), (float)(pr.Vy / spd));
        var perp = new Vector2(-dir.Y, dir.X);
        double flick = 0.85 + 0.15 * Math.Sin(Time.GetTicksMsec() / 1000.0 * 40.0 + pr.Id * 1.7);
        switch (pr.Archetype)
        {
            case WeaponArchetype.Railgun:
            {
                float heavyScale = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.2);
                var tail = p - dir * 26f * heavyScale * combatZoom;
                DrawLine(tail, p, new Color(1f, 0.8f, 0.3f, 0.22f), 5f * heavyScale, true);
                DrawLine(tail, p, new Color(0.4f, 0.9f, 1f, 0.55f), 2.6f * heavyScale, true);
                DrawLine(tail, p, new Color(1f, 0.98f, 0.85f, 0.95f), 1.4f * heavyScale, true);
                foreach (float sgn in new[] { -1f, 1f }) // Mach shock chevrons
                {
                    var basePt = p - dir * 10f * heavyScale + perp * sgn * 4f * heavyScale;
                    DrawLine(basePt, basePt - dir * 6f * heavyScale + perp * sgn * 5f * heavyScale, new Color(0.7f, 0.95f, 1f, 0.6f), 1.2f * heavyScale, true);
                }
                DrawCircle(p, 2.2f * heavyScale, new Color(1f, 1f, 1f, 0.95f));
                break;
            }
            case WeaponArchetype.Autocannon:
            {
                var tail = p - dir * 18f * combatZoom;
                DrawLine(tail, p, new Color(1f, 0.6f, 0.15f, 0.28f), 4f, true);
                DrawLine(tail, p, new Color(1f, 0.75f, 0.3f, 0.85f), 1.8f, true);
                DrawCircle(p, 2.4f, new Color(1f, 0.95f, 0.8f, 0.95f));
                break;
            }
            case WeaponArchetype.PulseLaser:
            case WeaponArchetype.PlasmaCannon:
            {
                Color core = pr.Archetype == WeaponArchetype.PlasmaCannon ? new Color(0.75f, 0.45f, 1f) : new Color(0.3f, 0.9f, 1f);
                var tail = p - dir * 20f * combatZoom;
                var wake = p - dir * 34f * combatZoom;
                DrawLine(wake, tail, new Color(core, 0.12f), 5f, true);
                DrawLine(tail, p, new Color(core, 0.35f), 4.5f, true);
                DrawLine(tail, p, new Color(core, 0.85f), 2.2f, true);
                DrawLine(tail, p, new Color(1f, 1f, 1f, 0.95f), 1.2f, true);
                DrawCircle(p, 2.2f, new Color(1f, 1f, 1f, 0.95f));
                break;
            }
            case WeaponArchetype.MissileSalvo:
            {
                bool heavy = pr.SplashRadius >= 40.0 || pr.Damage >= 55; // e.g. Hammerhead Torpedo Pod / Siege Torpedo
                float heavyScale = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.2);
                float scale = heavy ? Math.Max(1.45f, heavyScale) : heavyScale;
                var tail = p - dir * 22f * scale * combatZoom;
                DrawLine(tail, p, new Color(0.55f, 0.55f, 0.58f, 0.18f), 6f * scale, true); // smoke
                DrawLine(p - dir * 12f * scale * combatZoom, p, heavy ? new Color(1f, 0.85f, 0.35f, 0.95f * (float)flick) : new Color(1f, 0.55f, 0.15f, 0.8f * (float)flick), 3f * scale, true); // flame
                if (heavy) DrawLine(p - dir * 18f * scale * combatZoom, p, new Color(1f, 0.95f, 0.7f, 0.55f * (float)flick), 5f * scale, true); // fiery orange-white thruster glow
                var nose = p + dir * 6f * scale; var back = p - dir * 5f * scale;
                DrawColoredPolygon([nose, back + perp * 3.2f * scale, back - perp * 3.2f * scale], new Color(0.85f, 0.88f, 0.9f));
                DrawPolyline([nose, back + perp * 3.2f * scale, back - perp * 3.2f * scale, nose], heavy ? new Color(1f, 0.85f, 0.45f) : new Color(1f, 0.7f, 0.3f), 1.2f * scale, true);
                DrawCircle(p, 1.8f * scale, new Color(1f, 1f, 1f, 0.95f));
                break;
            }
            case WeaponArchetype.FlakCannon:
            {
                var tail = p - dir * 16f * combatZoom;
                DrawLine(tail, p, new Color(1f, 0.5f, 0.15f, 0.4f), 3.4f, true);
                DrawLine(tail, p, new Color(1f, 0.85f, 0.5f, 0.9f), 1.6f, true);
                DrawCircle(p, 2.4f, new Color(1f, 0.95f, 0.8f, 0.95f));
                break;
            }
            case WeaponArchetype.IonDisruptor:
            {
                var ionCol = new Color(0.486f, 0.55f, 1f); // #7c8cff electric blue-violet
                DrawCircle(p, 7f, new Color(ionCol, 0.18f * (float)flick));
                DrawCircle(p, 4.5f, new Color(ionCol, 0.45f * (float)flick));
                DrawCircle(p, 2.8f, new Color(0.85f, 0.9f, 1f, 0.95f));
                DrawCircle(p, 1.4f, new Color(1f, 1f, 1f, 0.98f));
                double orbit = Time.GetTicksMsec() / 1000.0 * 9.0 + pr.Id * 2.3;
                for (int k = 0; k < 2; k++) // two tiny jagged lightning arcs orbiting the orb
                {
                    double a0 = orbit + k * Math.PI;
                    var start = p + new Vector2((float)Math.Cos(a0), (float)Math.Sin(a0)) * 6f;
                    var mid = p + new Vector2((float)Math.Cos(a0 + 0.55), (float)Math.Sin(a0 + 0.55)) * 9.5f + perp * (k == 0 ? 2.5f : -2.5f);
                    var end = p + new Vector2((float)Math.Cos(a0 + 1.1), (float)Math.Sin(a0 + 1.1)) * 6f;
                    DrawLine(start, mid, new Color(ionCol, 0.9f * (float)flick), 1.3f, true);
                    DrawLine(mid, end, new Color(1f, 1f, 1f, 0.9f * (float)flick), 1.3f, true);
                }
                break;
            }
            default:
            {
                var tail = p - dir * 14f * combatZoom;
                DrawLine(tail, p, new Color(1f, 0.95f, 0.75f, 0.8f), 1.6f, true);
                DrawCircle(p, 2f, new Color(1f, 1f, 1f, 0.95f));
                break;
            }
        }
    }

    void DrawBeams(CombatWorld w)
    {
        foreach (var b in w.Beams)
        {
            float fade = b.MaxTicks > 0 ? Math.Clamp((float)b.RemainingTicks / b.MaxTicks, 0f, 1f) : 1f;
            double flick = 0.9 + 0.1 * Math.Sin(Time.GetTicksMsec() / 1000.0 * 55.0 + b.SourceShipId * 2.3 + b.TurretIndex);
            bool heavyLance = b.MaxTicks >= 12; // e.g. Tachyon Heavy Lance
            Color col = b.Archetype == WeaponArchetype.PointDefense ? new Color(0.4f, 0.9f, 1f) : heavyLance ? new Color(0.55f, 0.35f, 1f) : new Color(0.65f, 0.45f, 1f);
            var a = CombatToScreen(b.StartX, b.StartY);
            var e = CombatToScreen(b.EndX, b.EndY);
            float wOuter = Math.Max(1f, (float)b.Width * (heavyLance ? 6.5f : 3.5f) * combatZoom);
            float wMid = Math.Max(1f, (float)b.Width * (heavyLance ? 2.8f : 1.6f) * combatZoom);
            float wCore = Math.Max(1f, (float)b.Width * 0.65f * combatZoom);
            if (heavyLance) DrawLine(a, e, new Color(0.35f, 0.85f, 1f, 0.30f * fade * (float)flick), wOuter * 1.6f, true); // cyan-violet outer bloom
            DrawLine(a, e, new Color(col, 0.20f * fade * (float)flick), wOuter, true);
            DrawLine(a, e, new Color(col, 0.65f * fade * (float)flick), wMid, true);
            DrawLine(a, e, new Color(1f, 1f, 1f, 0.95f * fade * (float)flick), wCore, true);
            DrawCircle(a, Math.Max(2f, (float)b.Width * combatZoom), new Color(col, 0.7f * fade));
            if (b.HitTarget)
            {
                var dir = (e - a).Normalized(); var perp = new Vector2(-dir.Y, dir.X);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    DrawLine(e, e + dir * 8f + perp * sgn * 6f, new Color(1f, 1f, 1f, 0.9f * fade), 1.6f, true);
                    DrawLine(e, e - dir * 6f + perp * sgn * 8f, new Color(col, 0.8f * fade), 1.4f, true);
                }
                DrawCircle(e, 3f, new Color(1f, 1f, 1f, 0.95f * fade));
            }
        }
    }

    void DrawAsteroid(CombatObstacle obs)
    {
        if (obs.Destroyed) return;
        var center = CombatToScreen(obs.X, obs.Y);
        float r = (float)obs.Radius * combatZoom;
        if (r < 1f) return;
        // Deterministic 9-vertex faceted polygon from obs.Seed.
        uint state = unchecked((uint)(obs.Seed * 2654435761) ^ 0x9E3779B9u);
        float NextRand()
        {
            state = state * 1664525u + 1013904223u;
            return (state >> 8) / 16777216f;
        }
        var pts = new Vector2[9];
        for (int i = 0; i < 9; i++)
        {
            double a = i * Math.Tau / 9.0 + (NextRand() - 0.5f) * 0.18;
            float rr = r * (0.80f + 0.25f * NextRand()); // 0.80..1.05 * Radius
            pts[i] = center + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rr;
        }
        DrawPolygon(pts, [new Color("1d2430")]);
        DrawPolyline([pts[0], pts[1], pts[2], pts[3], pts[4], pts[5], pts[6], pts[7], pts[8], pts[0]], new Color("0d121a"), 1.6f, true);
        // Sunlit upper-left rim highlight.
        DrawArc(center, r * 0.95f, -2.6f, -1.2f, 12, new Color("4a5b74"), 2.2f, true);
        // 2-3 recessed craters.
        int craters = 2 + (int)(NextRand() * 2.0);
        for (int k = 0; k < craters; k++)
        {
            double a = NextRand() * Math.Tau;
            float d = r * (0.25f + 0.3f * NextRand());
            DrawCircle(center + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * d, r * (0.12f + 0.08f * NextRand()), new Color(0.07f, 0.09f, 0.12f, 0.85f));
        }
        // Phase 70: deterministic fracture cracks below 70% HP, more below 35%.
        if (obs.MaxHp > 0 && obs.Hp < obs.MaxHp * 0.70)
        {
            bool critical = obs.Hp < obs.MaxHp * 0.35;
            int crackCount = critical ? 6 : 3;
            uint crackState = unchecked((uint)(obs.Seed * 40503) ^ 0x51ED270Bu);
            float CrackRand() { crackState = crackState * 1664525u + 1013904223u; return (crackState >> 8) / 16777216f; }
            for (int k = 0; k < crackCount; k++)
            {
                double a = CrackRand() * Math.Tau;
                double bend = (CrackRand() - 0.5f) * 0.7;
                var dir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                var perp = new Vector2(-dir.Y, dir.X);
                var start = center + dir * r * 0.12f;
                var mid = center + dir * r * 0.55f + perp * (float)bend * r * 0.25f;
                var end = center + dir * r * (0.85f + 0.15f * CrackRand());
                DrawLine(start, mid, new Color(0.02f, 0.02f, 0.03f, 0.95f), 2f, true);
                DrawLine(mid, end, new Color(0.02f, 0.02f, 0.03f, 0.95f), 2f, true);
                DrawLine(start, mid, new Color(1f, 0.62f, 0.15f, critical ? 0.85f : 0.55f), 1f, true);
                DrawLine(mid, end, new Color(1f, 0.62f, 0.15f, critical ? 0.85f : 0.55f), 1f, true);
            }
        }
    }

    void DrawImpacts(CombatWorld w)
    {
        foreach (var imp in w.Impacts)
        {
            float fade = imp.MaxTicks > 0 ? Math.Clamp((float)imp.RemainingTicks / imp.MaxTicks, 0f, 1f) : 1f;
            var p = CombatToScreen(imp.X, imp.Y);
            switch (imp.Kind)
            {
                case "shield":
                {
                    var target = imp.TargetShipId is int id ? w.Ships.FirstOrDefault(s => s.Id == id) : null;
                    float r = target != null ? (float)target.Hull.Radius * combatZoom + 4f : 14f * combatZoom;
                    float a0 = (float)imp.Angle;
                    DrawArc(p, r, a0 - 0.7f, a0 + 0.7f, 12, new Color(0.5f, 0.9f, 1f, 0.55f * fade), 2.4f, true);
                    DrawArc(p, r + 3f, a0 - 0.45f, a0 + 0.45f, 10, new Color(0.8f, 0.97f, 1f, 0.8f * fade), 1.4f, true);
                    DrawCircle(p, 2.6f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "armor_ricochet":
                {
                    // Phase W7: crisp brief silver-white glancing glint ring/streak.
                    DrawArc(p, 10f, (float)imp.Angle - 0.9f, (float)imp.Angle + 0.9f, 12, new Color(0.88f, 0.93f, 1.0f, 0.9f * fade), 1.8f, true);
                    double ga = imp.Angle + Math.PI / 2.0;
                    DrawLine(p, p + new Vector2((float)Math.Cos(ga), (float)Math.Sin(ga)) * 14f, new Color(0.88f, 0.93f, 1.0f, 0.95f * fade), 1.6f, true);
                    DrawCircle(p, 2.6f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "armor":
                case "hull":
                {
                    Color col = imp.Kind == "armor" ? new Color(1f, 0.75f, 0.3f) : new Color(1f, 0.4f, 0.15f);
                    for (int k = 0; k < 6; k++)
                    {
                        double a = imp.Angle + k * Math.Tau / 6.0;
                        DrawLine(p, p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 9f, new Color(col, 0.9f * fade), 1.6f, true);
                    }
                    DrawCircle(p, 3.2f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "missile_blast":
                {
                    float rr = Math.Max(4f, (float)imp.Radius * combatZoom * (1.15f - 0.15f * fade));
                    DrawArc(p, rr, 0, MathF.Tau, 28, new Color(1f, 0.6f, 0.2f, 0.85f * fade), 2.6f, true);
                    DrawCircle(p, Math.Max(2f, rr * 0.35f), new Color(1f, 0.95f, 0.8f, 0.95f * fade));
                    DrawCircle(p, rr * 0.7f, new Color(0.5f, 0.45f, 0.4f, 0.25f * fade));
                    break;
                }
                case "plasma_splash":
                {
                    // Phase 18: PlasmaCannon hit (HighExplosive + SplashRadius > 0,
                    // non-missile). Violet-orange ionized ring + bright core flash.
                    float rr = Math.Max(4f, (float)imp.Radius * combatZoom * (1.15f - 0.15f * fade));
                    DrawCircle(p, rr * 0.7f, new Color(0.55f, 0.3f, 1f, 0.30f * fade));
                    DrawArc(p, rr, 0, MathF.Tau, 28, new Color(1f, 0.55f, 0.15f, 0.9f * fade), 2.6f, true);
                    DrawArc(p, rr * 0.72f, 0, MathF.Tau, 24, new Color(0.65f, 0.4f, 1f, 0.85f * fade), 2.2f, true);
                    DrawCircle(p, Math.Max(2f, rr * 0.35f), new Color(0.8f, 0.6f, 1f, 0.9f * fade));
                    DrawCircle(p, Math.Max(1.5f, rr * 0.18f), new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "flak_burst":
                {
                    float rr = Math.Max(4f, (float)imp.Radius * combatZoom * (1.15f - 0.15f * fade));
                    DrawCircle(p, rr * 0.7f, new Color(0.12f, 0.12f, 0.14f, 0.35f * fade)); // dark smoky concussion puff
                    DrawArc(p, rr, 0, MathF.Tau, 28, new Color(1f, 0.85f, 0.45f, 0.9f * fade), 2.6f, true); // amber-white fragmentation ring
                    DrawArc(p, rr * 0.55f, 0, MathF.Tau, 20, new Color(1f, 0.95f, 0.8f, 0.85f * fade), 1.6f, true);
                    for (int k = 0; k < 7; k++) // sharp radial shrapnel streaks
                    {
                        double a = imp.Angle + k * Math.Tau / 7.0 + 0.2;
                        var dir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        DrawLine(p + dir * rr * 0.3f, p + dir * rr * 1.35f, new Color(1f, 0.9f, 0.6f, 0.9f * fade), 1.4f, true);
                    }
                    DrawCircle(p, 3f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "flank_crit":
                {
                    for (int k = 0; k < 8; k++)
                    {
                        double a = imp.Angle + k * Math.Tau / 8.0;
                        DrawLine(p, p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 14f, new Color(1f, 0.85f, 0.3f, 0.95f * fade), 2f, true);
                    }
                    DrawArc(p, 12f, 0, MathF.Tau, 20, new Color(1f, 0.8f, 0.25f, 0.9f * fade), 2.4f, true);
                    DrawCircle(p, 3.6f, new Color(1f, 0.95f, 0.7f, 0.95f * fade));
                    break;
                }
                case "flare_burst":
                {
                    DrawArc(p, 16f * combatZoom + 6f, 0, MathF.Tau, 24, new Color(1f, 0.75f, 0.25f, 0.9f * fade), 2.4f, true);
                    for (int k = 0; k < 6; k++)
                    {
                        double a = k * Math.Tau / 6.0;
                        DrawCircle(p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * (14f * combatZoom + 6f), 2.6f, new Color(1f, 0.8f, 0.3f, 0.95f * fade));
                    }
                    DrawCircle(p, 3f, new Color(1f, 0.95f, 0.8f, 0.95f * fade));
                    break;
                }
                case "asteroid_hit":
                {
                    float rr = Math.Max(3f, (float)imp.Radius * combatZoom);
                    DrawCircle(p, rr * 0.7f, new Color(0.55f, 0.48f, 0.38f, 0.35f * fade));
                    for (int k = 0; k < 6; k++)
                    {
                        double a = imp.Angle + k * Math.Tau / 6.0;
                        DrawLine(p, p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rr * 1.4f, new Color(0.72f, 0.62f, 0.45f, 0.9f * fade), 1.6f, true);
                    }
                    DrawCircle(p, 2.6f, new Color(0.85f, 0.78f, 0.62f, 0.95f * fade));
                    break;
                }
                case "asteroid_shatter":
                {
                    if (fxSeenImpactFx.Add($"asteroid_shatter|{imp.X}|{imp.Y}|{imp.Radius}"))
                    {
                        for (int k = 0; k < 6; k++)
                        {
                            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
                            double a = FxRand() * Math.Tau;
                            double speed = 30.0 + FxRand() * 90.0;
                            fxDebris.Add(new DebrisFx
                            {
                                X = imp.X, Y = imp.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                                Angle = FxRand() * Math.Tau, Spin = (FxRand() - 0.5) * 6.0,
                                Age = 0, Life = 2.5 + FxRand() * 2.0, Size = 3.5 + FxRand() * 5.0
                            });
                        }
                    }
                    float progress = 1f - fade;
                    float rr = Math.Max(4f, (float)imp.Radius * combatZoom * (0.35f + 0.85f * progress));
                    DrawCircle(p, rr * 0.7f, new Color(0.45f, 0.40f, 0.33f, 0.30f * fade));
                    DrawArc(p, rr, 0, MathF.Tau, 32, new Color(0.72f, 0.62f, 0.45f, 0.9f * fade), 2.6f, true);
                    DrawArc(p, rr * 0.6f, 0, MathF.Tau, 24, new Color(0.85f, 0.78f, 0.62f, 0.8f * fade), 1.6f, true);
                    for (int k = 0; k < 8; k++)
                    {
                        double a = imp.Angle + k * Math.Tau / 8.0 + 0.15;
                        var dir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        DrawLine(p + dir * rr * 0.3f, p + dir * rr * 1.35f, new Color(0.72f, 0.62f, 0.45f, 0.9f * fade), 1.6f, true);
                    }
                    DrawCircle(p, 3f, new Color(0.85f, 0.78f, 0.62f, 0.95f * fade));
                    break;
                }
                case "emp_discharge":
                {
                    float progress = 1f - fade;
                    float rr = Math.Max(4f, (float)imp.Radius * combatZoom * (0.15f + 0.85f * progress));
                    DrawCircle(p, rr * 0.55f, new Color(0.45f, 0.35f, 1f, 0.18f * fade));
                    DrawArc(p, rr, 0, MathF.Tau, 36, new Color(cyan, 0.95f * fade), 2.6f, true);
                    DrawArc(p, rr * 0.72f, 0, MathF.Tau, 32, new Color(violet, 0.9f * fade), 2.2f, true);
                    for (int k = 0; k < 4; k++) // jagged radial lightning bolts
                    {
                        double a = imp.Angle + k * Math.PI / 2.0 + 0.35;
                        var dir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var perp = new Vector2(-dir.Y, dir.X);
                        var start = p + dir * rr * 0.25f;
                        var mid = p + dir * rr * 0.62f + perp * (k % 2 == 0 ? 7f : -7f);
                        var end = p + dir * rr * 1.15f;
                        DrawLine(start, mid, new Color(cyan, 0.95f * fade), 1.8f, true);
                        DrawLine(mid, end, new Color(violet, 0.95f * fade), 1.8f, true);
                    }
                    DrawCircle(p, 3f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "ion_hit":
                {
                    var ionCol = new Color(0.486f, 0.55f, 1f); // #7c8cff
                    float rr = Math.Max(6f, 14f * combatZoom * (1.15f - 0.15f * fade));
                    DrawCircle(p, rr * 0.55f, new Color(ionCol, 0.22f * fade));
                    DrawArc(p, rr, 0, MathF.Tau, 28, new Color(ionCol, 0.95f * fade), 2.6f, true);
                    DrawArc(p, rr * 0.72f, 0, MathF.Tau, 24, new Color(1f, 1f, 1f, 0.85f * fade), 1.6f, true);
                    for (int k = 0; k < 4; k++) // jagged lightning arcs
                    {
                        double a = imp.Angle + k * Math.PI / 2.0 + 0.3;
                        var dir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var perp = new Vector2(-dir.Y, dir.X);
                        var start = p + dir * rr * 0.3f;
                        var mid = p + dir * rr * 0.65f + perp * (k % 2 == 0 ? 5f : -5f);
                        var end = p + dir * rr * 1.2f;
                        DrawLine(start, mid, new Color(ionCol, 0.95f * fade), 1.6f, true);
                        DrawLine(mid, end, new Color(1f, 1f, 1f, 0.9f * fade), 1.6f, true);
                    }
                    DrawCircle(p, 3f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
                case "pd_intercept":
                {
                    for (int k = 0; k < 4; k++)
                    {
                        double a = imp.Angle + k * Math.PI / 2.0;
                        DrawLine(p, p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 8f, new Color(0.6f, 0.95f, 1f, 0.9f * fade), 1.6f, true);
                    }
                    DrawArc(p, 7f, 0, MathF.Tau, 16, new Color(1f, 0.85f, 0.4f, 0.8f * fade), 1.6f, true);
                    DrawCircle(p, 2.6f, new Color(1f, 1f, 1f, 0.95f * fade));
                    break;
                }
            }
        }
    }

    // Phase 92: two deterministic, allocation-free parallax star layers
    // over the playArea, wrapped modulo the viewport so stars never run
    // out during chases or free-camera panning. Static integer hash only:
    // positions/colors/sizes are stable across frames and captures.
    static uint CombatStarHash(int index, int layer, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B9u ^ (uint)index * 0x85EBCA6Bu ^ (uint)layer * 0xC2B2AE35u;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return h;
        }
    }
    static float CombatStarFrac(uint h, int shift) => ((h >> shift) & 0x3FFu) / 1024f; // 0..1
    static float CombatStarMod(float v, float m) => v - MathF.Floor(v / m) * m;

    void DrawCombatStarfield(Rect2 playArea, int seed)
    {
        if (playArea.Size.X <= 0f || playArea.Size.Y <= 0f) return;
        // Deep layer: 55 dim distant stars at 0.12x parallax.
        for (int i = 0; i < 55; i++)
        {
            uint h = CombatStarHash(i, 0, seed);
            Vector2 pos = playArea.Position + new Vector2(
                CombatStarMod(CombatStarFrac(h, 0) * playArea.Size.X - combatCamPos.X * 0.12f, playArea.Size.X),
                CombatStarMod(CombatStarFrac(h, 10) * playArea.Size.Y - combatCamPos.Y * 0.12f, playArea.Size.Y));
            DrawCircle(pos, 0.8f + CombatStarFrac(h, 30) * 0.4f, // 0.8..1.2
                new Color(0.75f, 0.80f, 0.90f, 0.14f + CombatStarFrac(h, 20) * 0.12f)); // 0.14..0.26
        }
        // Mid layer: 35 brighter blue-white/warm stars at 0.28x parallax.
        for (int i = 0; i < 35; i++)
        {
            uint h = CombatStarHash(i, 1, seed);
            Vector2 pos = playArea.Position + new Vector2(
                CombatStarMod(CombatStarFrac(h, 0) * playArea.Size.X - combatCamPos.X * 0.28f, playArea.Size.X),
                CombatStarMod(CombatStarFrac(h, 10) * playArea.Size.Y - combatCamPos.Y * 0.28f, playArea.Size.Y));
            Color tint = (h % 3u) switch
            {
                0u => new Color(0.72f, 0.85f, 1.00f), // blue-white
                1u => new Color(1.00f, 0.98f, 0.92f), // warm white
                _ => new Color(1.00f, 0.88f, 0.62f),  // warm gold
            };
            DrawCircle(pos, 1.2f + CombatStarFrac(h, 30) * 0.6f, // 1.2..1.8
                new Color(tint, 0.28f + CombatStarFrac(h, 20) * 0.14f)); // 0.28..0.42
        }
    }

    // Phase 92: 4 diagonal hit-marker ticks around the locked target,
    // expanding slightly (r+6 -> r+14px) and fading as the timer decays.
    void DrawHitMarker(CombatWorld w)
    {
        if (fxHitMarkerTimer <= 0f) return;
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || player.LockedTargetId is not int lid) return;
        var target = w.Ships.FirstOrDefault(s => s.Id == lid && s.Alive && !s.Retreated && s.Team != player.Team);
        if (target == null) return;
        float fade = Math.Clamp(fxHitMarkerTimer / 0.22f, 0f, 1f);
        var c = CombatToScreen(target.X, target.Y);
        float r = (float)target.Hull.Radius * combatZoom;
        float offset = r + 6f + (1f - fade) * 8f; // r+6px fresh -> r+14px faded
        var col = new Color(fxHitMarkerColor, fade);
        foreach (float sx in new[] { -1f, 1f }) foreach (float sy in new[] { -1f, 1f })
        {
            var dir = new Vector2(sx, sy).Normalized();
            DrawLine(c + dir * offset, c + dir * (offset + 7f), col, 2.5f, true);
        }
    }

    void DrawCombat()
    {
        if (combatWorld == null) return;
        var w = combatWorld;
        ulong now = Time.GetTicksMsec();
        float fxDt = _combatPaused ? 0f : fxLastMsec == 0 ? 0.016f : Math.Clamp((float)(now - fxLastMsec) / 1000f, 0.001f, 0.1f);
        fxLastMsec = now;
        UpdateCombatFx(w, fxDt);

        // Visual Slice 15: parallax starfield / nebula / dust backdrop.
        var backdropPlayer = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        Vector2 backdropVel = backdropPlayer != null ? new Vector2((float)backdropPlayer.Vx, (float)backdropPlayer.Vy) : Vector2.Zero;
        SpaceBackdrop.Draw(this, Size, combatCamPos, backdropVel, w.Seed);
        // Phase 92: parallax combat starfield, before grid/asteroids/ships.
        DrawCombatStarfield(new Rect2(new Vector2(LeftWidth, 0f), new Vector2(Math.Max(0f, Size.X - ActiveRightWidth - LeftWidth), Size.Y)), w.Seed);

        float gridStep = 250f * combatZoom;
        if (gridStep >= 22f)
        {
            var c = CombatToScreen(0, 0);
            for (int gx = -8; gx <= 8; gx++)
                DrawLine(new Vector2(c.X + gx * gridStep, 0), new Vector2(c.X + gx * gridStep, Size.Y), new Color("1a2a42", 0.35f), 1f);
            for (int gy = -8; gy <= 8; gy++)
                DrawLine(new Vector2(LeftWidth, c.Y + gy * gridStep), new Vector2(Size.X - ActiveRightWidth, c.Y + gy * gridStep), new Color("1a2a42", 0.35f), 1f);
        }

        DrawArc(CombatToScreen(0, 0), (float)w.BoundaryRadius * combatZoom, 0, MathF.Tau, 72,
            w.Mode == CombatMode.Arena ? new Color(coral, 0.45f) : new Color(cyan, 0.25f), 1.6f, true);

        foreach (var obs in w.Obstacles) DrawAsteroid(obs);

        // Phase 48: drifting charred hulks, under live ships.
        foreach (var wk in fxWrecks)
        {
            double alpha = wk.Age > wk.Life - 3.0 ? (wk.Life - wk.Age) / 3.0 : 1.0;
            var wp = CombatToScreen(wk.X, wk.Y);
            float wr = (float)wk.Radius * combatZoom;
            Texture2D? wreckSprite = 2f * wr > 10f ? SpriteBank.Get(SpriteBank.HullSpriteName(wk.HullId)) : null;
            if (wreckSprite != null)
            {
                SpriteBank.DrawCentered(this, wreckSprite, wp, (float)wk.Angle + MathF.PI * 0.5f, (float)(wk.Radius * 2.6) * combatZoom, modulate: new Color(0.28f, 0.24f, 0.22f, (float)alpha * 0.85f));
            }
            else
            {
                var fwd = new Vector2((float)Math.Cos(wk.Angle), (float)Math.Sin(wk.Angle));
                var right = new Vector2(-fwd.Y, fwd.X);
                var poly = new Vector2[] { wp + fwd * wr * 1.25f, wp - fwd * wr * 0.85f + right * wr * 0.85f, wp - fwd * wr * 0.45f, wp - fwd * wr * 0.85f - right * wr * 0.85f };
                DrawColoredPolygon(poly, new Color(0.28f, 0.24f, 0.22f, (float)alpha * 0.85f));
                DrawPolyline([.. poly, poly[0]], new Color(0.45f, 0.4f, 0.38f, (float)alpha * 0.85f), 1.4f, true);
            }
        }

        DrawFleetOrderVectors(w);
        DrawPlayerWeaponRangeRings(w);
        DrawPlayerForwardBoresight(w);
        DrawPlayerDriftVector(w);

        bool fleetSymbols = combatZoom < 0.28f;
        bool tacticalCues = combatZoom < 0.70f;

        foreach (var trail in fxMissileTrails.Values)
        {
            if (trail.Count < 2) continue;
            var pts = new Vector2[trail.Count];
            for (int i = 0; i < trail.Count; i++) pts[i] = CombatToScreen(trail[i].X, trail[i].Y);
            DrawPolyline(pts, new Color(0.55f, 0.55f, 0.58f, 0.18f), 6f, true); // smoky outer ribbon
            DrawPolyline(pts, new Color(1f, 0.55f, 0.15f, 0.8f), 3f, true); // warm amber-orange exhaust
        }
        foreach (var pr in w.Projectiles) DrawProjectile(pr);
        DrawBeams(w);
        DrawImpacts(w);

        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated) continue;
            var sp = CombatToScreen(s.X, s.Y);
            if (sp.X < LeftWidth - 20 || sp.X > Size.X - ActiveRightWidth + 20) continue;

            Color teamCol = s.IsPlayerControlled ? mint : s.Team == 0 ? cyan : coral;
            float r = (float)s.Hull.Radius * combatZoom;

            if (fleetSymbols)
            {
                float sym = s.Hull.Role == "fighter" ? 4.5f : s.Hull.Role == "freighter" ? 7.5f : 6.5f;
                if (s.Hull.Role == "freighter") DrawRect(new Rect2(sp - new Vector2(sym, sym), new Vector2(sym * 2, sym * 2)), teamCol);
                else DrawCircle(sp, sym, teamCol);
                if (s.IsPlayerControlled) DrawArc(sp, sym + 4f, 0, MathF.Tau, 16, mint, 1.8f, true);
                continue;
            }

            Vector2 fwd = new((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
            Vector2 right = new(-fwd.Y, fwd.X);

            if (tacticalCues)
            {
                DrawLine(sp, sp + new Vector2((float)s.Vx, (float)s.Vy) * 0.45f * combatZoom, new Color(teamCol, 0.45f), 1.1f, true);
                if (s.IsPlayerControlled) DrawArc(sp, 370f * combatZoom, 0, MathF.Tau, 48, new Color(mint, 0.22f), 1f, true);
            }

            float frontCap = (float)CombatEngine.FrontShieldCap(s);
            float rearCap = (float)CombatEngine.RearShieldCap(s);
            // Visual Slice 18: hemispheres below 25% of MaxShield flicker fast
            // (deterministic sine seeded by ship id) so failing shields sputter.
            double flickT = Time.GetTicksMsec() / 1000.0;
            float FrontFlicker(double shield) => s.Hull.MaxShield > 0 && shield / s.Hull.MaxShield < 0.25
                ? 0.45f + 0.55f * (0.5f + 0.5f * MathF.Sin((float)(flickT * 28.0 + s.Id * 2.399)))
                : 1f;
            if (s.FrontShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18, new Color(cyan, (0.15f + 0.65f * (frontCap > 0 ? (float)(s.FrontShield / frontCap) : 0f)) * FrontFlicker(s.FrontShield)), 2.0f + 1.0f * (frontCap > 0 ? (float)(s.FrontShield / frontCap) : 0f), true);
            if (s.RearShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18, new Color(violet, (0.15f + 0.55f * (rearCap > 0 ? (float)(s.RearShield / rearCap) : 0f)) * FrontFlicker(s.RearShield)), 1.6f + 0.8f * (rearCap > 0 ? (float)(s.RearShield / rearCap) : 0f), true);
            if (s.ShieldsUp && !s.Venting && !s.IsOverloaded && (s.FrontShield + s.RearShield) < s.Hull.MaxShield * 0.99 && r >= 12f) // Phase 63: shield regen shimmer
            {
                float sweep = (float)(Time.GetTicksMsec() * 0.005 + s.Id) % MathF.Tau;
                DrawArc(sp, r + 4f, sweep, sweep + 0.35f, 8, new Color(0.36f, 0.9f, 1f, 0.45f), 2f, true);
            }
            if (fxShips.TryGetValue(s.Id, out var fxSt))
            {
                if (fxSt.FrontFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18, new Color(0.8f, 0.95f, 1f, fxSt.FrontFlash / 0.2f), 3.5f, true);
                if (fxSt.RearFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18, new Color(0.8f, 0.95f, 1f, fxSt.RearFlash / 0.2f), 3.5f, true);
                DrawEngineTrail(fxSt, s);
                // Phase 12: RCS attitude puffs on rapid rotation (Pilot view only).
                if (combatZoom >= 0.70f && r >= 14f && Math.Abs(fxSt.RcsDelta) > 0.025)
                {
                    float side = fxSt.RcsDelta > 0 ? -1f : 1f; // flank opposite turn direction
                    foreach (float along in new[] { 0.8f, -0.8f })
                    {
                        var puff = sp + fwd * (along * r) + right * (side * r * 0.95f);
                        DrawCircle(puff, 2.5f, new Color(0.75f, 0.95f, 1f, 0.9f));
                        DrawLine(puff, puff + right * side * 5f, new Color(1f, 1f, 1f, 0.7f), 1.4f, true);
                    }
                }
            }

            // Phase 85: faction-tinted dynamic exhaust plume (drawn before hull/sprite).
            DrawEngineExhaustPlume(s, sp, fwd, right, r, w.Tick);

            // Phase 37: sideways flux-venting exhaust plumes from both flanks.
            if (s.Venting && s.Alive && !s.Retreated && r >= 10f)
            {
                float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.014f + s.Id * 2.3f);
                foreach (float side in new[] { -1f, 1f })
                {
                    var origin = sp + right * (side * r * 1.45f);
                    var tip = origin + right * (side * r * 1.7f);
                    DrawPolygon([origin + fwd * r * 0.35f, origin - fwd * r * 0.35f, tip],
                        [new Color(0.36f, 0.9f, 1f, 0.30f + 0.20f * pulse)]);
                    DrawPolygon([origin + fwd * r * 0.18f, origin - fwd * r * 0.18f, origin + right * (side * r * 1.15f)],
                        [new Color(0.85f, 0.98f, 1f, 0.55f + 0.30f * pulse)]);
                    DrawCircle(origin, 2.2f, new Color(0.85f, 0.98f, 1f, 0.9f));
                }
            }

            if (s.IsSystemActive)
            {
                switch (s.Hull.ShipSystem)
                {
                    case ShipSystemKind.PhaseCloak:
                        DrawCircle(sp, r + 6f, new Color(violet, 0.18f));
                        DrawArc(sp, r + 6f, 0, MathF.Tau, 24, new Color(violet, 0.7f), 1.6f, true);
                        float wob = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.006f + s.Id * 1.3f);
                        DrawArc(sp, r + 10f + 2f * wob, 0, MathF.Tau, 28, new Color(violet, 0.35f + 0.3f * wob), 1.2f, true);
                        break;
                    case ShipSystemKind.FortressShield:
                        DrawArc(sp, r + 7f, 0, MathF.Tau, 28, new Color("4db8ff", 0.9f), 2.4f, true);
                        DrawArc(sp, r + 12f, 0, MathF.Tau, 28, new Color("4db8ff", 0.55f), 1.6f, true);
                        var hex = new Vector2[7];
                        for (int k = 0; k < 6; k++) { double a = k * Math.Tau / 6.0 + 0.3; hex[k] = sp + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * (r + 9.5f); }
                        hex[6] = hex[0];
                        DrawPolyline(hex, new Color(0.7f, 0.95f, 1f, 0.7f), 1.4f, true);
                        break;
                    case ShipSystemKind.BurnDrive:
                        // Plume above already renders the elongated amber burn.
                        break;
                    case ShipSystemKind.FlareLauncher:
                        DrawArc(sp, r + 7f, 0, MathF.Tau, 28, new Color(amber, 0.8f), 2f, true);
                        break;
                }
            }

            Texture2D? sprite = 2f * r > 10f ? SpriteBank.Get(SpriteBank.HullSpriteName(s.Hull.Id)) : null;
            if (sprite != null)
            {
                // Sprites point UP (-Y); ship.Angle == 0 points RIGHT (+X).
                bool cloaked = s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.PhaseCloak;
                SpriteBank.DrawCentered(this, sprite, sp, (float)s.Angle + MathF.PI * 0.5f, (float)(s.Hull.Radius * 2.6) * combatZoom, cloaked ? new Color(0.75f, 0.65f, 1f, 0.35f) : null);
            }
            else
            {
                Vector2[] poly = s.Hull.Role == "freighter"
                    ? [sp + fwd * r, sp + fwd * r * 0.4f + right * r * 0.8f, sp - fwd * r + right * r * 0.8f, sp - fwd * r - right * r * 0.8f, sp + fwd * r * 0.4f - right * r * 0.8f]
                    : [sp + fwd * r * 1.25f, sp - fwd * r * 0.85f + right * r * 0.85f, sp - fwd * r * 0.45f, sp - fwd * r * 0.85f - right * r * 0.85f];
                DrawColoredPolygon(poly, new Color("1c2f48"));
                DrawPolyline([.. poly, poly[0]], teamCol, 1.6f, true);
            }

            // Phase W6: visible rotating turret barrels on capital/destroyer
            // hulls (Radius >= 22). Drawn right after the hull sprite and
            // before the charge-up glint, along each turret's live AimAngle
            // so slew-rate differences are watchable. Zero per-frame
            // allocations: indexed loop, stack locals only.
            if (s.Alive && !s.Retreated && s.Hull.Radius >= 22 && r >= 12f)
            {
                for (int ti = 0; ti < s.Turrets.Length; ti++)
                {
                    var t = s.Turrets[ti];
                    var hp = t.Def;
                    // Same mount-offset formula as charge-up glints / muzzle flashes.
                    Vector2 tPos = sp + (fwd * (float)hp.LocalX + right * (float)hp.LocalY) * combatZoom;
                    Vector2 tDir = new((float)Math.Cos(t.AimAngle), (float)Math.Sin(t.AimAngle));
                    Vector2 perp = new(-tDir.Y, tDir.X);
                    // Recoil: max (3px) just after firing, recovering smoothly.
                    float recoilFrac = hp.CooldownTicks > 0 ? Math.Clamp((float)t.Cooldown / hp.CooldownTicks, 0f, 1f) : 0f;
                    float recoil = 3f * recoilFrac * recoilFrac;
                    bool heavy = hp.Damage >= 55;
                    bool pd = hp.WeaponKind == "pd";
                    float housingR = (heavy ? 3.2f : pd ? 1.8f : 2.4f) * Math.Clamp(combatZoom, 0.8f, 1.2f);
                    DrawCircle(tPos, housingR, new Color(0.16f, 0.21f, 0.29f, 0.92f));
                    DrawArc(tPos, housingR, 0, MathF.Tau, 12, new Color(0.55f, 0.68f, 0.82f, 0.75f), 1f, true);
                    Vector2 basePos = tPos - tDir * recoil;
                    if (heavy)
                    {
                        float len = Math.Clamp(9.5f * combatZoom, 5f, 14f);
                        Vector2 tip = tPos + tDir * Math.Max(2f, len - recoil);
                        // Twin heavy barrels offset either side of the aim axis.
                        DrawLine(basePos + perp * 1.1f, tip + perp * 1.1f, pale, 2.4f, true);
                        DrawLine(basePos - perp * 1.1f, tip - perp * 1.1f, pale, 2.4f, true);
                        DrawCircle(tip, 2f, cyan); // cyan energy tip accent
                    }
                    else if (pd)
                    {
                        float len = Math.Clamp(5.0f * combatZoom, 3f, 7f);
                        Vector2 tip = tPos + tDir * Math.Max(2f, len - recoil);
                        DrawLine(basePos, tip, pale, 1.3f, true);
                        DrawCircle(tip, 1.5f, amber); // amber CIWS tip accent
                    }
                    else
                    {
                        float len = Math.Clamp(7.0f * combatZoom, 4f, 10f);
                        Vector2 tip = tPos + tDir * Math.Max(2f, len - recoil);
                        DrawLine(basePos, tip, pale, 1.8f, true);
                        Color accent = hp.DamageType switch
                        {
                            DamageType.Kinetic => new Color(1f, 0.85f, 0.3f),
                            DamageType.HighExplosive => new Color(1f, 0.35f, 0.15f),
                            DamageType.Fragmentation => new Color(1f, 0.7f, 0.25f),
                            _ => cyan,
                        };
                        DrawCircle(tip, 1.5f, accent);
                    }
                    // Phase 12: capacitor ready glow on Beam Lances / Railguns.
                    if (t.Cooldown == 0 && hp.Archetype is WeaponArchetype.BeamLance or WeaponArchetype.Railgun)
                    {
                        float len = Math.Clamp(9.5f * combatZoom, 5f, 14f);
                        Vector2 tip = tPos + tDir * Math.Max(2f, len - recoil);
                        float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f + s.Id * 1.7f + (float)hp.LocalX);
                        Color glowCol = hp.Archetype == WeaponArchetype.BeamLance ? new Color(0.36f, 0.85f, 1f) : new Color(1f, 0.8f, 0.3f);
                        DrawCircle(tip, 3f, new Color(glowCol, 0.35f + 0.45f * pulse));
                        DrawCircle(tip, 1.5f, new Color(1f, 1f, 1f, 0.6f + 0.4f * pulse));
                    }
                }
            }

            // Phase 87: BeamLance / Railgun pre-fire charge-up glint in the
            // final cooldown window (1..6 ticks). Zero per-frame allocations:
            // indexed loop, stack locals only, no LINQ / array creation.
            if (r >= 8f && s.Alive && !s.Retreated && !s.Venting && !s.IsOverloaded)
            {
                for (int i = 0; i < s.Turrets.Length; i++)
                {
                    var t = s.Turrets[i];
                    if (t.Def.Archetype is not (WeaponArchetype.BeamLance or WeaponArchetype.Railgun)) continue;
                    if (t.Cooldown <= 0 || t.Cooldown > 6) continue;
                    float chargeT = (7f - t.Cooldown) / 6f; // ~0.17 .. 1.0
                    // Same mount-offset formula as the turret draw above.
                    Vector2 tPos = sp + (fwd * (float)t.Def.LocalX + right * (float)t.Def.LocalY) * combatZoom;
                    Vector2 tDir = new((float)Math.Cos(t.AimAngle), (float)Math.Sin(t.AimAngle));
                    float recoilFrac = t.Def.CooldownTicks > 0 ? Math.Clamp((float)t.Cooldown / t.Def.CooldownTicks, 0f, 1f) : 0f;
                    float recoil = 3f * recoilFrac * recoilFrac;
                    float barrelLen = Math.Max(8f, 14f * combatZoom);
                    Vector2 muzzle = tPos + tDir * Math.Max(2f, barrelLen - recoil);
                    if (t.Def.Archetype == WeaponArchetype.BeamLance)
                    {
                        DrawCircle(muzzle, (2.5f + 4.5f * chargeT) * combatZoom, new Color(0.45f, 0.6f, 1f, 0.30f * chargeT));
                        DrawCircle(muzzle, 1.5f + 1.5f * chargeT, new Color(0.85f, 1f, 1f, 0.35f + 0.65f * chargeT));
                        Vector2 perp = new(-tDir.Y, tDir.X);
                        float tickLen = 3f + 2f * chargeT;
                        DrawLine(muzzle - perp * tickLen, muzzle - perp * 2f + tDir * 1.5f, new Color(0.85f, 1f, 1f, 0.6f * chargeT), 1f, true);
                        DrawLine(muzzle + perp * tickLen, muzzle + perp * 2f + tDir * 1.5f, new Color(0.85f, 1f, 1f, 0.6f * chargeT), 1f, true);
                    }
                    else // Railgun: hot amber-cyan magnetic capacitor glint.
                    {
                        DrawCircle(muzzle, (2f + 3.5f * chargeT) * combatZoom, new Color(1f, 0.8f, 0.35f, 0.28f * chargeT));
                        DrawCircle(muzzle, 1.5f + 1.5f * chargeT, new Color(1f, 1f, 1f, 0.35f + 0.65f * chargeT));
                    }
                }
            }

            float hpFrac = (float)(s.HullHp / s.Hull.MaxHull);
            float bw = Math.Max(16f, r * 2f);
            DrawRect(new Rect2(sp + new Vector2(-bw / 2f, r + 6f), new Vector2(bw, 3f)), new Color("182433"));
            DrawRect(new Rect2(sp + new Vector2(-bw / 2f, r + 6f), new Vector2(bw * hpFrac, 3f)), teamCol);

            // Dual-segment flux bar: soft (cyan) then hard (amber/orange).
            if (s.Hull.MaxFlux > 0)
            {
                float softFrac = (float)Math.Clamp(s.SoftFlux / s.Hull.MaxFlux, 0.0, 1.0);
                float hardFrac = (float)Math.Clamp(s.HardFlux / s.Hull.MaxFlux, 0.0, 1.0);
                Vector2 fy = sp + new Vector2(-bw / 2f, r + 11f);
                DrawRect(new Rect2(fy, new Vector2(bw, 3f)), new Color("182433"));
                if (softFrac > 0) DrawRect(new Rect2(fy, new Vector2(bw * softFrac, 3f)), cyan);
                if (hardFrac > 0) DrawRect(new Rect2(fy + new Vector2(bw * softFrac, 0), new Vector2(bw * hardFrac, 3f)), new Color("ffb347"));
                float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.012f);
                if (s.IsOverloaded)
                {
                    DrawOverloadArcs(sp, r, s);
                    DrawArc(sp, r + 7f, 0, MathF.Tau, 24, new Color(coral, 0.4f + 0.6f * pulse), 2.2f, true);
                    DrawString(ThemeDB.FallbackFont, sp + new Vector2(-bw / 2f, r + 24f), "OVERLOADED", fontSize: 9, modulate: coral);
                }
                else if (s.Venting)
                {
                    DrawArc(sp, r + 7f, 0, MathF.Tau, 24, new Color(cyan, 0.4f + 0.6f * pulse), 2f, true);
                    DrawString(ThemeDB.FallbackFont, sp + new Vector2(-bw / 2f, r + 24f), "VENTING", fontSize: 9, modulate: cyan);
                }
            }
        }

        // Explosions: expanding shockwave ring + bright core flash, then sparks.
        foreach (var e in fxExplosions)
        {
            float t = (float)(e.Age / e.Life);
            var ep = CombatToScreen(e.X, e.Y);
            DrawArc(ep, (float)e.Radius * (0.5f + t * 4f) * combatZoom, 0, MathF.Tau, 32, new Color(1f, 0.6f, 0.25f, (1f - t) * 0.9f), 2.5f, true);
            DrawCircle(ep, Math.Max(1f, (float)e.Radius * (1f - t * 0.5f) * combatZoom), new Color(1f, 0.95f, 0.8f, (1f - t) * 0.95f));
        }
        foreach (var p in fxSparks)
        {
            float t = (float)(p.Age / p.Life);
            DrawCircle(CombatToScreen(p.X, p.Y), 2f, new Color(p.Color, (1f - t) * 0.95f));
        }
        // Phase 12: overload EMP shockwave rings (cyan-violet).
        foreach (var e in fxEmp)
        {
            float t = (float)(e.Age / e.Life);
            var ep = CombatToScreen(e.X, e.Y);
            float rr = (float)e.Radius * (1f + t * 3.5f) * combatZoom;
            DrawArc(ep, rr, 0, MathF.Tau, 32, new Color(0.36f, 0.85f, 1f, (1f - t) * 0.9f), 2.4f, true);
            DrawArc(ep, rr * 0.7f, 0, MathF.Tau, 32, new Color(0.65f, 0.45f, 1f, (1f - t) * 0.8f), 1.6f, true);
        }
        foreach (var m in fxMuzzles)
        {
            float t = (float)(m.Age / m.Life);
            var mp = CombatToScreen(m.X, m.Y);
            var dir = new Vector2((float)Math.Cos(m.Angle), (float)Math.Sin(m.Angle));
            var perp = new Vector2(-dir.Y, dir.X);
            Color col = m.Archetype switch
            {
                WeaponArchetype.Railgun or WeaponArchetype.BeamLance => new Color(0.7f, 0.95f, 1f),
                WeaponArchetype.MissileSalvo => new Color(0.6f, 0.6f, 0.62f),
                WeaponArchetype.PulseLaser or WeaponArchetype.PlasmaCannon => new Color(0.5f, 0.9f, 1f),
                _ => new Color(1f, 0.75f, 0.35f)
            };
            float heavyScale = m.HeavyScale > 0f ? m.HeavyScale : 1f;
            float len = (m.Archetype == WeaponArchetype.MissileSalvo ? 10f : 14f) * heavyScale;
            DrawPolygon([mp + dir * len, mp + perp * 4f * heavyScale, mp - perp * 4f * heavyScale], [new Color(col, (1f - t) * 0.85f)]);
            if (m.Archetype == WeaponArchetype.Railgun)
            {
                // Phase 18: twin angled electromagnetic rail-spark lines
                // flanking the central cyan-white muzzle flash cone.
                foreach (float sgn in new[] { -1f, 1f })
                {
                    DrawLine(mp + perp * sgn * 4f * heavyScale, mp + dir * 18f * heavyScale + perp * sgn * 10f * heavyScale, new Color(0.7f, 0.95f, 1f, (1f - t) * 0.9f), 1.4f * heavyScale, true);
                    DrawLine(mp + perp * sgn * 4f * heavyScale, mp + dir * 10f * heavyScale + perp * sgn * 7f * heavyScale, new Color(1f, 1f, 1f, (1f - t) * 0.8f), 1f * heavyScale, true);
                }
            }
            DrawCircle(mp, 3.5f * heavyScale, new Color(1f, 1f, 1f, (1f - t) * 0.95f));
            if (m.Archetype == WeaponArchetype.MissileSalvo) DrawCircle(mp, 6f * heavyScale, new Color(0.5f, 0.5f, 0.52f, (1f - t) * 0.4f));
        }
        foreach (var d in fxDebris)
        {
            float t = (float)(d.Age / d.Life);
            var dp = CombatToScreen(d.X, d.Y);
            var fwd = new Vector2((float)Math.Cos(d.Angle), (float)Math.Sin(d.Angle));
            var perp = new Vector2(-fwd.Y, fwd.X);
            float sz = (float)d.Size * combatZoom;
            DrawColoredPolygon([dp + fwd * sz, dp + perp * sz * 0.6f, dp - fwd * sz * 0.7f, dp - perp * sz * 0.6f], new Color(0.45f, 0.48f, 0.52f, (1f - t) * 0.9f));
            DrawPolyline([dp + fwd * sz, dp + perp * sz * 0.6f, dp - fwd * sz * 0.7f, dp - perp * sz * 0.6f, dp + fwd * sz], new Color(0.7f, 0.72f, 0.75f, (1f - t) * 0.8f), 1f, true);
        }
        // Phase 85: crippled-ship charcoal/amber smoke (expanding, fading).
        foreach (var p in fxDamageSmoke)
        {
            float t = (float)(p.Age / p.Life);
            var pp = CombatToScreen(p.X, p.Y);
            DrawCircle(pp, (float)p.Radius * (1f + t * 2.2f) * combatZoom, p.Amber ? new Color(0.55f, 0.35f, 0.12f, (1f - t) * 0.4f) : new Color(0.08f, 0.08f, 0.09f, (1f - t) * 0.45f));
        }
        // Visual Slice 18: hull-damage smoke (expanding, fading) and embers.
        foreach (var p in fxSmoke)
        {
            float t = (float)(p.Age / p.Life);
            var pp = CombatToScreen(p.X, p.Y);
            if (p.Ember) DrawCircle(pp, (float)p.Radius, new Color(1f, 0.55f, 0.15f, (1f - t) * 0.95f));
            else DrawCircle(pp, (float)p.Radius * (1f + t * 2.2f) * combatZoom, new Color(0.12f, 0.12f, 0.14f, (1f - t) * 0.35f));
        }

        DrawTacticalRangeOverlay(w);
        DrawFloaters();
        DrawKillFeed();
        DrawOffscreenHostileIndicators(w);
        DrawIncomingMissileWarning(w);
        DrawIncomingMissileThreatLines(w);
        DrawMissileThreatChevron(w);
        DrawTargetLockReticle(w);
        DrawHitMarker(w);
        DrawFocusFireMarker(w);
        DrawLockedThreatRing(w);
        DrawCallsignTags(w);
        DrawBattleHeader(w);
        DrawTacticalPausePill();
        DrawBattleConcludedBanner(w);
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        if (player != null) DrawShipStatusConsole(player);
        DrawWeaponHardpointStrip(this, w, Size);
        DrawReinforcementStatus(w);
        DrawHoveredWeaponArc(w);
        DrawFriendlyFleetRoster(this, w, Size);
        DrawTargetInfoConsole(this, w, Size);
        DrawRadarMinimap(w);
        DrawZoomTierRail(this, Size);
        if (hullHitFlash > 0.01f)
        {
            var vignetteCol = new Color(coral, 0.28f * hullHitFlash);
            float vx0 = LeftWidth, vx1 = Size.X - ActiveRightWidth;
            DrawRect(new Rect2(new Vector2(vx0, 0), new Vector2(vx1 - vx0, 14f)), vignetteCol);
            DrawRect(new Rect2(new Vector2(vx0, Size.Y - 14f), new Vector2(vx1 - vx0, 14f)), vignetteCol);
            DrawRect(new Rect2(new Vector2(vx0, 0), new Vector2(14f, Size.Y)), vignetteCol);
            DrawRect(new Rect2(new Vector2(vx1 - 14f, 0), new Vector2(14f, Size.Y)), vignetteCol);
        }
        // Bottom hint strip: centered pill in the 32px strip below the
        // lifted HUD panels (panels now end at Size.Y - 32f), so it never
        // overlaps the Ship Status Console, hardpoint strip, or radar.
        const string hint = "WASD fly  ·  E/Shift fire  ·  T target · G autofire  ·  Tab switch ship  ·  Wheel zoom  ·  Space pause";
        var hintFont = ThemeDB.FallbackFont;
        float hintW = hintFont.GetStringSize(hint, HorizontalAlignment.Left, -1, 12).X;
        float hintCenterX = (LeftWidth + (Size.X - ActiveRightWidth)) / 2f;
        var hintRect = new Rect2(new Vector2(hintCenterX - hintW / 2f - 8f, Size.Y - 26f), new Vector2(hintW + 16f, 20f));
        DrawRect(hintRect, new Color(0.043f, 0.075f, 0.133f, 0.88f));
        DrawRect(hintRect, HudBorder, filled: false, width: 1f);
        DrawString(hintFont, new Vector2(hintCenterX - hintW / 2f, Size.Y - 10f), hint, fontSize: 12, modulate: dim);
        // Phase 78: scorecard drawn LAST, over every other combat HUD overlay.
        if (_combatScorecardOpen) DrawCombatScorecard(w);
    }
}

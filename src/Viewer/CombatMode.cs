using Godot;
using Voidwright.Combat;

public partial class Atlas
{
    // ---- Client-side combat VFX (Visual Slice 5) ----
    // Purely presentational: never reads/writes simulation state except
    // observing it during _Draw. Capped, ring-reused, reset per combat.
    ExplosionShaderPool? explosionShaderPool;
    CombatGlowLayer? combatGlowLayer;

    /// <summary>Pooled GPU shader quads for turbulent volumetric fBM explosions,
    /// missile blasts, plasma splashes, and flak clouds. Zero per-frame allocations.</summary>
    sealed partial class ExplosionShaderPool : Node2D
    {
        const int PoolSize = 28;
        readonly List<(ColorRect Rect, ShaderMaterial Mat)> _pool = new(PoolSize);

        public override void _Ready()
        {
            ZIndex = 0;
            var shader = GD.Load<Shader>("res://shaders/explosion.gdshader");
            if (shader == null) return;
            for (int i = 0; i < PoolSize; i++)
            {
                var mat = new ShaderMaterial { Shader = shader };
                var rect = new ColorRect
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Material = mat,
                    Visible = false,
                };
                AddChild(rect);
                _pool.Add((rect, mat));
            }
        }

        public void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++)
                _pool[i].Rect.Visible = false;
        }

        public void SetSlot(int idx, Vector2 center, float radiusPx, float progress, float seed, Vector3 hot, Vector3 mid, Vector3 cool, float intensity = 1f)
        {
            if (idx < 0 || idx >= _pool.Count) return;
            var (rect, mat) = _pool[idx];
            float size = Math.Max(8f, radiusPx * 2f);
            rect.Position = center - new Vector2(size * 0.5f, size * 0.5f);
            rect.Size = new Vector2(size, size);
            rect.Visible = true;
            mat.SetShaderParameter("progress", Math.Clamp(progress, 0f, 1f));
            mat.SetShaderParameter("seed", seed);
            mat.SetShaderParameter("intensity", intensity);
            mat.SetShaderParameter("hot_color", hot);
            mat.SetShaderParameter("mid_color", mid);
            mat.SetShaderParameter("cool_color", cool);
        }

        public void HideFrom(int startIdx)
        {
            for (int i = startIdx; i < _pool.Count; i++)
                _pool[i].Rect.Visible = false;
        }
    }

    void SyncExplosionShaders()
    {
        if (explosionShaderPool == null) return;
        if (!InCombat || combatWorld == null)
        {
            explosionShaderPool.HideAll();
            return;
        }
        int slot = 0;
        // Slice 4B: dark molten-crimson / burnt-amber fissures, no bright disc.
        var fireHot = new Vector3(1.0f, 0.72f, 0.38f);
        var fireMid = new Vector3(0.85f, 0.22f, 0.05f);
        var fireCool = new Vector3(0.30f, 0.05f, 0.03f);
        var plasmaHot = new Vector3(1.0f, 0.94f, 1.0f);
        var plasmaMid = new Vector3(0.78f, 0.34f, 1.0f);
        var plasmaCool = new Vector3(0.32f, 0.08f, 0.65f);
        // Slice 8: gritty 40k flak — burnt-amber core into charcoal/ash, never bright white.
        var flakHot = new Vector3(1.0f, 0.62f, 0.18f);
        var flakMid = new Vector3(0.55f, 0.28f, 0.08f);
        var flakCool = new Vector3(0.12f, 0.10f, 0.09f);

        foreach (var e in fxExplosions)
        {
            float t = Math.Clamp((float)(e.Age / e.Life), 0f, 1f);
            var ep = CombatToScreen(e.X, e.Y);
            float rad = (float)e.Radius * 3.8f * combatZoom;
            float seed = (float)(Math.Abs((e.X * 0.13 + e.Y * 0.29 + e.Radius * 0.71) % 97.0) + 1.0);
            explosionShaderPool.SetSlot(slot++, ep, rad, t, seed, fireHot, fireMid, fireCool, 1.0f);
        }
        foreach (var imp in combatWorld.Impacts)
        {
            if (imp.Kind is not ("missile_blast" or "plasma_splash" or "flak_burst" or "pd_intercept" or "asteroid_shatter" or "ram_impact")) continue;
            float fade = imp.MaxTicks > 0 ? Math.Clamp((float)imp.RemainingTicks / imp.MaxTicks, 0f, 1f) : 1f;
            float prog = 1f - fade;
            var ip = CombatToScreen(imp.X, imp.Y);
            float rad = Math.Max(14f, (float)imp.Radius * 1.95f * combatZoom);
            float seed = (float)(Math.Abs((imp.X * 0.17 + imp.Y * 0.31) % 97.0) + 1.0);
            if (imp.Kind == "plasma_splash")
                explosionShaderPool.SetSlot(slot++, ip, rad, prog, seed, plasmaHot, plasmaMid, plasmaCool, 1.1f);
            else if (imp.Kind is "flak_burst" or "pd_intercept")
                explosionShaderPool.SetSlot(slot++, ip, rad * 0.85f, prog, seed, flakHot, flakMid, flakCool, 0.85f);
            else if (imp.Kind == "asteroid_shatter")
                explosionShaderPool.SetSlot(slot++, ip, rad * 1.1f, prog, seed, new Vector3(1.0f, 0.86f, 0.58f), new Vector3(0.62f, 0.44f, 0.26f), new Vector3(0.24f, 0.20f, 0.17f), 0.72f);
            else if (imp.Kind == "ram_impact")
                explosionShaderPool.SetSlot(slot++, ip, rad * 0.9f, prog, seed, new Vector3(1.0f, 0.72f, 0.30f), new Vector3(0.85f, 0.42f, 0.12f), new Vector3(0.30f, 0.22f, 0.18f), 0.85f);
            else
                explosionShaderPool.SetSlot(slot++, ip, rad, prog, seed, fireHot, fireMid, fireCool, 1.05f);
        }
        explosionShaderPool.HideFrom(slot);
    }

    /// <summary>Additive-blended child layer for incandescent weapon cores, optical bloom,
    /// beams, muzzle flashes, explosion fireballs, and hot sparks. Sits at ZIndex=0 right
    /// after CelestialRenderer so it draws over Atlas._Draw() (smoke/hulls) and under UI Controls.</summary>
    sealed partial class CombatGlowLayer : Node2D
    {
        readonly Atlas _atlas;
        public CombatGlowLayer(Atlas atlas)
        {
            _atlas = atlas;
            ZIndex = 0;
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }
        public override void _Draw()
        {
            if (_atlas.InCombat && _atlas.combatWorld != null)
                _atlas.DrawCombatAdditiveGlow(this);
        }
    }

    const int MaxExplosions = 32;
    const int MaxSparks = 200;
    const int MaxMuzzleFlashes = 64;
    const int MaxFloaters = 48;
    const int MaxSmoke = 128; // Visual Slice 18: capped hull-damage smoke/ember pool
    const int MaxDamageSmoke = 64; // Phase 85: capped crippled-ship charcoal/amber smoke pool
    const int MaxDebris = 48; // Phase 2: capped drifting wreckage debris pool
    const int MaxEmpFx = 16; // Phase 12: capped overload EMP shockwave pool
    const int MaxWrecks = 16; // Phase 48: capped drifting charred wreck pool
    const int MaxFlak = 32; // Slice 8: capped gritty PD flak-cloud pool
    const int MaxCookOff = 8; // Slice 8: capped capital cook-off sequences
    const int MaxShieldCollapses = 16; // Slice 12: capped void-shield collapse discharge pool
    const int MaxCallouts = 12; // Slice 12: capped world-space subsystem callout pool
    const int MaxRockDust = 96; // Slice 12: capped asteroid impact dust pool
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
    readonly List<FlakFx> fxFlak = new(MaxFlak);
    readonly List<CookOffFx> fxCookOff = new(MaxCookOff);
    readonly List<ShieldCollapseFx> fxShieldCollapses = new(MaxShieldCollapses);
    readonly List<CalloutFx> fxCallouts = new(MaxCallouts);
    readonly List<RockDustFx> fxRockDust = new(MaxRockDust);
    int fxLastEventCount; // Slice 12: CombatWorld.Events cursor for subsystem callouts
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
    struct DebrisFx { public double X, Y, Vx, Vy, Angle, Spin, Age, Life, Size; public bool Slag; public bool Rock; }
    struct EmpFx { public double X, Y, Age, Life, Radius; }
    struct WreckFx { public string HullId; public double X, Y, Vx, Vy, Angle, Spin, Radius, Age, Life; public float SmokeTimer; public int Team; }
    struct FlakFx { public double X, Y, Age, Life, Seed; }
    struct CookOffFx { public double X, Y, Vx, Vy, Age, Life, NextAt, Radius, Angle, Mass; public int Done, Total; }
    struct FloaterFx { public double X, Y, Age, Life; public string Text; public Color Color; }
    struct ShieldCollapseFx { public double X, Y, Age, Life, Radius, Seed; }
    struct CalloutFx { public double X, Y, Age, Life, OffsetY; public int ShipId; public string Text; public Color Color; }
    struct RockDustFx { public double X, Y, Vx, Vy, Age, Life, Radius; public bool Ochre; }
    sealed class ShipFxState
    {
        public bool Seen;
        public bool PrevAlive = true;
        public bool PrevOverloaded, PrevVenting, PrevCrippled, PrevSystemActive, PrevShieldGenDisabled;
        public FleetOrder PrevOrder = FleetOrder.Attack;
        public double PrevFront, PrevRear, PrevArmor, PrevHullHp;
        public float FrontFlash, RearFlash; // seconds remaining
        public int[] PrevCooldowns = [];
        public float SmokeTimer; // Visual Slice 18: hull-damage smoke accumulator (seconds)
        public float BrakeRcsTimer; // Phase W11: bow retro-braking RCS accumulator (seconds)
        public float DamageSmokeTimer; // Phase 85: crippled-ship smoke accumulator (seconds)
        public float ArcTimer; // Phase 85: crippled-ship electrical-arc accumulator (seconds)
        public float FireTimer; // Slice 4B: hull-breach fire/ember accumulator (seconds)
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
        fxExplosions.Clear(); fxSparks.Clear(); fxMuzzles.Clear(); fxShips.Clear(); fxFloaters.Clear(); fxSmoke.Clear(); fxDamageSmoke.Clear(); fxKillFeed.Clear(); fxDebris.Clear(); fxMissileTrails.Clear(); fxEmp.Clear(); fxSeenImpactFx.Clear(); fxWrecks.Clear(); fxFlak.Clear(); fxCookOff.Clear(); fxShieldCollapses.Clear(); fxCallouts.Clear(); fxRockDust.Clear(); fxLastEventCount = 0;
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

    // Slice 4B: mass-weighted, damped shake. Tonnage scales the impulse
    // (fighter ~0.5x, capital ~2.5x); capped so the HUD stays readable.
    void AddMassWeightedShake(double mass, double baseAmount)
    {
        double scale = Math.Clamp(0.5 + Math.Log(Math.Max(1.0, mass)) / Math.Log(850.0) * 2.0, 0.5, 2.5);
        shakeIntensity = MathF.Min(18f, shakeIntensity + (float)(baseAmount * scale));
    }

    void SpawnExplosion(double x, double y, double radius, bool isCapital = false)
    {
        if (fxExplosions.Count >= MaxExplosions) fxExplosions.RemoveAt(0);
        fxExplosions.Add(new ExplosionFx { X = x, Y = y, Age = 0, Life = 0.8, Radius = radius });
        // Slice 4B: fast glowing slag streaks radiating from the detonation.
        int slagCount = isCapital ? 8 : 4;
        for (int i = 0; i < slagCount; i++)
        {
            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
            double a = FxRand() * Math.Tau;
            double speed = isCapital ? 140 + FxRand() * 320 : 110 + FxRand() * 260;
            fxDebris.Add(new DebrisFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Angle = a, Spin = (FxRand() - 0.5) * 4.0,
                Age = 0, Life = 0.35 + FxRand() * 0.45, Size = 1.5 + FxRand() * 2.0, Slag = true
            });
        }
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
    // Slice 18 (atmosphere): scale multiplies both lifetime and radius so
    // damaged heavy hulls (>=150t) trail a visibly larger, longer plume.
    void SpawnSmoke(double x, double y, double vx, double vy, bool ember, float scale = 1f)
    {
        if (fxSmoke.Count >= MaxSmoke) fxSmoke.RemoveAt(0);
        fxSmoke.Add(new SmokeFx
        {
            X = x, Y = y, Vx = vx, Vy = vy, Age = 0,
            Life = (ember ? 0.5 + FxRand() * 0.4 : 1.2 + FxRand() * 0.8) * scale,
            Radius = (ember ? 1.5 : 4.0 + FxRand() * 3.0) * scale, Ember = ember
        });
    }

    // Phase 85: one capped slow-drifting charcoal/amber puff from a crippled hull.
    // Slice 18 (atmosphere): scale multiplies both lifetime and radius.
    void SpawnDamageSmoke(double x, double y, double vx, double vy, bool amber, float scale = 1f)
    {
        if (fxDamageSmoke.Count >= MaxDamageSmoke) fxDamageSmoke.RemoveAt(0);
        fxDamageSmoke.Add(new DamageSmokeFx
        {
            X = x, Y = y, Vx = vx, Vy = vy, Age = 0,
            Life = (1.4 + FxRand() * 1.0) * scale, Radius = (3.5 + FxRand() * 3.0) * scale, Amber = amber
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

    // Slice 14: gritty ram burst — molten metallic sparks along the
    // contact normal plus hull-plate shrapnel debris.
    void SpawnRamImpactFx(double x, double y, double angle)
    {
        for (int i = 0; i < 10; i++)
        {
            double a = angle + (FxRand() - 0.5) * 1.6;
            double speed = 180.0 + FxRand() * 260.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.3 + FxRand() * 0.35, Color = FxRand() < 0.5 ? new Color(1f, 0.72f, 0.25f) : new Color(0.85f, 0.87f, 0.89f) });
        }
        for (int i = 0; i < 4; i++)
        {
            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
            double a = angle + (FxRand() - 0.5) * 2.2;
            double speed = 60.0 + FxRand() * 120.0;
            fxDebris.Add(new DebrisFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Angle = FxRand() * Math.Tau, Spin = (FxRand() - 0.5) * 8.0, Age = 0, Life = 1.2 + FxRand() * 1.4, Size = 2.0 + FxRand() * 3.5, Slag = true });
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

    // Slice 12: void-shield collapse discharge — 5-7 jagged branching
    // pale-blue/white arcs across the hull radius for ~0.45s plus a dark
    // static ripple. Deliberately no bright neon bubble: arcs are drawn
    // in DrawShieldCollapses with muted steel-blue/white strokes.
    void SpawnShieldCollapse(CombatShip s)
    {
        if (fxShieldCollapses.Count >= MaxShieldCollapses) fxShieldCollapses.RemoveAt(0);
        fxShieldCollapses.Add(new ShieldCollapseFx { X = s.X, Y = s.Y, Age = 0, Life = 0.45, Radius = s.Hull.Radius, Seed = FxRand() * 97.0 });
    }

    // Slice 12: compact world-space subsystem callout. Stacks vertically
    // (18px per live callout for the same ship) so simultaneous hits on
    // one hull never overlap unreadably. Capped at MaxCallouts.
    void SpawnCallout(CombatShip s, string text, Color color)
    {
        if (fxCallouts.Count >= MaxCallouts) fxCallouts.RemoveAt(0);
        int stack = 0;
        foreach (var c in fxCallouts) if (c.ShipId == s.Id) stack++;
        fxCallouts.Add(new CalloutFx { X = s.X, Y = s.Y, Age = 0, Life = 1.6, OffsetY = stack * 18.0, ShipId = s.Id, Text = text, Color = color });
    }

    // Slice 12: gritty asteroid impact — dark-grey/ochre dust puffs plus
    // angular stone fragments flying off the impact normal (base angle
    // impAngle + PI, i.e. back along the incoming projectile's path).
    void SpawnAsteroidImpactFx(double x, double y, double impAngle, bool shatter)
    {
        int dust = shatter ? 6 : 3;
        for (int i = 0; i < dust; i++)
        {
            double a = impAngle + Math.PI + (FxRand() - 0.5) * 1.6;
            double speed = 10.0 + FxRand() * 26.0;
            if (fxRockDust.Count >= MaxRockDust) fxRockDust.RemoveAt(0);
            fxRockDust.Add(new RockDustFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.9 + FxRand() * 0.7, Radius = 3.0 + FxRand() * 3.5, Ochre = FxRand() < 0.45 });
        }
        int frags = shatter ? 8 : 4;
        for (int i = 0; i < frags; i++)
        {
            double a = impAngle + Math.PI + (FxRand() - 0.5) * 1.8;
            double speed = shatter ? 45.0 + FxRand() * 130.0 : 35.0 + FxRand() * 95.0;
            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
            fxDebris.Add(new DebrisFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Angle = FxRand() * Math.Tau, Spin = (FxRand() - 0.5) * 6.0, Age = 0, Life = 1.6 + FxRand() * 1.6, Size = 2.5 + FxRand() * 4.0, Rock = true });
        }
    }

    void SpawnDebris(double x, double y, bool isCapital = false)
    {
        int count = isCapital ? 14 : 7 + (int)(FxRand() * 3); // capital: 14 shards, else 7-9
        for (int i = 0; i < count; i++)
        {
            if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
            double a = FxRand() * Math.Tau;
            bool slag = FxRand() < 0.35; // Slice 4B: some shards are glowing slag streaks
            double speed = slag ? 120 + FxRand() * 260 : 30 + FxRand() * 110;
            fxDebris.Add(new DebrisFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Angle = FxRand() * Math.Tau, Spin = (FxRand() - 0.5) * 6.0,
                Age = 0, Life = slag ? 0.4 + FxRand() * 0.5 : 2.5 + FxRand() * 2.0, Size = slag ? 1.5 + FxRand() * 2.0 : 2.5 + FxRand() * 4.0, Slag = slag
            });
        }
    }

    // Slice 7: charred hulk left drifting after a ship is destroyed.
    // Fighters leave only brief spinning debris; capital hulls drift
    // 25-35s (scaled by tonnage) with a slow tumble.
    void SpawnWreck(CombatShip s)
    {
        if (fxWrecks.Count >= MaxWrecks) fxWrecks.RemoveAt(0);
        bool fighter = s.Hull.Role == "fighter";
        double life = fighter ? 4.5 : 25.0 + Math.Clamp(s.Hull.Mass / 850.0, 0.0, 1.0) * 10.0;
        fxWrecks.Add(new WreckFx
        {
            HullId = s.Hull.Id, X = s.X, Y = s.Y,
            Vx = s.Vx * (fighter ? 0.6 : 0.45), Vy = s.Vy * (fighter ? 0.6 : 0.45),
            Angle = s.Angle, Spin = fighter ? (FxRand() - 0.5) * 4.4 : (FxRand() - 0.5) * 0.7,
            Radius = s.Hull.Radius, Age = 0, Life = life, SmokeTimer = 0f, Team = s.Team
        });
    }

    // Slice 8: gritty 40k PD flak cloud — expanding charcoal/ash puffs,
    // a brief burnt-amber shrapnel flash, and tiny metallic flecks.
    void SpawnFlakCloud(double x, double y)
    {
        if (fxFlak.Count >= MaxFlak) fxFlak.RemoveAt(0);
        fxFlak.Add(new FlakFx { X = x, Y = y, Age = 0, Life = 0.9, Seed = FxRand() * 97.0 });
        for (int i = 0; i < 4; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 10.0 + FxRand() * 22.0;
            SpawnSmoke(x, y, Math.Cos(a) * speed, Math.Sin(a) * speed, false);
        }
        for (int i = 0; i < 6; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 140.0 + FxRand() * 220.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.18 + FxRand() * 0.18,
                Color = FxRand() < 0.5 ? new Color(0.82f, 0.84f, 0.86f) : new Color(1f, 0.72f, 0.30f) });
        }
        for (int i = 0; i < 2; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 60.0 + FxRand() * 90.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.25 + FxRand() * 0.15, Color = new Color(1f, 0.62f, 0.18f) });
        }
    }

    // Slice 8: capital cook-off on a fresh wreck (tonnage >= 150t).
    // 3-4 staggered secondary detonations over 0.9-1.3s, then the hulk
    // settles into its long drifting charred state.
    void SpawnCookOff(CombatShip s)
    {
        if (s.Hull.Mass < 150.0) return;
        if (fxCookOff.Count >= MaxCookOff) fxCookOff.RemoveAt(0);
        fxCookOff.Add(new CookOffFx
        {
            X = s.X, Y = s.Y, Vx = s.Vx * 0.45, Vy = s.Vy * 0.45,
            Age = 0, Life = 0.9 + FxRand() * 0.4, NextAt = 0.12,
            Radius = s.Hull.Radius, Angle = s.Angle, Mass = s.Hull.Mass,
            Done = 0, Total = 3 + (FxRand() < 0.5 ? 1 : 0)
        });
    }

    void DetonateCookOff(CookOffFx c)
    {
        double a = FxRand() * Math.Tau;
        double off = c.Radius * (0.35 + FxRand() * 0.55);
        double px = c.X + Math.Cos(a) * off, py = c.Y + Math.Sin(a) * off;
        SpawnExplosion(px, py, c.Radius * 0.45);
        SpawnSmoke(px, py, Math.Cos(a) * 14.0, Math.Sin(a) * 14.0, false);
        SpawnDamageSmoke(px, py, (FxRand() - 0.5) * 12.0, (FxRand() - 0.5) * 12.0, true);
        for (int i = 0; i < 5; i++)
        {
            double sa = FxRand() * Math.Tau;
            double speed = 120.0 + FxRand() * 260.0;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx { X = px, Y = py, Vx = Math.Cos(sa) * speed, Vy = Math.Sin(sa) * speed, Age = 0, Life = 0.3 + FxRand() * 0.3,
                Color = FxRand() < 0.5 ? new Color(1f, 0.45f, 0.12f) : new Color(0.85f, 0.15f, 0.10f) });
        }
        if (fxDebris.Count >= MaxDebris) fxDebris.RemoveAt(0);
        fxDebris.Add(new DebrisFx { X = px, Y = py, Vx = Math.Cos(a) * 160.0, Vy = Math.Sin(a) * 160.0, Angle = a, Spin = (FxRand() - 0.5) * 6.0, Age = 0, Life = 0.5 + FxRand() * 0.4, Size = 1.5 + FxRand() * 2.0, Slag = true });
        AddMassWeightedShake(c.Mass, 2.5);
    }

    // Detect transitions (death / shield drop / turret fire) and age all
    // effects. Called once per _Draw from DrawCombat.
    void UpdateCombatFx(CombatWorld w, float dt)
    {
        if (!ReferenceEquals(fxWorld, w)) { fxWorld = w; ResetCombatFx(); }
        // Slice 12: poll newly appended CombatWorld.Events for subsystem
        // callouts. First pass only baselines the cursor (no replay spam).
        if (!fxInitialized) fxLastEventCount = w.Events.Count;
        else
        {
            if (fxLastEventCount > w.Events.Count) fxLastEventCount = 0;
            for (int ei = fxLastEventCount; ei < w.Events.Count; ei++)
            {
                var ev = w.Events[ei];
                if (ev.Kind is not ("subsystem_disabled" or "subsystem_repaired" or "overload")) continue;
                foreach (var s in w.Ships)
                {
                    if (!ev.Detail.StartsWith(s.Name, StringComparison.Ordinal)) continue;
                    if (ev.Kind == "subsystem_disabled")
                    {
                        if (ev.Detail.Contains("Engines")) SpawnCallout(s, "ENGINES OFFLINE", new Color(0.85f, 0.35f, 0.30f));
                        else if (ev.Detail.Contains("Reactor")) SpawnCallout(s, "REACTOR HIT", new Color(0.85f, 0.65f, 0.30f));
                        else if (ev.Detail.Contains("Shield generator")) SpawnCallout(s, "SHIELD GEN OFFLINE", new Color(0.85f, 0.35f, 0.30f));
                        else if (ev.Detail.Contains("offline")) SpawnCallout(s, "TURRET OFFLINE", new Color(0.85f, 0.65f, 0.30f));
                    }
                    else if (ev.Kind == "subsystem_repaired") SpawnCallout(s, "SUBSYSTEM RESTORED", new Color(0.35f, 0.80f, 0.50f));
                    else SpawnCallout(s, "VOID OVERLOAD", new Color(0.65f, 0.75f, 0.85f));
                    break;
                }
            }
            fxLastEventCount = w.Events.Count;
        }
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
        // Slice 4B: damped mass-weighted shake — quadratic falloff so
        // small impacts barely move the camera, capital detonations kick
        // hard then settle; two incommensurate frequencies, no HUD jitter.
        shakeIntensity *= MathF.Exp(-4.2f * dt);
        if (shakeIntensity <= 0.1f) { shakeIntensity = 0f; shakeOffset = Vector2.Zero; }
        else
        {
            double t = Time.GetTicksMsec() / 1000.0;
            float amp = shakeIntensity * shakeIntensity / 18f * 0.55f;
            shakeOffset = new Vector2((float)Math.Sin(t * 41.0), (float)Math.Cos(t * 47.0)) * amp;
        }
        foreach (var s in w.Ships)
        {
            if (!fxShips.TryGetValue(s.Id, out var st))
            {
                st = new ShipFxState { PrevAlive = s.Alive, PrevFront = s.FrontShield, PrevRear = s.RearShield, PrevArmor = s.Armor, PrevHullHp = s.HullHp, PrevCooldowns = new int[s.Turrets.Length], PrevAngle = s.Angle, PrevCrippled = s.IsCrippled, PrevSystemActive = s.IsSystemActive, PrevOrder = s.Order, PrevShieldGenDisabled = s.ShieldGenDisabled };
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
                    SpawnCookOff(s);
                    AddMassWeightedShake(s.Hull.Mass, isCapital ? 9.0 : 5.0);
                }
                if (!st.PrevOverloaded && s.IsOverloaded)
                {
                    SpawnShieldCollapse(s); // Slice 12: void-shield collapse discharge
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
                if (!st.PrevShieldGenDisabled && s.ShieldGenDisabled) SpawnShieldCollapse(s); // Slice 12: shield-gen offline discharge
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
                            AddMassWeightedShake(s.Hull.Mass, 1.6);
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
            st.Seen = true; st.PrevAlive = s.Alive; st.PrevOverloaded = s.IsOverloaded; st.PrevVenting = s.Venting; st.PrevCrippled = s.IsCrippled; st.PrevSystemActive = s.IsSystemActive; st.PrevFront = s.FrontShield; st.PrevRear = s.RearShield; st.PrevArmor = s.Armor; st.PrevHullHp = s.HullHp; st.PrevAngle = s.Angle; st.PrevOrder = s.Order; st.PrevShieldGenDisabled = s.ShieldGenDisabled;
            for (int i = 0; i < s.Turrets.Length && i < st.PrevCooldowns.Length; i++) st.PrevCooldowns[i] = s.Turrets[i].Cooldown;
            st.FrontFlash = Math.Max(0f, st.FrontFlash - dt); st.RearFlash = Math.Max(0f, st.RearFlash - dt);
            // Slice 4B: persistent battle damage. Hull <65% OR armor
            // stripped (<=10% of MaxArmor) trails charcoal smoke behind
            // the hull and flickers breach fires; <35% hull adds heavier
            // smoke/embers and intermittent blue-white electrical arcs.
            bool armorStripped = s.Hull.MaxArmor > 0 && s.Armor <= s.Hull.MaxArmor * 0.10;
            double hullFrac = s.Hull.MaxHull > 0 ? s.HullHp / s.Hull.MaxHull : 1.0;
            bool damaged = s.Alive && !s.Retreated && (hullFrac < 0.65 || armorStripped);
            bool critical = damaged && hullFrac < 0.35;
            if (damaged)
            {
                // Slice 18 (atmosphere): heavy hulls (>=150t: destroyers,
                // cruisers, carriers) get 1.35x smoke lifetime/size so a
                // battered capital visibly trails a grim plume.
                float heavySmokeScale = s.Hull.Mass >= 150.0 ? 1.35f : 1f;
                double severity = Math.Clamp((0.65 - hullFrac) / 0.65 + (armorStripped ? 0.25 : 0.0), 0.1, 1.25);
                st.SmokeTimer += dt;
                float interval = (float)(0.42 - 0.30 * Math.Clamp(severity, 0.0, 1.0)); // 0.42s -> 0.12s
                while (st.SmokeTimer >= interval)
                {
                    st.SmokeTimer -= interval;
                    // Trail behind the hull: emit opposite velocity, drift aft.
                    double a = s.Angle + Math.PI + (FxRand() - 0.5) * 1.2;
                    double off = FxRand() * s.Hull.Radius * 0.6;
                    bool ember = FxRand() < (critical ? 0.45 : 0.25);
                    double speed = ember ? 25.0 + FxRand() * 35.0 : 8.0 + FxRand() * 18.0;
                    SpawnSmoke(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off,
                        Math.Cos(a) * speed - s.Vx * 0.35, Math.Sin(a) * speed - s.Vy * 0.35, ember, heavySmokeScale);
                }
                // Hull-breach fires: flickering ember sparks on the silhouette.
                st.FireTimer += dt;
                float fireInterval = critical ? 0.10f : 0.22f;
                while (st.FireTimer >= fireInterval)
                {
                    st.FireTimer -= fireInterval;
                    double a = FxRand() * Math.Tau;
                    double off = s.Hull.Radius * (0.55 + FxRand() * 0.45);
                    SpawnSmoke(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off,
                        Math.Cos(a) * (20.0 + FxRand() * 30.0) - s.Vx * 0.1,
                        Math.Sin(a) * (20.0 + FxRand() * 30.0) - s.Vy * 0.1, true, heavySmokeScale);
                }
            }
            else { st.SmokeTimer = 0f; st.FireTimer = 0f; }
            if (critical && (float)s.Hull.Radius * combatZoom >= 8f)
            {
                st.DamageSmokeTimer += dt;
                float smokeInterval = 0.12f; // heavier than the <65% trail
                while (st.DamageSmokeTimer >= smokeInterval)
                {
                    st.DamageSmokeTimer -= smokeInterval;
                    double a = FxRand() * Math.Tau;
                    double off = FxRand() * s.Hull.Radius * 0.5;
                    SpawnDamageSmoke(s.X + Math.Cos(a) * off, s.Y + Math.Sin(a) * off,
                        (FxRand() - 0.5) * 14.0 - s.Vx * 0.25, (FxRand() - 0.5) * 14.0 - s.Vy * 0.25,
                        FxRand() < 0.45, s.Hull.Mass >= 150.0 ? 1.35f : 1f);
                }
                st.ArcTimer += dt;
                if (st.ArcTimer >= 0.25f + (float)FxRand() * 0.35f)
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
            if (imp.Kind != "flank_crit" && imp.Kind != "flare_burst" && imp.Kind != "armor_ricochet" && imp.Kind != "pd_intercept" && imp.Kind != "flak_burst" && imp.Kind != "asteroid_hit" && imp.Kind != "asteroid_shatter" && imp.Kind != "ram_impact") continue;
            if (imp.RemainingTicks != imp.MaxTicks) continue;
            if (!fxSeenImpactFx.Add($"{w.Tick}|{imp.Kind}|{imp.X}|{imp.Y}")) continue;
            if (imp.Kind == "asteroid_hit") SpawnAsteroidImpactFx(imp.X, imp.Y, imp.Angle, shatter: false); // Slice 12
            else if (imp.Kind == "asteroid_shatter") SpawnAsteroidImpactFx(imp.X, imp.Y, imp.Angle, shatter: true); // Slice 12
            else if (imp.Kind == "ram_impact") SpawnRamImpactFx(imp.X, imp.Y, imp.Angle); // Slice 14
            else if (imp.Kind is "pd_intercept" or "flak_burst") SpawnFlakCloud(imp.X, imp.Y);
            else if (imp.Kind == "flank_crit") SpawnFlankCritFx(imp.X, imp.Y);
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
                    fxSparks.Add(new SparkFx { X = imp.X, Y = imp.Y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed, Age = 0, Life = 0.25 + FxRand() * 0.2, Color = FxRand() < 0.5 ? new Color(0.82f, 0.84f, 0.86f) : new Color(1f, 0.72f, 0.30f) });
                }
            }
            else SpawnFlareBurst(imp.X, imp.Y);
        }
        // Slice 4B: heavy impacts kick the camera, scaled by target tonnage.
        foreach (var imp in w.Impacts)
        {
            if (imp.RemainingTicks != imp.MaxTicks) continue;
            if (imp.Kind is not ("hull" or "armor" or "missile_blast" or "plasma_splash" or "ram_impact")) continue;
            var tgt = imp.TargetShipId is int tid ? w.Ships.FirstOrDefault(s => s.Id == tid) : null;
            if (tgt != null && tgt.IsPlayerControlled) AddMassWeightedShake(tgt.Hull.Mass, imp.Kind == "missile_blast" ? 2.2 : imp.Kind == "ram_impact" ? 4.5 : 1.2);
            else if (tgt != null) AddMassWeightedShake(tgt.Hull.Mass, 0.5);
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
                    Color = FxRand() < 0.4 ? new Color(0.96f, 0.82f, 0.52f)
                        : FxRand() < 0.5 ? new Color(1f, 0.97f, 0.88f) : new Color(1f, 0.72f, 0.30f)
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
        for (int i = fxShieldCollapses.Count - 1; i >= 0; i--) { var e = fxShieldCollapses[i]; e.Age += dt; if (e.Age >= e.Life) fxShieldCollapses.RemoveAt(i); else fxShieldCollapses[i] = e; }
        for (int i = fxCallouts.Count - 1; i >= 0; i--) { var c = fxCallouts[i]; c.Age += dt; if (c.Age >= c.Life) fxCallouts.RemoveAt(i); else fxCallouts[i] = c; }
        for (int i = fxRockDust.Count - 1; i >= 0; i--) { var p = fxRockDust[i]; p.Age += dt; if (p.Age >= p.Life) { fxRockDust.RemoveAt(i); continue; } p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vx *= 0.98; p.Vy *= 0.98; fxRockDust[i] = p; }
        // Phase 48: drift charred hulks, damping velocity and slowly
        // rotating; emit dark smoke / orange embers while still burning.
        for (int i = fxWrecks.Count - 1; i >= 0; i--)
        {
            var wk = fxWrecks[i]; wk.Age += dt;
            if (wk.Age >= wk.Life) { fxWrecks.RemoveAt(i); continue; }
            wk.X += wk.Vx * dt; wk.Y += wk.Vy * dt;
            wk.Vx *= 0.995; wk.Vy *= 0.995; // Slice 7: slow drift damping
            wk.Angle += wk.Spin * dt;
            if (wk.Age < wk.Life * 0.85)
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
        for (int i = fxFlak.Count - 1; i >= 0; i--) { var f = fxFlak[i]; f.Age += dt; if (f.Age >= f.Life) fxFlak.RemoveAt(i); else fxFlak[i] = f; }
        for (int i = fxCookOff.Count - 1; i >= 0; i--)
        {
            var c = fxCookOff[i]; c.Age += dt;
            c.X += c.Vx * dt; c.Y += c.Vy * dt; c.Vx *= 0.995; c.Vy *= 0.995;
            if (c.Done < c.Total && c.Age >= c.NextAt)
            {
                DetonateCookOff(c);
                c.Done++;
                c.NextAt = c.Age + (c.Life / c.Total) * 0.9;
            }
            if (c.Age >= c.Life) fxCookOff.RemoveAt(i); else fxCookOff[i] = c;
        }
        fxInitialized = true; // Phase 49: first pass done; later new ships may announce warp-in
    }

    void DrawEngineTrail(ShipFxState st, CombatShip s)
    {
        if (st.TrailCount < 2) return;
        // Gritty exhaust wake: desaturated smoky steel-grey / dull amber, never neon.
        Color col = s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive ? new Color(0.72f, 0.58f, 0.38f)
            : s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.PhaseCloak ? new Color(0.55f, 0.52f, 0.62f)
            : new Color(0.52f, 0.55f, 0.58f);
        // Tapered ribbon: two passes over one pre-sized buffer.
        Span<Vector2> pts = stackalloc Vector2[TrailPoints];
        for (int i = 0; i < st.TrailCount; i++) pts[i] = CombatToScreen(st.Trail[(st.TrailHead + i) % TrailPoints].X, st.Trail[(st.TrailHead + i) % TrailPoints].Y);
        DrawPolyline(pts[..st.TrailCount], new Color(col, 0.10f), 5f, true);
        DrawPolyline(pts[..st.TrailCount], new Color(col, 0.28f), 2.2f, true);
    }

    // Phase 85: faction-tinted dynamic exhaust plume behind moving ships.
    // Length scales with speed/maxSpeed; BurnDrive boosts 1.7x with a bloom
    // ring. Large hulls (Radius >= 18, cruiser/carrier/destroyer/freighter)
    // get twin rear nozzles; smaller hulls get one focused main plume.
    // Slice 5: dark aft smoke + orange/blue sparks for damaged/disabled
    // engines, and intermittent sparks/smoke at disabled turret mounts.
    void DrawSubsystemDamageFx(CombatShip s, Vector2 sp, Vector2 fwd, Vector2 right, float r, int tick)
    {
        if (r < 2.5f) return;
        if (s.EngineIntegrity < 0.6)
        {
            float sputter = 0.5f + 0.5f * MathF.Sin(tick * 0.7f + s.Id * 2.399f);
            for (int k = 0; k < 3; k++)
            {
                float back = r * (1.2f + 0.45f * k + 0.2f * sputter);
                float side = ((k * 37 + s.Id * 11) % 5 - 2) * r * 0.18f;
                DrawCircle(sp - fwd * back + right * side, r * (0.28f + 0.08f * k), new Color(0.12f, 0.11f, 0.11f, 0.35f - 0.07f * k));
            }
            if ((tick + s.Id * 7) % 3 == 0)
            {
                Vector2 stern = sp - fwd * r * 0.9f;
                DrawLine(stern, stern - fwd * r * 0.5f + right * r * 0.3f, new Color(1f, 0.55f, 0.15f, 0.9f), 1.4f, true);
                DrawLine(stern, stern - fwd * r * 0.4f - right * r * 0.25f, new Color(0.45f, 0.7f, 1f, 0.9f), 1.2f, true);
            }
        }
        double cosA = Math.Cos(s.Angle), sinA = Math.Sin(s.Angle);
        for (int i = 0; i < s.Turrets.Length; i++)
        {
            if (!s.Turrets[i].Disabled) continue;
            var hp = s.Turrets[i].Def;
            Vector2 mount = sp + new Vector2((float)(hp.LocalX * cosA - hp.LocalY * sinA), (float)(hp.LocalX * sinA + hp.LocalY * cosA)) * combatZoom;
            if ((tick + i * 13 + s.Id * 7) % 9 < 4)
            {
                DrawCircle(mount, 2.2f, new Color(0.15f, 0.14f, 0.14f, 0.5f));
                DrawLine(mount, mount + new Vector2((float)Math.Cos(tick * 1.3f + i), (float)Math.Sin(tick * 1.3f + i)) * 5f, new Color(1f, 0.6f, 0.2f, 0.9f), 1.2f, true);
            }
        }
    }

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
        float plumeLen = r * (1.0f + 1.8f * frac) * flicker * (burnDrive ? 1.7f : 1f) * (lightCraft ? 1.18f : 1f) * (0.35f + 0.65f * (float)s.EngineIntegrity);
        float plumeHalf = r * (0.22f + 0.12f * frac) * flicker * (capital ? 1.45f : lightCraft ? 0.7f : 1f);
        // Gritty naval exhaust: hot pale-white/amber core at the nozzle fading
        // into muted smoky steel-grey / desaturated amber-blue plume. No neon.
        Color core = new Color(1f, 0.92f, 0.72f); // pale-white / amber nozzle core
        Color glow = new Color(0.55f, 0.58f, 0.62f); // smoky steel-grey plume body
        Color mid = new Color(0.62f, 0.58f, 0.48f); // desaturated amber-grey transition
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
            // Turbulent plume: ragged outer smoke, desaturated mid, short hot core.
            float turb = 0.92f + 0.08f * MathF.Sin(tick * 2.3f + nozzle * 1.7f + s.Id);
            Layer(1f, 1f * turb, new Color(glow, burnDrive ? 0.38f : 0.30f));
            Layer(0.62f, 0.72f * turb, new Color(mid, burnDrive ? 0.45f : 0.38f));
            Layer(0.32f, 0.45f, new Color(core, 0.85f));
            Layer(0.16f, 0.26f, new Color(1f, 1f, 1f, 0.9f));
            if (twin) DrawCircle(nozzlePos, 2.5f, new Color(core, 0.95f)); // crisp nozzle cap
        }
        if (burnDrive)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(tick * 0.12f + s.Id * 1.7f);
            DrawArc(sp - fwd * (r * 0.8f), r * 0.6f, 0, MathF.Tau, 24, new Color(core, 0.25f + 0.2f * pulse), 1.4f, true); // faint nozzle ring
            foreach (float f in new[] { 0.55f, 0.82f }) // Mach shock ellipses
            {
                var center = sp - fwd * (plumeLen * f);
                float halfW = plumeHalf * (1f - f * 0.65f);
                var ellipse = new Vector2[13];
                for (int k = 0; k < 12; k++) { double a = k * Math.Tau / 12.0; ellipse[k] = center + fwd * (float)(Math.Cos(a) * r * 0.14f) + right * (float)(Math.Sin(a) * halfW); }
                ellipse[12] = ellipse[0];
                DrawPolyline(ellipse, new Color(0.85f, 0.80f, 0.72f, 0.22f + 0.18f * pulse), 1.2f, true);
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

    // Slice 12: void-shield collapse discharge. 5-7 jagged branching
    // pale-blue/white arcs crackling across the hull radius, over a
    // subtle dark-static ripple. Muted, no bright neon bubble.
    void DrawShieldCollapses()
    {
        foreach (var e in fxShieldCollapses)
        {
            float t = Math.Clamp((float)(e.Age / e.Life), 0f, 1f);
            float inv = 1f - t;
            var ep = CombatToScreen(e.X, e.Y);
            float r = (float)e.Radius * combatZoom;
            if (r < 2f) continue;
            // Dark-static ripple: expanding dull-grey ring + faint disc.
            float rippleR = r * (0.6f + t * 1.6f);
            DrawCircle(ep, rippleR, new Color(0.10f, 0.11f, 0.12f, inv * 0.10f));
            DrawArc(ep, rippleR, 0, MathF.Tau, 28, new Color(0.35f, 0.38f, 0.42f, inv * 0.35f), 1.4f, true);
            ulong state = unchecked((ulong)(e.Seed * 2654435761.0) ^ (ulong)Time.GetTicksMsec() * 40503UL);
            float NextF() { state = state * 6364136223846793005UL + 1442695040888963407UL; return ((state >> 33) % 1000) / 1000f; }
            int arcs = 5 + (int)(e.Seed % 3.0); // 5-7 arcs
            for (int k = 0; k < arcs; k++)
            {
                double a0 = NextF() * Math.Tau;
                var pts = new Vector2[4];
                for (int seg = 0; seg < pts.Length; seg++)
                {
                    double a = a0 + (NextF() - 0.5) * 0.9;
                    float rr = r * (0.35f + 0.65f * (float)(seg / 3.0)) * (0.85f + 0.3f * NextF());
                    pts[seg] = ep + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rr;
                }
                Color col = k % 2 == 0 ? new Color(0.65f, 0.80f, 1f, inv * 0.9f) : new Color(0.92f, 0.97f, 1f, inv * 0.95f);
                DrawPolyline(pts, col, 1.3f, true);
                // Branch off the second segment.
                var branch = new Vector2[3];
                for (int seg = 0; seg < branch.Length; seg++)
                {
                    double a = a0 + (NextF() - 0.5) * 1.4;
                    float rr = r * (0.2f + 0.35f * seg) * (0.8f + 0.4f * NextF());
                    branch[seg] = ep + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * rr;
                }
                DrawPolyline(branch, new Color(col, inv * 0.6f), 1.0f, true);
            }
        }
    }

    // Slice 12/15: crisp compact world-space subsystem callouts. Start
    // well above the hull (and its below-hull status badge) at
    // -radius - 34px, drift up gently, fade over 1.6s, dark backing
    // plate for legibility. De-conflicted at draw time against every
    // already-placed callout: any pair within 90px horizontally and
    // 18px vertically is pushed 18px further up, so no two labels
    // (including callouts for different ships) ever overlap.
    void DrawCallouts()
    {
        if (combatZoom < 0.28f) return;
        var font = ThemeDB.FallbackFont;
        var placed = new List<Vector2>(fxCallouts.Count); // text-baseline centres already drawn
        foreach (var c in fxCallouts)
        {
            float t = (float)(c.Age / c.Life);
            float alpha = t < 0.12f ? t / 0.12f : 1f - Math.Max(0f, t - 0.55f) / 0.45f;
            if (alpha <= 0f) continue;
            float radiusPx = 14f;
            if (combatWorld != null)
            {
                var ship = combatWorld.Ships.FirstOrDefault(s => s.Id == c.ShipId);
                if (ship != null) radiusPx = (float)ship.Hull.Radius * combatZoom;
            }
            float offsetY = -radiusPx - 34f - (float)c.OffsetY - (float)c.Age * 14f;
            var p = CombatToScreen(c.X, c.Y) + new Vector2(0, offsetY);
            float w = font.GetStringSize(c.Text, HorizontalAlignment.Left, -1, 11).X;
            for (int guard = 0; guard < MaxCallouts; guard++)
            {
                bool conflict = false;
                foreach (var q in placed)
                    if (Math.Abs(q.X - p.X) < 90f && Math.Abs(q.Y - p.Y) < 18f) { conflict = true; break; }
                if (!conflict) break;
                p.Y -= 18f;
            }
            placed.Add(p);
            var rect = new Rect2(p - new Vector2(w / 2f - 5f, 13f), new Vector2(w + 10f, 16f));
            DrawRect(rect, new Color(0.05f, 0.06f, 0.08f, 0.78f * alpha));
            DrawRect(rect, new Color(c.Color, 0.55f * alpha), filled: false, width: 1f);
            DrawString(font, p - new Vector2(w / 2f, 0), c.Text, fontSize: 11, modulate: new Color(c.Color, alpha));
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

    /// <summary>Additive-blended light/emission pass drawn on CombatGlowLayer over smoke & hulls.</summary>
    void DrawCombatAdditiveGlow(CanvasItem ci)
    {
        var w = combatWorld;
        if (w == null) return;
        double nowSec = Time.GetTicksMsec() / 1000.0;
        float z = Math.Clamp(combatZoom, 0.45f, 3.5f);

        void AddBloom(Vector2 c, float r, Color col, float a)
        {
            if (r <= 0.5f || a <= 0.005f) return;
            ci.DrawCircle(c, r, new Color(col, a * 0.14f));
            ci.DrawCircle(c, r * 0.55f, new Color(col, a * 0.28f));
            ci.DrawCircle(c, r * 0.25f, new Color(col, a * 0.55f));
        }
        void AddStreak(Vector2 head, Vector2 tail, Vector2 perp, float hw, Color col)
        {
            var sh = head.Lerp(tail, 0.15f);
            ci.DrawColoredPolygon([head, sh + perp * hw, tail, sh - perp * hw], col);
        }

        // 1. Additive weapon projectile glow & incandescent cores
        foreach (var pr in w.Projectiles)
        {
            var p = CombatToScreen(pr.X, pr.Y);
            if (p.X < ActiveLeftWidth || p.X > Size.X - ActiveRightWidth) continue;
            double spd = Math.Sqrt(pr.Vx * pr.Vx + pr.Vy * pr.Vy);
            if (spd < 1e-6) continue;
            var dir = new Vector2((float)(pr.Vx / spd), (float)(pr.Vy / spd));
            var perp = new Vector2(-dir.Y, dir.X);
            float flick = (float)(0.88 + 0.12 * Math.Sin(nowSec * 46.0 + pr.Id * 1.7));

            switch (pr.Archetype)
            {
                case WeaponArchetype.Railgun:
                {
                    float hs = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.2);
                    AddBloom(p, 7f * hs, new Color(0.95f, 0.72f, 0.38f), 0.45f * flick);
                    AddStreak(p + dir * 2.5f * hs, p - dir * (36f * hs * z), perp, 2.2f * hs, new Color(0.62f, 0.58f, 0.50f, 0.22f));
                    AddStreak(p + dir * 2.5f * hs, p - dir * (16f * hs * z), perp, 1.0f * hs, new Color(1f, 0.97f, 0.88f, 0.75f));
                    break;
                }
                case WeaponArchetype.Autocannon:
                case WeaponArchetype.FlakCannon:
                {
                    float len = 18f * z;
                    AddBloom(p, 7.5f, new Color(1f, 0.62f, 0.20f), 0.58f * flick);
                    AddStreak(p + dir * 1.5f, p - dir * len, perp, 1.4f, new Color(1f, 0.74f, 0.30f, 0.45f * flick));
                    break;
                }
                case WeaponArchetype.PulseLaser:
                {
                    float len = 24f * z;
                    Color col = new(0.96f, 0.82f, 0.52f); // searing pale-gold
                    AddBloom(p, 7f, col, 0.45f * flick);
                    AddStreak(p + dir * 2f, p - dir * len, perp, 2.2f, new Color(col, 0.38f * flick));
                    break;
                }
                case WeaponArchetype.PlasmaCannon:
                {
                    Color col = new(0.72f, 0.52f, 0.38f); // desaturated ochre plasma
                    AddBloom(p, 10f * flick, col, 0.55f);
                    AddBloom(p, 5f * flick, new Color(1f, 0.85f, 0.60f), 0.5f);
                    break;
                }
                case WeaponArchetype.MissileSalvo:
                {
                    bool heavy = pr.SplashRadius >= 40.0 || pr.Damage >= 55;
                    float hs = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.0);
                    float scale = heavy ? Math.Max(1.35f, hs) : hs;
                    var eng = p - dir * (4.5f * scale);
                    AddBloom(eng, (heavy ? 8f : 5f) * scale, new Color(0.85f, 0.62f, 0.38f), 0.45f * flick);
                    break;
                }
                case WeaponArchetype.IonDisruptor:
                {
                    AddBloom(p, 9f * flick, new Color(0.55f, 0.60f, 0.66f), 0.45f);
                    break;
                }
            }
        }

        // 2. Additive beam bloom & impact flares
        foreach (var b in w.Beams)
        {
            float fade = b.MaxTicks > 0 ? Math.Clamp((float)b.RemainingTicks / b.MaxTicks, 0f, 1f) : 1f;
            float flick = (float)(0.90 + 0.10 * Math.Sin(nowSec * 58.0 + b.SourceShipId * 2.3 + b.TurretIndex));
            bool heavyLance = b.MaxTicks >= 12;
            Color col = heavyLance ? new Color(0.98f, 0.78f, 0.42f) : new Color(0.96f, 0.82f, 0.52f);
            var a = CombatToScreen(b.StartX, b.StartY);
            var e = CombatToScreen(b.EndX, b.EndY);
            float bw = Math.Max(1f, (float)b.Width * combatZoom);
            // Mirror of DrawBeams: tight heat-haze (<=2.8x, low alpha) + incandescent core.
            ci.DrawLine(a, e, new Color(col, 0.10f * fade * flick), bw * (heavyLance ? 2.8f : 2.4f), true);
            ci.DrawLine(a, e, new Color(1f, 0.97f, 0.88f, 0.85f * fade * flick), bw * (heavyLance ? 1.5f : 1.15f), true);
            if (b.HitTarget)
                AddBloom(e, Math.Max(4f, bw * 1.6f), new Color(1f, 0.72f, 0.30f), 0.5f * fade * flick);
        }

        // 3. Additive muzzle flash blooms
        foreach (var m in fxMuzzles)
        {
            float t = Math.Clamp((float)(m.Age / m.Life), 0f, 1f);
            float inv = 1f - t;
            var mp = CombatToScreen(m.X, m.Y);
            float hs = m.HeavyScale > 0f ? m.HeavyScale : 1f;
            // Directional cone only (no circular bloom): short forward streak + smoke puff.
            Color col = m.Archetype switch
            {
                WeaponArchetype.Railgun or WeaponArchetype.BeamLance or WeaponArchetype.PulseLaser => new Color(0.96f, 0.82f, 0.52f),
                WeaponArchetype.PlasmaCannon => new Color(0.85f, 0.62f, 0.38f),
                _ => new Color(1f, 0.68f, 0.32f)
            };
            var mdir = new Vector2((float)Math.Cos(m.Angle), (float)Math.Sin(m.Angle));
            var mperp = new Vector2(-mdir.Y, mdir.X);
            ci.DrawColoredPolygon([mp + mdir * (14f * hs * inv), mp + mperp * (2.2f * hs * inv), mp, mp - mperp * (2.2f * hs * inv)], new Color(col, inv * 0.7f));
            ci.DrawCircle(mp, (3f + t * 7f) * hs, new Color(0.42f, 0.42f, 0.44f, inv * 0.22f));
        }

        // 4. Additive impact flashes (shield, flak, missile, plasma, hull)
        foreach (var imp in w.Impacts)
        {
            float fade = imp.MaxTicks > 0 ? Math.Clamp((float)imp.RemainingTicks / imp.MaxTicks, 0f, 1f) : 1f;
            var p = CombatToScreen(imp.X, imp.Y);
            float rr = Math.Max(6f, (float)imp.Radius * combatZoom);
            switch (imp.Kind)
            {
                case "shield":
                    AddBloom(p, 8f * Math.Clamp(combatZoom, 0.6f, 2f), new Color(0.62f, 0.66f, 0.68f), 0.35f * fade);
                    break;
                case "missile_blast":
                    AddBloom(p, rr * 1.1f, new Color(1f, 0.58f, 0.16f), 0.88f * fade);
                    break;
                case "plasma_splash":
                    AddBloom(p, rr * 1.1f, new Color(0.72f, 0.52f, 0.38f), 0.6f * fade);
                    break;
                case "flak_burst":
                    AddBloom(p, rr * 0.85f, new Color(1f, 0.72f, 0.28f), 0.78f * fade);
                    break;
                case "emp_discharge":
                case "ion_hit":
                    AddBloom(p, rr * 0.95f, new Color(0.55f, 0.60f, 0.66f), 0.5f * fade);
                    break;
                case "armor":
                case "hull":
                    AddBloom(p, 11f * Math.Clamp(combatZoom, 0.6f, 2f), new Color(1f, 0.58f, 0.18f), 0.72f * fade);
                    break;
            }
        }

        // 5. Subtle additive ambient glow around shader fireballs (doesn't wash out fBM detail)
        foreach (var e in fxExplosions)
        {
            float t = Math.Clamp((float)(e.Age / e.Life), 0f, 1f);
            float inv = 1f - t;
            float easeOut = 1f - inv * inv;
            var ep = CombatToScreen(e.X, e.Y);
            float baseR = (float)e.Radius * combatZoom;
            if (baseR < 0.5f) continue;

            Color fireCol = t < 0.30f
                ? new Color(1f, 0.85f, 0.52f).Lerp(new Color(1f, 0.52f, 0.14f), t / 0.30f)
                : new Color(1f, 0.52f, 0.14f).Lerp(new Color(0.75f, 0.18f, 0.04f), (t - 0.30f) / 0.70f);
            float fireA = MathF.Pow(inv, 1.8f) * 0.48f;
            AddBloom(ep, baseR * (1.8f + 1.6f * easeOut), fireCol, fireA);
        }

        // 6. Additive incandescent spark cores
        foreach (var p in fxSparks)
        {
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            float inv = 1f - t;
            var sp = CombatToScreen(p.X, p.Y);
            var vel = new Vector2((float)p.Vx, (float)p.Vy);
            float spd = vel.Length();
            if (spd > 6f)
            {
                var dir = vel / spd;
                var perp = new Vector2(-dir.Y, dir.X);
                float streakLen = Math.Clamp(spd * 0.04f * combatZoom * (0.45f + 0.55f * inv), 2.5f, 15.0f);
                AddStreak(sp + dir * 1f, sp - dir * streakLen, perp, 0.9f * inv + 0.35f, new Color(p.Color, inv * 0.72f));
            }
        }
        // 7. Additive shield-hit refraction flares & hot thruster nozzle blooms
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated) continue;
            var sp = CombatToScreen(s.X, s.Y);
            if (sp.X < ActiveLeftWidth - 30 || sp.X > Size.X - ActiveRightWidth + 30) continue;
            float r = (float)s.Hull.Radius * combatZoom;
            if (r < 5f) continue;

            if (fxShips.TryGetValue(s.Id, out var fxSt))
            {
                if (fxSt.FrontFlash > 0f)
                {
                    float fa = Math.Clamp(fxSt.FrontFlash / 0.2f, 0f, 1f);
                    ci.DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 20, new Color(0.62f, 0.66f, 0.68f, fa * 0.30f), 3.0f, true);
                    ci.DrawArc(sp, r + 4f, (float)s.Angle - 1.25f, (float)s.Angle + 1.25f, 18, new Color(0.92f, 0.90f, 0.82f, fa * 0.7f), 1.4f, true);
                }
                if (fxSt.RearFlash > 0f)
                {
                    float ra = Math.Clamp(fxSt.RearFlash / 0.2f, 0f, 1f);
                    ci.DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 20, new Color(0.55f, 0.58f, 0.62f, ra * 0.30f), 3.0f, true);
                    ci.DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.25f, (float)s.Angle + MathF.PI + 1.25f, 18, new Color(0.88f, 0.86f, 0.80f, ra * 0.7f), 1.4f, true);
                }
            }

            if (s.Thrusting)
            {
                var fwd = new Vector2((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
                var nozzle = sp - fwd * (r * 0.95f);
                Color engCol = new Color(0.85f, 0.72f, 0.52f); // dim desaturated amber nozzle glow
                float flick = (float)(0.85 + 0.15 * Math.Sin(nowSec * 38.0 + s.Id * 2.1));
                AddBloom(nozzle, Math.Max(4f, r * 0.45f), engCol, 0.30f * flick);
            }
        }

        // 8. Additive hull-fire embers on damaged/crippled ships
        foreach (var p in fxSmoke)
        {
            if (!p.Ember) continue;
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            var pp = CombatToScreen(p.X, p.Y);
            AddBloom(pp, (float)p.Radius * 3.2f, new Color(1f, 0.52f, 0.14f), (1f - t) * 0.78f);
        }
    }

    /// <summary>Draws a tapered streak (widest near head, tapering to a fine point at tail) for realistic tracers and energy bolts.</summary>
    void DrawTaperedStreak(Vector2 head, Vector2 tail, Vector2 perp, float headHalfWidth, Color col)
    {
        var shoulder = head.Lerp(tail, 0.14f);
        DrawColoredPolygon([head, shoulder + perp * headHalfWidth, tail, shoulder - perp * headHalfWidth], col);
    }

    /// <summary>Draws a soft multi-ring radial bloom without hard cartoon edges.</summary>
    void DrawSoftBloom(Vector2 center, float radius, Color col, float alpha)
    {
        if (radius <= 0.5f || alpha <= 0.005f) return;
        DrawCircle(center, radius, new Color(col, alpha * 0.14f));
        DrawCircle(center, radius * 0.58f, new Color(col, alpha * 0.30f));
        DrawCircle(center, radius * 0.28f, new Color(col, alpha * 0.65f));
    }

    void DrawProjectile(Projectile pr)
    {
        var p = CombatToScreen(pr.X, pr.Y);
        if (p.X < ActiveLeftWidth || p.X > Size.X - ActiveRightWidth) return;
        double spd = Math.Sqrt(pr.Vx * pr.Vx + pr.Vy * pr.Vy);
        if (spd < 1e-6) return;
        var dir = new Vector2((float)(pr.Vx / spd), (float)(pr.Vy / spd));
        var perp = new Vector2(-dir.Y, dir.X);
        double nowSec = Time.GetTicksMsec() / 1000.0;
        float flick = (float)(0.88 + 0.12 * Math.Sin(nowSec * 46.0 + pr.Id * 1.7));
        float z = Math.Clamp(combatZoom, 0.45f, 3.5f);

        switch (pr.Archetype)
        {
            case WeaponArchetype.Railgun:
            {
                float hs = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.2);
                float wakeLen = 42f * hs * z;
                float coreLen = 24f * hs * z;
                var wakeTail = p - dir * wakeLen;
                var coreTail = p - dir * coreLen;
                // Short smoky ion wake + hot tungsten/amber sabot core
                DrawTaperedStreak(p + dir * 2f * hs, wakeTail, perp, 4.2f * hs, new Color(0.55f, 0.52f, 0.48f, 0.14f));
                DrawTaperedStreak(p + dir * 2f * hs, p - dir * (coreLen * 1.35f), perp, 2.4f * hs, new Color(0.85f, 0.62f, 0.32f, 0.40f));
                DrawTaperedStreak(p + dir * 2.5f * hs, coreTail, perp, 1.35f * hs, new Color(1f, 0.88f, 0.62f, 0.92f));
                DrawTaperedStreak(p + dir * 2.5f * hs, p - dir * (coreLen * 0.55f), perp, 0.7f * hs, new Color(1f, 1f, 1f, 0.98f));
                // Swept-back translucent Mach shock cones
                int cones = hs >= 1.35f ? 2 : 1;
                for (int ci = 0; ci < cones; ci++)
                {
                    float offset = (8f + ci * 9f) * hs * z;
                    float spread = (4.5f + ci * 1.8f) * hs;
                    float alpha = (0.42f - ci * 0.14f) * flick;
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        var apex = p - dir * offset;
                        var wing = apex - dir * (7.5f * hs * z) + perp * (sgn * spread);
                        DrawLine(apex, wing, new Color(0.85f, 0.82f, 0.76f, alpha * 0.7f), 1.1f * hs, true);
                    }
                }
                DrawSoftBloom(p, 5f * hs, new Color(0.95f, 0.78f, 0.45f), 0.5f * flick);
                break;
            }
            case WeaponArchetype.Autocannon:
            {
                // Realistic tracer belt: every 3rd round is a bright incandescent tracer;
                // intermediate rounds are tighter, slightly dimmer tungsten slugs.
                bool tracer = (pr.Id % 3) == 0;
                float len = (tracer ? 24f : 15f) * z;
                var wakeTail = p - dir * (len * 1.60f);
                var tracerTail = p - dir * len;
                var coreTail = p - dir * (len * 0.45f);
                DrawTaperedStreak(p, wakeTail, perp, tracer ? 2.2f : 1.5f, new Color(0.65f, 0.38f, 0.18f, tracer ? 0.12f : 0.08f));
                DrawTaperedStreak(p + dir * 1.5f, tracerTail, perp, tracer ? 1.95f : 1.25f, new Color(1f, 0.52f, 0.14f, (tracer ? 0.38f : 0.24f) * flick));
                DrawTaperedStreak(p + dir * 1.5f, p - dir * (len * 0.72f), perp, tracer ? 1.20f : 0.85f, new Color(1f, 0.80f, 0.36f, tracer ? 0.90f : 0.72f));
                DrawTaperedStreak(p + dir * 2.0f, coreTail, perp, tracer ? 0.68f : 0.48f, new Color(1f, 0.98f, 0.88f, tracer ? 0.96f : 0.85f));
                DrawSoftBloom(p, tracer ? 4.8f : 2.8f, new Color(1f, 0.72f, 0.30f), (tracer ? 0.60f : 0.35f) * flick);
                break;
            }
            case WeaponArchetype.PulseLaser:
            {
                // Crisp searing pale-gold bolt (no neon blue)
                float len = 24f * z;
                var wakeTail = p - dir * (len * 1.6f);
                var boltTail = p - dir * len;
                Color col = new(0.96f, 0.82f, 0.52f);
                DrawTaperedStreak(p + dir * 2f, wakeTail, perp, 3.6f, new Color(col, 0.10f));
                DrawTaperedStreak(p + dir * 2f, boltTail, perp, 2.4f, new Color(col, 0.36f * flick));
                DrawTaperedStreak(p + dir * 2f, p - dir * (len * 0.75f), perp, 1.25f, new Color(1f, 0.92f, 0.72f, 0.88f));
                DrawTaperedStreak(p + dir * 2f, p - dir * (len * 0.45f), perp, 0.65f, new Color(1f, 1f, 1f, 0.98f));
                DrawSoftBloom(p, 4.5f, col, 0.45f * flick);
                break;
            }
            case WeaponArchetype.PlasmaCannon:
            {
                // Superheated plasma bolt: desaturated ochre/amber thermal gradient
                float len = 20f * z;
                Color outer = new(0.62f, 0.48f, 0.36f);
                Color mid = new(0.95f, 0.72f, 0.42f);
                DrawTaperedStreak(p + dir * 2f, p - dir * (len * 1.7f), perp, 4.8f, new Color(outer, 0.14f));
                DrawTaperedStreak(p + dir * 2f, p - dir * len, perp, 3.0f, new Color(outer, 0.42f * flick));
                DrawTaperedStreak(p + dir * 2f, p - dir * (len * 0.6f), perp, 1.8f, new Color(mid, 0.85f * flick));
                DrawSoftBloom(p, 6.0f * flick, outer, 0.55f);
                DrawCircle(p, 2.1f * flick, new Color(1f, 0.96f, 1f, 0.96f));
                break;
            }
            case WeaponArchetype.MissileSalvo:
            {
                bool heavy = pr.SplashRadius >= 40.0 || pr.Damage >= 55;
                float hs = (float)Math.Clamp(0.85 + pr.Damage / 55.0, 0.9, 2.0);
                float scale = heavy ? Math.Max(1.35f, hs) : hs;
                // Ragged smoky grey-ochre exhaust: dim hot motor tip only, no clean flame ribbon.
                var enginePos = p - dir * (4.5f * scale);
                float flameLen = (heavy ? 13f : 9f) * scale * z * flick;
                DrawTaperedStreak(enginePos, enginePos - dir * (flameLen * 1.6f), perp, 3.6f * scale, new Color(0.48f, 0.46f, 0.42f, 0.28f * flick));
                DrawTaperedStreak(enginePos, enginePos - dir * flameLen, perp, 2.2f * scale, new Color(0.72f, 0.58f, 0.38f, 0.45f * flick));
                DrawTaperedStreak(enginePos, enginePos - dir * (flameLen * 0.42f), perp, 1.0f * scale, new Color(1f, 0.92f, 0.72f, 0.9f));
                DrawSoftBloom(enginePos, 4f * scale, new Color(0.85f, 0.68f, 0.42f), 0.4f * flick);

                // Tapered metallic fuselage + swept tail fins
                var nose = p + dir * (6.2f * scale);
                var shoulder = p + dir * (2.2f * scale);
                var tail = p - dir * (4.5f * scale);
                float bodyW = 1.65f * scale;
                float finW = 3.2f * scale;
                // Fins
                DrawColoredPolygon([tail + dir * (2.0f * scale), tail - dir * (0.6f * scale) + perp * finW, tail - dir * (0.6f * scale) - perp * finW], new Color(0.32f, 0.36f, 0.42f));
                // Main metallic body
                DrawColoredPolygon([nose, shoulder + perp * bodyW, tail + perp * (bodyW * 0.85f), tail - perp * (bodyW * 0.85f), shoulder - perp * bodyW], new Color(0.76f, 0.80f, 0.84f));
                // Warhead tip band
                DrawLine(shoulder + perp * bodyW, shoulder - perp * bodyW, heavy ? new Color(0.95f, 0.38f, 0.18f) : new Color(0.95f, 0.68f, 0.22f), 1.3f * scale, true);
                break;
            }
            case WeaponArchetype.FlakCannon:
            {
                // Heavy proximity-fused tungsten/HE shell with smoky amber tracer
                float len = 18f * z;
                DrawTaperedStreak(p, p - dir * (len * 1.4f), perp, 2.8f, new Color(0.32f, 0.26f, 0.22f, 0.22f));
                DrawTaperedStreak(p + dir * 1.5f, p - dir * len, perp, 2.0f, new Color(1f, 0.56f, 0.16f, 0.48f * flick));
                DrawTaperedStreak(p + dir * 1.5f, p - dir * (len * 0.55f), perp, 1.1f, new Color(1f, 0.88f, 0.55f, 0.92f));
                DrawSoftBloom(p, 4.5f, new Color(1f, 0.68f, 0.25f), 0.55f * flick);
                break;
            }
            case WeaponArchetype.IonDisruptor:
            {
                var ionCol = new Color(0.55f, 0.60f, 0.66f); // desaturated steel-grey ion
                DrawTaperedStreak(p, p - dir * (16f * z), perp, 3.2f, new Color(ionCol, 0.18f * flick));
                DrawSoftBloom(p, 7f * flick, ionCol, 0.45f);
                DrawCircle(p, 2.4f, new Color(0.88f, 0.94f, 1f, 0.95f));
                DrawCircle(p, 1.2f, new Color(1f, 1f, 1f, 0.98f));
                double orbit = nowSec * 11.0 + pr.Id * 2.3;
                for (int k = 0; k < 2; k++)
                {
                    double a0 = orbit + k * Math.PI;
                    var start = p + new Vector2((float)Math.Cos(a0), (float)Math.Sin(a0)) * 4.5f;
                    var mid = p + new Vector2((float)Math.Cos(a0 + 0.55), (float)Math.Sin(a0 + 0.55)) * 7.8f + perp * (k == 0 ? 1.8f : -1.8f);
                    var end = p + new Vector2((float)Math.Cos(a0 + 1.1), (float)Math.Sin(a0 + 1.1)) * 4.5f;
                    DrawLine(start, mid, new Color(ionCol, 0.75f * flick), 1.0f, true);
                    DrawLine(mid, end, new Color(0.92f, 0.96f, 1f, 0.85f * flick), 0.9f, true);
                }
                break;
            }
            default:
            {
                float len = 16f * z;
                DrawTaperedStreak(p + dir * 1f, p - dir * len, perp, 1.4f, new Color(1f, 0.88f, 0.62f, 0.82f));
                DrawSoftBloom(p, 3.5f, new Color(1f, 0.9f, 0.7f), 0.5f);
                break;
            }
        }
    }

    void DrawBeams(CombatWorld w)
    {
        double nowSec = Time.GetTicksMsec() / 1000.0;
        foreach (var b in w.Beams)
        {
            float fade = b.MaxTicks > 0 ? Math.Clamp((float)b.RemainingTicks / b.MaxTicks, 0f, 1f) : 1f;
            float flick = (float)(0.94 + 0.06 * Math.Sin(nowSec * 58.0 + b.SourceShipId * 2.3 + b.TurretIndex));
            bool heavyLance = b.MaxTicks >= 12; // e.g. Tachyon Heavy Lance
            // Gritty naval lance palette: searing pale-gold / molten-amber /
            // steel-white. No neon anime blue/violet, no 8x bloom, no pulses.
            Color heat = heavyLance ? new Color(0.85f, 0.55f, 0.22f) : new Color(0.88f, 0.68f, 0.32f);
            Color mid = heavyLance ? new Color(0.98f, 0.78f, 0.42f) : new Color(0.96f, 0.82f, 0.52f);
            var a = CombatToScreen(b.StartX, b.StartY);
            var e = CombatToScreen(b.EndX, b.EndY);
            var diff = e - a;
            float len = diff.Length();
            if (len < 1f) continue;
            var dir = diff / len;
            var perp = new Vector2(-dir.Y, dir.X);
            float bw = Math.Max(1f, (float)b.Width * combatZoom);
            // Tight incandescent core (1.0-1.5x) + subtle heat-haze falloff
            // (<=2.8x, low alpha). Heavy lances slightly wider, still lethal-tight.
            DrawLine(a, e, new Color(heat, 0.10f * fade * flick), bw * (heavyLance ? 2.8f : 2.4f), true);
            DrawLine(a, e, new Color(mid, 0.28f * fade * flick), bw * (heavyLance ? 1.9f : 1.6f), true);
            DrawLine(a, e, new Color(1f, 0.97f, 0.88f, 0.95f * fade * flick), bw * (heavyLance ? 1.5f : 1.15f), true);
            // Tight emitter glint only (no lens-flare cross, no big bloom).
            DrawCircle(a, Math.Max(1.2f, bw * 0.7f), new Color(1f, 0.97f, 0.88f, 0.85f * fade));
            if (b.HitTarget)
            {
                // Sharp spark/slag spray at the impact point: directional,
                // biased back along the beam with molten amber/steel-white sparks.
                DrawCircle(e, Math.Max(1.5f, bw * 0.8f), new Color(1f, 0.97f, 0.88f, 0.96f * fade));
                uint h = unchecked((uint)(b.SourceShipId * 73856093 ^ b.TurretIndex * 19349663 ^ (int)(nowSec * 18.0) * 83492791));
                int sprays = heavyLance ? 7 : 5;
                for (int si = 0; si < sprays; si++)
                {
                    h = h * 1664525u + 1013904223u;
                    float spread = (((h >> 8) & 0xFF) / 255f - 0.5f) * 1.5f;
                    h = h * 1664525u + 1013904223u;
                    float slen = (5f + (((h >> 8) & 0xFF) / 255f) * (heavyLance ? 16f : 11f));
                    var sDir = (-dir * 1.6f + perp * spread).Normalized();
                    var sPerp = new Vector2(-sDir.Y, sDir.X);
                    Color sparkCol = si % 3 == 0 ? new Color(1f, 0.97f, 0.88f) : si % 3 == 1 ? new Color(1f, 0.72f, 0.30f) : new Color(0.82f, 0.84f, 0.86f);
                    DrawTaperedStreak(e + sDir * slen, e, sPerp, 0.9f, new Color(sparkCol, 0.85f * fade));
                }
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
                    float prog = 1f - fade;
                    float span = 0.35f + prog * 0.35f; // narrow brittle arc, flares only at impact angle
                    // Muted brittle shield flare: low-alpha desaturated steel arc + crisp hot point.
                    DrawArc(p, r, a0 - span, a0 + span, 16, new Color(0.62f, 0.66f, 0.68f, 0.35f * fade), 2.2f, true);
                    DrawArc(p, r + 1.5f, a0 - span * 0.55f, a0 + span * 0.55f, 12, new Color(0.92f, 0.90f, 0.82f, 0.65f * fade), 1.2f, true);
                    DrawCircle(p, 2.0f * fade + 0.6f, new Color(1f, 0.97f, 0.88f, 0.9f * fade));
                    break;
                }
                case "armor_ricochet":
                {
                    // Angled metallic ricochet: primary deflection streak + secondary
                    // spark, steel-silver with molten amber tip (light round off heavy armor).
                    float prog = 1f - fade;
                    double ga = imp.Angle + Math.PI / 2.0;
                    var gDir = new Vector2((float)Math.Cos(ga), (float)Math.Sin(ga));
                    var gPerp = new Vector2(-gDir.Y, gDir.X);
                    DrawTaperedStreak(p + gDir * (14f + prog * 12f), p - gDir * 3f, gPerp, 1.4f * fade + 0.4f, new Color(0.82f, 0.84f, 0.86f, 0.9f * fade));
                    DrawTaperedStreak(p + gDir * (8f + prog * 6f), p, gPerp, 0.8f * fade + 0.3f, new Color(1f, 0.72f, 0.30f, 0.85f * fade));
                    var g2 = (gDir * 0.7f + gPerp * 0.7f).Normalized();
                    var g2Perp = new Vector2(-g2.Y, g2.X);
                    DrawTaperedStreak(p + g2 * (7f + prog * 5f), p, g2Perp, 0.7f * fade + 0.3f, new Color(1f, 0.88f, 0.62f, 0.8f * fade));
                    DrawSoftBloom(p, 4.5f, new Color(0.85f, 0.82f, 0.78f), 0.4f * fade);
                    break;
                }
                case "armor":
                case "hull":
                {
                    // Asymmetric directional spall/molten spray + smoke puff on hull breach
                    bool isHull = imp.Kind == "hull";
                    float prog = 1f - fade;
                    Color hotCol = isHull ? new Color(1f, 0.45f, 0.14f) : new Color(1f, 0.76f, 0.30f);
                    if (isHull)
                        DrawCircle(p, (4f + prog * 9f) * Math.Clamp(combatZoom, 0.6f, 2f), new Color(0.10f, 0.09f, 0.09f, 0.36f * fade));
                    DrawSoftBloom(p, (6f + prog * 4f) * Math.Clamp(combatZoom, 0.6f, 2f), hotCol, 0.6f * fade);
                    uint h = unchecked((uint)((int)(imp.X * 13) * 73856093 ^ (int)(imp.Y * 17) * 19349663));
                    int rays = isHull ? 7 : 5;
                    for (int k = 0; k < rays; k++)
                    {
                        h = h * 1664525u + 1013904223u;
                        double jitter = (((h >> 8) & 0xFF) / 255.0 - 0.5) * 1.65;
                        h = h * 1664525u + 1013904223u;
                        float rayLen = (5f + (((h >> 8) & 0xFF) / 255f) * (isHull ? 12f : 8f)) * (0.4f + 0.6f * prog);
                        double a = imp.Angle + jitter;
                        var rDir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var rPerp = new Vector2(-rDir.Y, rDir.X);
                        DrawTaperedStreak(p + rDir * rayLen, p, rPerp, 1.1f * fade + 0.3f, new Color(k < 2 ? new Color(1f, 0.96f, 0.84f) : hotCol, 0.88f * fade));
                    }
                    DrawCircle(p, 2.2f * fade + 0.6f, new Color(1f, 0.98f, 0.90f, 0.95f * fade));
                    break;
                }
                case "missile_blast":
                {
                    float prog = 1f - fade;
                    float rr = Math.Max(6f, (float)imp.Radius * combatZoom * (0.35f + 0.85f * prog));
                    // Expanding dark soot/smoke cloud
                    DrawCircle(p, rr * 0.88f, new Color(0.11f, 0.10f, 0.10f, 0.38f * fade));
                    // Clustered billowing fireball lobes (deterministic)
                    uint h = unchecked((uint)((int)(imp.X * 11) * 73856093 ^ (int)(imp.Y * 19) * 19349663));
                    for (int k = 0; k < 5; k++)
                    {
                        h = h * 1664525u + 1013904223u;
                        double a = (((h >> 8) & 0xFF) / 255.0) * Math.Tau;
                        h = h * 1664525u + 1013904223u;
                        float d = rr * (0.15f + 0.32f * (((h >> 8) & 0xFF) / 255f));
                        var lp = p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * d;
                        DrawCircle(lp, rr * 0.36f, new Color(0.95f, 0.38f + 0.28f * fade, 0.10f, 0.48f * fade));
                    }
                    // Incandescent core flash + faint supersonic pressure wave
                    DrawSoftBloom(p, rr * 0.72f, new Color(1f, 0.76f, 0.32f), 0.92f * fade);
                    DrawCircle(p, Math.Max(2f, rr * 0.28f * fade), new Color(1f, 0.97f, 0.88f, 0.96f * fade));
                    DrawArc(p, rr * 1.12f, 0, MathF.Tau, 32, new Color(1f, 0.75f, 0.42f, 0.36f * fade * fade), 1.4f * fade + 0.4f, true);
                    break;
                }
                case "plasma_splash":
                {
                    float prog = 1f - fade;
                    float rr = Math.Max(6f, (float)imp.Radius * combatZoom * (0.35f + 0.85f * prog));
                    DrawCircle(p, rr * 0.82f, new Color(0.32f, 0.14f, 0.55f, 0.30f * fade));
                    uint h = unchecked((uint)((int)(imp.X * 23) * 73856093 ^ (int)(imp.Y * 29) * 19349663));
                    for (int k = 0; k < 4; k++)
                    {
                        h = h * 1664525u + 1013904223u;
                        double a = (((h >> 8) & 0xFF) / 255.0) * Math.Tau;
                        var lp = p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * (rr * 0.28f);
                        DrawCircle(lp, rr * 0.34f, new Color(0.75f, 0.35f, 1f, 0.42f * fade));
                    }
                    DrawSoftBloom(p, rr * 0.6f, new Color(0.95f, 0.55f, 0.85f), 0.9f * fade);
                    DrawArc(p, rr * 1.05f, 0, MathF.Tau, 32, new Color(1f, 0.58f, 0.22f, 0.72f * fade), 1.8f * fade + 0.5f, true);
                    DrawArc(p, rr * 0.72f, 0, MathF.Tau, 24, new Color(0.68f, 0.45f, 1f, 0.75f * fade), 1.4f, true);
                    DrawCircle(p, Math.Max(1.5f, rr * 0.22f * fade), new Color(1f, 1f, 1f, 0.96f * fade));
                    break;
                }
                case "flak_burst":
                {
                    // Battlestar-style gritty proximity-fuse flak: ragged dark charcoal smoke cloud,
                    // jagged incandescent tungsten core, and asymmetric shrapnel streaks (no cartoon ring).
                    float prog = 1f - fade;
                    float rr = Math.Max(6f, (float)imp.Radius * combatZoom * (0.45f + 0.70f * prog));
                    uint h = unchecked((uint)((int)(imp.X * 31) * 73856093 ^ (int)(imp.Y * 37) * 19349663));
                    float NextF() { h = h * 1664525u + 1013904223u; return ((h >> 8) & 0xFFFF) / 65535f; }
                    // Ragged multi-puff dark smoke cloud
                    for (int k = 0; k < 6; k++)
                    {
                        float a = NextF() * MathF.Tau;
                        float d = rr * (0.12f + 0.42f * NextF());
                        float pr = rr * (0.34f + 0.28f * NextF());
                        var sp = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
                        DrawCircle(sp, pr, new Color(0.08f, 0.08f, 0.10f, 0.44f * fade));
                    }
                    // Warm internal flash illuminating the smoke
                    DrawSoftBloom(p, rr * 0.62f, new Color(1f, 0.70f, 0.28f), 0.85f * fade);
                    // Asymmetric high-velocity tungsten shrapnel streaks
                    for (int k = 0; k < 9; k++)
                    {
                        double a = imp.Angle + NextF() * Math.Tau;
                        float sStart = rr * (0.12f + 0.22f * NextF());
                        float sEnd = rr * (0.85f + 0.65f * NextF()) * (0.55f + 0.45f * prog);
                        var sDir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var sPerp = new Vector2(-sDir.Y, sDir.X);
                        DrawTaperedStreak(p + sDir * sEnd, p + sDir * sStart, sPerp, 0.9f * fade + 0.25f, new Color(1f, 0.88f, 0.56f, 0.85f * fade));
                    }
                    DrawCircle(p, 2.6f * fade + 0.5f, new Color(1f, 0.98f, 0.90f, 0.95f * fade));
                    break;
                }
                case "ram_impact":
                {
                    // Slice 14: molten spark fan + hull-plate shrapnel streaks
                    // along the contact normal, fading with the impact.
                    float prog = 1f - fade;
                    DrawSoftBloom(p, (8f + prog * 6f) * Math.Clamp(combatZoom, 0.6f, 2f), new Color(1f, 0.62f, 0.18f), 0.7f * fade);
                    uint h = unchecked((uint)((int)(imp.X * 17) * 73856093 ^ (int)(imp.Y * 23) * 19349663));
                    for (int k = 0; k < 8; k++)
                    {
                        h = h * 1664525u + 1013904223u;
                        double jitter = (((h >> 8) & 0xFF) / 255.0 - 0.5) * 1.6;
                        h = h * 1664525u + 1013904223u;
                        float rayLen = (8f + (((h >> 8) & 0xFF) / 255f) * 16f) * (0.4f + 0.6f * prog);
                        double a = imp.Angle + jitter;
                        var rDir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var rPerp = new Vector2(-rDir.Y, rDir.X);
                        DrawTaperedStreak(p + rDir * rayLen, p, rPerp, 1.2f * fade + 0.3f, new Color(k < 3 ? new Color(1f, 0.96f, 0.84f) : new Color(1f, 0.62f, 0.18f), 0.9f * fade));
                    }
                    DrawCircle(p, 2.6f * fade + 0.6f, new Color(1f, 0.98f, 0.90f, 0.95f * fade));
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
                    // Slice 8: gritty 40k PD flak — expanding charcoal/ash
                    // rings, burnt-amber shrapnel flash, metallic flecks.
                    float prog = 1f - fade;
                    float rr = Math.Max(5f, (float)imp.Radius * combatZoom * (0.5f + 0.8f * prog));
                    uint h = unchecked((uint)((int)(imp.X * 41) * 73856093 ^ (int)(imp.Y * 43) * 19349663));
                    float NextF() { h = h * 1664525u + 1013904223u; return ((h >> 8) & 0xFFFF) / 65535f; }
                    for (int k = 0; k < 4; k++)
                    {
                        float a = NextF() * MathF.Tau;
                        float d = rr * (0.1f + 0.45f * NextF());
                        DrawCircle(p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d, rr * (0.32f + 0.26f * NextF()), new Color(0.08f, 0.08f, 0.10f, 0.44f * fade));
                    }
                    DrawArc(p, rr * 1.05f, 0, MathF.Tau, 24, new Color(0.16f, 0.15f, 0.14f, 0.5f * fade), 1.6f, true);
                    DrawSoftBloom(p, rr * 0.6f, new Color(1f, 0.62f, 0.18f), 0.85f * fade);
                    for (int k = 0; k < 6; k++)
                    {
                        double a = imp.Angle + NextF() * Math.Tau;
                        var sDir = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                        var sPerp = new Vector2(-sDir.Y, sDir.X);
                        DrawTaperedStreak(p + sDir * rr * (0.85f + 0.6f * NextF()) * (0.55f + 0.45f * prog), p + sDir * rr * 0.12f, sPerp, 0.9f * fade + 0.25f, new Color(0.82f, 0.84f, 0.86f, 0.85f * fade));
                    }
                    DrawCircle(p, 2.2f * fade + 0.5f, new Color(1f, 0.85f, 0.55f, 0.95f * fade));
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

    // Slice 18 (atmosphere): 52 deterministic drifting void-dust / battle-ash
    // motes at 0.35x camera parallax, drawn behind grid/ships so tactical
    // readability is untouched. Charcoal/warm-grey, alpha 0.08..0.18, with
    // slow sinusoidal drift (phase from the same integer hash as the
    // starfield, so positions are stable per seed and allocation-free).
    void DrawCombatVoidDust(Rect2 playArea, int seed)
    {
        if (playArea.Size.X <= 0f || playArea.Size.Y <= 0f) return;
        double t = Time.GetTicksMsec() / 1000.0;
        for (int i = 0; i < 52; i++)
        {
            uint h = CombatStarHash(i, 2, seed);
            float driftX = (float)Math.Sin(t * (0.10 + CombatStarFrac(h, 20) * 0.12) + CombatStarFrac(h, 30) * Math.Tau) * 6f;
            float driftY = (float)Math.Cos(t * (0.08 + CombatStarFrac(h, 20) * 0.10) + CombatStarFrac(h, 30) * Math.Tau) * 5f;
            Vector2 pos = playArea.Position + new Vector2(
                CombatStarMod(CombatStarFrac(h, 0) * playArea.Size.X - combatCamPos.X * 0.35f + driftX, playArea.Size.X),
                CombatStarMod(CombatStarFrac(h, 10) * playArea.Size.Y - combatCamPos.Y * 0.35f + driftY, playArea.Size.Y));
            Color tint = (h % 3u) switch
            {
                0u => new Color(0.32f, 0.30f, 0.29f), // charcoal
                1u => new Color(0.55f, 0.50f, 0.44f), // warm grey
                _ => new Color(0.42f, 0.40f, 0.38f),  // battle ash
            };
            DrawCircle(pos, 0.8f + CombatStarFrac(h, 30) * 0.8f, // 0.8..1.6
                new Color(tint, 0.08f + CombatStarFrac(h, 20) * 0.10f)); // 0.08..0.18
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
        var combatPlayArea = new Rect2(new Vector2(LeftWidth, 0f), new Vector2(Math.Max(0f, Size.X - ActiveRightWidth - LeftWidth), Size.Y));
        DrawCombatStarfield(combatPlayArea, w.Seed);
        DrawCombatVoidDust(combatPlayArea, w.Seed);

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
            // Slice 7: fade out very slowly over the last 5s of a 25-35s life.
            double alpha = wk.Age > wk.Life - 5.0 ? (wk.Life - wk.Age) / 5.0 : 1.0;
            var wp = CombatToScreen(wk.X, wk.Y);
            float wr = (float)wk.Radius * combatZoom;
            Texture2D? wreckSprite = 2f * wr > 10f ? SpriteBank.Get(SpriteBank.HullSpriteName(wk.HullId)) : null;
            if (wreckSprite != null)
            {
                SpriteBank.DrawCentered(this, wreckSprite, wp, (float)wk.Angle + MathF.PI * 0.5f, (float)(wk.Radius * 2.6) * combatZoom, modulate: new Color(0.26f, 0.23f, 0.22f, (float)alpha * 0.9f));
            }
            else
            {
                var fwd = new Vector2((float)Math.Cos(wk.Angle), (float)Math.Sin(wk.Angle));
                var right = new Vector2(-fwd.Y, fwd.X);
                var poly = new Vector2[] { wp + fwd * wr * 1.25f, wp - fwd * wr * 0.85f + right * wr * 0.85f, wp - fwd * wr * 0.45f, wp - fwd * wr * 0.85f - right * wr * 0.85f };
                DrawColoredPolygon(poly, new Color(0.26f, 0.23f, 0.22f, (float)alpha * 0.9f));
                DrawPolyline([.. poly, poly[0]], new Color(0.45f, 0.4f, 0.38f, (float)alpha * 0.9f), 1.4f, true);
            }
            // Slice 7: dying hull-breach embers — deterministic positions
            // (hash of hull id + slot), flickering burnt-amber/crimson,
            // fading with the wreck's remaining life.
            if (wr >= 3f)
            {
                float emberAlpha = (float)(alpha * Math.Clamp(1.0 - wk.Age / wk.Life * 0.7, 0.15, 1.0));
                for (int k = 0; k < 3; k++)
                {
                    int hash = (int)((uint)wk.HullId.GetHashCode() ^ (uint)(k * 0x9E3779B9u)) & 0x7fffffff;
                    double ea = (hash % 628) / 100.0;
                    double off = (0.35 + (hash % 65) / 100.0) * wr;
                    float flicker = 0.55f + 0.45f * MathF.Sin((float)wk.Age * (6f + k * 1.7f) + k * 2.4f);
                    Color emberCol = k % 2 == 0 ? new Color(1f, 0.55f, 0.15f) : new Color(0.85f, 0.15f, 0.1f);
                    DrawCircle(wp + new Vector2((float)(Math.Cos(ea) * off), (float)(Math.Sin(ea) * off)),
                        Math.Max(1.2f, 2.2f * combatZoom) * flicker, new Color(emberCol, emberAlpha * flicker));
                }
            }
        }

        // Slice 8: persistent gritty flak clouds (charcoal/ash rings +
        // burnt-amber core) and capital cook-off crimson fissures.
        foreach (var f in fxFlak)
        {
            float t = Math.Clamp((float)(f.Age / f.Life), 0f, 1f);
            float inv = 1f - t;
            var fp = CombatToScreen(f.X, f.Y);
            float rr = (6f + t * 26f) * combatZoom;
            uint h = unchecked((uint)(f.Seed * 2654435761u));
            float NextF() { h = h * 1664525u + 1013904223u; return ((h >> 8) & 0xFFFF) / 65535f; }
            for (int k = 0; k < 4; k++)
            {
                float a = NextF() * MathF.Tau;
                float d = rr * (0.1f + 0.45f * NextF());
                DrawCircle(fp + new Vector2(MathF.Cos(a), MathF.Sin(a)) * d, rr * (0.32f + 0.26f * NextF()), new Color(0.08f, 0.08f, 0.10f, 0.44f * inv));
            }
            DrawArc(fp, rr * 1.05f, 0, MathF.Tau, 24, new Color(0.16f, 0.15f, 0.14f, 0.5f * inv), 1.6f, true);
            DrawSoftBloom(fp, rr * 0.6f, new Color(1f, 0.62f, 0.18f), 0.85f * inv);
        }
        foreach (var c in fxCookOff)
        {
            float t = Math.Clamp((float)(c.Age / c.Life), 0f, 1f);
            var cp = CombatToScreen(c.X, c.Y);
            float pulse = 0.6f + 0.4f * MathF.Sin((float)c.Age * 22f);
            DrawArc(cp, (float)c.Radius * combatZoom * (0.85f + 0.15f * t), 0, MathF.Tau, 32, new Color(0.85f, 0.15f, 0.10f, (1f - t) * 0.7f * pulse), 2.2f, true);
            DrawSoftBloom(cp, (float)c.Radius * combatZoom * 0.7f, new Color(1f, 0.45f, 0.12f), (1f - t) * 0.5f * pulse);
        }
        DrawFleetOrderVectors(w);
        DrawPlayerWeaponRangeRings(w);
        DrawPlayerForwardBoresight(w);
        DrawPlayerDriftVector(w);

        bool fleetSymbols = combatZoom < 0.28f;
        bool tacticalCues = combatZoom < 0.70f;

        // Segmented, expanding, turbulent missile exhaust smoke ribbons
        foreach (var trail in fxMissileTrails.Values)
        {
            int n = trail.Count;
            if (n < 2) continue;
            float zc = Math.Clamp(combatZoom, 0.5f, 2.0f);
            for (int i = 0; i < n - 1; i++)
            {
                float frac = (float)(i + 1) / (n - 1); // 0 = oldest tail, 1 = newest near thruster
                var a = CombatToScreen(trail[i].X, trail[i].Y);
                var b = CombatToScreen(trail[i + 1].X, trail[i + 1].Y);
                // Ragged segmented smoke: deterministic per-segment width jitter,
                // smoky grey-ochre, dim hot motor tip only on the newest segment.
                float jitter = 0.75f + 0.45f * (float)Math.Sin(i * 2.399 + n * 0.7);
                float smokeW = (1.8f + (1f - frac) * 5.2f) * zc * jitter;
                Color smokeCol = new Color(0.48f, 0.45f, 0.40f, frac * 0.20f);
                DrawLine(a, b, smokeCol, smokeW, true);
                DrawCircle(a, smokeW * 0.62f, new Color(0.42f, 0.40f, 0.36f, frac * 0.12f));
                if (frac > 0.85f)
                {
                    float heat = (frac - 0.85f) / 0.15f;
                    DrawLine(a, b, new Color(0.95f, 0.72f, 0.42f, heat * 0.45f), 1.4f + heat * 1.0f, true);
                }
            }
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
            {
                float fFrac = frontCap > 0 ? (float)(s.FrontShield / frontCap) : 0f;
                float fa = (0.08f + 0.30f * fFrac) * FrontFlicker(s.FrontShield);
                DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 20, new Color(0.62f, 0.66f, 0.68f, fa), 1.2f + 0.5f * fFrac, true);
            }
            if (s.RearShield > 1f)
            {
                float rFrac = rearCap > 0 ? (float)(s.RearShield / rearCap) : 0f;
                float ra = (0.08f + 0.28f * rFrac) * FrontFlicker(s.RearShield);
                DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 20, new Color(0.55f, 0.58f, 0.62f, ra), 1.1f + 0.45f * rFrac, true);
            }
            if (s.ShieldsUp && !s.Venting && !s.IsOverloaded && (s.FrontShield + s.RearShield) < s.Hull.MaxShield * 0.99 && r >= 12f) // Phase 63: shield regen shimmer
            {
                float sweep = (float)(Time.GetTicksMsec() * 0.005 + s.Id) % MathF.Tau;
                DrawArc(sp, r + 4f, sweep, sweep + 0.35f, 8, new Color(0.62f, 0.66f, 0.68f, 0.25f), 1.4f, true);
            }
            if (fxShips.TryGetValue(s.Id, out var fxSt))
            {
                if (fxSt.FrontFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18, new Color(0.92f, 0.90f, 0.82f, fxSt.FrontFlash / 0.2f * 0.7f), 1.8f, true);
                if (fxSt.RearFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18, new Color(0.88f, 0.86f, 0.80f, fxSt.RearFlash / 0.2f * 0.7f), 1.8f, true);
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
            // Slice 5: disabled engines cut the plume; damaged engines get smoke/sparks.
            if (!s.EnginesDisabled) DrawEngineExhaustPlume(s, sp, fwd, right, r, w.Tick);
            DrawSubsystemDamageFx(s, sp, fwd, right, r, w.Tick);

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
                // Slice 4B: scorch the hull sprite as damage mounts (no sprite art change).
                double hullFracD = s.Hull.MaxHull > 0 ? s.HullHp / s.Hull.MaxHull : 1.0;
                bool armorStrippedD = s.Hull.MaxArmor > 0 && s.Armor <= s.Hull.MaxArmor * 0.10;
                Color? spriteMod = cloaked ? new Color(0.75f, 0.65f, 1f, 0.35f)
                    : hullFracD < 0.65 || armorStrippedD ? new Color(0.62f, 0.58f, 0.56f, 1f) : null;
                SpriteBank.DrawCentered(this, sprite, sp, (float)s.Angle + MathF.PI * 0.5f, (float)(s.Hull.Radius * 2.6) * combatZoom, spriteMod);
            }
            else
            {
                Vector2[] poly = s.Hull.Role == "freighter"
                    ? [sp + fwd * r, sp + fwd * r * 0.4f + right * r * 0.8f, sp - fwd * r + right * r * 0.8f, sp - fwd * r - right * r * 0.8f, sp + fwd * r * 0.4f - right * r * 0.8f]
                    : [sp + fwd * r * 1.25f, sp - fwd * r * 0.85f + right * r * 0.85f, sp - fwd * r * 0.45f, sp - fwd * r * 0.85f - right * r * 0.85f];
                DrawColoredPolygon(poly, new Color("1c2f48"));
                DrawPolyline([.. poly, poly[0]], teamCol, 1.6f, true);
            }
            // Slice 4B: flickering hull-breach fires on the silhouette
            // (<65% hull or stripped armor); <35% adds blue-white arcs.
            {
                double hullFracD = s.Hull.MaxHull > 0 ? s.HullHp / s.Hull.MaxHull : 1.0;
                bool armorStrippedD = s.Hull.MaxArmor > 0 && s.Armor <= s.Hull.MaxArmor * 0.10;
                if ((hullFracD < 0.65 || armorStrippedD) && r >= 8f)
                {
                    double nowSecD = Time.GetTicksMsec() / 1000.0;
                    int breachCount = hullFracD < 0.35 ? 3 : 2;
                    for (int bi = 0; bi < breachCount; bi++)
                    {
                        double ba = s.Angle + bi * 2.1 + s.Id * 0.7;
                        float flick = 0.55f + 0.45f * MathF.Sin((float)(nowSecD * (9.0 + bi * 3.1) + s.Id * 2.399 + bi * 1.7));
                        var bp = sp + new Vector2((float)Math.Cos(ba), (float)Math.Sin(ba)) * r * 0.85f;
                        DrawCircle(bp, Math.Max(1.5f, r * 0.10f) * flick, new Color(0.85f, 0.22f, 0.05f, 0.85f * flick));
                        DrawCircle(bp, Math.Max(1f, r * 0.05f) * flick, new Color(1f, 0.72f, 0.38f, 0.95f * flick));
                    }
                    if (hullFracD < 0.35)
                    {
                        // Quantized seed so arcs jump in short bursts, not per-frame noise.
                        ulong arcSeed = (ulong)(nowSecD * 14.0) * 2654435761UL ^ (ulong)(s.Id * 40503);
                        var arcPts = new Vector2[4];
                        for (int ai = 0; ai < arcPts.Length; ai++)
                        {
                            arcSeed = arcSeed * 6364136223846793005UL + 1442695040888963407UL;
                            double aa = s.Angle + (arcSeed % 628) / 100.0 + ai * 0.55;
                            arcPts[ai] = sp + new Vector2((float)Math.Cos(aa), (float)Math.Sin(aa)) * (r * (0.8f + ((arcSeed >> 33) % 30) / 100f));
                        }
                        DrawPolyline(arcPts, new Color(0.6f, 0.85f, 1f, 0.85f), 1.3f, true);
                    }
                }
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
                        if (recoilFrac > 0.25f)
                        {
                            Color heatCol = hp.Archetype is WeaponArchetype.BeamLance or WeaponArchetype.Railgun
                                ? new Color(0.45f, 0.92f, 1f, recoilFrac * 0.85f)
                                : new Color(1f, 0.55f, 0.15f, recoilFrac * 0.85f);
                            DrawLine(basePos.Lerp(tip, 0.55f) + perp * 1.1f, tip + perp * 1.1f, heatCol, 2.8f, true);
                            DrawLine(basePos.Lerp(tip, 0.55f) - perp * 1.1f, tip - perp * 1.1f, heatCol, 2.8f, true);
                        }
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
                else if (s.IsCrippled)
                {
                    DrawString(ThemeDB.FallbackFont, sp + new Vector2(-bw / 2f, r + 24f), "CRIPPLED", fontSize: 9, modulate: coral);
                }
            }
        }

        // Explosions: volumetric fBM fireball & smoke are rendered by ExplosionShaderPool;
        // here we only draw directional hull-rupture jets so the shader's turbulent detail stays crisp.
        foreach (var e in fxExplosions)
        {
            float t = Math.Clamp((float)(e.Age / e.Life), 0f, 1f);
            float inv = 1f - t;
            float easeOut = 1f - inv * inv;
            var ep = CombatToScreen(e.X, e.Y);
            float baseR = (float)e.Radius * combatZoom;
            if (baseR < 0.5f) continue;

            uint h = unchecked((uint)((int)(e.X * 13) * 73856093 ^ (int)(e.Y * 29) * 19349663 ^ (int)(e.Radius * 7) * 83492791));
            float NextR() { h = h * 1664525u + 1013904223u; return ((h >> 8) & 0xFFFF) / 65535f; }

            int jets = e.Radius >= 24 ? 5 : 3;
            for (int k = 0; k < jets; k++)
            {
                float a = NextR() * MathF.Tau;
                float jetLen = baseR * (1.2f + 2.4f * easeOut) * (0.55f + 0.45f * NextR());
                var jDir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                var jPerp = new Vector2(-jDir.Y, jDir.X);
                DrawTaperedStreak(ep + jDir * jetLen, ep + jDir * (baseR * 0.35f), jPerp, baseR * 0.16f * inv, new Color(0.85f, 0.22f, 0.05f, inv * inv * 0.38f));
            }
        }

        // Velocity-stretched incandescent sparks (hot tip + cooling tail)
        foreach (var p in fxSparks)
        {
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            float inv = 1f - t;
            var sp = CombatToScreen(p.X, p.Y);
            var vel = new Vector2((float)p.Vx, (float)p.Vy);
            float spd = vel.Length();
            if (spd > 6f)
            {
                var dir = vel / spd;
                var perp = new Vector2(-dir.Y, dir.X);
                float streakLen = Math.Clamp(spd * 0.045f * combatZoom * (0.45f + 0.55f * inv), 3.0f, 18.0f);
                DrawTaperedStreak(sp + dir * 1.2f, sp - dir * streakLen, perp, 1.15f * (0.45f + 0.55f * inv), new Color(p.Color, inv * 0.90f));
                if (t < 0.45f)
                    DrawCircle(sp, 1.1f, new Color(1f, 0.98f, 0.92f, (1f - t / 0.45f) * 0.92f));
            }
            else
            {
                DrawCircle(sp, 1.4f * inv + 0.5f, new Color(p.Color, inv * 0.90f));
            }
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
            float t = Math.Clamp((float)(m.Age / m.Life), 0f, 1f);
            float inv = 1f - t;
            var mp = CombatToScreen(m.X, m.Y);
            var dir = new Vector2((float)Math.Cos(m.Angle), (float)Math.Sin(m.Angle));
            var perp = new Vector2(-dir.Y, dir.X);
            float hs = m.HeavyScale > 0f ? m.HeavyScale : 1f;

            // All muzzle flashes: tight directional cone + faint propellant
            // smoke puff. No circular blooms, no lens-flare crosses.
            DrawCircle(mp + dir * (3f * t * hs), (4f + t * 8f) * hs, new Color(0.42f, 0.42f, 0.44f, inv * 0.22f));
            switch (m.Archetype)
            {
                case WeaponArchetype.Railgun:
                {
                    DrawTaperedStreak(mp + dir * (20f * hs * inv), mp, perp, 2.2f * hs * inv, new Color(0.85f, 0.62f, 0.32f, inv * 0.6f));
                    DrawTaperedStreak(mp + dir * (13f * hs * inv), mp, perp, 1.1f * hs * inv, new Color(1f, 0.97f, 0.88f, inv * 0.95f));
                    break;
                }
                case WeaponArchetype.BeamLance:
                case WeaponArchetype.PulseLaser:
                case WeaponArchetype.PlasmaCannon:
                {
                    Color col = m.Archetype == WeaponArchetype.PlasmaCannon ? new Color(0.85f, 0.62f, 0.38f) : new Color(0.96f, 0.82f, 0.52f);
                    DrawTaperedStreak(mp + dir * (13f * hs * inv), mp, perp, 1.8f * hs * inv, new Color(col, inv * 0.8f));
                    DrawTaperedStreak(mp + dir * (8f * hs * inv), mp, perp, 0.9f * hs * inv, new Color(1f, 0.97f, 0.88f, inv * 0.95f));
                    break;
                }
                case WeaponArchetype.MissileSalvo:
                {
                    DrawTaperedStreak(mp + dir * (9f * hs * inv), mp, perp, 1.8f * hs * inv, new Color(0.95f, 0.72f, 0.42f, inv * 0.7f));
                    break;
                }
                default: // Autocannon / FlakCannon / Ballistic
                {
                    Color flashCol = new(1f, 0.68f, 0.32f);
                    DrawTaperedStreak(mp + dir * (15f * hs * inv), mp, perp, 2.2f * hs * inv, new Color(flashCol, inv * 0.7f));
                    DrawTaperedStreak(mp + dir * (9f * hs * inv), mp, perp, 1.1f * hs * inv, new Color(1f, 0.97f, 0.86f, inv * 0.95f));
                    break;
                }
            }
        }
        foreach (var d in fxDebris)
        {
            float t = Math.Clamp((float)(d.Age / d.Life), 0f, 1f);
            float inv = 1f - t;
            var dp = CombatToScreen(d.X, d.Y);
            var fwd = new Vector2((float)Math.Cos(d.Angle), (float)Math.Sin(d.Angle));
            var perp = new Vector2(-fwd.Y, fwd.X);
            float sz = (float)d.Size * combatZoom;
            if (d.Rock) // Slice 12: angular stone fragment, ochre/dark-grey, no molten glow
            {
                Vector2 r0 = dp + fwd * sz * 1.15f;
                Vector2 r1 = dp + fwd * sz * 0.2f + perp * sz * 0.7f;
                Vector2 r2 = dp - fwd * sz * 0.9f + perp * sz * 0.35f;
                Vector2 r3 = dp - fwd * sz * 0.6f - perp * sz * 0.6f;
                DrawColoredPolygon([r0, r1, r2, r3], new Color(0.32f, 0.28f, 0.22f, inv * 0.95f));
                DrawLine(r0, r1, new Color(0.55f, 0.48f, 0.36f, inv * 0.85f), 1.1f, true);
                continue;
            }
            if (d.Slag) // Slice 4B: glowing slag streak along velocity
            {
                var vel = new Vector2((float)d.Vx, (float)d.Vy);
                float spd = vel.Length();
                if (spd > 1f)
                {
                    var dir = vel / spd;
                    var sPerp = new Vector2(-dir.Y, dir.X);
                    DrawTaperedStreak(dp + dir * sz * 0.5f, dp - dir * sz * 3.0f, sPerp, sz * 0.35f * inv, new Color(1f, 0.48f, 0.14f, inv * 0.9f));
                    DrawCircle(dp, sz * 0.4f, new Color(1f, 0.85f, 0.55f, inv * 0.95f));
                }
                continue;
            }
            // Jagged asymmetric hull-plate shard with sunlit edge & fresh molten glow
            Vector2 p0 = dp + fwd * sz * 1.1f;
            Vector2 p1 = dp + fwd * sz * 0.25f + perp * sz * 0.65f;
            Vector2 p2 = dp - fwd * sz * 0.85f + perp * sz * 0.40f;
            Vector2 p3 = dp - fwd * sz * 0.65f - perp * sz * 0.55f;
            Vector2 p4 = dp + fwd * sz * 0.15f - perp * sz * 0.45f;
            DrawColoredPolygon([p0, p1, p2, p3, p4], new Color(0.24f, 0.27f, 0.31f, inv * 0.92f));
            // Sunlit metallic bevel edge
            DrawLine(p0, p1, new Color(0.68f, 0.74f, 0.82f, inv * 0.85f), 1.1f, true);
            DrawLine(p4, p0, new Color(0.55f, 0.60f, 0.68f, inv * 0.75f), 1.0f, true);
            // Glowing molten seared edge while fresh
            if (t < 0.50f)
            {
                float heat = 1f - (t / 0.50f);
                DrawLine(p2, p3, new Color(1f, 0.48f, 0.14f, heat * 0.92f), 1.6f, true);
                DrawSoftBloom(dp - fwd * sz * 0.6f, sz * 0.9f, new Color(1f, 0.45f, 0.12f), heat * 0.45f);
            }
        }
        // Phase 85: crippled-ship charcoal/amber smoke (soft layered billowing puffs).
        foreach (var p in fxDamageSmoke)
        {
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            float inv = 1f - t;
            var pp = CombatToScreen(p.X, p.Y);
            float rad = (float)p.Radius * (1f + t * 2.4f) * combatZoom;
            Color c = p.Amber ? new Color(0.42f, 0.24f, 0.10f, inv * 0.30f) : new Color(0.06f, 0.06f, 0.07f, inv * 0.36f);
            DrawCircle(pp, rad, c);
            DrawCircle(pp, rad * 0.55f, new Color(c.R, c.G, c.B, c.A * 0.85f));
        }
        // Slice 12: asteroid impact dust — dark-grey/ochre billowing puffs.
        foreach (var p in fxRockDust)
        {
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            float inv = 1f - t;
            var pp = CombatToScreen(p.X, p.Y);
            float rad = (float)p.Radius * (1f + t * 2.2f) * combatZoom;
            Color c = p.Ochre ? new Color(0.42f, 0.36f, 0.26f, inv * 0.32f) : new Color(0.14f, 0.14f, 0.15f, inv * 0.36f);
            DrawCircle(pp, rad, c);
            DrawCircle(pp, rad * 0.55f, new Color(c.R, c.G, c.B, c.A * 0.85f));
        }
        // Visual Slice 18: hull-damage smoke (soft layered puffs) and embers.
        foreach (var p in fxSmoke)
        {
            float t = Math.Clamp((float)(p.Age / p.Life), 0f, 1f);
            float inv = 1f - t;
            var pp = CombatToScreen(p.X, p.Y);
            if (p.Ember) DrawCircle(pp, (float)p.Radius * (0.5f + 0.5f * inv), new Color(1f, 0.62f, 0.20f, inv * 0.95f));
            else
            {
                float rad = (float)p.Radius * (1f + t * 2.3f) * combatZoom;
                DrawCircle(pp, rad, new Color(0.09f, 0.09f, 0.11f, inv * 0.28f));
                DrawCircle(pp, rad * 0.55f, new Color(0.06f, 0.06f, 0.07f, inv * 0.22f));
            }
        }

        DrawTacticalRangeOverlay(w);
        DrawShieldCollapses();
        DrawFloaters();
        DrawCallouts();
        DrawKillFeed();
        DrawTacticalLog(w);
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

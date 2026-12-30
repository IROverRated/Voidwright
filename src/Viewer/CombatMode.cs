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
    float shakeIntensity;
    Vector2 shakeOffset;
    const int TrailPoints = 10;
    CombatWorld? fxWorld;
    ulong fxLastMsec;
    ulong fxRngState = 0x9E3779B97F4A7C15UL;
    readonly List<ExplosionFx> fxExplosions = new(MaxExplosions);
    readonly List<SparkFx> fxSparks = new(MaxSparks);
    readonly List<MuzzleFx> fxMuzzles = new(MaxMuzzleFlashes);
    readonly List<FloaterFx> fxFloaters = new(MaxFloaters);
    readonly Dictionary<int, ShipFxState> fxShips = new();

    struct ExplosionFx { public double X, Y, Age, Life, Radius; }
    struct SparkFx { public double X, Y, Vx, Vy, Age, Life; public Color Color; }
    struct MuzzleFx { public double X, Y, Age, Life; }
    struct FloaterFx { public double X, Y, Age, Life; public string Text; public Color Color; }
    sealed class ShipFxState
    {
        public bool Seen;
        public bool PrevAlive = true;
        public bool PrevOverloaded, PrevVenting;
        public double PrevFront, PrevRear;
        public float FrontFlash, RearFlash; // seconds remaining
        public int[] PrevCooldowns = [];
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
        fxExplosions.Clear(); fxSparks.Clear(); fxMuzzles.Clear(); fxShips.Clear(); fxFloaters.Clear();
        shakeIntensity = 0f; shakeOffset = Vector2.Zero;
        fxRngState = 0x9E3779B97F4A7C15UL;
    }

    void SpawnFloater(double x, double y, string text, Color color)
    {
        if (fxFloaters.Count >= MaxFloaters) fxFloaters.RemoveAt(0);
        fxFloaters.Add(new FloaterFx { X = x, Y = y, Age = 0, Life = 1.2, Text = text, Color = color });
    }

    void SpawnExplosion(double x, double y, double radius)
    {
        if (fxExplosions.Count >= MaxExplosions) fxExplosions.RemoveAt(0);
        fxExplosions.Add(new ExplosionFx { X = x, Y = y, Age = 0, Life = 0.8, Radius = radius });
        int count = 12 + (int)(FxRand() * 5); // 12-16 sparks
        for (int i = 0; i < count; i++)
        {
            double a = FxRand() * Math.Tau;
            double speed = 60 + FxRand() * 220;
            if (fxSparks.Count >= MaxSparks) fxSparks.RemoveAt(0);
            fxSparks.Add(new SparkFx
            {
                X = x, Y = y, Vx = Math.Cos(a) * speed, Vy = Math.Sin(a) * speed,
                Age = 0, Life = 0.5 + FxRand() * 0.3,
                Color = FxRand() < 0.4 ? new Color(1f, 0.95f, 0.8f) : new Color(1f, 0.55f, 0.2f)
            });
        }
    }

    void SpawnMuzzle(double x, double y)
    {
        if (fxMuzzles.Count >= MaxMuzzleFlashes) fxMuzzles.RemoveAt(0);
        fxMuzzles.Add(new MuzzleFx { X = x, Y = y, Age = 0, Life = 0.08 });
    }

    // Detect transitions (death / shield drop / turret fire) and age all
    // effects. Called once per _Draw from DrawCombat.
    void UpdateCombatFx(CombatWorld w, float dt)
    {
        if (!ReferenceEquals(fxWorld, w)) { fxWorld = w; ResetCombatFx(); }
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
                st = new ShipFxState { PrevAlive = s.Alive, PrevFront = s.FrontShield, PrevRear = s.RearShield, PrevCooldowns = new int[s.Turrets.Length] };
                fxShips[s.Id] = st;
            }
            if (st.Seen)
            {
                if (st.PrevAlive && !s.Alive && !s.Retreated)
                {
                    SpawnExplosion(s.X, s.Y, s.Hull.Radius);
                    shakeIntensity += (float)Math.Clamp(6.0 + s.Hull.Radius * 0.1, 6.0, 12.0);
                    SpawnFloater(s.X, s.Y, "DESTROYED", new Color(1f, 0.45f, 0.2f));
                }
                if (!st.PrevOverloaded && s.IsOverloaded)
                {
                    SpawnFloater(s.X, s.Y, "OVERLOAD!", new Color(1f, 0.35f, 0.1f));
                    if (s.IsPlayerControlled) shakeIntensity += 10f;
                }
                if (!st.PrevVenting && s.Venting) SpawnFloater(s.X, s.Y, "VENTING", cyan);
                if (s.FrontShield < st.PrevFront - 0.01) st.FrontFlash = 0.2f;
                if (s.RearShield < st.PrevRear - 0.01) st.RearFlash = 0.2f;
                for (int i = 0; i < s.Turrets.Length && i < st.PrevCooldowns.Length; i++)
                    if (s.Turrets[i].Cooldown > st.PrevCooldowns[i])
                        SpawnMuzzle(s.X + Math.Cos(s.Angle) * s.Turrets[i].Def.LocalX - Math.Sin(s.Angle) * s.Turrets[i].Def.LocalY,
                                    s.Y + Math.Sin(s.Angle) * s.Turrets[i].Def.LocalX + Math.Cos(s.Angle) * s.Turrets[i].Def.LocalY);
            }
            st.Seen = true; st.PrevAlive = s.Alive; st.PrevOverloaded = s.IsOverloaded; st.PrevVenting = s.Venting; st.PrevFront = s.FrontShield; st.PrevRear = s.RearShield;
            for (int i = 0; i < s.Turrets.Length && i < st.PrevCooldowns.Length; i++) st.PrevCooldowns[i] = s.Turrets[i].Cooldown;
            st.FrontFlash = Math.Max(0f, st.FrontFlash - dt); st.RearFlash = Math.Max(0f, st.RearFlash - dt);
            // Engine trail: push while thrusting, drop oldest otherwise.
            if (s.Thrusting && s.Alive && !s.Retreated)
            {
                if (st.TrailCount < TrailPoints) { st.Trail[(st.TrailHead + st.TrailCount) % TrailPoints] = new Vector2((float)s.X, (float)s.Y); st.TrailCount++; }
                else { st.Trail[st.TrailHead] = new Vector2((float)s.X, (float)s.Y); st.TrailHead = (st.TrailHead + 1) % TrailPoints; }
            }
            else if (st.TrailCount > 0) { st.TrailHead = (st.TrailHead + 1) % TrailPoints; st.TrailCount--; }
        }
        for (int i = fxExplosions.Count - 1; i >= 0; i--) { var e = fxExplosions[i]; e.Age += dt; if (e.Age >= e.Life) fxExplosions.RemoveAt(i); else fxExplosions[i] = e; }
        for (int i = fxSparks.Count - 1; i >= 0; i--) { var p = fxSparks[i]; p.Age += dt; if (p.Age >= p.Life) { fxSparks.RemoveAt(i); continue; } p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Vx *= 0.92; p.Vy *= 0.92; fxSparks[i] = p; }
        for (int i = fxMuzzles.Count - 1; i >= 0; i--) { var m = fxMuzzles[i]; m.Age += dt; if (m.Age >= m.Life) fxMuzzles.RemoveAt(i); else fxMuzzles[i] = m; }
        for (int i = fxFloaters.Count - 1; i >= 0; i--) { var f = fxFloaters[i]; f.Age += dt; if (f.Age >= f.Life) fxFloaters.RemoveAt(i); else fxFloaters[i] = f; }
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
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated || s.Team == player.Team) continue;
            double d = Math.Sqrt((s.X - player.X) * (s.X - player.X) + (s.Y - player.Y) * (s.Y - player.Y));
            if (d < best) { best = d; target = s; }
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
        var font = ThemeDB.FallbackFont;
        string label = $"{best:0}u";
        float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X;
        DrawString(font, c + new Vector2(-lw / 2f, half + 16f), label, fontSize: 11, modulate: col);
    }

    string CombatViewTier => combatZoom >= 0.70f ? "PILOT" : combatZoom >= 0.28f ? "TACTICAL" : "FLEET";

    Vector2 CombatToScreen(double wx, double wy) =>
        Center + shakeOffset + (new Vector2((float)wx, (float)wy) - combatCamPos) * combatZoom;

    void DrawCombat()
    {
        if (combatWorld == null) return;
        var w = combatWorld;
        ulong now = Time.GetTicksMsec();
        float fxDt = fxLastMsec == 0 ? 0.016f : Math.Clamp((float)(now - fxLastMsec) / 1000f, 0.001f, 0.1f);
        fxLastMsec = now;
        UpdateCombatFx(w, fxDt);

        // Visual Slice 15: parallax starfield / nebula / dust backdrop.
        var backdropPlayer = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        Vector2 backdropVel = backdropPlayer != null ? new Vector2((float)backdropPlayer.Vx, (float)backdropPlayer.Vy) : Vector2.Zero;
        SpaceBackdrop.Draw(this, Size, combatCamPos, backdropVel, w.Seed);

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

        bool fleetSymbols = combatZoom < 0.28f;
        bool tacticalCues = combatZoom < 0.70f;

        foreach (var pr in w.Projectiles)
        {
            var p = CombatToScreen(pr.X, pr.Y);
            if (p.X < LeftWidth || p.X > Size.X - ActiveRightWidth) continue;
            // Velocity-aligned streak: length/width/colour by kind & damage type.
            double tailSec = pr.Kind == "missile" ? 0.09 : pr.DamageType switch { DamageType.HighExplosive => 0.05, DamageType.Energy => 0.04, _ => 0.03 };
            var tail = CombatToScreen(pr.X - pr.Vx * tailSec, pr.Y - pr.Vy * tailSec);
            Color pc = pr.DamageType switch
            {
                DamageType.Kinetic => new Color(1.0f, 0.95f, 0.75f),
                DamageType.HighExplosive => new Color(1.0f, 0.35f, 0.15f),
                DamageType.Fragmentation => new Color(1.0f, 0.85f, 0.55f),
                _ => cyan
            };
            if (pr.Kind == "missile") // long, smoky: translucent outer + bright core
            {
                DrawLine(tail, p, new Color(pc, 0.25f), 4.5f, true);
                DrawLine(tail, p, new Color(pc, 0.7f), 2.5f, true);
            }
            else if (pr.DamageType == DamageType.HighExplosive) // fiery bolt
            {
                DrawLine(tail, p, new Color(1f, 0.6f, 0.2f, 0.5f), 3.2f, true);
                DrawLine(tail, p, new Color(1f, 0.95f, 0.85f), 1.4f, true);
            }
            else if (pr.DamageType == DamageType.Energy) // bright beam-bolt
            {
                DrawLine(tail, p, new Color(pc, 0.35f), 3.4f, true);
                DrawLine(tail, p, new Color(0.9f, 0.98f, 1f), 1.6f, true);
            }
            else // crisp tracer (Kinetic / Fragmentation)
                DrawLine(tail, p, pc, 1.6f, true);
            DrawCircle(p, pr.Kind == "missile" ? 2.6f : 2f, new Color(1f, 1f, 1f, 0.95f));
        }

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

            float halfMax = (float)(s.Hull.MaxShield * 0.5);
            if (s.FrontShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18, new Color(cyan, 0.15f + 0.65f * (float)(s.FrontShield / halfMax)), 2.0f, true);
            if (s.RearShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18, new Color(violet, 0.15f + 0.55f * (float)(s.RearShield / halfMax)), 1.6f, true);
            if (fxShips.TryGetValue(s.Id, out var fxSt))
            {
                if (fxSt.FrontFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18, new Color(0.8f, 0.95f, 1f, fxSt.FrontFlash / 0.2f), 3.5f, true);
                if (fxSt.RearFlash > 0) DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18, new Color(0.8f, 0.95f, 1f, fxSt.RearFlash / 0.2f), 3.5f, true);
                DrawEngineTrail(fxSt, s);
            }

            bool burnDriveActive = s.IsSystemActive && s.Hull.ShipSystem == ShipSystemKind.BurnDrive;
            if (s.Thrusting)
            {
                // Thruster plume behind the ship (drawn before the hull/sprite).
                float plumeLen = burnDriveActive ? r * 3.2f : r * 1.9f;
                float plumeHalf = burnDriveActive ? r * 0.42f : r * 0.28f;
                DrawPolygon([sp - fwd * (r * 0.8f) + right * plumeHalf, sp - fwd * (r * 0.8f) - right * plumeHalf, sp - fwd * plumeLen],
                    [burnDriveActive ? new Color(1f, 0.72f, 0.25f, 0.95f) : new Color(amber, 0.75f)]);
                DrawPolygon([sp - fwd * (r * 0.8f) + right * plumeHalf * 0.45f, sp - fwd * (r * 0.8f) - right * plumeHalf * 0.45f, sp - fwd * (plumeLen * 0.65f)],
                    [new Color(1f, 1f, 1f, burnDriveActive ? 0.95f : 0.7f)]);
            }

            if (s.IsSystemActive)
            {
                switch (s.Hull.ShipSystem)
                {
                    case ShipSystemKind.PhaseCloak:
                        DrawCircle(sp, r + 6f, new Color(violet, 0.18f));
                        DrawArc(sp, r + 6f, 0, MathF.Tau, 24, new Color(violet, 0.7f), 1.6f, true);
                        break;
                    case ShipSystemKind.FortressShield:
                        DrawArc(sp, r + 7f, 0, MathF.Tau, 28, new Color("4db8ff", 0.9f), 2.4f, true);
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
                SpriteBank.DrawCentered(this, sprite, sp, (float)s.Angle + MathF.PI * 0.5f, (float)(s.Hull.Radius * 2.6) * combatZoom);
            }
            else
            {
                Vector2[] poly = s.Hull.Role == "freighter"
                    ? [sp + fwd * r, sp + fwd * r * 0.4f + right * r * 0.8f, sp - fwd * r + right * r * 0.8f, sp - fwd * r - right * r * 0.8f, sp + fwd * r * 0.4f - right * r * 0.8f]
                    : [sp + fwd * r * 1.25f, sp - fwd * r * 0.85f + right * r * 0.85f, sp - fwd * r * 0.45f, sp - fwd * r * 0.85f - right * r * 0.85f];
                DrawColoredPolygon(poly, new Color("1c2f48"));
                DrawPolyline([.. poly, poly[0]], teamCol, 1.6f, true);
            }

            foreach (var t in s.Turrets)
            {
                Vector2 tPos = sp + (fwd * (float)t.Def.LocalX + right * (float)t.Def.LocalY) * combatZoom;
                Vector2 tDir = new((float)Math.Cos(t.AimAngle), (float)Math.Sin(t.AimAngle));
                DrawLine(tPos, tPos + tDir * Math.Max(4f, 8f * combatZoom), pale, 1.3f, true);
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
        foreach (var m in fxMuzzles)
        {
            float t = (float)(m.Age / m.Life);
            DrawCircle(CombatToScreen(m.X, m.Y), 5f, new Color(1f, 0.95f, 0.7f, (1f - t) * 0.95f));
        }

        DrawFloaters();
        DrawTargetLockReticle(w);
        DrawBattleHeader(w);
        DrawBattleConcludedBanner(w);
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        if (player != null) DrawShipStatusConsole(player);
        DrawRadarMinimap(w);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "WASD fly  ·  E/Shift fire  ·  Wheel zoom (Pilot↔Tactical↔Fleet)  ·  Space pause",
            fontSize: 12, modulate: dim);
    }
}

using Godot;
using Voidwright.Combat;

public partial class Atlas
{
    string CombatViewTier => combatZoom >= 0.70f ? "PILOT" : combatZoom >= 0.28f ? "TACTICAL" : "FLEET";

    Vector2 CombatToScreen(double wx, double wy) =>
        Center + (new Vector2((float)wx, (float)wy) - combatCamPos) * combatZoom;

    void DrawCombat()
    {
        if (combatWorld == null) return;
        var w = combatWorld;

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
            Color pc = pr.DamageType switch
            {
                DamageType.Kinetic => new Color(1.0f, 0.95f, 0.75f), // warm gold/white
                DamageType.HighExplosive => new Color(1.0f, 0.35f, 0.15f), // fiery orange-red
                DamageType.Fragmentation => new Color(1.0f, 0.85f, 0.55f), // pale amber
                _ => cyan // Energy: bright cyan
            };
            var tail = CombatToScreen(pr.X - pr.Vx * 0.03, pr.Y - pr.Vy * 0.03);
            DrawLine(tail, p, pc, pr.Kind == "missile" ? 2.5f : 1.6f, true);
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

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"COMBAT ({CombatViewTier} VIEW)  /  {w.Mode.ToString().ToUpperInvariant()}  /  TICK {w.Tick}",
            fontSize: 13, modulate: mint);
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        if (player != null && player.Hull.MaxFlux > 0)
        {
            string state = player.IsOverloaded ? "OVERLOADED" : player.Venting ? "VENTING" : player.ShieldsUp ? "SHIELDS UP" : "SHIELDS DOWN";
            DrawHudPill(new(LeftWidth + 18, 38),
                $"FLUX {player.TotalFlux:0}/{player.Hull.MaxFlux:0}  HARD {player.HardFlux:0}  SOFT {player.SoftFlux:0}  {state}",
                player.IsOverloaded ? coral : player.Venting ? cyan : mint, UiTheme.BorderSubtle, 11);
            string sysState = player.Hull.ShipSystem == ShipSystemKind.None ? "SYS: NONE"
                : player.IsSystemActive ? $"SYS: ACTIVE {player.Hull.ShipSystem} {player.SystemActiveTicks}"
                : player.SystemCooldownRemaining > 0 ? $"SYS: CD {player.SystemCooldownRemaining}"
                : $"SYS: READY {player.Hull.ShipSystem} [F]";
            DrawHudPill(new(LeftWidth + 18, 56), sysState,
                player.IsSystemActive ? amber : player.SystemCooldownRemaining > 0 ? dim : mint, UiTheme.BorderSubtle, 11);
        }
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "WASD fly  ·  E/Shift fire  ·  F Ship System  ·  V Vent  ·  X Shields  ·  Wheel zoom (Pilot↔Tactical↔Fleet)  ·  Space pause",
            fontSize: 12, modulate: dim);
    }
}

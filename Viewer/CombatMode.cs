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
            Color pc = pr.Kind switch { "energy" => cyan, "missile" => amber, _ => pr.Team == 0 ? mint : coral };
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

            if (s.Thrusting)
                DrawLine(sp - fwd * (r * 0.8f), sp - fwd * (r * 1.9f), amber, Math.Max(1.5f, 3f * combatZoom), true);

            Vector2[] poly = s.Hull.Role == "freighter"
                ? [sp + fwd * r, sp + fwd * r * 0.4f + right * r * 0.8f, sp - fwd * r + right * r * 0.8f, sp - fwd * r - right * r * 0.8f, sp + fwd * r * 0.4f - right * r * 0.8f]
                : [sp + fwd * r * 1.25f, sp - fwd * r * 0.85f + right * r * 0.85f, sp - fwd * r * 0.45f, sp - fwd * r * 0.85f - right * r * 0.85f];
            DrawColoredPolygon(poly, new Color("1c2f48"));
            DrawPolyline([.. poly, poly[0]], teamCol, 1.6f, true);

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
        }

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"COMBAT ({CombatViewTier} VIEW)  /  {w.Mode.ToString().ToUpperInvariant()}  /  TICK {w.Tick}",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "WASD fly  ·  E/Shift fire  ·  Wheel zoom (Pilot↔Tactical↔Fleet)  ·  Space pause",
            fontSize: 12, modulate: dim);
    }
}

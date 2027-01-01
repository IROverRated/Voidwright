using Godot;
using Voidwright.Combat;

// Visual Slice 7: Starsector-style tactical HUD (partial class on Atlas).
public partial class Atlas
{
    static readonly Color HudPanelBg = new(0.043f, 0.075f, 0.133f, 0.88f);
    static readonly Color HudBorder = new(0.36f, 0.55f, 0.68f, 0.9f); // cyan-slate

    void DrawHudBar(Vector2 pos, float width, float frac, Color fill, string label, string readout, int fontSize = 10)
    {
        var font = ThemeDB.FallbackFont;
        DrawString(font, pos, label, fontSize: fontSize, modulate: dim);
        float barX = pos.X + 52f;
        float barW = width - 52f - 58f;
        Vector2 barPos = new(barX, pos.Y - 3f);
        DrawRect(new Rect2(barPos, new Vector2(barW, 7f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
        if (barW > 0 && frac > 0) DrawRect(new Rect2(barPos, new Vector2(barW * Math.Clamp(frac, 0f, 1f), 7f)), fill);
        DrawRect(new Rect2(barPos, new Vector2(barW, 7f)), HudBorder, filled: false, width: 1f);
        DrawString(font, new Vector2(barX + barW + 6f, pos.Y), readout, fontSize: fontSize, modulate: pale);
    }

    // Slice 10: compact 4-quadrant armor readout (F/P/S/A mini-bars).
    void DrawArmorQuadrants(CanvasItem canvas, Vector2 pos, float width, CombatShip ship)
    {
        var font = ThemeDB.FallbackFont;
        string[] labels = ["F", "P", "S", "A"];
        double[] vals = [ship.ForeArmor, ship.PortArmor, ship.StarboardArmor, ship.AftArmor];
        double[] maxs = [ship.ForeArmorMax, ship.PortArmorMax, ship.StarboardArmorMax, ship.AftArmorMax];
        Color[] cols = [new Color(1f, 0.82f, 0.3f), new Color(0.36f, 0.78f, 1f), new Color(0.78f, 0.55f, 1f), new Color(1f, 0.45f, 0.4f)];
        float segW = (width - 12f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            float x = pos.X + i * segW;
            canvas.DrawString(font, new Vector2(x, pos.Y + 8f), labels[i], fontSize: 9, modulate: dim);
            var bar = new Rect2(new Vector2(x + 12f, pos.Y + 1f), new Vector2(segW - 16f, 6f));
            canvas.DrawRect(bar, new Color(0.09f, 0.14f, 0.22f, 0.95f));
            float frac = maxs[i] > 0 ? (float)Math.Clamp(vals[i] / maxs[i], 0.0, 1.0) : 0f;
            if (bar.Size.X > 0 && frac > 0) canvas.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * frac, 6f)), cols[i]);
            canvas.DrawRect(bar, HudBorder, filled: false, width: 1f);
        }
    }

    void DrawShipStatusConsole(CombatShip player)
    {
        const float panelW = 300f, panelH = 172f;
        var origin = new Vector2(LeftWidth + 16f, Size.Y - panelH - 32f);
        var rect = new Rect2(origin, new Vector2(panelW, panelH));
        DrawRect(rect, HudPanelBg);
        DrawRect(rect, HudBorder, filled: false, width: 1f);
        var font = ThemeDB.FallbackFont;
        var thumb = new Rect2(origin + new Vector2(8f, 8f), new Vector2(36f, 36f));
        _lastShieldFocusRect = thumb;
        DrawRect(thumb, new Color(0.09f, 0.14f, 0.22f, 0.95f));
        DrawRect(thumb, HudBorder, filled: false, width: 1f);
        if (SpriteBank.Get(SpriteBank.HullSpriteName(player.Hull.Id)) is Texture2D tex)
            SpriteBank.DrawCentered(this, tex, thumb.GetCenter(), 0f, 36f);
        // Phase 7: front/rear shield hemisphere arcs wrapping the thumbnail.
        if (player.Hull.MaxShield > 0)
        {
            double frontCap = CombatEngine.FrontShieldCap(player);
            double rearCap = CombatEngine.RearShieldCap(player);
            float frontFrac = frontCap > 0 ? (float)Math.Clamp(player.FrontShield / frontCap, 0.0, 1.0) : 0f;
            float rearFrac = rearCap > 0 ? (float)Math.Clamp(player.RearShield / rearCap, 0.0, 1.0) : 0f;
            DrawArc(thumb.GetCenter(), 22f, -MathF.PI, 0f, 16, new Color(cyan, 0.25f + 0.75f * frontFrac), 1.5f + 2f * frontFrac, true);
            DrawArc(thumb.GetCenter(), 22f, 0f, MathF.PI, 16, new Color(violet, 0.25f + 0.75f * rearFrac), 1.5f + 2f * rearFrac, true);
        }
        DrawString(font, origin + new Vector2(52f, 22f), player.Name, fontSize: 13, modulate: pale);
        // Phase W9: flagship tonnage on the hull subtitle line. The
        // BAL/FWD/AFT tag is right-aligned on the same row; the subtitle
        // starts at x+52 and the longest hull name + tonnage stays well
        // clear of the right-aligned tag at panelW - tagW - 8.
        DrawString(font, origin + new Vector2(52f, 38f), $"{player.Hull.DisplayName} · {player.Hull.Mass:0}t", fontSize: 10, modulate: dim);
        // Visual Slice 31: speed gauge in the header/status area.
        string spdText = $"SPD {Math.Sqrt(player.Vx * player.Vx + player.Vy * player.Vy):0}/{player.Hull.MaxSpeed:0}";
        float spdW = font.GetStringSize(spdText, HorizontalAlignment.Left, -1, 10).X;
        DrawString(font, origin + new Vector2(panelW - spdW - 8f, 22f), spdText, fontSize: 10, modulate: cyan);
        string focusTag = player.ShieldFocus switch { ShieldFocus.Front => "FWD", ShieldFocus.Rear => "AFT", _ => "BAL" };
        Color focusTagCol = player.ShieldFocus switch { ShieldFocus.Front => cyan, ShieldFocus.Rear => violet, _ => dim };
        float tagW = font.GetStringSize(focusTag, HorizontalAlignment.Left, -1, 9).X;
        DrawString(font, origin + new Vector2(panelW - tagW - 8f, 38f), focusTag, fontSize: 9, modulate: focusTagCol);
        float y = origin.Y + 56f;
        double shieldFrac = player.Hull.MaxShield > 0 ? Math.Clamp((player.FrontShield + player.RearShield) / player.Hull.MaxShield, 0.0, 1.0) : 0.0;
        DrawHudBar(new Vector2(origin.X + 10f, y), panelW - 20f, (float)shieldFrac, new Color(0.36f, 0.78f, 1f), "SHIELD", $"{player.FrontShield + player.RearShield:0}/{player.Hull.MaxShield:0}");
        y += 18f;
        double armorFrac = player.Hull.MaxArmor > 0 ? Math.Clamp(player.Armor / player.Hull.MaxArmor, 0.0, 1.0) : 0.0;
        DrawHudBar(new Vector2(origin.X + 10f, y), panelW - 20f, (float)armorFrac, new Color(1f, 0.78f, 0.25f), "ARMOR", $"{player.Armor:0}/{player.Hull.MaxArmor:0}");
        y += 18f;
        DrawArmorQuadrants(this, new Vector2(origin.X + 10f, y - 8f), panelW - 20f, player);
        y += 18f;
        double hullFrac = player.Hull.MaxHull > 0 ? Math.Clamp(player.HullHp / player.Hull.MaxHull, 0.0, 1.0) : 0.0;
        Color hullCol = hullFrac > 0.60 ? emerald : hullFrac >= 0.30 ? amber : coral;
        DrawHudBar(new Vector2(origin.X + 10f, y), panelW - 20f, (float)hullFrac, hullCol, "HULL", $"{player.HullHp:0}/{player.Hull.MaxHull:0}");
        y += 18f;
        float barX = origin.X + 62f, barW = panelW - 20f - 52f - 58f;
        DrawString(font, new Vector2(origin.X + 10f, y), "FLUX", fontSize: 10, modulate: dim);
        var barPos = new Vector2(barX, y - 3f);
        DrawRect(new Rect2(barPos, new Vector2(barW, 7f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
        if (player.Hull.MaxFlux > 0)
        {
            float hardFrac = (float)Math.Clamp(player.HardFlux / player.Hull.MaxFlux, 0.0, 1.0);
            float softFrac = (float)Math.Clamp(player.SoftFlux / player.Hull.MaxFlux, 0.0, 1.0);
            if (hardFrac > 0) DrawRect(new Rect2(barPos, new Vector2(barW * hardFrac, 7f)), new Color(1f, 0.45f, 0.2f));
            if (softFrac > 0) DrawRect(new Rect2(barPos + new Vector2(barW * hardFrac, 0), new Vector2(barW * softFrac, 7f)), cyan);
        }
        DrawRect(new Rect2(barPos, new Vector2(barW, 7f)), HudBorder, filled: false, width: 1f);
        DrawString(font, new Vector2(barX + barW + 6f, y), $"{player.TotalFlux:0}/{player.Hull.MaxFlux:0}", fontSize: 10, modulate: pale);
        if (player.IsOverloaded) DrawString(font, new Vector2(origin.X + 10f, y + 16f), "OVERLOADED", fontSize: 10, modulate: coral);
        else if (player.Venting) DrawString(font, new Vector2(origin.X + 10f, y + 16f), "VENTING", fontSize: 10, modulate: cyan);
        else if (player.IsCrippled) DrawString(font, new Vector2(origin.X + 10f, y + 16f), "CRIPPLED", fontSize: 10, modulate: coral);
        y += 18f;
        var sysRect = new Rect2(new Vector2(origin.X + 10f, y - 11f), new Vector2(panelW - 20f, 16f));
        _lastSysBtnRect = sysRect;
        DrawRect(sysRect, new Color(0.09f, 0.14f, 0.22f, 0.95f));
        DrawRect(sysRect, HudBorder, filled: false, width: 1f);
        if (player.Hull.ShipSystem == ShipSystemKind.None)
            DrawString(font, sysRect.Position + new Vector2(6f, 12f), "SYS [F]: NONE", fontSize: 10, modulate: dim);
        else if (player.IsSystemActive)
            DrawString(font, sysRect.Position + new Vector2(6f, 12f), $"SYS [F]: {player.Hull.ShipSystem}  ACTIVE", fontSize: 10, modulate: amber);
        else if (player.SystemCooldownRemaining > 0)
        {
            int totalCd = player.Hull.SystemDurationTicks + player.Hull.SystemCooldownTicks;
            float cdFrac = totalCd > 0 ? 1f - (float)player.SystemCooldownRemaining / totalCd : 0f;
            DrawString(font, sysRect.Position + new Vector2(6f, 12f), $"SYS [F]: {player.Hull.ShipSystem}  CD", fontSize: 10, modulate: dim);
            DrawRect(new Rect2(sysRect.Position + new Vector2(sysRect.Size.X - 70f, 5f), new Vector2(60f, 6f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
            if (cdFrac > 0) DrawRect(new Rect2(sysRect.Position + new Vector2(sysRect.Size.X - 70f, 5f), new Vector2(60f * Math.Clamp(cdFrac, 0f, 1f), 6f)), cyan);
        }
        else
            DrawString(font, sysRect.Position + new Vector2(6f, 12f), $"SYS [F]: {player.Hull.ShipSystem}  READY", fontSize: 10, modulate: cyan);
        {
            // Slice 15: venting doubles EmergencyDamageControl repair
            // (Engine.cs: 0.04 vs 0.02/tick). Surface "DMG CTRL 2x" only
            // while venting with a damaged subsystem, right-aligned on
            // the subsystem line; subsystem entries stop 10px short of
            // it so the cue never overlaps bars or text.
            bool dmgCtrl2x = player.Venting && (player.EngineIntegrity < 1.0 || player.ReactorIntegrity < 1.0 || player.ShieldGenIntegrity < 1.0 || player.Turrets.Any(t => t.Hp < t.MaxHp));
            const string dmgCtrlText = "DMG CTRL 2\u00D7";
            float dmgCtrlW = dmgCtrl2x ? font.GetStringSize(dmgCtrlText, HorizontalAlignment.Left, -1, 10).X : 0f;
            float rightLimit = origin.X + panelW - 8f - (dmgCtrl2x ? dmgCtrlW + 10f : 0f);
            float sx = origin.X + 10f;
            if (player.EngineIntegrity < 1.0) { string t = player.EnginesDisabled ? "ENG OFFLINE" : $"ENG {player.EngineIntegrity * 100:0}%"; float tw = font.GetStringSize(t, HorizontalAlignment.Left, -1, 10).X; if (sx + tw <= rightLimit) { DrawString(font, new Vector2(sx, origin.Y + panelH - 12f), t, fontSize: 10, modulate: player.EnginesDisabled ? coral : amber); sx += tw + 10f; } }
            if (player.ReactorMaxHp > 0 && player.ReactorIntegrity < 1.0) { string t = player.ReactorDisabled ? "RCT OFFLINE" : $"RCT {player.ReactorIntegrity * 100:0}%"; float tw = font.GetStringSize(t, HorizontalAlignment.Left, -1, 10).X; if (sx + tw <= rightLimit) { DrawString(font, new Vector2(sx, origin.Y + panelH - 12f), t, fontSize: 10, modulate: player.ReactorDisabled ? coral : amber); sx += tw + 10f; } }
            if (player.ShieldGenMaxHp > 0 && player.ShieldGenIntegrity < 1.0) { string t = player.ShieldGenDisabled ? "SHD-G OFFLINE" : $"SHD-G {player.ShieldGenIntegrity * 100:0}%"; float tw = font.GetStringSize(t, HorizontalAlignment.Left, -1, 10).X; if (sx + tw <= rightLimit) DrawString(font, new Vector2(sx, origin.Y + panelH - 12f), t, fontSize: 10, modulate: player.ShieldGenDisabled ? coral : amber); }
            if (dmgCtrl2x) DrawString(font, new Vector2(origin.X + panelW - dmgCtrlW - 8f, origin.Y + panelH - 12f), dmgCtrlText, fontSize: 10, modulate: new Color(0.42f, 0.72f, 0.52f)); // muted emerald
        }
    }

    // Phase 80: diegetic incoming-missile warning pill, right above the
    // Player Status Console. Zero per-frame allocations (stack scan only).
    static bool IsInboundMissile(Projectile pr, CombatShip player)
        => pr.Active && pr.Team != player.Team && (pr.IsHoming || pr.Archetype == WeaponArchetype.MissileSalvo);

    // Nearest inbound missile within 260u of the player; also reports the count.
    static Projectile? NearestInboundMissile(CombatWorld w, CombatShip player, out int count)
    {
        Projectile? nearest = null;
        double best = double.MaxValue;
        count = 0;
        foreach (var pr in w.Projectiles)
        {
            if (!IsInboundMissile(pr, player)) continue;
            double dx = pr.X - player.X, dy = pr.Y - player.Y;
            double d2 = dx * dx + dy * dy;
            if (d2 > 260.0 * 260.0) continue;
            count++;
            if (d2 < best) { best = d2; nearest = pr; }
        }
        return nearest;
    }

    void DrawIncomingMissileWarning(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        if (NearestInboundMissile(w, player, out int count) == null) return;
        string text = $"⚠ MISSILE INBOUND ({count})";
        var font = ThemeDB.FallbackFont;
        float pulse = 0.825f + 0.175f * MathF.Sin((float)w.Tick * 0.4f); // alpha 0.65..1.0
        float panelW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X + 28f;
        // Right above the Player Status Console (300x154 at LeftWidth+16, Size.Y-154-32).
        var rect = new Rect2(new Vector2(LeftWidth + 16f, Size.Y - 154f - 32f - 26f), new Vector2(panelW, 20f));
        Color accent = new Color(1f, 0.55f, 0.25f); // coral/amber
        DrawRect(rect, new Color(accent, 0.25f * pulse));
        DrawRect(rect, new Color(accent, pulse), filled: false, width: 1.5f);
        DrawString(font, rect.Position + new Vector2(14f, 14f), text, fontSize: 13, modulate: new Color(accent, pulse));
    }

    // Visual Slice 37: sleek translucent top-left kill feed. Pure _Draw only.
    void DrawKillFeed()
    {
        if (fxKillFeed.Count == 0) return;
        var font = ThemeDB.FallbackFont;
        const float rowH = 22f;
        for (int i = 0; i < fxKillFeed.Count; i++)
        {
            var entry = fxKillFeed[i];
            float alpha = entry.Age > KillFeedLifetime - 1.0f ? Math.Clamp((KillFeedLifetime - entry.Age) / 1.0f, 0f, 1f) : 1f;
            // Phase 23: rich event tags; fall back to Team for legacy entries.
            string kind = string.IsNullOrEmpty(entry.Kind) ? (entry.Team == 1 ? "KILL" : "LOST") : entry.Kind;
            Color accent = kind switch { "KILL" => emerald, "LOST" => coral, "CAPSUNK" => new Color(1f, 0.85f, 0.28f), "CAPLOST" => new Color(1f, 0.38f, 0.34f), "OVL" => amber, "WING" => cyan, "QRF" => cyan, "WAVE" => coral, _ => pale };
            string text = kind switch
            {
                "CAPSUNK" => $"★ CAPITAL SUNK: {entry.Name}",
                "CAPLOST" => $"★ CAPITAL LOST: {entry.Name}",
                "KILL" => $"[KILL] {entry.Name} destroyed",
                "LOST" => $"[LOST] {entry.Name} destroyed",
                "OVL" => $"[OVL] {entry.Name} overloaded",
                "WING" => $"[WING] {entry.Name} launched",
                "QRF" => $"[QRF] {entry.Name} warped in",
                "WAVE" => $"[WAVE] {entry.Name} warped in",
                _ => $"[KILL] {entry.Name} destroyed",
            };
            float textW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X;
            var origin = new Vector2(LeftWidth + 16f, 68f + i * rowH); // Phase 23: clear of the left sidebar
            var rect = new Rect2(origin, new Vector2(textW + 16f, 18f));
            DrawRect(rect, new Color(0.043f, 0.075f, 0.133f, 0.72f * alpha));
            DrawRect(rect, new Color(accent, 0.85f * alpha), filled: false, width: 1f);
            DrawRect(new Rect2(origin, new Vector2(3f, 18f)), new Color(accent, 0.9f * alpha));
            DrawString(font, origin + new Vector2(8f, 13f), text, fontSize: 11, modulate: new Color(accent, alpha));
        }
    }

    // Slice 7: diegetic Tactical Log — last 4 notable events from
    // CombatWorld.Events. Fixed at LeftWidth+16, y=170: below the kill
    // feed (ends ~156) and above the roster's worst-case top (288 at
    // 720p), clear of the battle header / target console on the right.
    void DrawTacticalLog(CombatWorld w)
    {
        const float panelW = 344f, rowH = 16f;
        var font = ThemeDB.FallbackFont;
        // Collect newest-first, scanning backwards so only the tail is read.
        var picked = new (string Kind, string Detail)[4];
        int count = 0;
        string? lastPickedDetail = null;
        for (int i = w.Events.Count - 1; i >= 0 && count < 4; i--)
        {
            string kind = w.Events[i].Kind;
            string lk = kind.ToLowerInvariant();
            bool notable = lk is "subsystem_disabled" or "subsystem_repaired" or "break_off" or "emergency_retreat" or "reinforcementsarrived" or "overload" or "ram_impact"
                || lk.Contains("destroyed");
            // Skip consecutive duplicates (e.g. repeated break-off lines for
            // the same ship) so every visible line adds fresh information.
            if (notable && w.Events[i].Detail != lastPickedDetail)
            {
                picked[count++] = (kind, w.Events[i].Detail);
                lastPickedDetail = w.Events[i].Detail;
            }
        }
        if (count == 0) return;
        var origin = new Vector2(LeftWidth + 16f, 170f);
        var rect = new Rect2(origin, new Vector2(panelW, 14f + count * rowH + 4f));
        DrawRect(rect, new Color(0.043f, 0.075f, 0.133f, 0.55f));
        DrawRect(rect, new Color(HudBorder, 0.55f), filled: false, width: 1f);
        DrawString(font, origin + new Vector2(8f, 12f), "TACTICAL LOG", fontSize: 9, modulate: new Color(dim, 0.9f));
        for (int r = 0; r < count; r++)
        {
            var (kind, detail) = picked[count - 1 - r]; // oldest first, newest at bottom
            string lk = kind.ToLowerInvariant();
            // Team 0 = friendly loss (crimson/amber), Team 1 = enemy loss (emerald/steel-amber).
            int team = -1;
            foreach (var s in w.Ships) if (detail.Contains(s.Name, StringComparison.Ordinal)) { team = s.Team; break; }
            if (team < 0 && detail.Contains("Team 0")) team = 0;
            else if (team < 0 && detail.Contains("Team 1")) team = 1;
            Color col;
            if (lk == "subsystem_repaired") col = emerald;
            else if (lk == "reinforcementsarrived") col = team == 0 ? cyan : coral;
            else if (lk == "overload") col = amber;
            else if (lk == "break_off" || lk == "emergency_retreat") col = team == 0 ? amber : new Color(0.75f, 0.82f, 0.90f);
            else col = team == 0 ? new Color(1f, 0.38f, 0.34f) : emerald; // disabled / destroyed
            string text = detail;
            float maxW = panelW - 16f;
            while (text.Length > 1 && font.GetStringSize(text, HorizontalAlignment.Left, -1, 10).X > maxW) text = text[..^1];
            if (text != detail && text.Length > 1) text = text[..^1] + "…";
            DrawString(font, origin + new Vector2(8f, 28f + r * rowH), text, fontSize: 10, modulate: new Color(col, 0.92f));
        }
    }

    Rect2[] _lastWeaponSlotRects = Array.Empty<Rect2>();
    readonly (Rect2 Rect, FleetOrder Order)[] _lastOrderPillRects = new (Rect2, FleetOrder)[6];
    Rect2 _lastShieldFocusRect;
    Rect2 _lastSysBtnRect;
    Rect2 _lastAutofirePillRect;
    Rect2 _lastAutopilotPillRect;
    Rect2 _lastQrfPillRect;
    Rect2 _lastCombatSpeedPillRect;
    Rect2 _lastScorecardPillRect; // Phase 68: clickable [B] STATS pill
    Rect2 _lastRangePillRect; // Phase 78: clickable [N] RNG pill
    Rect2 _lastFreeCamPillRect;
    Rect2 _lastAarReturnBtnRect; // Phase 55: clickable [Return to System] button on the AAR banner
    Rect2 _lastAarRematchBtnRect; // Phase 60: skirmish AAR [Rematch]
    Rect2 _lastAarSetupBtnRect; // Phase 60: skirmish AAR [Change Setup]
    readonly List<(Rect2 Rect, int ShipId)> _lastRosterCardRects = new();

    // Shared geometry for the weapon strip so input hit-testing matches _Draw.
    Rect2 GetWeaponSlotRect(int index, int count, Vector2 viewSize)
    {
        const float slotW = 200f;
        float slotH = count >= 6 ? 20f : count == 5 ? 23f : 26f;
        float gap = count > 4 ? 2.5f : 4f;
        float x = LeftWidth + 16f + 300f + 12f;
        float bottom = viewSize.Y - 32f;
        float totalH = Math.Max(1, count) * slotH + Math.Max(0, Math.Max(1, count) - 1) * gap;
        float top = bottom - totalH;
        return new Rect2(new Vector2(x, top + index * (slotH + gap)), new Vector2(slotW, slotH));
    }

    void ToggleWeaponHoldFire(int index)
    {
        if (combatWorld == null || index < 0) return;
        var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || index >= player.Turrets.Length) return;
        var turret = player.Turrets[index];
        turret.HoldFire = !turret.HoldFire;
        SpawnFloater(player.X, player.Y, $"{turret.Def.Name}: {(turret.HoldFire ? "HOLD" : "AUTO")}", turret.HoldFire ? amber : emerald);
        QueueRedraw();
    }

    // Visual Slice 31: weapon hardpoint strip to the right of the Ship Status Console.
    // Pure _Draw calls only; no Control allocations.
    void DrawWeaponHardpointStrip(CanvasItem canvas, CombatWorld world, Vector2 viewSize)
    {
        var player = world.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null || player.Turrets.Length == 0) { _lastWeaponSlotRects = Array.Empty<Rect2>(); _lastAutofirePillRect = default; return; }
        const float slotW = 200f;
        float slotH = player.Turrets.Length >= 6 ? 20f : player.Turrets.Length == 5 ? 23f : 26f;
        float gap = player.Turrets.Length > 4 ? 2.5f : 4f;
        float x = LeftWidth + 16f + 300f + 12f; // 12px gap right of the 300px console
        float bottom = viewSize.Y - 32f; // bottom-aligned with the console
        float totalH = player.Turrets.Length * slotH + Math.Max(0, player.Turrets.Length - 1) * gap;
        float top = bottom - totalH;
        _lastWeaponSlotRects = new Rect2[player.Turrets.Length];
        for (int i = 0; i < player.Turrets.Length; i++) _lastWeaponSlotRects[i] = GetWeaponSlotRect(i, player.Turrets.Length, viewSize);
        var font = ThemeDB.FallbackFont;
        bool fluxBlocked = player.IsOverloaded || player.Venting;
        // Autofire indicator pill above the strip.
        {
            var pill = new Rect2(new Vector2(x, top - 20f), new Vector2(64f, 16f));
            _lastAutofirePillRect = pill;
            Color pillCol = _combatAutofire ? emerald : amber;
            canvas.DrawRect(pill, new Color(pillCol, 0.25f));
            canvas.DrawRect(pill, pillCol, filled: false, width: 1f);
            string pillText = _combatAutofire ? "[AUTO]" : "MANUAL";
            float pw = font.GetStringSize(pillText, HorizontalAlignment.Left, -1, 9).X;
            canvas.DrawString(font, pill.Position + new Vector2((pill.Size.X - pw) / 2f, 12f), pillText, fontSize: 9, modulate: pillCol);

            // Clickable [P] AI Pilot toggle pill to the right of QRF/Autofire
            var apPill = new Rect2(new Vector2(x + 166f, top - 20f), new Vector2(76f, 16f));
            _lastAutopilotPillRect = apPill;
            Color apCol = _combatPlayerAutopilot ? cyan : new Color(0.55f, 0.65f, 0.78f);
            canvas.DrawRect(apPill, new Color(apCol, _combatPlayerAutopilot ? 0.28f : 0.14f));
            canvas.DrawRect(apPill, apCol, filled: false, width: 1f);
            string apText = _combatPlayerAutopilot ? "[P] AI PILOT" : "[P] MANUAL";
            float apw = font.GetStringSize(apText, HorizontalAlignment.Left, -1, 9).X;
            canvas.DrawString(font, apPill.Position + new Vector2((apPill.Size.X - apw) / 2f, 12f), apText, fontSize: 9, modulate: apCol);
        }
        for (int i = 0; i < player.Turrets.Length; i++)
        {
            var turret = player.Turrets[i];
            var origin = new Vector2(x, top + i * (slotH + gap));
            var rect = new Rect2(origin, new Vector2(slotW, slotH));
            canvas.DrawRect(rect, turret.HoldFire ? new Color(0.043f, 0.075f, 0.133f, 0.6f) : HudPanelBg);
            bool hovered = rect.HasPoint(GetViewport().GetMousePosition());
            canvas.DrawRect(rect, hovered ? cyan : turret.HoldFire ? new Color(0.45f, 0.5f, 0.55f, 0.9f) : HudBorder, filled: false, width: hovered ? 2f : 1f);
            // [F1]..[F6] index badge, vertically centered in the slot.
            const float fBadgeW = 24f;
            var fBadgeRect = new Rect2(origin + new Vector2(slotW - 28f, (slotH - 10f) / 2f), new Vector2(fBadgeW, 10f));
            canvas.DrawRect(fBadgeRect, new Color(turret.HoldFire ? amber : cyan, 0.25f));
            canvas.DrawRect(fBadgeRect, turret.HoldFire ? amber : cyan, filled: false, width: 1f);
            string idxText = $"F{i + 1}";
            float idxW = font.GetStringSize(idxText, HorizontalAlignment.Left, -1, 8).X;
            canvas.DrawString(font, fBadgeRect.Position + new Vector2((fBadgeRect.Size.X - idxW) / 2f, 8f), idxText, fontSize: 8, modulate: turret.HoldFire ? amber : cyan);
            // Archetype/role badge.
            string badge;
            Color badgeCol;
            if (turret.Def.WeaponKind == "pd") { badge = "PD"; badgeCol = new Color(1f, 0.7f, 0.25f); }
            else switch (turret.Def.Archetype)
            {
                case WeaponArchetype.Railgun: badge = "RAIL"; badgeCol = new Color(1f, 0.85f, 0.3f); break;
                case WeaponArchetype.BeamLance: badge = "BEAM"; badgeCol = new Color(0.65f, 0.45f, 1f); break;
                case WeaponArchetype.MissileSalvo: badge = "MSL"; badgeCol = new Color(1f, 0.35f, 0.15f); break;
                case WeaponArchetype.PulseLaser: badge = "PLS"; badgeCol = cyan; break;
                case WeaponArchetype.PlasmaCannon: badge = "PLS"; badgeCol = new Color(0.75f, 0.45f, 1f); break;
                case WeaponArchetype.FlakCannon: badge = "FLK"; badgeCol = new Color(1f, 0.7f, 0.25f); break;
                case WeaponArchetype.IonDisruptor: badge = "ION"; badgeCol = new Color(0.486f, 0.55f, 1f); break; // #7c8cff
                default: badge = "AUTO"; badgeCol = new Color(1f, 0.85f, 0.3f); break;
            }
            var badgeRect = new Rect2(origin + new Vector2(4f, (slotH - 14f) / 2f), new Vector2(30f, 14f));
            canvas.DrawRect(badgeRect, new Color(badgeCol, 0.85f));
            float badgeTextW = font.GetStringSize(badge, HorizontalAlignment.Left, -1, 9).X;
            canvas.DrawString(font, badgeRect.Position + new Vector2((badgeRect.Size.X - badgeTextW) / 2f, 11f), badge, fontSize: 9, modulate: new Color(0.05f, 0.07f, 0.12f));
            // Flux/shot or range readout at the right edge (measured first so the
            // name truncation can reserve its width and never overlap it).
            string readout = turret.Disabled ? "[OFFLINE]" : turret.HoldFire ? "HOLD" : turret.Def.BeamDurationTicks > 0 ? $"{turret.Def.Range:0}u" : $"{turret.Def.Damage:0} dmg";
            float statW = font.GetStringSize(readout, HorizontalAlignment.Left, -1, 9).X;
            float statX = fBadgeRect.Position.X - statW - 6f;
            float nameMaxW = slotW - 38f - (fBadgeW + statW + 16f);
            string name = turret.Def.Name;
            while (name.Length > 1 && font.GetStringSize(name, HorizontalAlignment.Left, -1, 10).X > nameMaxW)
                name = name[..^1];
            if (name != turret.Def.Name && name.Length > 1) name = name[..^1] + "…";
            canvas.DrawString(font, origin + new Vector2(38f, slotH * 0.5f + 3.5f), name, fontSize: 10, modulate: turret.Disabled ? new Color(0.55f, 0.5f, 0.5f) : pale);
            canvas.DrawString(font, new Vector2(statX, origin.Y + slotH * 0.5f + 3.5f), readout, fontSize: 9, modulate: turret.Disabled ? new Color(0.85f, 0.35f, 0.3f) : turret.HoldFire ? amber : dim);
            // Reload bar along the bottom edge.
            float frac = turret.Cooldown <= 0 ? 1f
                : turret.Def.CooldownTicks > 0 ? (float)Math.Clamp(1.0 - (double)turret.Cooldown / turret.Def.CooldownTicks, 0.0, 1.0) : 1f;
            var barPos = origin + new Vector2(4f, slotH - 4f);
            float barW = slotW - 8f;
            canvas.DrawRect(new Rect2(barPos, new Vector2(barW, 3f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
            if (!turret.Disabled && !turret.HoldFire && frac > 0)
            {
                Color fill = fluxBlocked ? new Color(0.7f, 0.2f, 0.15f, 0.6f) : badgeCol;
                canvas.DrawRect(new Rect2(barPos, new Vector2(barW * frac, 3f)), fill);
            }
            // Phase 61: hover tooltip card above the strip. Pure _Draw only.
            if (hovered)
            {
                var hp = turret.Def;
                // Phase W8: lifted 22px (top-56 -> top-78) so the tooltip's
                // bottom edge (top-30) clears the [AUTO]/[R] QRF pills
                // (top-20..top-4) by 10px for both 4- and 6-slot strips.
                var tip = new Rect2(new Vector2(x, top - 78f), new Vector2(220f, 48f));
                canvas.DrawRect(tip, HudPanelBg);
                canvas.DrawRect(tip, cyan, filled: false, width: 1f);
                canvas.DrawString(font, tip.Position + new Vector2(8f, 14f), $"{hp.Name}  [{hp.DamageType}]", fontSize: 10, modulate: pale);
                canvas.DrawString(font, tip.Position + new Vector2(8f, 27f), $"DMG {hp.Damage:0}×{hp.BurstCount} · RNG {hp.Range:0}u · CD {hp.CooldownTicks / 30.0:0.0}s · FLUX {hp.Damage * 0.55:0}", fontSize: 9, modulate: dim);
                canvas.DrawString(font, tip.Position + new Vector2(8f, 40f), $"Click or [F{i + 1}] to toggle HOLD-FIRE", fontSize: 9, modulate: turret.HoldFire ? amber : emerald);
            }
        }
    }

    // Phase 47: clickable [R] QRF pill beside the [AUTO] pill above the
    // Weapon Hardpoint Strip, so it never collides with the Battle Header,
    // Kill Feed, or Target Info Console.
    void DrawReinforcementStatus(CombatWorld w)
    {
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) { _lastQrfPillRect = default; return; }
        float slotH = player.Turrets.Length >= 6 ? 20f : player.Turrets.Length == 5 ? 23f : 26f;
        float gap = player.Turrets.Length > 4 ? 2.5f : 4f;
        float x = LeftWidth + 16f + 300f + 12f;
        float bottom = Size.Y - 32f;
        float totalH = player.Turrets.Length * slotH + Math.Max(0, player.Turrets.Length - 1) * gap;
        float top = bottom - totalH;
        ReinforcementWave? pending = w.Reinforcements.Where(r => !r.Deployed).OrderBy(r => r.ArrivalTick).FirstOrDefault();
        string text; Color accent; bool pulsing = false;
        if (pending != null)
        {
            double secs = Math.Max(0.0, (pending.ArrivalTick - w.Tick) * CombatWorld.Dt);
            if (pending.Team == 0) { text = $"QRF IN {secs:0.0}s"; accent = mint; pulsing = true; }
            else { text = $"⚠ HOSTILE WAVE IN {secs:0.0}s"; accent = coral; pulsing = true; }
        }
        else if (!w.Team0QrfCalled) { text = "[R] QRF READY"; accent = cyan; }
        else { text = "QRF DEPLOYED"; accent = dim; }
        var font = ThemeDB.FallbackFont;
        float pillW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 10).X + 16f;
        var pill = new Rect2(new Vector2(x + 72f, top - 20f), new Vector2(pillW, 16f));
        _lastQrfPillRect = pill;
        float pulse = pulsing ? 0.6f + 0.4f * MathF.Sin((float)Time.GetTicksMsec() * 0.012f) : 1f;
        bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
        DrawRect(pill, new Color(accent, (hovered ? 0.35f : 0.22f) * pulse));
        DrawRect(pill, new Color(accent, pulse), filled: false, width: hovered ? 2f : 1f);
        float tw = font.GetStringSize(text, HorizontalAlignment.Left, -1, 10).X;
        DrawString(font, pill.Position + new Vector2((pill.Size.X - tw) / 2f, 12f), text, fontSize: 10, modulate: new Color(accent, pulse));
    }

    void TryCallPlayerQrfFromHud()
    {
        if (combatWorld == null) return;
        if (!CombatEngine.TryCallPlayerQrf(combatWorld)) return;
        var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        if (player != null) SpawnFloater(player.X, player.Y, "QRF INBOUND!", cyan);
        QueueRedraw();
    }

    // Visual Slice 22: top-right target info console for the nearest hostile.
    void DrawTargetBar(CanvasItem canvas, Vector2 pos, float width, float frac, Color fill, string label, string readout)
    {
        var font = ThemeDB.FallbackFont;
        canvas.DrawString(font, pos, label, fontSize: 10, modulate: dim);
        float barX = pos.X + 52f;
        float barW = width - 52f - 58f;
        Vector2 barPos = new(barX, pos.Y - 3f);
        canvas.DrawRect(new Rect2(barPos, new Vector2(barW, 6f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
        if (barW > 0 && frac > 0) canvas.DrawRect(new Rect2(barPos, new Vector2(barW * Math.Clamp(frac, 0f, 1f), 6f)), fill);
        canvas.DrawRect(new Rect2(barPos, new Vector2(barW, 6f)), HudBorder, filled: false, width: 1f);
        canvas.DrawString(font, new Vector2(barX + barW + 6f, pos.Y), readout, fontSize: 10, modulate: pale);
    }

    void DrawTargetInfoConsole(CanvasItem canvas, CombatWorld world, Vector2 viewSize)
    {
        var player = world.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        if (player == null) return;
        CombatShip? target = null;
        double best = double.MaxValue;
        bool locked = false;
        if (player.LockedTargetId is int lid)
        {
            var lt = world.Ships.FirstOrDefault(s => s.Id == lid && s.Alive && !s.Retreated && s.Team != player.Team);
            if (lt != null) { target = lt; locked = true; best = Math.Sqrt((lt.X - player.X) * (lt.X - player.X) + (lt.Y - player.Y) * (lt.Y - player.Y)); }
        }
        if (target == null)
        {
            foreach (var s in world.Ships)
            {
                if (!s.Alive || s.Retreated || s.Team == player.Team) continue;
                double dx = s.X - player.X, dy = s.Y - player.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < best) { best = d; target = s; }
            }
        }
        if (target == null) return;
        const float panelW = 240f, panelH = 170f; // +14px for the Phase 83 role/DPS telemetry row
        var origin = new Vector2(viewSize.X - ActiveRightWidth - panelW - 16f, 72f);
        var rect = new Rect2(origin, new Vector2(panelW, panelH));
        canvas.DrawRect(rect, HudPanelBg);
        canvas.DrawRect(rect, coral, filled: false, width: 1f);
        var font = ThemeDB.FallbackFont;
        var thumb = new Rect2(origin + new Vector2(8f, 8f), new Vector2(32f, 32f));
        canvas.DrawRect(thumb, new Color(0.09f, 0.14f, 0.22f, 0.95f));
        canvas.DrawRect(thumb, coral, filled: false, width: 1f);
        if (SpriteBank.Get(SpriteBank.HullSpriteName(target.Hull.Id)) is Texture2D tex)
            SpriteBank.DrawCentered(canvas, tex, thumb.GetCenter(), 0f, 32f);
        // Phase 61: front/rear shield hemisphere arcs wrapping the thumbnail,
        // mirroring DrawShipStatusConsole (cyan top/front, violet bottom/rear).
        if (target.Hull.MaxShield > 0)
        {
            double frontCap = CombatEngine.FrontShieldCap(target);
            double rearCap = CombatEngine.RearShieldCap(target);
            float frontFrac = frontCap > 0 ? (float)Math.Clamp(target.FrontShield / frontCap, 0.0, 1.0) : 0f;
            float rearFrac = rearCap > 0 ? (float)Math.Clamp(target.RearShield / rearCap, 0.0, 1.0) : 0f;
            canvas.DrawArc(thumb.GetCenter(), 20f, -MathF.PI, 0f, 16, new Color(cyan, 0.25f + 0.75f * frontFrac), 1.5f + 2f * frontFrac, true);
            canvas.DrawArc(thumb.GetCenter(), 20f, 0f, MathF.PI, 16, new Color(violet, 0.25f + 0.75f * rearFrac), 1.5f + 2f * rearFrac, true);
        }
        canvas.DrawString(font, origin + new Vector2(48f, 20f), target.Name, fontSize: 12, modulate: pale);
        canvas.DrawString(font, origin + new Vector2(48f, 34f), target.Hull.DisplayName, fontSize: 10, modulate: dim);
        if (locked)
        {
            var lockRect = new Rect2(origin + new Vector2(48f, 38f), new Vector2(52f, 14f));
            canvas.DrawRect(lockRect, new Color(cyan, 0.25f));
            canvas.DrawRect(lockRect, cyan, filled: false, width: 1f);
            canvas.DrawString(font, lockRect.Position + new Vector2(6f, 11f), "LOCKED", fontSize: 9, modulate: cyan);
        }
        string distText = $"{best:0}u";
        float distW = font.GetStringSize(distText, HorizontalAlignment.Left, -1, 10).X;
        canvas.DrawString(font, origin + new Vector2(panelW - distW - 8f, 20f), distText, fontSize: 10, modulate: coral);
        float y = origin.Y + 54f;
        double shieldFrac = target.Hull.MaxShield > 0 ? Math.Clamp((target.FrontShield + target.RearShield) / target.Hull.MaxShield, 0.0, 1.0) : 0.0;
        DrawTargetBar(canvas, new Vector2(origin.X + 10f, y), panelW - 20f, (float)shieldFrac, new Color(0.36f, 0.78f, 1f), "SHIELD", $"{target.FrontShield + target.RearShield:0}/{target.Hull.MaxShield:0}");
        y += 14f;
        double armorFrac = target.Hull.MaxArmor > 0 ? Math.Clamp(target.Armor / target.Hull.MaxArmor, 0.0, 1.0) : 0.0;
        DrawTargetBar(canvas, new Vector2(origin.X + 10f, y), panelW - 20f, (float)armorFrac, new Color(1f, 0.78f, 0.25f), "ARMOR", $"{target.Armor:0}/{target.Hull.MaxArmor:0}");
        y += 14f;
        DrawArmorQuadrants(canvas, new Vector2(origin.X + 10f, y - 8f), panelW - 20f, target);
        y += 14f;
        double hullFrac = target.Hull.MaxHull > 0 ? Math.Clamp(target.HullHp / target.Hull.MaxHull, 0.0, 1.0) : 0.0;
        Color hullCol = hullFrac > 0.60 ? emerald : hullFrac >= 0.30 ? amber : coral;
        DrawTargetBar(canvas, new Vector2(origin.X + 10f, y), panelW - 20f, (float)hullFrac, hullCol, "HULL", $"{target.HullHp:0}/{target.Hull.MaxHull:0}");
        y += 14f;
        float barX = origin.X + 62f, barW = panelW - 20f - 52f - 58f;
        canvas.DrawString(font, new Vector2(origin.X + 10f, y), "FLUX", fontSize: 10, modulate: dim);
        var barPos = new Vector2(barX, y - 3f);
        canvas.DrawRect(new Rect2(barPos, new Vector2(barW, 6f)), new Color(0.09f, 0.14f, 0.22f, 0.95f));
        if (target.Hull.MaxFlux > 0)
        {
            float hardFrac = (float)Math.Clamp(target.HardFlux / target.Hull.MaxFlux, 0.0, 1.0);
            float softFrac = (float)Math.Clamp(target.SoftFlux / target.Hull.MaxFlux, 0.0, 1.0);
            if (hardFrac > 0) canvas.DrawRect(new Rect2(barPos, new Vector2(barW * hardFrac, 6f)), new Color(1f, 0.45f, 0.2f));
            if (softFrac > 0) canvas.DrawRect(new Rect2(barPos + new Vector2(barW * hardFrac, 0), new Vector2(barW * softFrac, 6f)), cyan);
        }
        canvas.DrawRect(new Rect2(barPos, new Vector2(barW, 6f)), HudBorder, filled: false, width: 1f);
        canvas.DrawString(font, new Vector2(barX + barW + 6f, y), $"{target.TotalFlux:0}/{target.Hull.MaxFlux:0}", fontSize: 10, modulate: pale);
        string sysText = target.Hull.ShipSystem == ShipSystemKind.None ? "SYS: NONE" : target.IsSystemActive ? $"SYS: {target.Hull.ShipSystem}  ACTIVE" : $"SYS: {target.Hull.ShipSystem}";
        {
            float sx = origin.X + 10f;
            if (target.EngineIntegrity < 1.0) { string t = target.EnginesDisabled ? "ENG OFFLINE" : $"ENG {target.EngineIntegrity * 100:0}%"; canvas.DrawString(font, new Vector2(sx, origin.Y + panelH - 38f), t, fontSize: 10, modulate: target.EnginesDisabled ? coral : amber); sx += font.GetStringSize(t, HorizontalAlignment.Left, -1, 10).X + 10f; }
            if (target.ReactorMaxHp > 0 && target.ReactorIntegrity < 1.0) { string t = target.ReactorDisabled ? "RCT OFFLINE" : $"RCT {target.ReactorIntegrity * 100:0}%"; canvas.DrawString(font, new Vector2(sx, origin.Y + panelH - 38f), t, fontSize: 10, modulate: target.ReactorDisabled ? coral : amber); sx += font.GetStringSize(t, HorizontalAlignment.Left, -1, 10).X + 10f; }
            if (target.ShieldGenMaxHp > 0 && target.ShieldGenIntegrity < 1.0) { string t = target.ShieldGenDisabled ? "SHD-G OFFLINE" : $"SHD-G {target.ShieldGenIntegrity * 100:0}%"; canvas.DrawString(font, new Vector2(sx, origin.Y + panelH - 38f), t, fontSize: 10, modulate: target.ShieldGenDisabled ? coral : amber); }
        }
        canvas.DrawString(font, origin + new Vector2(10f, panelH - 24f), sysText, fontSize: 10, modulate: target.IsSystemActive ? amber : dim);
        // Phase 83: role + fitted-DPS telemetry on its own bottom row, with
        // right-aligned status/flank tags kept clear of the left-hand text.
        double dps = target.Hull.Hardpoints.Sum(hp => hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks)));
        string telemetry = $"{target.Hull.Role.ToUpperInvariant()} · {target.Hull.Mass:0}t · {dps:0} DPS";
        float telemetryW = font.GetStringSize(telemetry, HorizontalAlignment.Left, -1, 10).X;
        float telemetryRight = origin.X + 10f + telemetryW;
        canvas.DrawString(font, origin + new Vector2(10f, panelH - 10f), telemetry, fontSize: 10, modulate: amber);
        string? statusBadge = target.IsCrippled ? "CRIPPLED" : target.IsOverloaded ? "OVERLOADED" : target.Venting ? "VENTING" : null;
        Color statusCol = target.IsCrippled || target.IsOverloaded ? coral : cyan;
        if (target.IsOverloaded) statusCol = new Color(coral, 0.65f + 0.35f * (0.5f + 0.5f * MathF.Sin((float)world.Tick * 0.4f)));
        bool flanked = player.Alive && target.Team != player.Team && CombatEngine.IsInRearFlankArc(player, target);
        float cursorRight = origin.X + panelW - 10f; // right edge for the next tag
        if (flanked)
        {
            const string flankText = "FLANK +25%";
            float fw = font.GetStringSize(flankText, HorizontalAlignment.Left, -1, 10).X;
            var pill = new Rect2(new Vector2(cursorRight - fw - 12f, origin.Y + panelH - 20f), new Vector2(fw + 12f, 14f));
            canvas.DrawRect(pill, new Color(emerald, 0.25f));
            canvas.DrawRect(pill, emerald, filled: false, width: 1f);
            canvas.DrawString(font, pill.Position + new Vector2(6f, 11f), flankText, fontSize: 10, modulate: emerald);
            cursorRight = pill.Position.X - 8f;
        }
        // Phase W8: HEAVY ARMOR tactical indicator. Suppressed when a
        // FLANK +25% / OVERLOADED tag occupies the right slot, and never
        // drawn over the left-hand telemetry text.
        bool heavyArmor = target.Hull.Mass >= 400 && target.Armor > target.Hull.MaxArmor * 0.40;
        if (heavyArmor && !flanked && !target.IsOverloaded)
        {
            const string heavyText = "HEAVY ARMOR";
            float hw = font.GetStringSize(heavyText, HorizontalAlignment.Left, -1, 10).X;
            if (cursorRight - hw - 12f >= telemetryRight + 6f)
            {
                var pill = new Rect2(new Vector2(cursorRight - hw - 12f, origin.Y + panelH - 20f), new Vector2(hw + 12f, 14f));
                canvas.DrawRect(pill, new Color(amber, 0.25f));
                canvas.DrawRect(pill, amber, filled: false, width: 1f);
                canvas.DrawString(font, pill.Position + new Vector2(6f, 11f), heavyText, fontSize: 10, modulate: amber);
                cursorRight = pill.Position.X - 8f;
            }
        }
        if (statusBadge != null)
        {
            float bw = font.GetStringSize(statusBadge, HorizontalAlignment.Left, -1, 10).X;
            if (cursorRight - bw >= telemetryRight + 6f) // never overlap the telemetry text
                canvas.DrawString(font, new Vector2(cursorRight - bw, origin.Y + panelH - 8f), statusBadge, fontSize: 10, modulate: statusCol);
        }
    }

    // Visual Slice 19: friendly fleet roster, stacked above the Ship Status Console.
    void DrawFriendlyFleetRoster(CanvasItem canvas, CombatWorld world, Vector2 viewSize)
    {
        const float cardW = 188f, cardH = 34f, gap = 4f;
        var friendly = world.Ships
            .Where(s => s.Team == 0 && s.Alive && !s.Retreated)
            .OrderByDescending(s => s.IsPlayerControlled).ThenBy(s => s.Id)
            .ToList();
        _lastRosterCardRects.Clear();
        if (friendly.Count == 0) return;
        int shown = Math.Min(6, friendly.Count);
        int remaining = friendly.Count - shown;
        float footerH = remaining > 0 ? 14f : 0f;
        float totalH = shown * cardH + Math.Max(0, shown - 1) * gap + footerH;
        // Bottom-anchored just above the Ship Status Console (154px tall, 32px margin).
        float bottom = viewSize.Y - 154f - 32f - 8f;
        float top = bottom - totalH;
        var font = ThemeDB.FallbackFont;
        float x = LeftWidth + 16f;
        for (int i = 0; i < shown; i++)
        {
            var ship = friendly[i];
            var origin = new Vector2(x, top + i * (cardH + gap));
            var rect = new Rect2(origin, new Vector2(cardW, cardH));
            _lastRosterCardRects.Add((rect, ship.Id));
            bool rosterHovered = !ship.IsPlayerControlled && rect.HasPoint(GetViewport().GetMousePosition());
            canvas.DrawRect(rect, new Color(0.043f, 0.075f, 0.133f, 0.88f));
            canvas.DrawRect(rect, rosterHovered ? new Color(cyan, 0.9f) : ship.IsPlayerControlled ? cyan : HudBorder, filled: false, width: rosterHovered ? 2f : 1f);
            var thumb = new Rect2(origin + new Vector2(4f, 5f), new Vector2(24f, 24f));
            canvas.DrawRect(thumb, new Color(0.09f, 0.14f, 0.22f, 0.95f));
            if (SpriteBank.Get(SpriteBank.HullSpriteName(ship.Hull.Id)) is Texture2D tex)
                SpriteBank.DrawCentered(canvas, tex, thumb.GetCenter(), 0f, 24f);
            string tag = ship.IsPlayerControlled ? "FLAG" : ship.Order switch
            {
                FleetOrder.Attack => "ATK", FleetOrder.Escort => "ESC", FleetOrder.Flank => "FLK",
                FleetOrder.Intercept => "INT", FleetOrder.Retreat => "RET", _ => "HLD",
            };
            Color tagCol = pale;
            if (ship.IsOverloaded) { tag = "OVL"; tagCol = coral; }
            else if (ship.Venting) { tag = "VNT"; tagCol = cyan; }
            float tagW = font.GetStringSize(tag, HorizontalAlignment.Left, -1, 10).X;
            // Slice 16: prioritized offline-subsystem alert pill, laid out
            // right-to-left between the class tag and the order/status tag
            // so it never overlaps the name, class tag, or ATK/VNT/FLAG.
            string? alert = ship.EnginesDisabled ? "ENG!" : ship.ReactorDisabled ? "RCT!" : ship.ShieldGenDisabled ? "SHD!"
                : ship.Turrets.Any(t => t.Disabled && t.Def.WeaponKind != "pd") ? "WPN!" : null;
            Color alertCol = alert is "ENG!" or "SHD!" ? new Color(0.85f, 0.35f, 0.30f) : new Color(1f, 0.78f, 0.25f); // muted crimson / amber
            float alertW = alert != null ? font.GetStringSize(alert, HorizontalAlignment.Left, -1, 9).X + 8f : 0f;
            // Phase W13: muted 3-letter class tag beside the name, reserving its
            // width (plus gaps) so the truncated name can never reach the
            // right-aligned order/status tag.
            string classTag = ScorecardClassTag(ship.Hull.Role);
            float classTagW = font.GetStringSize(classTag, HorizontalAlignment.Left, -1, 10).X;
            float nameMaxW = cardW - 32f - classTagW - tagW - 18f - (alert != null ? alertW + 6f : 0f);
            string name = ship.Name;
            while (name.Length > 1 && font.GetStringSize(name, HorizontalAlignment.Left, -1, 10).X > nameMaxW)
                name = name[..^1];
            if (name != ship.Name && name.Length > 1) name = name[..^1] + "…";
            canvas.DrawString(font, origin + new Vector2(32f, 13f), name, fontSize: 10, modulate: pale);
            float nameW = font.GetStringSize(name, HorizontalAlignment.Left, -1, 10).X;
            canvas.DrawString(font, origin + new Vector2(32f + nameW + 4f, 13f), classTag, fontSize: 10, modulate: dim);
            if (alert != null)
            {
                var alertRect = new Rect2(new Vector2(cardW - tagW - 6f - alertW - 6f, origin.Y + 4f), new Vector2(alertW, 12f));
                canvas.DrawRect(alertRect, new Color(alertCol, 0.9f));
                float alertTextW = font.GetStringSize(alert, HorizontalAlignment.Left, -1, 9).X;
                canvas.DrawString(font, alertRect.Position + new Vector2((alertRect.Size.X - alertTextW) / 2f, 9f), alert, fontSize: 9, modulate: new Color(0.05f, 0.07f, 0.12f));
            }
            canvas.DrawString(font, origin + new Vector2(cardW - tagW - 6f, 13f), tag, fontSize: 10, modulate: tagCol);
            float barX = origin.X + 32f, barW = cardW - 38f;
            double hullFrac = ship.Hull.MaxHull > 0 ? Math.Clamp(ship.HullHp / ship.Hull.MaxHull, 0.0, 1.0) : 0.0;
            Color hullCol = hullFrac > 0.60 ? emerald : hullFrac >= 0.30 ? amber : coral;
            var hullBar = new Rect2(new Vector2(barX, origin.Y + 18f), new Vector2(barW, 3f));
            canvas.DrawRect(hullBar, new Color(0.09f, 0.14f, 0.22f, 0.95f));
            if (hullFrac > 0) canvas.DrawRect(new Rect2(hullBar.Position, new Vector2(barW * (float)hullFrac, 3f)), hullCol);
            double fluxFrac = ship.Hull.MaxFlux > 0 ? Math.Clamp(ship.TotalFlux / ship.Hull.MaxFlux, 0.0, 1.0) : 0.0;
            var fluxBar = new Rect2(new Vector2(barX, origin.Y + 25f), new Vector2(barW, 3f));
            canvas.DrawRect(fluxBar, new Color(0.09f, 0.14f, 0.22f, 0.95f));
            if (fluxFrac > 0) canvas.DrawRect(new Rect2(fluxBar.Position, new Vector2(barW * (float)fluxFrac, 3f)), fluxFrac >= 0.80 ? new Color(1f, 0.7f, 0.25f) : cyan);
        }
        if (remaining > 0)
            canvas.DrawString(font, new Vector2(x + 4f, bottom - 2f), $"+{remaining} more", fontSize: 10, modulate: dim);
    }

    void DrawRadarMinimap(CombatWorld w)
    {
        const float size = 160f;
        var origin = new Vector2(Size.X - ActiveRightWidth - size - 16f, Size.Y - size - 32f);
        var rect = new Rect2(origin, new Vector2(size, size));
        DrawRect(rect, HudPanelBg);
        DrawRect(rect, HudBorder, filled: false, width: 1f);
        var center = rect.GetCenter();
        float scale = w.BoundaryRadius > 0 ? 76f / (float)w.BoundaryRadius : 0f;
        foreach (float fr in new[] { 1f / 3f, 2f / 3f, 1f })
            DrawArc(center, 76f * fr, 0, MathF.Tau, 48, new Color(cyan, 0.25f), 1f, true);
        DrawLine(center + new Vector2(-76f, 0), center + new Vector2(76f, 0), new Color(cyan, 0.18f), 1f, true);
        DrawLine(center + new Vector2(0, -76f), center + new Vector2(0, 76f), new Color(cyan, 0.18f), 1f, true);
        Vector2 tl = (new Vector2(LeftWidth, 0) - Center) / combatZoom + combatCamPos;
        Vector2 br = (new Vector2(Size.X - ActiveRightWidth, Size.Y) - Center) / combatZoom + combatCamPos;
        Vector2 vTl = center + new Vector2((float)tl.X, (float)tl.Y) * scale;
        Vector2 vBr = center + new Vector2((float)br.X, (float)br.Y) * scale;
        DrawRect(new Rect2(vTl, vBr - vTl), new Color(cyan, 0.35f), filled: false, width: 1f);
        var player = w.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
        foreach (var obs in w.Obstacles)
        {
            if (obs.Destroyed) continue;
            Vector2 p = center + new Vector2((float)obs.X, (float)obs.Y) * scale;
            if (p.DistanceTo(center) > 76f) p = center + (p - center).Normalized() * 76f;
            DrawCircle(p, Math.Max(2f, (float)obs.Radius * scale), new Color(0.45f, 0.52f, 0.62f, 0.45f));
        }
        // Slice 16: active drifting wrecks as tiny dim dark-grey × markers,
        // drawn under live ships so fallen hulls stay unobtrusive.
        foreach (var wreck in fxWrecks)
        {
            if (wreck.Age >= wreck.Life) continue;
            Vector2 wp = center + new Vector2((float)wreck.X, (float)wreck.Y) * scale;
            if (wp.DistanceTo(center) > 76f) wp = center + (wp - center).Normalized() * 76f;
            var xCol = new Color(0.35f, 0.35f, 0.38f, 0.7f);
            DrawLine(wp - new Vector2(2.5f, 2.5f), wp + new Vector2(2.5f, 2.5f), xCol, 1f, true);
            DrawLine(wp + new Vector2(-2.5f, 2.5f), wp + new Vector2(2.5f, -2.5f), xCol, 1f, true);
        }
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated) continue;
            Vector2 p = center + new Vector2((float)s.X, (float)s.Y) * scale;
            if (p.DistanceTo(center) > 76f) p = center + (p - center).Normalized() * 76f;
            if (s.IsPlayerControlled)
            {
                var fwd = new Vector2((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
                var perp = new Vector2(-fwd.Y, fwd.X);
                var tri = new Vector2[] { p + fwd * 7f, p - fwd * 5f + perp * 4.5f, p - fwd * 5f - perp * 4.5f };
                DrawColoredPolygon(tri, new Color(0.85f, 0.98f, 1f));
                DrawPolyline([tri[0], tri[1], tri[2], tri[0]], new Color(0.36f, 0.78f, 1f), 1.2f, true);
            }
            else if (s.Hull.Role is "carrier" or "cruiser")
            {
                // Phase W6: capital anchor — bold 4.5px diamond + bright outer ring.
                Color col = s.Team == 0 ? emerald : coral;
                var dia = new Vector2[] { p + new Vector2(0, -4.5f), p + new Vector2(4.5f, 0), p + new Vector2(0, 4.5f), p + new Vector2(-4.5f, 0), p + new Vector2(0, -4.5f) };
                DrawColoredPolygon(dia, new Color(col, 0.85f));
                DrawPolyline(dia, col, 1.6f, true);
                DrawArc(p, 6.5f, 0, MathF.Tau, 20, new Color(col, 0.9f), 1.4f, true);
                DrawCircle(p, 1.5f, col);
            }
            else if (s.Hull.Role == "destroyer")
            {
                // Phase W6: medium 3.2px directional triangle.
                Color col = s.Team == 0 ? emerald : coral;
                var fwd = new Vector2((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
                var perp = new Vector2(-fwd.Y, fwd.X);
                var tri = new Vector2[] { p + fwd * 3.2f, p - fwd * 2.4f + perp * 3.2f, p - fwd * 2.4f - perp * 3.2f };
                DrawColoredPolygon(tri, new Color(col, 0.85f));
                DrawPolyline([tri[0], tri[1], tri[2], tri[0]], col, 1.2f, true);
            }
            else if (s.Hull.Role == "freighter")
                DrawRect(new Rect2(p - new Vector2(3.2f, 3.2f), new Vector2(6.4f, 6.4f)), s.Team == 0 ? emerald : coral);
            else if (s.Hull.Role is "frigate" or "corvette")
            {
                // Phase W6: crisp 2.4px directional chevron + pip.
                Color col = s.Team == 0 ? emerald : coral;
                var fwd = new Vector2((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
                var perp = new Vector2(-fwd.Y, fwd.X);
                DrawLine(p - fwd * 1.2f + perp * 2.4f, p + fwd * 2.4f, col, 1.4f, true);
                DrawLine(p + fwd * 2.4f, p - fwd * 1.2f - perp * 2.4f, col, 1.4f, true);
                DrawCircle(p, 1.2f, col);
            }
            else // fighter (interceptor)
                DrawCircle(p, 1.5f, s.Team == 0 ? emerald : coral);
            // Slice 16: subtle amber outline + pip for engine-disabled ships.
            if (s.EnginesDisabled)
            {
                DrawArc(p, 8f, 0, MathF.Tau, 20, new Color(1f, 0.78f, 0.25f, 0.9f), 1.2f, true);
                DrawCircle(p, 1.5f, new Color(1f, 0.78f, 0.25f, 0.9f));
            }
        }
        // Hostile missile pings: pulsing amber dots.
        float pulse = 0.5f + 0.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.012f);
        foreach (var pr in w.Projectiles)
        {
            if (!pr.Active || pr.Kind != "missile" || pr.Team == (player?.Team ?? 0)) continue;
            Vector2 p = center + new Vector2((float)pr.X, (float)pr.Y) * scale;
            if (p.DistanceTo(center) > 76f) p = center + (p - center).Normalized() * 76f;
            DrawCircle(p, 1.5f + 0.5f * pulse, new Color(1f, 0.75f, 0.25f, 0.6f + 0.4f * pulse));
        }
    }

    // Visual Slice 40: vertical Zoom Tier Rail. Pure _Draw only; no Control allocations.
    // Log-mapped between the wheel bounds (0.14..2.5) so PILOT/TAC/FLEET ticks
    // stay legible; the pip tracks the smoothed combatZoom.
    void DrawZoomTierRail(CanvasItem canvas, Vector2 viewSize)
    {
        const float railH = 110f;
        const float minZoom = 0.14f, maxZoom = 2.5f;
        float x = viewSize.X - 24f;
        float top = viewSize.Y * 0.5f - railH * 0.5f;
        float bottom = top + railH;
        float ZoomY(float z) => bottom - Math.Clamp((MathF.Log(MathF.Max(z, minZoom)) - MathF.Log(minZoom)) / (MathF.Log(maxZoom) - MathF.Log(minZoom)), 0f, 1f) * railH;
        var font = ThemeDB.FallbackFont;
        canvas.DrawRect(new Rect2(new Vector2(x - 7f, top - 6f), new Vector2(14f, railH + 12f)), new Color(0.043f, 0.075f, 0.133f, 0.55f));
        canvas.DrawLine(new Vector2(x, top), new Vector2(x, bottom), new Color(cyan, 0.35f), 1.5f, true);
        // Tier ticks at the CombatViewTier thresholds (0.70 PILOT, 0.28 TAC).
        (string Label, float Zoom, bool Active)[] tiers =
        [
            ("PILOT", 0.70f, combatZoom >= 0.70f),
            ("TAC", 0.28f, combatZoom >= 0.28f && combatZoom < 0.70f),
            ("FLEET", minZoom, combatZoom < 0.28f),
        ];
        foreach (var (label, zoom, active) in tiers)
        {
            float y = ZoomY(zoom);
            Color col = active ? cyan : dim;
            canvas.DrawLine(new Vector2(x - 5f, y), new Vector2(x + 5f, y), active ? cyan : new Color(cyan, 0.4f), active ? 2f : 1.2f, true);
            float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, 9).X;
            canvas.DrawString(font, new Vector2(x - 10f - lw, y + 3f), label, fontSize: 9, modulate: col);
        }
        // Glowing cyan pip at the current (smoothed) normalized zoom position.
        float pipY = ZoomY(combatZoom);
        canvas.DrawCircle(new Vector2(x, pipY), 7f, new Color(cyan, 0.18f));
        canvas.DrawCircle(new Vector2(x, pipY), 4.5f, new Color(cyan, 0.45f));
        canvas.DrawCircle(new Vector2(x, pipY), 2.5f, cyan);
        canvas.DrawLine(new Vector2(x - 9f, pipY), new Vector2(x + 9f, pipY), cyan, 1.5f, true);
    }

    FleetOrder? _activeFleetOrder; // Visual Slice 41: last order issued via IssueFleetOrder.

    // Active wingman order: first alive non-player Team 0 ship's Order
    // (reflects IssueTeamOrder), falling back to the last issued order.
    FleetOrder? ActiveFleetOrder(CombatWorld w)
        => w.Ships.FirstOrDefault(s => s.Team == 0 && !s.IsPlayerControlled && s.Alive && !s.Retreated)?.Order ?? _activeFleetOrder;

    void DrawBattleHeader(CombatWorld w)
    {
        // Phase W11: live surviving fleet tonnage, zero allocations (simple loop).
        int friendly = 0, hostile = 0;
        double friendlyTons = 0.0, hostileTons = 0.0;
        foreach (var s in w.Ships)
        {
            if (!s.Alive || s.Retreated) continue;
            if (s.Team == 0) { friendly++; friendlyTons += s.Hull.Mass; }
            else if (s.Team == 1) { hostile++; hostileTons += s.Hull.Mass; }
        }
        string line1 = $"FRIENDLY: {friendly} ({friendlyTons:N0}t) vs HOSTILE: {hostile} ({hostileTons:N0}t) · {CombatViewTier} · {w.Mode.ToString().ToUpperInvariant()} · TICK {w.Tick}";
        const string extraKeys = "[V] Vent · [X] Shields · [F] System";
        (string Key, string Label, FleetOrder Order)[] orders =
        [
            ("1", "Attack", FleetOrder.Attack), ("2", "Escort", FleetOrder.Escort),
            ("3", "Flank", FleetOrder.Flank), ("4", "Intercept", FleetOrder.Intercept),
            ("5", "Retreat", FleetOrder.Retreat), ("6", "Hold", FleetOrder.Hold),
        ];
        var font = ThemeDB.FallbackFont;
        FleetOrder? active = ActiveFleetOrder(w);
        const float pillH = 18f, pillGap = 6f, pillPadX = 8f;
        float pillsW = 0f;
        foreach (var (key, label, _) in orders)
            pillsW += font.GetStringSize($"[{key}] {label}", HorizontalAlignment.Left, -1, 11).X + pillPadX * 2f + pillGap;
        pillsW -= pillGap;
        float extraW = font.GetStringSize(extraKeys, HorizontalAlignment.Left, -1, 11).X;
        // Phase 80: fixed-width right-side pills laid out right-to-left from
        // the combat viewport right edge, so none can spill behind the sidebar.
        string speedText = _combatSpeedScale switch { <= 0.75f => "0.5×", >= 1.25f => "1.5×", _ => "1.0×" };
        const string scorecardText = "[B] STATS";
        const string rangeText = "[N] RNG";
        const float speedPillW = 42f, scorecardPillW = 70f, rangePillW = 58f;
        float panelW = Math.Max(font.GetStringSize(line1, HorizontalAlignment.Left, -1, 12).X, pillsW + pillGap + extraW) + 24f + speedPillW + scorecardPillW + rangePillW + 22f;
        var playArea = new Rect2(new Vector2(LeftWidth, 0f), new Vector2(Math.Max(0f, Size.X - ActiveRightWidth - LeftWidth), Size.Y));
        float rightEdge = playArea.End.X - 8f;
        float centerX = (LeftWidth + (Size.X - ActiveRightWidth)) / 2f;
        var rect = new Rect2(new Vector2(Math.Max(LeftWidth + 8f, rightEdge + 8f - panelW), 10f), new Vector2(panelW, 52f));
        DrawRect(rect, HudPanelBg);
        DrawRect(rect, HudBorder, filled: false, width: 1f);
        DrawString(font, rect.Position + new Vector2(12f, 16f), line1, fontSize: 12, modulate: pale);
        float speedX = rightEdge - 42f;
        float statsX = speedX - 76f;
        float rngX = statsX - 64f;
        {
            var pill = new Rect2(new Vector2(speedX, rect.Position.Y + 4f), new Vector2(speedPillW, 18f));
            _lastCombatSpeedPillRect = pill;
            Color pillCol = _combatSpeedScale switch { <= 0.75f => amber, >= 1.25f => mint, _ => cyan };
            bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
            DrawRect(pill, new Color(pillCol, hovered ? 0.35f : 0.22f));
            DrawRect(pill, pillCol, filled: false, width: hovered ? 2f : 1f);
            float tw = font.GetStringSize(speedText, HorizontalAlignment.Left, -1, 11).X;
            DrawString(font, pill.Position + new Vector2((pill.Size.X - tw) / 2f, 13f), speedText, fontSize: 11, modulate: pillCol);
        }
        {
            var pill = new Rect2(new Vector2(rngX, rect.Position.Y + 4f), new Vector2(rangePillW, 18f));
            _lastRangePillRect = pill;
            bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
            Color pillCol = _combatRangeOverlay ? cyan : dim;
            DrawRect(pill, new Color(pillCol, hovered ? 0.35f : _combatRangeOverlay ? 0.3f : 0.15f));
            DrawRect(pill, pillCol, filled: false, width: hovered || _combatRangeOverlay ? 2f : 1f);
            float tw = font.GetStringSize(rangeText, HorizontalAlignment.Left, -1, 11).X;
            DrawString(font, pill.Position + new Vector2((pill.Size.X - tw) / 2f, 13f), rangeText, fontSize: 11, modulate: _combatRangeOverlay ? cyan : pale);
        }
        {
            var pill = new Rect2(new Vector2(statsX, rect.Position.Y + 4f), new Vector2(scorecardPillW, 18f));
            _lastScorecardPillRect = pill;
            bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
            Color pillCol = _combatScorecardOpen ? cyan : dim;
            DrawRect(pill, new Color(pillCol, hovered ? 0.35f : _combatScorecardOpen ? 0.3f : 0.15f));
            DrawRect(pill, pillCol, filled: false, width: hovered || _combatScorecardOpen ? 2f : 1f);
            float tw = font.GetStringSize(scorecardText, HorizontalAlignment.Left, -1, 11).X;
            DrawString(font, pill.Position + new Vector2((pill.Size.X - tw) / 2f, 13f), scorecardText, fontSize: 11, modulate: _combatScorecardOpen ? cyan : pale);
        }
        float x = rect.Position.X + 12f;
        float pillY = rect.Position.Y + 26f;
        int pillIndex = 0;
        foreach (var (key, label, order) in orders)
        {
            string text = $"[{key}] {label}";
            float pillW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X + pillPadX * 2f;
            var pill = new Rect2(new Vector2(x, pillY), new Vector2(pillW, pillH));
            if (pillIndex < _lastOrderPillRects.Length) _lastOrderPillRects[pillIndex] = (pill, order);
            pillIndex++;
            if (active == order)
            {
                // Bright cyan-gold active highlight with a crisp border.
                DrawRect(pill.Grow(1f), new Color(cyan, 0.35f));
                DrawRect(pill, new Color(1f, 0.82f, 0.3f, 0.95f)); // gold fill
                DrawRect(pill, cyan, filled: false, width: 2f);
                DrawString(font, pill.Position + new Vector2(pillPadX, 13f), text, fontSize: 11, modulate: new Color(0.05f, 0.12f, 0.16f));
            }
            else
            {
                bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
                DrawRect(pill, new Color(0.09f, 0.14f, 0.22f, 0.95f));
                DrawRect(pill, hovered ? new Color(cyan, 0.9f) : HudBorder, filled: false, width: hovered ? 2f : 1f);
                DrawString(font, pill.Position + new Vector2(pillPadX, 13f), text, fontSize: 11, modulate: hovered ? pale : dim);
            }
            x += pillW + pillGap;
        }
        DrawString(font, new Vector2(x, pillY + 13f), extraKeys, fontSize: 11, modulate: dim);
        // Phase 30: subtle free-cam indicator / follow shortcut, below the header.
        if (!combatFollowPlayer && !captureMode)
        {
            const string freeText = "FREE CAM · [C] FOLLOW";
            float fw = font.GetStringSize(freeText, HorizontalAlignment.Left, -1, 10).X + 16f;
            var pill = new Rect2(new Vector2(rect.Position.X + rect.Size.X - fw - 8f, rect.Position.Y + rect.Size.Y + 4f), new Vector2(fw, 16f));
            _lastFreeCamPillRect = pill;
            bool hovered = pill.HasPoint(GetViewport().GetMousePosition());
            DrawRect(pill, new Color(cyan, hovered ? 0.3f : 0.15f));
            DrawRect(pill, new Color(cyan, 0.7f), filled: false, width: 1f);
            float tw = font.GetStringSize(freeText, HorizontalAlignment.Left, -1, 10).X;
            DrawString(font, pill.Position + new Vector2((pill.Size.X - tw) / 2f, 12f), freeText, fontSize: 10, modulate: cyan);
        }
        else _lastFreeCamPillRect = default;
    }

    // Phase 30: cycle 1.0x -> 1.5x -> 0.5x -> 1.0x (direction +1) or reverse.
    void CycleCombatSpeed(int direction)
    {
        float[] speeds = [0.5f, 1.0f, 1.5f];
        int idx = Array.IndexOf(speeds, _combatSpeedScale);
        if (idx < 0) idx = 1;
        _combatSpeedScale = speeds[(idx + direction + speeds.Length) % speeds.Length];
    }

    // Phase 68/78: live battle scorecard. Pure _Draw only; no Control allocations.
    // Drawn last (see DrawCombat) over a viewport scrim; fixed right-aligned
    // HULL/DMG/KILLS columns with >=14px right padding so nothing clips.
    void DrawCombatScorecard(CombatWorld w)
    {
        var playArea = new Rect2(new Vector2(LeftWidth, 0f), new Vector2(Math.Max(0f, Size.X - ActiveRightWidth - LeftWidth), Size.Y));
        DrawRect(playArea, new Color(0.01f, 0.02f, 0.05f, 0.45f));
        float panelW = Math.Min(600f, Math.Max(0f, playArea.Size.X - 24f));
        var friendly = w.Ships.Where(s => s.Team == 0).OrderByDescending(s => s.BattleDamageDealt).ThenBy(s => s.Id).Take(8).ToList();
        var hostile = w.Ships.Where(s => s.Team == 1).OrderByDescending(s => s.BattleDamageDealt).ThenBy(s => s.Id).Take(8).ToList();
        int rows = Math.Max(friendly.Count, hostile.Count);
        float panelH = 56f + Math.Max(1, rows) * 18f + 24f;
        var origin = new Vector2(playArea.Position.X + (playArea.Size.X - panelW) / 2f, Size.Y * 0.5f - panelH / 2f);
        var rect = new Rect2(origin, new Vector2(panelW, panelH));
        DrawRect(rect, new Color(0.04f, 0.07f, 0.13f, 0.92f));
        DrawRect(rect, cyan, filled: false, width: 1.5f);
        var font = ThemeDB.FallbackFont;
        const string title = "BATTLE SCORECARD  ·  [B]";
        float tw = font.GetStringSize(title, HorizontalAlignment.Left, -1, 14).X;
        DrawString(font, origin + new Vector2((panelW - tw) / 2f, 20f), title, fontSize: 14, modulate: cyan);
        DrawLine(origin + new Vector2(12f, 28f), origin + new Vector2(panelW - 12f, 28f), HudBorder, 1f, true);
        DrawLine(origin + new Vector2(panelW / 2f, 32f), origin + new Vector2(panelW / 2f, panelH - 16f), new Color(HudBorder, 0.6f), 1f, true);
        // Phase W13: live surviving tonnage (alive, not retreated) in headers.
        double friendlyTons = w.Ships.Where(s => s.Team == 0 && s.Alive && !s.Retreated).Sum(s => s.Hull.Mass);
        double hostileTons = w.Ships.Where(s => s.Team == 1 && s.Alive && !s.Retreated).Sum(s => s.Hull.Mass);
        float half = panelW / 2f;
        DrawScorecardColumn(origin + new Vector2(8f, 44f), half, $"FRIENDLY TASK FORCE ({friendlyTons:N0}t)", emerald, friendly);
        DrawScorecardColumn(origin + new Vector2(half + 8f, 44f), half, $"HOSTILE FORCES ({hostileTons:N0}t)", coral, hostile);
        DrawString(font, origin + new Vector2(16f, panelH - 8f), "[B] / click [B] STATS to close", fontSize: 10, modulate: dim);
    }

    static string ScorecardClassTag(string role) => role.ToLowerInvariant() switch
    {
        "frigate" => "FRG", "corvette" => "COR", "destroyer" => "DST",
        "cruiser" => "CRU", "carrier" => "CAR", "freighter" => "FRT",
        "fighter" => "STR", _ => role.Length >= 3 ? role.ToUpperInvariant()[..3] : role.ToUpperInvariant(),
    };

    void DrawScorecardColumn(Vector2 origin, float halfW, string header, Color accent, List<CombatShip> ships)
    {
        var font = ThemeDB.FallbackFont;
        DrawString(font, origin, header, fontSize: 11, modulate: accent);
        if (ships.Count == 0) { DrawString(font, origin + new Vector2(0f, 18f), "(none)", fontSize: 11, modulate: dim); return; }
        // Phase 80: fixed right-aligned columns inside the half-column.
        // Name+tag at colX+10, truncated (<=10 chars, then measured) so its
        // width never reaches the HULL column; HULL/DMG/KILLS right-aligned.
        float colX = origin.X;
        float hullRight = colX + halfW - 122f;
        float dmgRight = colX + halfW - 58f;
        float killsRight = colX + halfW - 12f;
        float nameX = colX + 10f;
        float nameMaxW = hullRight - nameX - 8f; // stricter than hullRight - colX - 16
        for (int i = 0; i < ships.Count; i++)
        {
            var s = ships[i];
            float y = origin.Y + 18f + i * 18f;
            string tag = ScorecardClassTag(s.Hull.Role);
            string name = s.Name.Length > 10 ? s.Name[..10] : s.Name;
            string left = $"{name} [{tag}]";
            while (name.Length > 1 && font.GetStringSize(left, HorizontalAlignment.Left, -1, 11).X > nameMaxW) { name = name[..^1]; left = $"{name} [{tag}]"; }
            DrawString(font, new Vector2(nameX, y), left, fontSize: 11, modulate: pale);
            string hull = !s.Alive ? "KIA" : s.Retreated ? "RET" : s.Hull.MaxHull > 0 ? $"{s.HullHp / s.Hull.MaxHull * 100.0:0}%" : "-";
            string dmg = $"DMG {s.BattleDamageDealt:0}";
            string kills = $"KILLS {s.BattleKills}";
            DrawString(font, new Vector2(hullRight - font.GetStringSize(hull, HorizontalAlignment.Left, -1, 11).X, y), hull, fontSize: 11, modulate: !s.Alive ? coral : pale);
            DrawString(font, new Vector2(dmgRight - font.GetStringSize(dmg, HorizontalAlignment.Left, -1, 11).X, y), dmg, fontSize: 11, modulate: dim);
            DrawString(font, new Vector2(killsRight - font.GetStringSize(kills, HorizontalAlignment.Left, -1, 11).X, y), kills, fontSize: 11, modulate: !s.Alive ? coral : dim);
        }
    }

    void DrawBattleConcludedBanner(CombatWorld w)
    {
        if (!CombatEngine.IsBattleOver(w)) { _lastAarReturnBtnRect = default; _lastAarRematchBtnRect = default; _lastAarSetupBtnRect = default; return; }
        int friendlyRem = w.Ships.Count(s => s.Team == 0 && s.Alive && !s.Retreated);
        int hostileRem = w.Ships.Count(s => s.Team == 1 && s.Alive && !s.Retreated);
        int friendlyRet = w.Ships.Count(s => s.Team == 0 && s.Retreated);
        int hostileRet = w.Ships.Count(s => s.Team == 1 && s.Retreated);
        int friendlyLost = w.Ships.Count(s => s.Team == 0 && !s.Alive);
        int hostileLost = w.Ships.Count(s => s.Team == 1 && !s.Alive);
        bool victory = friendlyRem > 0 && hostileRem == 0;
        bool defeat = friendlyRem == 0 && hostileRem > 0;
        string title = victory ? "VICTORY" : defeat ? "DEFEAT" : "BATTLE CONCLUDED";
        Color accent = victory ? emerald : defeat ? coral : amber;
        const float panelW = 540f;
        var leftLines = new List<(string Text, Color Color)>
        {
            ($"Friendly: {friendlyRem}/{w.Team0Started} alive · {friendlyLost} lost · {friendlyRet} ret", pale),
            ($"Hostile: {hostileRem}/{w.Team1Started} alive · {hostileLost} lost · {hostileRet} ret", pale),
        };
        var flagship = w.Ships.FirstOrDefault(s => s.IsPlayerControlled);
        if (flagship != null)
        {
            if (!flagship.Alive)
                leftLines.Add(("Flagship: DESTROYED", coral));
            else
            {
                double pct = flagship.Hull.MaxHull > 0 ? flagship.HullHp / flagship.Hull.MaxHull * 100.0 : 0.0;
                leftLines.Add(( $"Flagship: {flagship.HullHp:0}/{flagship.Hull.MaxHull:0} hull ({pct:0}%)", pct >= 50.0 ? emerald : amber));
            }
        }
        var rightLines = new List<(string Text, Color Color)>
        {
            ($"Total Damage Dealt: {w.TotalDamageDealt:0}", pale),
            ($"Shots Fired: {w.ShotsFired}  ·  Missiles Intercepted: {w.MissilesIntercepted}", pale),
            ($"Overloads: {w.OverloadsTriggered}  ·  Systems Activated: {w.SystemsActivated}", pale),
            ($"Flank Crits: {w.FlankCrits}", pale),
            ($"Subsystems Disabled: {w.SubsystemsDisabledCount}", amber),
        };
        if (w.SubsystemsRepairedCount > 0)
            rightLines.Add(( $"Subsystems Repaired: {w.SubsystemsRepairedCount}", emerald));
        if (hostileLost > 0 && friendlyRem > 0)
            rightLines.Add(( $"Est. Salvage: +{hostileLost * 2} Metal · +{hostileLost * 2} Fuel · +{hostileLost} Supplies", emerald));
        // Phase 68: friendly MVP (highest BattleDamageDealt > 0), gold line.
        var mvp = w.Ships.Where(s => s.Team == 0 && s.BattleDamageDealt > 0).OrderByDescending(s => s.BattleDamageDealt).ThenBy(s => s.Id).FirstOrDefault();
        if (mvp != null)
            rightLines.Add(( $"MVP: {mvp.Name} ({mvp.BattleDamageDealt:0} dmg · {mvp.BattleKills} kills)", new Color(1f, 0.82f, 0.3f)));
        // Phase 89: escort promotion celebration, up to 2 gold lines + overflow.
        var promoGold = new Color(1f, 0.85f, 0.30f);
        for (int i = 0; i < Math.Min(2, w.PromotedEscorts.Count); i++)
            rightLines.Add(( $"★ PROMOTED: {w.PromotedEscorts[i]}", promoGold));
        if (w.PromotedEscorts.Count > 2)
            rightLines.Add(( $"+{w.PromotedEscorts.Count - 2} more promoted", promoGold));
        // Grow panel so the longest column clears the footer buttons (top at panelH-38).
        float panelH = Math.Max(232f, 146f + (Math.Max(leftLines.Count, rightLines.Count) - 1) * 16f);
        var origin = new Vector2((LeftWidth + (Size.X - ActiveRightWidth)) / 2f - panelW / 2f, Size.Y * 0.5f - panelH / 2f);
        var rect = new Rect2(origin, new Vector2(panelW, panelH));
        DrawRect(rect, new Color(0.04f, 0.07f, 0.13f, 0.92f));
        DrawRect(rect, accent, filled: false, width: 2f);
        var font = ThemeDB.FallbackFont;
        float tw = font.GetStringSize(title, HorizontalAlignment.Left, -1, 28).X;
        DrawString(font, origin + new Vector2((panelW - tw) / 2f, 34f), title, fontSize: 28, modulate: accent);
        string sub = $"{w.ScenarioName}  ·  Duration {w.Tick / 30.0:0.0}s  ({w.Tick} ticks)";
        DrawString(font, origin + new Vector2((panelW - font.GetStringSize(sub, HorizontalAlignment.Left, -1, 12).X) / 2f, 54f), sub, fontSize: 12, modulate: pale);
        DrawLine(origin + new Vector2(16f, 62f), origin + new Vector2(panelW - 16f, 62f), HudBorder, 1f, true);
        float lx = origin.X + 20f, rx = origin.X + 275f;
        DrawLine(origin + new Vector2(262f, 70f), origin + new Vector2(262f, panelH - 48f), new Color(HudBorder, 0.5f), 1f, true);
        DrawString(font, new Vector2(lx, origin.Y + 80f), "FLEET STATUS", fontSize: 11, modulate: cyan);
        DrawString(font, new Vector2(rx, origin.Y + 80f), "COMBAT TELEMETRY", fontSize: 11, modulate: cyan);
        for (int i = 0; i < leftLines.Count; i++) DrawString(font, new Vector2(lx, origin.Y + 100f + i * 16f), leftLines[i].Text, fontSize: 11, modulate: leftLines[i].Color);
        for (int i = 0; i < rightLines.Count; i++) DrawString(font, new Vector2(rx, origin.Y + 100f + i * 16f), rightLines[i].Text, fontSize: 11, modulate: rightLines[i].Color);
        // Phase 60: skirmish AAR gets three footer buttons; campaign keeps
        // the single Phase 55 return button.
        if (_activeEncounterIsSkirmish)
        {
            _lastAarReturnBtnRect = default;
            var specs = new (string Text, Color Accent)[] { ("[Rematch]", cyan), ("[Change Setup]", amber), ("[Return]", emerald) };
            float[] widths = specs.Select(s => Math.Max(84f, font.GetStringSize(s.Text, HorizontalAlignment.Left, -1, 11).X + 16f)).ToArray();
            float totalW = widths.Sum() + 16f; // two 8px gaps
            float x = origin.X + (panelW - totalW) / 2f;
            float y = origin.Y + panelH - 38f;
            for (int i = 0; i < specs.Length; i++)
            {
                var r = new Rect2(new Vector2(x, y), new Vector2(widths[i], 26f));
                if (i == 0) _lastAarRematchBtnRect = r;
                else if (i == 1) _lastAarSetupBtnRect = r;
                else _lastAarReturnBtnRect = r;
                bool hov = r.HasPoint(GetViewport().GetMousePosition());
                DrawRect(r, hov ? new Color(specs[i].Accent, 0.45f) : new Color(specs[i].Accent, 0.22f));
                DrawRect(r, hov ? specs[i].Accent : new Color(specs[i].Accent, 0.7f), filled: false, width: hov ? 2f : 1f);
                float btnTw2 = font.GetStringSize(specs[i].Text, HorizontalAlignment.Left, -1, 11).X;
                DrawString(font, r.Position + new Vector2((r.Size.X - btnTw2) / 2f, 17f), specs[i].Text, fontSize: 11, modulate: hov ? pale : specs[i].Accent);
                x += widths[i] + 8f;
            }
            return;
        }
        _lastAarRematchBtnRect = default; _lastAarSetupBtnRect = default;
        string btnText = defeat ? "[Return to System]" : "[Return to System & Collect Salvage]";
        float btnW = Math.Max(220f, font.GetStringSize(btnText, HorizontalAlignment.Left, -1, 11).X + 16f);
        var btnRect = new Rect2(new Vector2(origin.X + (panelW - btnW) / 2f, origin.Y + panelH - 38f), new Vector2(btnW, 26f));
        _lastAarReturnBtnRect = btnRect;
        bool btnHovered = btnRect.HasPoint(GetViewport().GetMousePosition());
        DrawRect(btnRect, btnHovered ? new Color(emerald, 0.45f) : new Color(emerald, 0.22f));
        DrawRect(btnRect, btnHovered ? emerald : cyan, filled: false, width: btnHovered ? 2f : 1f);
        float btnTw = font.GetStringSize(btnText, HorizontalAlignment.Left, -1, 11).X;
        DrawString(font, btnRect.Position + new Vector2((btnRect.Size.X - btnTw) / 2f, 17f), btnText, fontSize: 11, modulate: btnHovered ? pale : emerald);
    }

    // Visual Slice 26: amber tactical-pause pill, centred below the battle header.
    void DrawTacticalPausePill()
    {
        if (!_combatPaused) return;
        const string text = "TACTICAL PAUSE · ISSUE ORDERS / CLICK TARGETS · [SPACE] RESUME";
        var font = ThemeDB.FallbackFont;
        float panelW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X + 28f;
        float centerX = (LeftWidth + (Size.X - ActiveRightWidth)) / 2f;
        // Header at y=10 is 52px tall; y=68 leaves 6px breathing room below it.
        var rect = new Rect2(new Vector2(centerX - panelW / 2f, 68f), new Vector2(panelW, 26f));
        DrawRect(rect, new Color(amber, 0.22f));
        DrawRect(rect, amber, filled: false, width: 1.5f);
        DrawString(font, rect.Position + new Vector2(14f, 17f), text, fontSize: 13, modulate: amber);
    }

    // Phase 22: single hit-test entry for combat HUD clicks, called before
    // target-locking in space. Uses only rects stored during _Draw.
    bool TryHandleCombatHudClick(Vector2 screenPos)
    {
        if (combatWorld == null) return false;
        if (_activeEncounterIsSkirmish && _lastAarRematchBtnRect.HasArea() && _lastAarRematchBtnRect.HasPoint(screenPos))
        {
            if (!string.IsNullOrEmpty(_lastSkirmishScenario))
                StartSkirmish(_lastSkirmishScenario, _lastSkirmishMode, _lastSkirmishHull, _lastSkirmishSeed + 1, _lastSkirmishFittedWeapons);
            return true;
        }
        if (_activeEncounterIsSkirmish && _lastAarSetupBtnRect.HasArea() && _lastAarSetupBtnRect.HasPoint(screenPos))
        {
            EndSkirmishEncounter();
            OpenSkirmishMenu();
            return true;
        }
        if (_lastAarReturnBtnRect.HasArea() && _lastAarReturnBtnRect.HasPoint(screenPos))
        {
            if (_activeEncounterIsSkirmish) EndSkirmishEncounter(); else ToggleEncounter();
            return true;
        }
        if (_lastScorecardPillRect.HasPoint(screenPos)) { _combatScorecardOpen = !_combatScorecardOpen; QueueRedraw(); return true; }
        if (_lastRangePillRect.HasPoint(screenPos)) { _combatRangeOverlay = !_combatRangeOverlay; QueueRedraw(); return true; }
        if (_lastCombatSpeedPillRect.HasPoint(screenPos)) { CycleCombatSpeed(1); QueueRedraw(); return true; }
        if (_lastFreeCamPillRect.HasPoint(screenPos)) { combatFollowPlayer = true; QueueRedraw(); return true; }
        foreach (var (rect, order) in _lastOrderPillRects)
            if (rect.HasPoint(screenPos)) { IssueFleetOrder(order); QueueRedraw(); return true; }
        if (_lastShieldFocusRect.HasPoint(screenPos))
        {
            var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
            if (player != null)
            {
                CombatEngine.CycleShieldFocus(player);
                string label = player.ShieldFocus switch { ShieldFocus.Front => "SHIELDS: FRONT", ShieldFocus.Rear => "SHIELDS: REAR", _ => "SHIELDS: BALANCED" };
                SpawnFloater(player.X, player.Y, label, cyan);
            }
            QueueRedraw(); return true;
        }
        if (_lastSysBtnRect.HasPoint(screenPos))
        {
            var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
            if (player != null) CombatEngine.TryActivateSystem(combatWorld, player);
            QueueRedraw(); return true;
        }
        if (_lastQrfPillRect.HasPoint(screenPos)) { TryCallPlayerQrfFromHud(); return true; }
        if (_lastAutofirePillRect.HasPoint(screenPos))
        {
            _combatAutofire = !_combatAutofire;
            var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (player != null) SpawnFloater(player.X, player.Y, _combatAutofire ? "AUTOFIRE ON" : "AUTOFIRE OFF", _combatAutofire ? emerald : amber);
            QueueRedraw(); return true;
        }
        if (_lastAutopilotPillRect.HasPoint(screenPos))
        {
            _combatPlayerAutopilot = !_combatPlayerAutopilot;
            var player = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (player != null) SpawnFloater(player.X, player.Y, _combatPlayerAutopilot ? "AI AUTOPILOT ON" : "MANUAL HELM", _combatPlayerAutopilot ? cyan : amber);
            QueueRedraw(); return true;
        }
        foreach (var (rect, shipId) in _lastRosterCardRects)
        {
            if (!rect.HasPoint(screenPos)) continue;
            if (!CombatEngine.SwitchPlayerShip(combatWorld, shipId)) return true;
            var ship = combatWorld.Ships.FirstOrDefault(s => s.Id == shipId);
            if (ship != null) SpawnFloater(ship.X, ship.Y, $"CONTROL: {ship.Name}", cyan);
            QueueRedraw(); return true;
        }
        return false;
    }

    // Keys 1-5: order all non-player friendly ships (Team 0, !IsPlayerControlled).
    void IssueFleetOrder(FleetOrder order)
    {
        _activeFleetOrder = order;
        if (combatWorld == null) return;
        CombatEngine.IssueTeamOrder(combatWorld, 0, order, includeFreighters: true);
        if (order == FleetOrder.Escort)
        {
            int? playerId = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled)?.Id;
            if (playerId.HasValue)
                foreach (var s in combatWorld.Ships.Where(s => s.Team == 0 && !s.IsPlayerControlled && s.Alive && !s.Retreated))
                    s.EscortTargetId = playerId;
        }
    }
}

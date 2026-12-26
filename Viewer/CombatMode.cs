using Godot;
using Voidwright.Combat;
using System.Text;

public partial class Atlas
{
    CombatWorld? combatWorld;
    bool combatRunning = true;
    double combatAccum;
    Vector2 combatCamPos = Vector2.Zero;
    bool combatFollowPlayer = true;
    float combatZoom = 0.95f;

    readonly OptionButton combatScenarioOpt = new(), combatModeOpt = new();
    Button? combatPlayBtn;
    readonly Label combatHudLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label combatRosterLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label combatEventsLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    void BuildCombatLeftUi(VBoxContainer ui)
    {
        AddTitle(ui, "COMBAT COMPARISON (P4)", 12, mint);
        combatScenarioOpt.AddItem("Convoy Ambush (10)");
        combatScenarioOpt.AddItem("Skirmish (45 ships)");
        combatScenarioOpt.AddItem("Engagement (120 ships)");
        combatScenarioOpt.ItemSelected += _ => StartCombat();
        AddField(ui, "Scenario", combatScenarioOpt);

        combatModeOpt.AddItem("Continuous (Opt C)");
        combatModeOpt.AddItem("Arena (Opt A)");
        combatModeOpt.ItemSelected += _ => StartCombat();
        AddField(ui, "Mode", combatModeOpt);

        var row1 = new HBoxContainer();
        ui.AddChild(row1);
        combatPlayBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        combatPlayBtn.Pressed += () => { combatRunning = !combatRunning; combatPlayBtn.Text = combatRunning ? "Pause" : "Play"; };
        var rstBtn = new Button { Text = "Restart", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        rstBtn.Pressed += StartCombat;
        row1.AddChild(combatPlayBtn);
        row1.AddChild(rstBtn);

        AddTitle(ui, "STRATEGIC ORDERS", 11, amber);
        var ordRow = new HBoxContainer();
        ui.AddChild(ordRow);
        var bAtk = new Button { Text = "Attack", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bAtk.Pressed += () => { if (combatWorld != null) CombatEngine.IssueTeamOrder(combatWorld, 0, FleetOrder.Attack); RefreshCombatUi(); };
        var bEsc = new Button { Text = "Escort", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bEsc.Pressed += () => { if (combatWorld != null) CombatEngine.IssueTeamOrder(combatWorld, 0, FleetOrder.Escort); RefreshCombatUi(); };
        var bRet = new Button { Text = "Retreat", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bRet.Pressed += () => { if (combatWorld != null) CombatEngine.IssueTeamOrder(combatWorld, 0, FleetOrder.Retreat); RefreshCombatUi(); };
        ordRow.AddChild(bAtk);
        ordRow.AddChild(bEsc);
        ordRow.AddChild(bRet);

        AddBtn(ui, "Call QRF Reinforcements", () =>
        {
            if (combatWorld == null) return;
            CombatEngine.CallReinforcements(combatWorld, team: 0, "interceptor", count: 2, delayTicks: 30);
            RefreshCombatUi();
        });
        AddBtn(ui, "Switch Ship (Frigate ↔ Ftr)", SwitchCombatShip);
        AddBtn(ui, "Snap Camera to Ship (F)", () => { combatFollowPlayer = true; combatZoom = 0.95f; QueueRedraw(); });

        AddTitle(ui, "TELEMETRY", 11, cyan);
        ui.AddChild(combatHudLabel);
    }

    void BuildCombatRightUi(VBoxContainer rui)
    {
        AddTitle(rui, "FLEET & HULL STATUS", 12, mint);
        rui.AddChild(combatRosterLabel);
        AddTitle(rui, "COMBAT LOG", 11, amber);
        rui.AddChild(combatEventsLabel);
    }

    void StartCombat()
    {
        int sSeed = int.TryParse(seed.Text, out int parsed) ? parsed : 42;
        var cmode = combatModeOpt.Selected == 0 ? CombatMode.Continuous : CombatMode.Arena;
        combatWorld = combatScenarioOpt.Selected switch
        {
            0 => CombatScenarios.ConvoyAmbush(sSeed, cmode),
            1 => CombatScenarios.FleetSkirmish(sSeed, 45, cmode),
            _ => CombatScenarios.FleetSkirmish(sSeed, 120, cmode)
        };
        combatRunning = true;
        combatAccum = 0;
        combatFollowPlayer = true;
        combatZoom = combatScenarioOpt.Selected == 0 ? 0.85f : 0.42f;
        if (combatPlayBtn != null) combatPlayBtn.Text = "Pause";
        RefreshCombatUi();
        QueueRedraw();
    }

    void SwitchCombatShip()
    {
        if (combatWorld == null) return;
        var friendly = combatWorld.Ships.Where(s => s.Team == 0 && s.Alive && !s.Retreated).ToList();
        if (friendly.Count == 0) return;
        int curIdx = friendly.FindIndex(s => s.IsPlayerControlled);
        var next = friendly[(curIdx + 1) % friendly.Count];
        CombatEngine.SwitchPlayerShip(combatWorld, next.Id);
        combatFollowPlayer = true;
        RefreshCombatUi();
        QueueRedraw();
    }

    void ProcessCombat(double delta)
    {
        if (combatWorld == null) return;
        if (combatRunning)
        {
            var inp = new PlayerFlightInput(
                Thrust: Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up),
                Brake: Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down),
                TurnLeft: Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left),
                TurnRight: Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right),
                Fire: Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Shift));

            combatAccum += delta;
            int steps = 0;
            while (combatAccum >= CombatWorld.Dt && steps < 3)
            {
                combatAccum -= CombatWorld.Dt;
                CombatEngine.Step(combatWorld, inp);
                steps++;
            }
            if (steps > 0 && combatWorld.Tick % 5 == 0) RefreshCombatUi();
        }

        if (combatFollowPlayer)
        {
            var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive && !s.Retreated);
            if (pl != null) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
        }
        QueueRedraw();
    }

    void HandleCombatInput(InputEvent e)
    {
        if (combatWorld == null) return;
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Space)
            {
                combatRunning = !combatRunning;
                if (combatPlayBtn != null) combatPlayBtn.Text = combatRunning ? "Pause" : "Play";
            }
            else if (k.Keycode == Key.F)
            {
                combatFollowPlayer = true;
                combatZoom = 0.95f;
            }
        }
        else if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right))
        {
            combatFollowPlayer = false;
            combatCamPos -= m.Relative / Math.Max(0.05f, combatZoom);
        }
        else if (e is InputEventMouseButton b && b.Pressed)
        {
            if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                combatZoom = Math.Clamp(combatZoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f), 0.12f, 2.5f);
            }
        }
        QueueRedraw();
    }

    string CombatViewTier => combatZoom >= 0.70f ? "PILOT" : combatZoom >= 0.28f ? "TACTICAL" : "FLEET";

    void RefreshCombatUi()
    {
        if (combatWorld == null) return;
        var o = CombatEngine.BuildOutcome(combatWorld);
        combatHudLabel.Text =
            $"View: {CombatViewTier} (zoom {combatZoom:F2}×)\n" +
            $"Mode: {o.Mode} · Tick {o.Ticks}\n" +
            $"Friendly: {o.Team0Alive} alive · {o.Team0Lost} lost · {o.Team0Retreated} ret\n" +
            $"Raiders:  {o.Team1Alive} alive · {o.Team1Lost} lost\n" +
            $"Shots: {o.ShotsFired} · PD Intercepts: {o.MissilesIntercepted}\n" +
            $"Cargo lost: {o.CargoLostUnits} u · QRF: +{o.ReinforcementsArrived}";

        var sb = new StringBuilder();
        var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled);
        if (pl != null)
        {
            sb.AppendLine($"PILOT: {pl.Name} ({(pl.Alive ? "ONLINE" : "DESTROYED")})");
            sb.AppendLine($"  Shields F:{pl.FrontShield:F0} / R:{pl.RearShield:F0} (max {pl.Hull.MaxShield * 0.5:F0})");
            sb.AppendLine($"  Armor {pl.Armor:F0}/{pl.Hull.MaxArmor:F0} · Hull {pl.HullHp:F0}/{pl.Hull.MaxHull:F0}");
            sb.AppendLine($"  Heat {pl.Heat:F0}/{pl.Hull.MaxHeat:F0} {(pl.Overheated ? "[OVERHEAT]" : "")}");
            sb.AppendLine();
        }
        foreach (var s in combatWorld.Ships.Where(x => x.Team == 0 && !x.IsPlayerControlled).Take(8))
        {
            string st = !s.Alive ? "LOST" : s.Retreated ? "RETREATED" : $"{s.Order}";
            sb.AppendLine($"{s.Name}: {st} · HP {s.HullHp:F0}/{s.Hull.MaxHull:F0}");
        }
        combatRosterLabel.Text = sb.ToString().TrimEnd();

        combatEventsLabel.Text = combatWorld.Events.Count == 0
            ? "Engaging..."
            : string.Join("\n", combatWorld.Events.TakeLast(6).Reverse().Select(ev => $"[t={ev.Tick}] {ev.Detail}"));
    }

    Vector2 CombatToScreen(double wx, double wy) =>
        Center + (new Vector2((float)wx, (float)wy) - combatCamPos) * combatZoom;

    void DrawCombat()
    {
        if (combatWorld == null) return;
        var w = combatWorld;

        // Subtle tactical grid
        float gridStep = 250f * combatZoom;
        if (gridStep >= 22f)
        {
            var c = CombatToScreen(0, 0);
            for (int gx = -8; gx <= 8; gx++)
                DrawLine(new Vector2(c.X + gx * gridStep, 0), new Vector2(c.X + gx * gridStep, Size.Y), new Color("1a2a42", 0.35f), 1f);
            for (int gy = -8; gy <= 8; gy++)
                DrawLine(new Vector2(LeftWidth, c.Y + gy * gridStep), new Vector2(Size.X - ActiveRightWidth, c.Y + gy * gridStep), new Color("1a2a42", 0.35f), 1f);
        }

        // Boundary / extraction ring
        DrawArc(CombatToScreen(0, 0), (float)w.BoundaryRadius * combatZoom, 0, MathF.Tau, 72,
            w.Mode == CombatMode.Arena ? new Color(coral, 0.45f) : new Color(cyan, 0.25f), 1.6f, true);

        bool fleetSymbols = combatZoom < 0.28f;
        bool tacticalCues = combatZoom < 0.70f;

        // Projectiles
        foreach (var pr in w.Projectiles)
        {
            var p = CombatToScreen(pr.X, pr.Y);
            if (p.X < LeftWidth || p.X > Size.X - ActiveRightWidth) continue;
            Color pc = pr.Kind switch
            {
                "energy" => cyan,
                "missile" => amber,
                _ => pr.Team == 0 ? mint : coral
            };
            var tail = CombatToScreen(pr.X - pr.Vx * 0.03, pr.Y - pr.Vy * 0.03);
            DrawLine(tail, p, pc, pr.Kind == "missile" ? 2.5f : 1.6f, true);
        }

        // Ships (scalable presentation across Pilot / Tactical / Fleet tiers!)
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
                if (s.Hull.Role == "freighter")
                    DrawRect(new Rect2(sp - new Vector2(sym, sym), new Vector2(sym * 2, sym * 2)), teamCol);
                else
                    DrawCircle(sp, sym, teamCol);
                if (s.IsPlayerControlled) DrawArc(sp, sym + 4f, 0, MathF.Tau, 16, mint, 1.8f, true);
                continue;
            }

            Vector2 fwd = new((float)Math.Cos(s.Angle), (float)Math.Sin(s.Angle));
            Vector2 right = new(-fwd.Y, fwd.X);

            if (tacticalCues)
            {
                // Velocity vector & max weapon range arc
                DrawLine(sp, sp + new Vector2((float)s.Vx, (float)s.Vy) * 0.45f * combatZoom, new Color(teamCol, 0.45f), 1.1f, true);
                if (s.IsPlayerControlled)
                    DrawArc(sp, 370f * combatZoom, 0, MathF.Tau, 48, new Color(mint, 0.22f), 1f, true);
            }

            // Directional Front & Rear Shield Arcs
            float halfMax = (float)(s.Hull.MaxShield * 0.5);
            if (s.FrontShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle - 1.35f, (float)s.Angle + 1.35f, 18,
                    new Color(cyan, 0.15f + 0.65f * (float)(s.FrontShield / halfMax)), 2.0f, true);
            if (s.RearShield > 1f)
                DrawArc(sp, r + 4f, (float)s.Angle + MathF.PI - 1.35f, (float)s.Angle + MathF.PI + 1.35f, 18,
                    new Color(violet, 0.15f + 0.55f * (float)(s.RearShield / halfMax)), 1.6f, true);

            // Thruster exhaust
            if (s.Thrusting)
            {
                var flame = sp - fwd * (r * 1.9f);
                DrawLine(sp - fwd * (r * 0.8f), flame, amber, Math.Max(1.5f, 3f * combatZoom), true);
            }

            // Authored hull silhouette
            Vector2[] poly = s.Hull.Role == "freighter"
                ? [sp + fwd * r, sp + fwd * r * 0.4f + right * r * 0.8f, sp - fwd * r + right * r * 0.8f, sp - fwd * r - right * r * 0.8f, sp + fwd * r * 0.4f - right * r * 0.8f]
                : [sp + fwd * r * 1.25f, sp - fwd * r * 0.85f + right * r * 0.85f, sp - fwd * r * 0.45f, sp - fwd * r * 0.85f - right * r * 0.85f];
            DrawColoredPolygon(poly, new Color("1c2f48"));
            DrawPolyline([.. poly, poly[0]], teamCol, 1.6f, true);

            // Rotating turrets
            foreach (var t in s.Turrets)
            {
                Vector2 tPos = sp + (fwd * (float)t.Def.LocalX + right * (float)t.Def.LocalY) * combatZoom;
                Vector2 tDir = new((float)Math.Cos(t.AimAngle), (float)Math.Sin(t.AimAngle));
                DrawLine(tPos, tPos + tDir * Math.Max(4f, 8f * combatZoom), pale, 1.3f, true);
            }

            // Compact hull bar
            float hpFrac = (float)(s.HullHp / s.Hull.MaxHull);
            float bw = Math.Max(16f, r * 2f);
            DrawRect(new Rect2(sp + new Vector2(-bw / 2f, r + 6f), new Vector2(bw, 3f)), new Color("182433"));
            DrawRect(new Rect2(sp + new Vector2(-bw / 2f, r + 6f), new Vector2(bw * hpFrac, 3f)), teamCol);
        }

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"COMBAT ({CombatViewTier} VIEW)  /  {w.Mode.ToString().ToUpperInvariant()}  /  TICK {w.Tick}",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "WASD fly  ·  E/Shift fire  ·  Wheel zoom (Pilot↔Tactical↔Fleet)  ·  Right-drag pan  ·  F snap back",
            fontSize: 12, modulate: dim);
    }
}

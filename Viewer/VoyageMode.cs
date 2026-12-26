using Godot;
using Voidwright;
using Voidwright.Economy;
using System.Text;

public partial class Atlas
{
    EconomyWorld? voyageWorld;
    bool voyageRunning = true;
    bool voyageGalacticMap = false;
    double voyageTickAccum;
    Vector2 shipPos = new(130, 0);
    Vector2 shipVel = Vector2.Zero;
    float shipAngle = -MathF.PI / 2f;
    bool shipThrusting;
    string voyageToast = "Use WASD to fly, E to dock at stations, M for Galactic Map.";

    readonly OptionButton voyageScenario = new();
    Button? voyageMapBtn, voyagePlayBtn, voyageDockBtn;
    readonly Label voyageHudLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label voyageJobLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label voyageLogLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label voyageStationHeader = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    VBoxContainer? voyageMarketBox, voyageJobsBox, voyageRefitBox;

    static readonly Vector2[] LocalBgStars = BuildBgStars();
    static Vector2[] BuildBgStars()
    {
        var rng = new Random(1337);
        var arr = new Vector2[90];
        for (int i = 0; i < arr.Length; i++)
            arr[i] = new Vector2((float)(rng.NextDouble() * 2 - 1) * 750f, (float)(rng.NextDouble() * 2 - 1) * 550f);
        return arr;
    }

    void BuildVoyageLeftUi(VBoxContainer ui)
    {
        AddTitle(ui, "FIRST PLAYABLE VOYAGE", 12, mint);
        voyageScenario.AddItem("Frontier (15 sys)");
        voyageScenario.AddItem("Minimal (3 sys)");
        voyageScenario.ItemSelected += idx => StartVoyage(idx == 0 ? "frontier" : "minimal");
        AddField(ui, "Scenario", voyageScenario);

        var topRow = new HBoxContainer();
        ui.AddChild(topRow);
        voyageMapBtn = new Button { Text = "Galaxy Map (M)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        voyageMapBtn.Pressed += ToggleVoyageMap;
        voyagePlayBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        voyagePlayBtn.Pressed += () =>
        {
            voyageRunning = !voyageRunning;
            voyagePlayBtn.Text = voyageRunning ? "Pause" : "Play";
        };
        topRow.AddChild(voyageMapBtn);
        topRow.AddChild(voyagePlayBtn);

        voyageDockBtn = AddBtn(ui, "Dock / Undock (E)", ToggleDock);
        AddBtn(ui, "New Voyage", () => StartVoyage(voyageScenario.Selected == 0 ? "frontier" : "minimal"));

        AddTitle(ui, "SHIP & LEDGER", 11, mint);
        ui.AddChild(voyageHudLabel);
        AddTitle(ui, "ACTIVE CONTRACT", 11, amber);
        ui.AddChild(voyageJobLabel);
        AddTitle(ui, "CAPTAIN'S LOG", 11, dim);
        ui.AddChild(voyageLogLabel);
    }

    void BuildVoyageRightUi(VBoxContainer rui)
    {
        AddTitle(rui, "STATION SERVICES", 12, mint);
        rui.AddChild(voyageStationHeader);

        AddTitle(rui, "MARKET (LIVE SCARCITY)", 11, emerald);
        voyageMarketBox = new VBoxContainer();
        voyageMarketBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(voyageMarketBox);

        AddTitle(rui, "CONTRACTS & SHORTAGES", 11, amber);
        voyageJobsBox = new VBoxContainer();
        voyageJobsBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(voyageJobsBox);

        AddTitle(rui, "SHIPYARD REFIT BAY", 11, cyan);
        voyageRefitBox = new VBoxContainer();
        voyageRefitBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(voyageRefitBox);
    }

    void StartVoyage(string scenarioName)
    {
        int sSeed = int.TryParse(seed.Text, out int parsed) ? parsed : 42;
        voyageWorld = Scenarios.Create(scenarioName, sSeed, systems: 15);
        PlayerActions.EnablePlayer(voyageWorld, "Capt. Wayfarer", startingCredits: 3500);
        // Advance a few ticks so quotes & NPC haulers are immediately alive
        Simulator.Run(voyageWorld, 8, verifyEveryTick: true);
        voyageRunning = true;
        voyageGalacticMap = false;
        voyageTickAccum = 0;
        if (voyagePlayBtn != null) voyagePlayBtn.Text = "Pause";
        if (voyageMapBtn != null) voyageMapBtn.Text = "Galaxy Map (M)";
        PlaceShipAtCurrentSystem();
        voyageToast = "Docked and ready. Accept a shortage contract or trade on the live market!";
        RefreshVoyageUi();
        QueueRedraw();
    }

    void PlaceShipAtCurrentSystem()
    {
        shipVel = Vector2.Zero;
        shipAngle = -MathF.PI / 2f;
        if (voyageWorld?.Player?.DockedStationId is int sid)
            shipPos = LocalStationPos(voyageWorld, voyageWorld.GetStation(sid));
        else
            shipPos = new Vector2(0, 110);
    }

    Vector2 LocalStationPos(EconomyWorld w, Station st)
    {
        var inSys = w.Stations.Where(x => x.SystemId == st.SystemId).ToList();
        int idx = Math.Max(0, inSys.FindIndex(x => x.Id == st.Id));
        float angle = -0.6f + idx * 2.1f;
        float dist = 125f + idx * 55f;
        return new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist);
    }

    Vector2 LocalBeaconPos(EconomyWorld w, int fromSys, int toSys)
    {
        var a = w.Map.Systems[fromSys];
        var b = w.Map.Systems[toSys];
        var dir = new Vector2((float)(b.X - a.X), (float)(b.Y - a.Y));
        if (dir.LengthSquared() < 1e-4f) dir = Vector2.Right;
        return dir.Normalized() * 235f;
    }

    void ToggleVoyageMap()
    {
        voyageGalacticMap = !voyageGalacticMap;
        if (voyageMapBtn != null) voyageMapBtn.Text = voyageGalacticMap ? "Local Flight (M)" : "Galaxy Map (M)";
        if (voyageGalacticMap) Fit();
        QueueRedraw();
    }

    void ToggleDock()
    {
        if (voyageWorld?.Player == null) return;
        var p = voyageWorld.Player;
        if (p.DockedStationId.HasValue)
        {
            PlayerActions.Undock(voyageWorld);
            shipPos += new Vector2(46, 0);
            shipVel = new Vector2(30, 0);
            voyageToast = "Undocked. Fly with WASD, reach a jump beacon or open Galaxy Map (M).";
            RefreshVoyageUi();
            QueueRedraw();
            return;
        }
        var local = voyageWorld.Stations.Where(st => st.SystemId == p.CurrentSystemId).ToArray();
        var near = local.FirstOrDefault(st => LocalStationPos(voyageWorld, st).DistanceTo(shipPos) <= 58f);
        if (near == null)
        {
            voyageToast = "Fly inside a station's glowing docking ring before docking (E).";
            QueueRedraw();
            return;
        }
        var (_, msg) = PlayerActions.Dock(voyageWorld, near.Id);
        shipVel = Vector2.Zero;
        shipPos = LocalStationPos(voyageWorld, near);
        voyageToast = msg;
        RefreshVoyageUi();
        QueueRedraw();
    }

    void TryPlayerJump(int targetSystemId)
    {
        if (voyageWorld?.Player == null) return;
        var (ok, msg) = PlayerActions.JumpToSystem(voyageWorld, targetSystemId);
        EconomyChecks.Reconcile(voyageWorld);
        voyageToast = msg;
        if (ok)
        {
            voyageGalacticMap = false;
            if (voyageMapBtn != null) voyageMapBtn.Text = "Galaxy Map (M)";
            shipPos = new Vector2(0, 155);
            shipVel = Vector2.Zero;
        }
        RefreshVoyageUi();
        QueueRedraw();
    }

    void ProcessVoyage(double delta)
    {
        if (voyageWorld?.Player == null) return;
        var p = voyageWorld.Player;

        // Advance background NPC economy in real time (1.5 ticks/sec)
        if (voyageRunning)
        {
            voyageTickAccum += delta * 1.5;
            if (voyageTickAccum >= 1.0)
            {
                voyageTickAccum -= 1.0;
                Simulator.Step(voyageWorld);
                EconomyChecks.Reconcile(voyageWorld);
                RefreshVoyageUi();
            }
        }

        // Inertial 2D spacecraft flight when undocked in Local Flight view
        shipThrusting = false;
        if (!voyageGalacticMap && !p.DockedStationId.HasValue)
        {
            float dt = (float)delta;
            float turn = (float)p.TurnSpeed;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) shipAngle -= turn * dt;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) shipAngle += turn * dt;

            var forward = new Vector2(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            {
                shipVel += forward * (float)p.ThrustAccel * dt;
                shipThrusting = true;
            }
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
            {
                shipVel = shipVel.MoveToward(Vector2.Zero, (float)p.ThrustAccel * 1.15f * dt);
            }

            float maxSpeed = (float)(p.CruiseSpeed * 3.2);
            if (shipVel.Length() > maxSpeed) shipVel = shipVel.Normalized() * maxSpeed;
            shipVel *= MathF.Pow(0.92f, dt); // subtle inertial flight-assist damping
            shipPos += shipVel * dt;

            // Keep ship within local system arena radius
            if (shipPos.Length() > 290f)
            {
                shipPos = shipPos.Normalized() * 290f;
                shipVel *= 0.4f;
            }
        }
        QueueRedraw();
    }

    void HandleVoyageInput(InputEvent e)
    {
        if (voyageWorld?.Player == null) return;
        var p = voyageWorld.Player;

        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.M) { ToggleVoyageMap(); return; }
            if (k.Keycode == Key.E) { ToggleDock(); return; }
            if (k.Keycode == Key.Space)
            {
                voyageRunning = !voyageRunning;
                if (voyagePlayBtn != null) voyagePlayBtn.Text = voyageRunning ? "Pause" : "Play";
                return;
            }
            if (k.Keycode == Key.J && !voyageGalacticMap && !p.DockedStationId.HasValue)
            {
                var neighbors = voyageWorld.Map.Lanes
                    .Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                    .Select(l => l.A == p.CurrentSystemId ? l.B : l.A)
                    .ToArray();
                foreach (int nb in neighbors)
                {
                    if (LocalBeaconPos(voyageWorld, p.CurrentSystemId, nb).DistanceTo(shipPos) <= 44f)
                    {
                        TryPlayerJump(nb);
                        return;
                    }
                }
                voyageToast = "Fly into a Jump Beacon ring to jump (J), or open Galaxy Map (M) to click a neighbor.";
                QueueRedraw();
                return;
            }
        }

        if (voyageGalacticMap)
        {
            if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right)) pan += m.Relative;
            else if (e is InputEventMouseButton b && b.Pressed)
            {
                if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
                if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                {
                    var old = zoom;
                    zoom = Math.Clamp(zoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1 / 1.2f), .25f, 40f);
                    var d = b.Position - Center;
                    pan = d - (d - pan) * zoom / old;
                }
                else if (b.ButtonIndex == MouseButton.Left)
                {
                    var target = voyageWorld.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position))!;
                    if (Pos(target).DistanceTo(b.Position) <= 18f && target.Id != p.CurrentSystemId)
                        TryPlayerJump(target.Id);
                }
            }
        }
        else if (e is InputEventMouseButton b && b.Pressed && b.ButtonIndex == MouseButton.Left)
        {
            if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            // Allow clicking a local jump beacon directly to jump if ship is near or docked/undocked
            var localPos = b.Position - Center;
            var neighbors = voyageWorld.Map.Lanes
                .Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                .Select(l => l.A == p.CurrentSystemId ? l.B : l.A)
                .ToArray();
            foreach (int nb in neighbors)
            {
                if (LocalBeaconPos(voyageWorld, p.CurrentSystemId, nb).DistanceTo(localPos) <= 24f)
                {
                    TryPlayerJump(nb);
                    return;
                }
            }
        }
    }

    void ClearChildren(Node? container)
    {
        if (container == null) return;
        foreach (var child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }

    void RefreshVoyageUi()
    {
        if (voyageWorld?.Player == null) return;
        var w = voyageWorld;
        var p = w.Player;
        var firm = PlayerActions.GetPlayerFirm(w);
        string sysName = string.IsNullOrEmpty(w.Map.Systems[p.CurrentSystemId].Name)
            ? $"VW-{p.CurrentSystemId:D5}" : w.Map.Systems[p.CurrentSystemId].Name;

        string cargoList = p.Cargo.Count == 0
            ? "Empty"
            : string.Join(", ", p.Cargo.Select(kv => $"{kv.Value} {kv.Key}"));

        voyageHudLabel.Text =
            $"{p.ShipName} ({p.HullName})\n" +
            $"System: {sysName} · Tick {w.Tick}\n" +
            $"Credits: {firm.Credits:N0} cr\n" +
            $"Fuel: {p.Fuel}/{p.FuelCapacity} · Cargo: {p.CargoUsed}/{p.CargoCapacity}\n" +
            $"Hold: {cargoList}\n" +
            $"Jobs: {p.JobsCompleted} · Trades: {p.TradesCompleted} · Jumps: {p.JumpsCompleted}";

        if (voyageDockBtn != null)
            voyageDockBtn.Text = p.DockedStationId.HasValue ? "Undock (E)" : "Dock at Station (E)";

        if (p.ActiveJob is PlayerJob job)
        {
            voyageJobLabel.AddThemeColorOverride("font_color", job.IsUrgentShortage ? coral : amber);
            voyageJobLabel.Text =
                $"{(job.IsUrgentShortage ? "[URGENT SHORTAGE] " : "")}Deliver {job.Delivered}/{job.Quantity} {job.Commodity}\n" +
                $"Dest: {job.DestStationName} (Sys #{job.DestSystemId})\n" +
                $"Bonus: +{job.BonusCredits} cr";
        }
        else
        {
            voyageJobLabel.AddThemeColorOverride("font_color", dim);
            voyageJobLabel.Text = "None. Dock at a station to accept a shortage contract.";
        }

        voyageLogLabel.Text = string.Join("\n", p.Log.TakeLast(5).Reverse());

        // Rebuild right-hand Docked Station panel
        ClearChildren(voyageMarketBox);
        ClearChildren(voyageJobsBox);
        ClearChildren(voyageRefitBox);

        if (!p.DockedStationId.HasValue)
        {
            voyageStationHeader.Text = $"In flight ({sysName}).\nFly inside a station ring and press E to dock.\n\n{voyageToast}";
            return;
        }

        var st = w.GetStation(p.DockedStationId.Value);
        var sh = new StringBuilder();
        sh.AppendLine($"{st.Name}  ({st.Role})");
        sh.AppendLine($"Owner: {w.GetFirm(st.OwnerFirmId).Name} ({w.GetFirm(st.OwnerFirmId).Credits:N0} cr)");
        foreach (var pr in st.Production) sh.AppendLine($"• {pr.Name}: {pr.Status}");
        foreach (var dm in st.Demands) sh.AppendLine($"• Demand {dm.Commodity}: {dm.Status}");
        voyageStationHeader.Text = sh.ToString().TrimEnd();

        // Refuel row
        if (voyageMarketBox != null)
        {
            var refRow = new HBoxContainer();
            voyageMarketBox.AddChild(refRow);
            var refBtn = new Button { Text = $"Refuel ({p.Fuel}/{p.FuelCapacity})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
            refBtn.Pressed += () =>
            {
                var (_, msg) = PlayerActions.Refuel(w, 0);
                EconomyChecks.Reconcile(w);
                voyageToast = msg;
                RefreshVoyageUi();
            };
            refRow.AddChild(refBtn);

            foreach (var c in CommodityCatalog.All)
            {
                int stock = st.GetStock(c);
                int cap = st.GetCapacity(c);
                int onBoard = p.GetCargo(c);
                if (cap == 0 && onBoard == 0) continue;

                int buyFromSt = PlayerActions.GetStationSellPrice(st, c);
                int sellToSt = PlayerActions.GetStationBuyPrice(st, c);
                var row = new HBoxContainer();
                voyageMarketBox.AddChild(row);
                var lbl = new Label { Text = $"{c} ({stock}/{cap})", CustomMinimumSize = new(96, 0) };
                row.AddChild(lbl);

                if (st.AvailableToSell(c) > 0)
                {
                    var b1 = new Button { Text = $"B5 ({buyFromSt})", CustomMinimumSize = new(0, 22), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                    var comCap = c;
                    b1.Pressed += () =>
                    {
                        var (_, msg) = PlayerActions.BuyCommodity(w, comCap, 5);
                        EconomyChecks.Reconcile(w);
                        voyageToast = msg;
                        RefreshVoyageUi();
                    };
                    row.AddChild(b1);
                }
                if (onBoard > 0 && st.AvailableSpace(c) > 0)
                {
                    var sAll = new Button { Text = $"Sell {onBoard} ({sellToSt})", CustomMinimumSize = new(0, 22), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                    var comCap = c;
                    sAll.Pressed += () =>
                    {
                        var (_, msg) = PlayerActions.SellCommodity(w, comCap, onBoard);
                        EconomyChecks.Reconcile(w);
                        voyageToast = msg;
                        RefreshVoyageUi();
                    };
                    row.AddChild(sAll);
                }
            }
        }

        // Jobs board
        if (voyageJobsBox != null)
        {
            var jobs = PlayerActions.GetAvailableJobs(w);
            foreach (var j in jobs.Take(4))
            {
                var jb = new Button
                {
                    Text = $"{(j.IsUrgentShortage ? "! " : "")}{j.Quantity} {j.Commodity} -> {j.DestStationName} (+{j.BonusCredits}cr)",
                    Disabled = p.ActiveJob != null,
                    CustomMinimumSize = new(0, 22)
                };
                var jobCap = j;
                jb.Pressed += () =>
                {
                    var (_, msg) = PlayerActions.AcceptJob(w, jobCap);
                    voyageToast = msg;
                    RefreshVoyageUi();
                };
                voyageJobsBox.AddChild(jb);
            }
        }

        // Refit bay
        if (voyageRefitBox != null)
        {
            foreach (string slot in new[] { "cargo", "engine", "fuel" })
            {
                var upg = PlayerActions.GetNextRefit(p, slot);
                var rb = new Button
                {
                    Text = upg != null ? $"{upg.Name} ({upg.Cost} cr)" : $"{slot.ToUpperInvariant()}: MAX TIER",
                    Disabled = upg == null,
                    CustomMinimumSize = new(0, 22)
                };
                string slotCap = slot;
                rb.Pressed += () =>
                {
                    var (_, msg) = PlayerActions.BuyRefit(w, slotCap);
                    EconomyChecks.Reconcile(w);
                    voyageToast = msg;
                    RefreshVoyageUi();
                };
                voyageRefitBox.AddChild(rb);
            }
        }
    }

    void DrawVoyage()
    {
        if (voyageWorld?.Player == null) return;
        var w = voyageWorld;
        var p = w.Player;

        if (voyageGalacticMap)
        {
            DrawEconomyMap(w, highlightPlayer: true);
            DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
                $"VOYAGE GALACTIC MAP  /  CLICK ANY ADJACENT SYSTEM TO JUMP  /  FUEL {p.Fuel}/{p.FuelCapacity}",
                fontSize: 13, modulate: mint);
            DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
                voyageToast, fontSize: 12, modulate: amber);
            return;
        }

        // Local 2D Star System Flight View
        Vector2 origin = Center;
        // Subtle parallax starfield
        foreach (var bg in LocalBgStars)
        {
            Vector2 sp = origin + bg - shipPos * 0.12f;
            if (sp.X > LeftWidth && sp.X < Size.X - ActiveRightWidth)
                DrawCircle(sp, 1.1f, new Color(pale, 0.25f));
        }

        var sys = w.Map.Systems[p.CurrentSystemId];
        Color starCol = StarColor(sys.Stars[0].Type);
        DrawCircle(origin, 44f, new Color(starCol, 0.14f));
        DrawCircle(origin, 24f, starCol);

        // Local stations & glowing docking rings
        foreach (var st in w.Stations.Where(x => x.SystemId == p.CurrentSystemId))
        {
            Vector2 sp = origin + LocalStationPos(w, st);
            bool inRange = !p.DockedStationId.HasValue && LocalStationPos(w, st).DistanceTo(shipPos) <= 58f;
            bool shortage = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal))
                || st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal));
            DrawArc(sp, 54f, 0, MathF.Tau, 36, inRange ? emerald : new Color(cyan, 0.35f), inRange ? 2.2f : 1.2f, true);
            DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), new Color("1b2f4d"));
            DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), shortage ? coral : mint, filled: false, width: 2f);
            DrawString(ThemeDB.FallbackFont, sp + new Vector2(-40, -18), st.Name, fontSize: 11, modulate: pale);
            if (inRange)
                DrawString(ThemeDB.FallbackFont, sp + new Vector2(-28, 28), "[E] DOCK", fontSize: 11, modulate: emerald);
            else if (shortage)
                DrawString(ThemeDB.FallbackFont, sp + new Vector2(-30, 28), "SHORTAGE!", fontSize: 11, modulate: coral);
        }

        // Jump Beacons to adjacent systems
        var neighbors = w.Map.Lanes
            .Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
            .Select(l => l.A == p.CurrentSystemId ? l.B : l.A)
            .ToArray();
        foreach (int nb in neighbors)
        {
            var bLocal = LocalBeaconPos(w, p.CurrentSystemId, nb);
            var bp = origin + bLocal;
            bool blocked = Pathfinding.IsLaneDisrupted(w, p.CurrentSystemId, nb);
            bool nearBeacon = !p.DockedStationId.HasValue && bLocal.DistanceTo(shipPos) <= 44f;
            int cost = PlayerActions.JumpFuelCost(w, p.CurrentSystemId, nb);
            Color bc = blocked ? coral : nearBeacon ? mint : cyan;
            DrawArc(bp, 22f, 0, MathF.Tau, 24, bc, nearBeacon ? 2.2f : 1.3f, true);
            string nbName = string.IsNullOrEmpty(w.Map.Systems[nb].Name) ? $"VW-{nb:D5}" : w.Map.Systems[nb].Name;
            DrawString(ThemeDB.FallbackFont, bp + new Vector2(-34, -26), $"{nbName} ({cost}F)", fontSize: 10, modulate: bc);
            if (nearBeacon && !blocked)
                DrawString(ThemeDB.FallbackFont, bp + new Vector2(-26, 34), "[J] JUMP", fontSize: 10, modulate: mint);
        }

        // NPC haulers currently in this system
        foreach (var h in w.Haulers.Where(x => x.CurrentSystemId == p.CurrentSystemId))
        {
            float ang = (float)(w.Tick * 0.15 + h.Id * 1.9);
            Vector2 hp = origin + new Vector2(MathF.Cos(ang) * 85f, MathF.Sin(ang) * 85f);
            DrawCircle(hp, 5f, amber);
            DrawString(ThemeDB.FallbackFont, hp + new Vector2(8, 4), h.Name, fontSize: 10, modulate: amber);
        }

        // Player Ship ("Kestrel Light Freighter") vector hull + exhaust plume
        Vector2 spDraw = origin + shipPos;
        Vector2 fwd = new(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
        Vector2 right = new(-fwd.Y, fwd.X);

        if (shipThrusting)
        {
            Vector2 flameTip = spDraw - fwd * (20f + 6f * MathF.Sin((float)Time.GetTicksMsec() * 0.04f));
            DrawPolygon([spDraw - fwd * 9f + right * 4f, spDraw - fwd * 9f - right * 4f, flameTip], [new Color("ffae42", 0.85f)]);
        }

        Vector2[] hull =
        [
            spDraw + fwd * 14f,
            spDraw + fwd * 2f + right * 9f,
            spDraw - fwd * 10f + right * 11f,
            spDraw - fwd * 8f,
            spDraw - fwd * 10f - right * 11f,
            spDraw + fwd * 2f - right * 9f
        ];
        DrawColoredPolygon(hull, new Color("355070"));
        DrawPolyline([.. hull, hull[0]], mint, 1.8f, true);
        DrawCircle(spDraw + fwd * 4f, 2.6f, cyan); // cockpit canopy

        // Velocity vector cue
        if (shipVel.Length() > 8f)
            DrawLine(spDraw, spDraw + shipVel * 0.22f, new Color(emerald, 0.55f), 1.3f, true);

        string sysLabel = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"VOYAGE  /  {sysLabel.ToUpperInvariant()}  /  SPEED {shipVel.Length():F0} u/s  /  FUEL {p.Fuel}/{p.FuelCapacity}  /  CARGO {p.CargoUsed}/{p.CargoCapacity}",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            voyageToast, fontSize: 12, modulate: amber);
    }
}

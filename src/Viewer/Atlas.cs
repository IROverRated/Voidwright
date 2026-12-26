using Godot;
using Voidwright;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Text;

public partial class Atlas : Node2D
{
    const float LeftWidth = 236f;
    const float RightWidth = 272f;

    // Seamless Zoom Layer Thresholds
    const float SectorZoomThreshold = 1.15f;
    const float SystemZoomThreshold = 2.60f;

    CampaignState? campaign;
    bool simRunning = true;
    double tickAccum;
    double ticksPerSec = 1.5;
    double combatAccum;

    // Camera & Zoom state (starts zoomed out on the whole galaxy!)
    Vector2 pan = Vector2.Zero;
    float zoom = 0.88f;
    int inspectedSystemId = -1;
    int focusedSystemId = -1;
    bool isSmokeMode;

    // Local System / Pilot Flight state
    Vector2 shipPos = new(130, 0);
    Vector2 shipVel = Vector2.Zero;
    float shipAngle = -MathF.PI / 2f;
    bool shipThrusting;

    static string SavePath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "voidwright-campaign-save.json");

    static readonly Vector2[] LocalBgStars = BuildBgStars();
    static Vector2[] BuildBgStars()
    {
        var rng = new Random(1337);
        var arr = new Vector2[95];
        for (int i = 0; i < arr.Length; i++)
            arr[i] = new Vector2((float)(rng.NextDouble() * 2 - 1) * 760f, (float)(rng.NextDouble() * 2 - 1) * 560f);
        return arr;
    }

    readonly Color mint = new("65e0c2"), pale = new("e5efff"), dim = new("94aac6"),
        coral = new("ff7a7a"), amber = new("ffb347"), violet = new("b88cff"), emerald = new("5de397"),
        cyan = new("5cc8ff");

    // UI Controls
    ColorRect? leftPanel, rightPanel;
    ScrollContainer? leftScroll, rightScroll;
    VBoxContainer? devDrawer, dockedGroup, intelGroup, marketBox, jobsBox, refitBox;
    Button? playBtn, dockBtn, fightBtn, devToggleBtn;
    readonly OptionButton speedOpt = new();
    readonly Label layerLabel = new(), dossierLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        jobLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        auditLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        stationHeader = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        sysHeader = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        sysBodiesLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        chronicleLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    SystemDiagram? diagram;

    // CombatMode compatibility fields
    CombatWorld? combatWorld;
    Vector2 combatCamPos = Vector2.Zero;
    bool combatFollowPlayer = true;
    float combatZoom = 0.85f;

    bool InCombat => campaign?.ActiveEncounter != null;
    bool InSystemLayer => !InCombat && zoom >= SystemZoomThreshold;
    bool InSectorLayer => !InCombat && zoom >= SectorZoomThreshold && zoom < SystemZoomThreshold;
    string CurrentLayerName => InCombat ? "COMBAT" : InSystemLayer ? "SYSTEM / PILOT" : InSectorLayer ? "SECTOR TRAFFIC" : "GALACTIC";

    float ActiveRightWidth => (rightPanel != null && rightPanel.Visible) ? RightWidth : 0f;
    Vector2 Size => GetViewportRect().Size;
    Vector2 Center => new((LeftWidth + (Size.X - ActiveRightWidth)) / 2f, Size.Y / 2f);
    float WorldRadius => (float)(campaign?.World.Economy.Map.Settings.Radius ?? 450.0);
    float ScaleFactor => Math.Max(0.0001f, Math.Min(Size.X - LeftWidth - ActiveRightWidth - 48f, Size.Y - 110f) / (2f * WorldRadius) * zoom);
    Vector2 Pos(double x, double y) => Center + pan + new Vector2((float)x, (float)y) * ScaleFactor;
    Vector2 Pos(StarSystem s) => Pos(s.X, s.Y);

    public override void _Ready()
    {
        isSmokeMode = OS.GetCmdlineUserArgs().Contains("--smoke");
        GetWindow().MinSize = new Vector2I(980, 660);
        if (!isSmokeMode) RestoreWindowState();
        var theme = new Theme { DefaultFontSize = 11 };

        // Left HUD Sidebar
        leftPanel = new ColorRect { Color = new("101d31"), Size = new(LeftWidth, Size.Y), Theme = theme };
        AddChild(leftPanel);
        leftScroll = new ScrollContainer
        {
            Position = new(10, 10),
            Size = new(LeftWidth - 20, Math.Max(100, Size.Y - 20)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftPanel.AddChild(leftScroll);
        var ui = new VBoxContainer { CustomMinimumSize = new(LeftWidth - 32, 0) };
        ui.AddThemeConstantOverride("separation", 5);
        leftScroll.AddChild(ui);

        AddTitle(ui, "VOIDWRIGHT", 20, pale);
        layerLabel.AddThemeFontSizeOverride("font_size", 11);
        layerLabel.AddThemeColorOverride("font_color", mint);
        ui.AddChild(layerLabel);

        // Quick Zoom Layer buttons
        var zRow = new HBoxContainer();
        ui.AddChild(zRow);
        var bGal = new Button { Text = "Galaxy (M)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        bGal.Pressed += ZoomToGalaxy;
        var bShip = new Button { Text = "Ship (F)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        bShip.Pressed += ZoomToShip;
        zRow.AddChild(bGal);
        zRow.AddChild(bShip);

        // Playback & Speed
        var pRow = new HBoxContainer();
        ui.AddChild(pRow);
        playBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        playBtn.Pressed += TogglePause;
        speedOpt.AddItem("0.5×");
        speedOpt.AddItem("1.5×");
        speedOpt.AddItem("4×");
        speedOpt.AddItem("12×");
        speedOpt.Selected = 1;
        speedOpt.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        speedOpt.ItemSelected += idx => ticksPerSec = idx switch { 0 => 0.5, 1 => 1.5, 2 => 4.0, _ => 12.0 };
        pRow.AddChild(playBtn);
        pRow.AddChild(speedOpt);

        dockBtn = AddBtn(ui, "Undock (E)", ToggleDock);
        fightBtn = AddBtn(ui, "Engage Raiders", ToggleEncounter);

        var ioRow = new HBoxContainer();
        ui.AddChild(ioRow);
        var bSave = new Button { Text = "Save", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bSave.Pressed += SaveCampaign;
        var bLoad = new Button { Text = "Reload", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bLoad.Pressed += LoadCampaign;
        ioRow.AddChild(bSave);
        ioRow.AddChild(bLoad);

        AddTitle(ui, "CAPTAIN & SHIP", 11, cyan);
        ui.AddChild(dossierLabel);
        AddTitle(ui, "ACTIVE CONTRACT", 11, amber);
        ui.AddChild(jobLabel);

        // Collapsible Dev / Observatory Drawer
        devToggleBtn = AddBtn(ui, "▸ Dev / Observatory Tools", () =>
        {
            if (devDrawer == null) return;
            devDrawer.Visible = !devDrawer.Visible;
            devToggleBtn!.Text = devDrawer.Visible ? "▾ Dev / Observatory Tools" : "▸ Dev / Observatory Tools";
        });
        devDrawer = new VBoxContainer { Visible = false };
        devDrawer.AddThemeConstantOverride("separation", 4);
        ui.AddChild(devDrawer);
        AddBtn(devDrawer, "New Hand of Fate", () => StartNewGame(Random.Shared.Next(1, 99999)));
        AddBtn(devDrawer, "Blockade Lane", TriggerBlockade);
        AddBtn(devDrawer, "Restore All Routes", () => { if (campaign != null) { Simulator.RestoreAllDisruptions(campaign.World.Economy); RefreshUi(); } });
        AddBtn(devDrawer, "Test Succession (Heir)", () =>
        {
            if (campaign == null || InCombat) return;
            CampaignEngine.TriggerSuccession(campaign, "Dynasty succession test");
            PlaceShipAtCurrentSystem();
            RefreshUi();
        });
        devDrawer.AddChild(auditLabel);

        // Right Context Sidebar
        rightPanel = new ColorRect
        {
            Color = new("101d31"),
            Position = new(Size.X - RightWidth, 0),
            Size = new(RightWidth, Size.Y),
            Theme = theme,
            Visible = true
        };
        AddChild(rightPanel);
        rightScroll = new ScrollContainer
        {
            Position = new(10, 10),
            Size = new(RightWidth - 20, Math.Max(100, Size.Y - 20)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightPanel.AddChild(rightScroll);
        var rui = new VBoxContainer { CustomMinimumSize = new(RightWidth - 32, 0) };
        rui.AddThemeConstantOverride("separation", 5);
        rightScroll.AddChild(rui);

        // Context A: Docked Station (Market, Contracts, Refit, Enterprise)
        dockedGroup = new VBoxContainer();
        dockedGroup.AddThemeConstantOverride("separation", 4);
        rui.AddChild(dockedGroup);
        AddTitle(dockedGroup, "STATION SERVICES", 12, mint);
        dockedGroup.AddChild(stationHeader);
        AddTitle(dockedGroup, "MARKET", 11, emerald);
        marketBox = new VBoxContainer(); marketBox.AddThemeConstantOverride("separation", 3);
        dockedGroup.AddChild(marketBox);
        AddTitle(dockedGroup, "SHORTAGE CONTRACTS", 11, amber);
        jobsBox = new VBoxContainer(); jobsBox.AddThemeConstantOverride("separation", 3);
        dockedGroup.AddChild(jobsBox);
        AddTitle(dockedGroup, "REFIT BAY", 11, cyan);
        refitBox = new VBoxContainer(); refitBox.AddThemeConstantOverride("separation", 3);
        dockedGroup.AddChild(refitBox);
        AddTitle(dockedGroup, "ENTERPRISE (P7)", 11, mint);
        var er1 = new HBoxContainer(); dockedGroup.AddChild(er1);
        var bFr = new Button { Text = "Freighter (2400)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bFr.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionFreighter(campaign); RefreshUi(); } };
        var bPt = new Button { Text = "Patrol (2800)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bPt.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionPatrol(campaign); RefreshUi(); } };
        er1.AddChild(bFr); er1.AddChild(bPt);
        var er2 = new HBoxContainer(); dockedGroup.AddChild(er2);
        var bMn = new Button { Text = "Build Mine (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bMn.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "mine"); RefreshUi(); } };
        var bRf = new Button { Text = "Refinery (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bRf.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "refinery"); RefreshUi(); } };
        er2.AddChild(bMn); er2.AddChild(bRf);

        // Context B: System Inspector & Bodies (when undocked or inspecting a star)
        intelGroup = new VBoxContainer { Visible = false };
        intelGroup.AddThemeConstantOverride("separation", 4);
        rui.AddChild(intelGroup);
        AddTitle(intelGroup, "SYSTEM & ORBITAL BODIES", 12, mint);
        diagram = new SystemDiagram { CustomMinimumSize = new(RightWidth - 34, 146) };
        intelGroup.AddChild(diagram);
        intelGroup.AddChild(sysHeader);
        intelGroup.AddChild(sysBodiesLabel);

        AddTitle(rui, "GALACTIC CHRONICLE", 11, dim);
        rui.AddChild(chronicleLabel);

        GetViewport().SizeChanged += OnResize;
        StartNewGame(42);

        if (isSmokeMode)
        {
            if (campaign == null) throw new Exception("Campaign failed to initialize");
            PersistenceChecks.Validate(campaign.World);
            var m = campaign.World.Economy.Map;
            for (int i = 0; i < 10; i++) CampaignEngine.Step(campaign);
            PersistenceChecks.Validate(campaign.World);
            GD.Print($"Atlas OK {m.Systems.Length} stars / {m.Lanes.Length} lanes");
        }
    }

    static string WindowStatePath => System.IO.Path.Combine(OS.GetUserDataDir(), "window-state.json");
    sealed record SavedWindowState(int Width, int Height, bool Maximized);

    void RestoreWindowState()
    {
        try
        {
            if (!System.IO.File.Exists(WindowStatePath)) return;
            var json = System.IO.File.ReadAllText(WindowStatePath);
            var st = System.Text.Json.JsonSerializer.Deserialize<SavedWindowState>(json);
            if (st == null) return;
            if (st.Maximized)
            {
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
            }
            else if (st.Width >= 980 && st.Height >= 660)
            {
                DisplayServer.WindowSetSize(new Vector2I(st.Width, st.Height));
            }
        }
        catch { /* ignore corrupt window preference */ }
    }

    void SaveWindowState()
    {
        if (isSmokeMode) return;
        try
        {
            var mode = DisplayServer.WindowGetMode();
            bool max = mode == DisplayServer.WindowMode.Maximized;
            var sz = DisplayServer.WindowGetSize();
            var st = new SavedWindowState(Math.Max(980, sz.X), Math.Max(660, sz.Y), max);
            System.IO.File.WriteAllText(WindowStatePath, System.Text.Json.JsonSerializer.Serialize(st));
        }
        catch { /* ignore IO errors on exit */ }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) SaveWindowState();
    }

    void AddTitle(VBoxContainer parent, string text, int size, Color c)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", c);
        parent.AddChild(label);
    }

    void AddField(VBoxContainer parent, string name, Control control)
    {
        var row = new HBoxContainer();
        parent.AddChild(row);
        row.AddChild(new Label { Text = name, CustomMinimumSize = new(82, 0) });
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        control.CustomMinimumSize = new(0, 22);
        row.AddChild(control);
    }

    Button AddBtn(VBoxContainer parent, string name, Action f)
    {
        var button = new Button { Text = name, CustomMinimumSize = new(0, 24) };
        button.Pressed += f;
        parent.AddChild(button);
        return button;
    }

    void OnResize()
    {
        if (leftPanel != null) leftPanel.Size = new(LeftWidth, Size.Y);
        if (leftScroll != null) leftScroll.Size = new(LeftWidth - 20, Math.Max(100, Size.Y - 20));
        if (rightPanel != null) { rightPanel.Position = new(Size.X - RightWidth, 0); rightPanel.Size = new(RightWidth, Size.Y); }
        if (rightScroll != null) rightScroll.Size = new(RightWidth - 20, Math.Max(100, Size.Y - 20));
        SaveWindowState();
        QueueRedraw();
    }

    void StartNewGame(int gameSeed)
    {
        campaign = CampaignEngine.StartNew(gameSeed, systems: 15, hardCap: 18);
        simRunning = true;
        tickAccum = 0;
        zoom = 0.88f; // Start zoomed out viewing the whole universe!
        pan = Vector2.Zero;
        inspectedSystemId = campaign.World.Economy.Player!.CurrentSystemId;
        focusedSystemId = inspectedSystemId;
        if (playBtn != null) playBtn.Text = "Pause";
        PlaceShipAtCurrentSystem();
        RefreshUi();
        QueueRedraw();
    }

    void PlaceShipAtCurrentSystem()
    {
        shipVel = Vector2.Zero;
        shipAngle = -MathF.PI / 2f;
        if (campaign?.World.Economy.Player?.DockedStationId is int sid)
            shipPos = LocalStationPos(campaign.World.Economy, campaign.World.Economy.GetStation(sid));
        else
            shipPos = new Vector2(0, 125);
    }

    void ZoomToGalaxy() { zoom = 0.88f; pan = Vector2.Zero; RefreshUi(); QueueRedraw(); }
    void ZoomToShip()
    {
        if (campaign?.World.Economy.Player == null) return;
        inspectedSystemId = campaign.World.Economy.Player.CurrentSystemId;
        focusedSystemId = inspectedSystemId;
        zoom = 3.2f;
        pan = Vector2.Zero;
        RefreshUi();
        QueueRedraw();
    }

    void TogglePause()
    {
        simRunning = !simRunning;
        if (playBtn != null) playBtn.Text = simRunning ? "Pause" : "Play";
    }

    void TriggerBlockade()
    {
        if (campaign == null) return;
        var econ = campaign.World.Economy;
        var lane = econ.Map.Lanes.FirstOrDefault(l => !Pathfinding.IsLaneDisrupted(econ, l.A, l.B));
        if (lane != null)
        {
            Simulator.AddDisruption(econ, lane.A, lane.B, econ.Tick, null, "Sector blockade");
            campaign.LastStatus = $"Blockade active on lane {lane.A}-{lane.B}!";
        }
        RefreshUi();
        QueueRedraw();
    }

    void ToggleEncounter()
    {
        if (campaign == null) return;
        if (InCombat)
        {
            CampaignEngine.ResolveEncounter(campaign);
            PlaceShipAtCurrentSystem();
            RefreshUi();
            QueueRedraw();
            return;
        }
        CampaignEngine.StartEncounter(campaign, "Sector raider distress call", raiderCount: 3);
        combatZoom = 0.85f;
        combatFollowPlayer = true;
        RefreshUi();
        QueueRedraw();
    }

    void SaveCampaign()
    {
        if (campaign == null || InCombat) return;
        CampaignEngine.Save(campaign, SavePath);
        campaign.LastStatus = $"Saved campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
        RefreshUi();
    }

    void LoadCampaign()
    {
        if (!System.IO.File.Exists(SavePath)) return;
        campaign = CampaignEngine.Load(SavePath);
        inspectedSystemId = campaign.World.Economy.Player!.CurrentSystemId;
        PlaceShipAtCurrentSystem();
        campaign.LastStatus = $"Reloaded campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
        RefreshUi();
        QueueRedraw();
    }

    Vector2 LocalStationPos(EconomyWorld w, Station st)
    {
        var inSys = w.Stations.Where(x => x.SystemId == st.SystemId).ToList();
        int idx = Math.Max(0, inSys.FindIndex(x => x.Id == st.Id));
        float angle = -0.6f + idx * 2.1f;
        float dist = 128f + idx * 54f;
        return new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist);
    }

    Vector2 LocalBeaconPos(EconomyWorld w, int fromSys, int toSys)
    {
        var a = w.Map.Systems[fromSys];
        var b = w.Map.Systems[toSys];
        var dir = new Vector2((float)(b.X - a.X), (float)(b.Y - a.Y));
        if (dir.LengthSquared() < 1e-4f) dir = Vector2.Right;
        return dir.Normalized() * 238f;
    }

    void ToggleDock()
    {
        if (campaign?.World.Economy.Player == null || InCombat) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (p.DockedStationId.HasValue)
        {
            PlayerActions.Undock(econ);
            shipPos += new Vector2(46, 0);
            shipVel = new Vector2(28, 0);
            if (!InSystemLayer) ZoomToShip();
            campaign.LastStatus = "Undocked. Fly with WASD, E to dock, J at jump beacons, Wheel to zoom out.";
            RefreshUi();
            QueueRedraw();
            return;
        }
        var near = econ.Stations.Where(st => st.SystemId == p.CurrentSystemId)
            .FirstOrDefault(st => LocalStationPos(econ, st).DistanceTo(shipPos) <= 60f);
        if (near == null)
        {
            campaign.LastStatus = "Zoom in to your system and fly inside a station docking ring to dock (E).";
            QueueRedraw();
            return;
        }
        var (_, msg) = PlayerActions.Dock(econ, near.Id);
        shipVel = Vector2.Zero;
        shipPos = LocalStationPos(econ, near);
        campaign.LastStatus = msg;
        CampaignEngine.RefreshLocalIntel(campaign);
        RefreshUi();
        QueueRedraw();
    }

    void TryJump(int targetSys)
    {
        if (campaign?.World.Economy.Player == null || InCombat) return;
        var (ok, msg) = PlayerActions.JumpToSystem(campaign.World.Economy, targetSys);
        PersistenceChecks.Validate(campaign.World);
        campaign.LastStatus = msg;
        if (ok)
        {
            inspectedSystemId = targetSys;
            focusedSystemId = targetSys;
            shipPos = new Vector2(0, 155);
            shipVel = Vector2.Zero;
            CampaignEngine.RefreshLocalIntel(campaign);
        }
        RefreshUi();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (campaign?.World.Economy.Player == null) return;

        if (InCombat)
        {
            var battle = campaign.ActiveEncounter!;
            if (simRunning)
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
                    CombatEngine.Step(battle, inp);
                    steps++;
                }
                if (CombatEngine.IsBattleOver(battle))
                {
                    CampaignEngine.ResolveEncounter(campaign);
                    PlaceShipAtCurrentSystem();
                    RefreshUi();
                }
            }
            var pl = battle.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (pl != null && combatFollowPlayer) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
            QueueRedraw();
            return;
        }

        // Advance unified economy & autonomy world smoothly
        if (simRunning)
        {
            tickAccum += delta * ticksPerSec;
            int steps = (int)tickAccum;
            if (steps > 0)
            {
                tickAccum -= steps;
                for (int i = 0; i < Math.Min(steps, 4); i++)
                {
                    CampaignEngine.Step(campaign);
                    PersistenceChecks.Validate(campaign.World);
                }
                RefreshUi();
            }
        }

        // Inertial 2D flight when zoomed into System layer & undocked
        var p = campaign.World.Economy.Player;
        shipThrusting = false;
        if (InSystemLayer && !p.DockedStationId.HasValue)
        {
            float dt = (float)delta;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) shipAngle -= (float)p.TurnSpeed * dt;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) shipAngle += (float)p.TurnSpeed * dt;
            var fwd = new Vector2(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            {
                shipVel += fwd * (float)p.ThrustAccel * dt;
                shipThrusting = true;
            }
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
                shipVel = shipVel.MoveToward(Vector2.Zero, (float)p.ThrustAccel * 1.15f * dt);

            float maxSpd = (float)(p.CruiseSpeed * 3.2);
            if (shipVel.Length() > maxSpd) shipVel = shipVel.Normalized() * maxSpd;
            shipVel *= MathF.Pow(0.92f, dt);
            shipPos += shipVel * dt;
            if (shipPos.Length() > 290f) { shipPos = shipPos.Normalized() * 290f; shipVel *= 0.4f; }
        }
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (campaign?.World.Economy.Player == null) return;

        if (InCombat)
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                combatZoom = Math.Clamp(combatZoom * (mb.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f), 0.14f, 2.5f);
            else if (e is InputEventKey ck && ck.Pressed && !ck.Echo && ck.Keycode == Key.Space) TogglePause();
            QueueRedraw();
            return;
        }

        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Space) { TogglePause(); return; }
            if (k.Keycode == Key.M) { ZoomToGalaxy(); return; }
            if (k.Keycode == Key.F) { ZoomToShip(); return; }
            if (k.Keycode == Key.E) { ToggleDock(); return; }
            if (k.Keycode == Key.J && InSystemLayer && !p.DockedStationId.HasValue)
            {
                var nbs = econ.Map.Lanes.Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                    .Select(l => l.A == p.CurrentSystemId ? l.B : l.A);
                foreach (int nb in nbs)
                    if (LocalBeaconPos(econ, p.CurrentSystemId, nb).DistanceTo(shipPos) <= 46f) { TryJump(nb); return; }
            }
        }
        else if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right) && !InSystemLayer)
        {
            pan += m.Relative;
        }
        else if (e is InputEventMouseButton b && b.Pressed)
        {
            if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                bool wasSys = InSystemLayer;
                float old = zoom;
                // Find the system nearest to the mouse pointer BEFORE changing zoom
                var hoveredSys = !wasSys ? econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position)) : null;
                zoom = Math.Clamp(zoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.22f : 1 / 1.22f), 0.45f, 5.0f);
                if (!InSystemLayer && !wasSys)
                {
                    var d = b.Position - Center;
                    pan = d - (d - pan) * zoom / old;
                }
                else if (InSystemLayer && !wasSys && hoveredSys != null)
                {
                    // Zooming into whichever system the mouse is hovering over!
                    focusedSystemId = hoveredSys.Id;
                    inspectedSystemId = hoveredSys.Id;
                    RefreshUi();
                }
                else if (!InSystemLayer && wasSys && focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length)
                {
                    // Smoothly center the previously focused system when zooming back out
                    var fs = econ.Map.Systems[focusedSystemId];
                    pan = -new Vector2((float)fs.X, (float)fs.Y) * ScaleFactor;
                }
                layerLabel.Text = $"LAYER: {CurrentLayerName}";
            }
            else if (b.ButtonIndex == MouseButton.Left)
            {
                if (InSystemLayer)
                {
                    var localPos = b.Position - Center;
                    var nbs = econ.Map.Lanes.Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                        .Select(l => l.A == p.CurrentSystemId ? l.B : l.A);
                    foreach (int nb in nbs)
                        if (LocalBeaconPos(econ, p.CurrentSystemId, nb).DistanceTo(localPos) <= 24f) { TryJump(nb); return; }
                }
                else
                {
                    var target = econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position))!;
                    if (Pos(target).DistanceTo(b.Position) <= 18f)
                    {
                        inspectedSystemId = target.Id;
                        bool adjacent = econ.Map.Lanes.Any(l =>
                            (l.A == p.CurrentSystemId && l.B == target.Id) || (l.B == p.CurrentSystemId && l.A == target.Id));
                        if (adjacent && target.Id != p.CurrentSystemId) TryJump(target.Id);
                        else RefreshUi();
                    }
                }
            }
        }
        QueueRedraw();
    }

    void ClearChildren(Node? container)
    {
        if (container == null) return;
        foreach (var child in container.GetChildren()) { container.RemoveChild(child); child.QueueFree(); }
    }

    void RefreshUi()
    {
        if (campaign?.World.Economy.Player == null) return;
        var w = campaign.World;
        var econ = w.Economy;
        var p = econ.Player;
        var firm = PlayerActions.GetPlayerFirm(econ);
        var ent = EnterpriseActions.GetSummary(campaign);

        layerLabel.Text = $"LAYER: {CurrentLayerName}";
        if (dockBtn != null) dockBtn.Text = p.DockedStationId.HasValue ? "Undock (E)" : "Dock at Station (E)";
        if (fightBtn != null) fightBtn.Text = InCombat ? "Disengage / Resolve" : "Engage Raiders";

        dossierLabel.Text =
            $"{campaign.Dossier.CaptainName} ({campaign.Dossier.Archetype})\n" +
            $"Year {w.CurrentYear} · Tick {w.Tick}\n" +
            $"Credits: {firm.Credits:N0} cr\n" +
            $"Fuel: {p.Fuel}/{p.FuelCapacity} · Cargo: {p.CargoUsed}/{p.CargoCapacity}\n" +
            $"Enterprise: {ent.OwnedFreighters} frt ({ent.FreighterDeliveries} del) · {ent.OwnedStations} stn · {ent.OwnedPatrols} pat";

        if (p.ActiveJob is PlayerJob job)
        {
            jobLabel.AddThemeColorOverride("font_color", job.IsUrgentShortage ? coral : amber);
            jobLabel.Text = $"{(job.IsUrgentShortage ? "[URGENT] " : "")}{job.Delivered}/{job.Quantity} {job.Commodity} -> {job.DestStationName} (+{job.BonusCredits}cr)";
        }
        else
        {
            jobLabel.AddThemeColorOverride("font_color", dim);
            jobLabel.Text = "None. Dock at a station for shortage contracts.";
        }

        long totalCr = econ.LaborPoolCredits + econ.Firms.Sum(f => f.Credits);
        auditLabel.AddThemeColorOverride("font_color", totalCr == econ.InitialTotalCredits ? emerald : coral);
        auditLabel.Text = $"LEDGER OK · Active {w.ActiveCharacters.Count}/{w.HardCap} · Archived {w.ArchivedCharacters.Count}";

        chronicleLabel.Text = string.Join("\n", w.History.TakeLast(5).Reverse().Select(h => $"[{h.Year}] {h.Summary}"));

        bool showDocked = !InCombat && p.DockedStationId.HasValue;
        if (dockedGroup != null) dockedGroup.Visible = showDocked;
        if (intelGroup != null) intelGroup.Visible = !showDocked;

        if (showDocked)
        {
            var st = econ.GetStation(p.DockedStationId!.Value);
            stationHeader.Text = $"{st.Name} ({st.Role}) — {econ.GetFirm(st.OwnerFirmId).Name}";
            ClearChildren(marketBox); ClearChildren(jobsBox); ClearChildren(refitBox);

            if (marketBox != null)
            {
                var refBtn = new Button { Text = $"Refuel ({p.Fuel}/{p.FuelCapacity})", CustomMinimumSize = new(0, 22) };
                refBtn.Pressed += () => { var (_, m) = PlayerActions.Refuel(econ, 0); PersistenceChecks.Validate(w); campaign.LastStatus = m; RefreshUi(); };
                marketBox.AddChild(refBtn);

                foreach (var c in CommodityCatalog.All)
                {
                    int stock = st.GetStock(c), cap = st.GetCapacity(c), onBoard = p.GetCargo(c);
                    if (cap == 0 && onBoard == 0) continue;
                    var row = new HBoxContainer(); marketBox.AddChild(row);
                    row.AddChild(new Label { Text = $"{c} ({stock}/{cap})", CustomMinimumSize = new(96, 0) });
                    if (st.AvailableToSell(c) > 0)
                    {
                        var cc = c;
                        var b = new Button { Text = $"B5 ({PlayerActions.GetStationSellPrice(st, c)})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
                        b.Pressed += () => { var (_, m) = PlayerActions.BuyCommodity(econ, cc, 5); PersistenceChecks.Validate(w); campaign.LastStatus = m; RefreshUi(); };
                        row.AddChild(b);
                    }
                    if (onBoard > 0 && st.AvailableSpace(c) > 0)
                    {
                        var cc = c;
                        var s = new Button { Text = $"Sell {onBoard} ({PlayerActions.GetStationBuyPrice(st, c)})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
                        s.Pressed += () => { var (_, m) = PlayerActions.SellCommodity(econ, cc, onBoard); PersistenceChecks.Validate(w); campaign.LastStatus = m; RefreshUi(); };
                        row.AddChild(s);
                    }
                }
            }
            if (jobsBox != null)
            {
                foreach (var j in PlayerActions.GetAvailableJobs(econ).Take(3))
                {
                    var jc = j;
                    var jb = new Button { Text = $"{(j.IsUrgentShortage ? "! " : "")}{j.Quantity} {j.Commodity} -> {j.DestStationName} (+{j.BonusCredits}cr)", Disabled = p.ActiveJob != null, CustomMinimumSize = new(0, 22) };
                    jb.Pressed += () => { var (_, m) = PlayerActions.AcceptJob(econ, jc); campaign.LastStatus = m; RefreshUi(); };
                    jobsBox.AddChild(jb);
                }
            }
            if (refitBox != null)
            {
                foreach (string slot in new[] { "cargo", "engine", "fuel" })
                {
                    var upg = PlayerActions.GetNextRefit(p, slot);
                    string sc = slot;
                    var rb = new Button { Text = upg != null ? $"{upg.Name} ({upg.Cost}cr)" : $"{slot.ToUpperInvariant()}: MAX", Disabled = upg == null, CustomMinimumSize = new(0, 22) };
                    rb.Pressed += () => { var (_, m) = PlayerActions.BuyRefit(econ, sc); PersistenceChecks.Validate(w); campaign.LastStatus = m; RefreshUi(); };
                    refitBox.AddChild(rb);
                }
            }
        }
        else
        {
            int sid = inspectedSystemId >= 0 && inspectedSystemId < econ.Map.Systems.Length ? inspectedSystemId : p.CurrentSystemId;
            var sys = econ.Map.Systems[sid];
            diagram?.SetSystem(sys);
            int age = CampaignEngine.IntelAge(campaign, sid);
            string intelTxt = age < 0 ? "UNEXPLORED" : age == 0 ? "LIVE INTEL" : $"STALE ({age}t)";
            sysHeader.Text = $"{(string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name)} · {intelTxt}";
            var sb = new StringBuilder();
            foreach (var st in sys.Stars) sb.AppendLine($"★ {st.Type} {st.MassSolar:F2}M☉ {st.TemperatureK}K");
            if (sys.Bodies != null)
                foreach (var b in sys.Bodies.Take(6))
                    sb.AppendLine($"#{b.Index} {b.Kind} @ {b.OrbitAu:F2} AU {(b.Habitability > 0 ? $"Hab {(int)(b.Habitability * 100)}%" : "")}");
            sysBodiesLabel.Text = sb.ToString().TrimEnd();
        }
    }

    internal static Color StarColor(string type) => type switch
    {
        "O" => new("9bb8ff"), "B" => new("b5d0ff"), "A" => new("dce8ff"), "F" => new("f6f4e8"),
        "G" => new("ffe7a3"), "K" => new("ffbd73"), "M" => new("ff8a6b"),
        "WD" => new("c9f6ff"), "NS" => new("c79dff"), "BH" => new("ff9e5e"), _ => new("e5efff")
    };

    Vector2 HaulerWorldPos(EconomyWorld w, Hauler h, double subTick)
    {
        var curSys = w.Map.Systems[h.CurrentSystemId];
        var c = h.ActiveContract;
        if (c != null && c.Route.Length > 1 && c.RouteStep < c.Route.Length - 1)
        {
            var a = w.Map.Systems[c.Route[c.RouteStep]];
            var b = w.Map.Systems[c.Route[c.RouteStep + 1]];
            double len = Math.Max(1.0, Pathfinding.Distance(w.Map, a.Id, b.Id));
            double t = Math.Clamp((c.LegProgress + h.Speed * subTick) / len, 0.0, 1.0);
            return new Vector2((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t));
        }
        return new Vector2((float)curSys.X + (h.Id % 3 - 1) * 14f, (float)curSys.Y - 14f);
    }

    public override void _Draw()
    {
        if (campaign?.World.Economy.Player == null) return;

        if (InCombat)
        {
            combatWorld = campaign.ActiveEncounter;
            DrawCombat();
            return;
        }

        if (InSystemLayer)
        {
            DrawSystemPilotLayer();
            return;
        }

        DrawGalacticAndSectorLayers();
    }

    void DrawGalacticAndSectorLayers()
    {
        var w = campaign!.World;
        var econ = w.Economy;
        var m = econ.Map;
        var p = econ.Player!;

        // Lanes & blockades
        foreach (var l in m.Lanes)
        {
            bool disrupted = Pathfinding.IsLaneDisrupted(econ, l.A, l.B);
            bool fromPlayer = l.A == p.CurrentSystemId || l.B == p.CurrentSystemId;
            var pa = Pos(m.Systems[l.A]);
            var pb = Pos(m.Systems[l.B]);
            DrawLine(pa, pb, disrupted ? coral : fromPlayer ? new Color(mint, 0.55f) : new Color("2f4b6e"), disrupted ? 2.5f : fromPlayer ? 1.8f : 1.3f, true);
            if (disrupted)
                DrawString(ThemeDB.FallbackFont, (pa + pb) * 0.5f + new Vector2(-24, -6), "BLOCKADE", fontSize: 10, modulate: coral);
        }

        // Stars & Fog-of-War Intel
        foreach (var s in m.Systems)
        {
            Vector2 sp = Pos(s);
            Color sc = StarColor(s.Stars[0].Type);
            DrawCircle(sp, 4.5f, sc);
            string label = string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;
            DrawString(ThemeDB.FallbackFont, sp + new Vector2(9, 14), label, fontSize: 10, modulate: dim);
            int age = CampaignEngine.IntelAge(campaign, s.Id);
            string tag = age < 0 ? "UNEXPLORED" : age == 0 ? "LIVE" : $"STALE {age}t";
            DrawString(ThemeDB.FallbackFont, sp + new Vector2(9, -4), tag, fontSize: 9, modulate: age < 0 ? dim : age == 0 ? emerald : amber);
        }

        // Stations & pulsing shortage alerts
        foreach (var st in econ.Stations)
        {
            var sp = Pos(m.Systems[st.SystemId]);
            bool shortage = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal))
                || st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal));
            Color col = st.Role switch { "mine" => amber, "fuel_depot" => cyan, "refinery" => violet, "factory" => new Color("f082ff"), _ => emerald };
            DrawArc(sp, 9.5f, 0, MathF.Tau, 6, col, 2f, true);
            if (shortage)
            {
                float pulse = 13f + 3f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f);
                DrawArc(sp, pulse, 0, MathF.Tau, 24, coral, 1.8f, true);
            }
        }

        // Sector Traffic Layer (smoothly interpolated haulers & patrols)
        if (InSectorLayer)
        {
            double subTick = simRunning ? Math.Clamp(tickAccum, 0, 1) : 0;
            foreach (var h in econ.Haulers)
            {
                var wp = HaulerWorldPos(econ, h, subTick);
                var hp = Pos(wp.X, wp.Y);
                Color hc = h.OwnerFirmId == p.FirmId ? mint : h.State == HaulerState.HeadingToDropoff ? emerald : cyan;
                DrawCircle(hp, 5f, hc);
                DrawArc(hp, 7.5f, 0, MathF.Tau, 14, new Color(hc, 0.5f), 1.2f, true);
            }
            foreach (var fl in w.DelegatedFleets)
            {
                var fp = Pos(m.Systems[fl.CurrentSystemId]) + new Vector2(-14, -18);
                Color fc = fl.Policy == "Responding" ? amber : cyan;
                DrawArc(fp, 6f, 0, MathF.Tau, 12, fc, 1.8f, true);
                DrawString(ThemeDB.FallbackFont, fp + new Vector2(8, 4), fl.Policy == "Responding" ? "QRF!" : "PATROL", fontSize: 10, modulate: fc);
            }
        }

        // Player beacon
        var pp = Pos(m.Systems[p.CurrentSystemId]);
        float pPulse = 15f + 3f * MathF.Sin((float)Time.GetTicksMsec() * 0.006f);
        DrawArc(pp, pPulse, 0, MathF.Tau, 32, mint, 2.4f, true);
        DrawString(ThemeDB.FallbackFont, pp + new Vector2(-18, -18), "YOU", fontSize: 11, modulate: mint);

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"{CurrentLayerName}  /  YEAR {w.CurrentYear}  /  ZOOM {zoom:F2}×  (SCROLL IN FOR SYSTEM & PLANETS)",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            campaign.LastStatus, fontSize: 12, modulate: amber);
    }

    void DrawSystemPilotLayer()
    {
        var w = campaign!.World;
        var econ = w.Economy;
        var p = econ.Player!;
        int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
        bool playerIsHere = viewSysId == p.CurrentSystemId;
        var sys = econ.Map.Systems[viewSysId];
        Vector2 origin = Center;

        // Parallax starfield
        foreach (var bg in LocalBgStars)
        {
            Vector2 sp = origin + bg - shipPos * 0.12f;
            if (sp.X > LeftWidth && sp.X < Size.X - ActiveRightWidth)
                DrawCircle(sp, 1.1f, new Color(pale, 0.25f));
        }

        // Habitable Zone + Real Orbital Planets, Belts & Moons!
        double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
        double hzIn = 0.72 * Math.Sqrt(totalLum), hzOut = 1.45 * Math.Sqrt(totalLum);
        var bodies = sys.Bodies ?? [];
        double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOut * 1.2) : Math.Max(2.0, hzOut * 1.4);
        float MapAu(double au) => 34f + 215f * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));

        if (sys.Stars[0].Type != "BH")
        {
            float rIn = MapAu(hzIn), rOut = MapAu(hzOut);
            DrawArc(origin, (rIn + rOut) * 0.5f, 0, MathF.Tau, 64, new Color("4be38a", 0.09f), Math.Max(4f, rOut - rIn), true);
        }

        foreach (var b in bodies)
        {
            float r = MapAu(b.OrbitAu);
            if (b.Kind == "belt")
            {
                DrawArc(origin, r, 0, MathF.Tau, 64, new Color("8da0b8", 0.22f), 4f, true);
                continue;
            }
            DrawArc(origin, r, 0, MathF.Tau, 64, new Color("253c59", 0.45f), 1f, true);
            float ang = (float)((sys.Id * 1.7 + b.Index * 2.399963) % MathF.Tau);
            Vector2 bp = origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
            Color bc = b.Kind switch
            {
                "molten" => new("ff7347"), "rocky" => new("c4a882"), "temperate" => new("5be0a0"),
                "gas" => new("e8b878"), "ice" => new("9be0ff"), "rogue" => new("a28cff"), _ => pale
            };
            float br = b.Kind == "gas" ? 8.5f : b.Kind == "temperate" ? 6f : 4.5f;
            DrawCircle(bp, br, bc);
            for (int mi = 0; mi < Math.Min(b.Moons, 4); mi++)
            {
                float ma = ang + 0.7f + mi * 1.5f;
                DrawCircle(bp + new Vector2(MathF.Cos(ma), MathF.Sin(ma)) * (br + 4.5f), 1.4f, pale);
            }
        }

        // Central star(s)
        for (int i = 0; i < sys.Stars.Length; i++)
        {
            Vector2 off = i == 0 ? Vector2.Zero : new Vector2(i == 1 ? 18f : -15f, i == 1 ? -12f : 14f);
            float sr = i == 0 ? 22f : 10f;
            Color sc = StarColor(sys.Stars[i].Type);
            DrawCircle(origin + off, sr * 1.9f, new Color(sc, 0.14f));
            DrawCircle(origin + off, sr, sc);
        }

        // Stations & Docking Rings
        foreach (var st in econ.Stations.Where(x => x.SystemId == viewSysId))
        {
            Vector2 sp = origin + LocalStationPos(econ, st);
            bool inRange = playerIsHere && !p.DockedStationId.HasValue && LocalStationPos(econ, st).DistanceTo(shipPos) <= 60f;
            DrawArc(sp, 54f, 0, MathF.Tau, 36, inRange ? emerald : new Color(cyan, 0.35f), inRange ? 2.2f : 1.2f, true);
            DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), new Color("1b2f4d"));
            DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), mint, filled: false, width: 2f);
            DrawString(ThemeDB.FallbackFont, sp + new Vector2(-40, -18), st.Name, fontSize: 11, modulate: pale);
            if (inRange) DrawString(ThemeDB.FallbackFont, sp + new Vector2(-28, 28), "[E] DOCK", fontSize: 11, modulate: emerald);
        }

        // Jump Beacons
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId)
            .Select(l => l.A == viewSysId ? l.B : l.A))
        {
            var bLocal = LocalBeaconPos(econ, viewSysId, nb);
            var bp = origin + bLocal;
            bool blocked = Pathfinding.IsLaneDisrupted(econ, viewSysId, nb);
            bool near = playerIsHere && !p.DockedStationId.HasValue && bLocal.DistanceTo(shipPos) <= 46f;
            Color bc = blocked ? coral : near ? mint : cyan;
            DrawArc(bp, 22f, 0, MathF.Tau, 24, bc, near ? 2.2f : 1.3f, true);
            string nbName = string.IsNullOrEmpty(econ.Map.Systems[nb].Name) ? $"VW-{nb:D5}" : econ.Map.Systems[nb].Name;
            DrawString(ThemeDB.FallbackFont, bp + new Vector2(-34, -26), $"{nbName} ({PlayerActions.JumpFuelCost(econ, viewSysId, nb)}F)", fontSize: 10, modulate: bc);
            if (near && !blocked) DrawString(ThemeDB.FallbackFont, bp + new Vector2(-26, 34), "[J] JUMP", fontSize: 10, modulate: mint);
        }

        // Player Ship (only drawn when viewing the player's current system)
        if (playerIsHere)
        {
            Vector2 spDraw = origin + shipPos;
            Vector2 fwd = new(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
            Vector2 right = new(-fwd.Y, fwd.X);
            if (shipThrusting)
                DrawPolygon([spDraw - fwd * 9f + right * 4f, spDraw - fwd * 9f - right * 4f, spDraw - fwd * 22f], [new Color("ffae42", 0.85f)]);
            Vector2[] hull = [spDraw + fwd * 14f, spDraw + fwd * 2f + right * 9f, spDraw - fwd * 10f + right * 11f, spDraw - fwd * 8f, spDraw - fwd * 10f - right * 11f, spDraw + fwd * 2f - right * 9f];
            DrawColoredPolygon(hull, new Color("355070"));
            DrawPolyline([.. hull, hull[0]], mint, 1.8f, true);
            DrawCircle(spDraw + fwd * 4f, 2.6f, cyan);
        }

        string sysLabel = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        string headerText = playerIsHere
            ? $"SYSTEM / PILOT  /  {sysLabel.ToUpperInvariant()}  /  SPEED {shipVel.Length():F0} u/s  (SCROLL OUT FOR GALAXY)"
            : $"REMOTE SYSTEM  /  {sysLabel.ToUpperInvariant()}  (PRESS F TO RETURN TO YOUR SHIP · SCROLL OUT FOR GALAXY)";
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28), headerText, fontSize: 12, modulate: playerIsHere ? mint : amber);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18), campaign.LastStatus, fontSize: 11, modulate: amber);
    }

    sealed partial class SystemDiagram : Control
    {
        StarSystem? sys;
        public void SetSystem(StarSystem s) { sys = s; QueueRedraw(); }
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color("0a1322"));
            DrawRect(new Rect2(Vector2.Zero, Size), new Color("253b59"), filled: false, width: 1f);
            if (sys == null) return;
            Vector2 center = Size / 2f;
            float maxR = Math.Min(Size.X, Size.Y) * 0.44f;
            var bodies = sys.Bodies ?? [];
            double maxAu = bodies.Length > 0 ? bodies[^1].OrbitAu : 2.0;
            float MapAu(double au) => 14f + (maxR - 14f) * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));
            DrawCircle(center, 6f, StarColor(sys.Stars[0].Type));
            foreach (var b in bodies)
            {
                float r = MapAu(b.OrbitAu);
                DrawArc(center, r, 0, MathF.Tau, 36, new Color("2a415e", 0.55f), 1f, true);
                if (b.Kind == "belt") continue;
                float a = (float)((sys.Id * 1.7 + b.Index * 2.399963) % MathF.Tau);
                DrawCircle(center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r, b.Kind == "gas" ? 4.2f : 2.8f,
                    b.Kind == "temperate" ? new Color("5be0a0") : new Color("c4a882"));
            }
        }
    }
}

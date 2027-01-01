using Godot;
using Voidwright;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Text;

public partial class Atlas : Node2D
{
    const float LeftWidth = 240f;
    const float RightWidth = 316f;
    const float TopBarHeight = 42f;

    // Seamless Zoom Layer Thresholds. Below SystemZoomThreshold the
    // view is GALACTIC (flows only — never individual ships).
    const float SystemZoomThreshold = 7.50f;

    // Local system world units (SYSTEM-SCALE-SCOPE.md, Phase 1 feel slice).
    // System diameter ~14,000-15,000 units; gate ring at 7,000.
    const float SystemRadius = 7000f;
    const float StationRingMin = 3800f;
    const float StationRingMax = 5200f;
    const float DockRadius = 200f;
    const float JumpRadius = 160f;
    const float LocalCruiseBase = 120f; // u/s at base engine tier
    const float JumpDurationSeconds = 3.0f; // charge / vulnerable window at the gate
    const float JumpTransitSeconds = 4.0f; // in-lane traversal, camera follows ship

    CampaignState? campaign;
    // Cached top trade opportunities for galactic-map flow arcs.
    // Refreshed at most every 20 world ticks (see RefreshTradeArcsCache),
    // never recomputed per frame in _Draw.
    List<TradeOpportunity> _tradeArcsCache = new();
    int _tradeArcsLastTick = int.MinValue;
    bool simRunning = true;
    double tickAccum;
    double ticksPerSec = 1.5;
    double combatAccum;

    // Camera & Zoom state (starts zoomed out on the whole galaxy!)
    Vector2 pan = Vector2.Zero;
    Vector2? _panGlideTarget; // Visual Slice 41: smooth galactic-map camera glide target.
    Vector2 sysPan = Vector2.Zero; // decoupled camera offset in world units (right-drag)
    bool cameraLocked = true; // locked: camera follows ship; decoupled: free pan
    float zoom = 0.88f;
    int inspectedSystemId = -1;
    int focusedSystemId = -1;
    int hoveredSystemId = -1;
    // Phase 19: cached hover jump-route. Recomputed only when the
    // hovered target or the player's current system changes.
    int _hoverRouteTargetId = -1;
    int _hoverRouteStartId = -1;
    int[]? _hoverRoutePath;
    bool isSmokeMode;
    bool captureMode;
    string captureOut = "";
    string captureModeName = "campaign";
    int captureFrames;
    Vector2? capturePickPos;

    // Local System / Pilot Flight state (world units, see SystemRadius)
    Vector2 shipPos = new(130, 0);
    Vector2 shipVel = Vector2.Zero;
    float shipAngle = -MathF.PI / 2f;
    bool shipThrusting;
    // Rolling world-space exhaust trail (oldest first, capped at 12).
    // Cleared on system jump / mode switch (see ClearEngineTrail callers).
    readonly List<Vector2> engineTrail = new();
    void ClearEngineTrail() => engineTrail.Clear();
    bool jumping;
    // Auto Pilot: destination set by right-clicking a PoI, flown by
    // steering shipAngle/shipVel in the flight block. Player ship only;
    // fleet freighters are NPC haulers on the conserved ledger.
    bool autoPilot;
    AutoPilotDest? autoDest;
    Rect2 _lastAutopilotCancelRect;
    PopupMenu? poiMenu;
    Label? poiInfoLabel;
    Button? poiActionButton;
    Button? poiBookmarkButton;
    OptionButton? bookmarksOpt;
    string _lastBookmarkSignature = "";
    string poiActionKind = "";
    int poiActionStationId = -1;
    int poiActionTargetSys = -1;
    // DestSystemId: system containing the PoI (may differ from the
    // player's current system; autopilot hops gates until it arrives).
    sealed record AutoPilotDest(string Kind, int StationId, int TargetSys, int BodyIndex, string Label, int DestSystemId);
    readonly List<(Rect2 Rect, int StationId)> _systemStationDockRects = new();
    int jumpTargetSys = -1;
    float jumpRemaining; // charge / vulnerable window
    float jumpTransitRemaining; // in-lane traversal after charging
    bool jumpTransiting;
    // Hyperspace arrival presentation (Visual Slice 21). Set only on a
    // successful CompleteJump; decayed in _Process, drawn in _Draw.
    float _warpFlashTimer; // 0.45s cyan-white flash on emergence
    float _arrivalBannerTimer; // 3.0s system-arrival banner
    int _arrivalSystemId = -1;
    string _arrivalTitle = ""; // spaced "ENTERING <SYSTEM NAME>"
    string _arrivalSubtitle = ""; // faction name or UNCLAIMED FRONTIER
    string _arrivalEventTag = ""; // active galaxy event tag, or ""
    string? _arrivalEmblemName; // SpriteBank emblem key, or null
    // Visual Slice 42: diegetic milestone toasts. Pure _Draw, zero Controls.
    EconomyWorld? _toastEconomy; // identity guard: reset baseline on world change
    int _lastMilestoneEventCount;
    float _toastTimer; // remaining toast lifetime (3.2s milestone / 2.6s save-load)
    float _toastDuration = 3.2f; // full lifetime of the current toast, for fade math
    string _toastTitle = "";
    string _toastDetail = "";
    Color _toastAccent = new("ffd166");
    // Presentation-only hauler positions (world units), integrated at
    // local cruise speed every frame — never derived from tick state.
    readonly Dictionary<int, Vector2> haulerVisualPos = new();
    readonly Dictionary<int, int> haulerVisualSys = new();
    // Phase: 0 = fly to station, 1 = dwell at station, 2 = fly to gate.
    readonly Dictionary<int, int> haulerPhase = new();
    readonly Dictionary<int, float> haulerDwell = new();
    readonly Dictionary<int, Vector2> haulerVisualDir = new();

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
    CelestialRenderer? celestials;
    Panel? leftPanel, rightPanel, newUniverseCard;
    ColorRect? newUniverseBackdrop;
    ScrollContainer? leftScroll, rightScroll;
    VBoxContainer? devDrawer, dockedGroup, intelGroup, marketBox, jobsBox, refitBox;
    Control? stationServicesCard, marketCard, refitCard;
    SystemEconomyPanel? systemEconomyPanel;
    Button? playBtn, dockBtn, fightBtn, devToggleBtn, jobPlotBtn;
    int _activeContractPlotSystemId = -1;
    IntelMenu? intelMenu;
    FleetMenu? fleetMenu;
    DockMenu? dockMenu;
    SkirmishMenu? skirmishMenu;
    PauseMenu? pauseMenu;
    TitleScreen? titleScreen;
    bool _labMode;
    bool _observatoryMode;
    PanelContainer? commandBar;
    PanelContainer? mapLayerBar;
    Button? mapTerritoryBtn, mapTradeBtn, mapPatrolsBtn, mapEventsBtn;
    bool _showMapTerritory = true, _showMapTrade = true, _showMapPatrols = true, _showMapEvents = true;
    HudOverlay? hudOverlay;
    Button? cmdIntelBtn, cmdMapBtn, cmdFleetBtn, cmdFittingsBtn, cmdCargoBtn, cmdStationBtn, cmdMenuBtn;
    LineEdit? nuSeedEdit;
    LineEdit? galaxySearchEdit;
    HBoxContainer? galaxySearchRow;
    OptionButton? nuSizeOpt, nuShapeOpt, nuPresetOpt;
    Label? nuBriefLine1, nuBriefLine2;
    bool NewUniverseOpen => newUniverseBackdrop != null && newUniverseBackdrop.Visible;
    readonly OptionButton speedOpt = new();
    readonly Label layerLabel = new(), dossierLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        jobLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        auditLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
        obsTelemetryLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart },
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
    float _targetCombatZoom = 0.85f; // Visual Slice 40: wheel target; combatZoom lerps toward it in _Process.
    bool combatShieldKeyPrev;
    bool combatSystemKeyPrev;
    bool combatShieldFocusKeyPrev;
    bool _combatPaused; // Visual Slice 26: tactical pause freezes CombatEngine.Step only.
    // Phase 60: last SkirmishMenu launch, for AAR [Rematch] / [Change Setup].
    bool _activeEncounterIsSkirmish;
    string _lastSkirmishScenario = "";
    CombatMode _lastSkirmishMode;
    string _lastSkirmishHull = "";
    int _lastSkirmishSeed;
    Dictionary<int, string>? _lastSkirmishFittedWeapons;
    bool _combatAutofire = true;
    bool _combatPlayerAutopilot = false;
    bool _combatScorecardOpen; // Phase 68: live [B] battle scorecard overlay.
    bool _combatRangeOverlay; // Phase 78: toggleable [N] tactical range-ring overlay.
    float _combatSpeedScale = 1.0f; // Phase 30: 0.5x / 1.0x / 1.5x tactical speed.

    bool InCombat => campaign?.ActiveEncounter != null;
    bool AnyModalOpen => NewUniverseOpen || intelMenu?.Visible == true || fleetMenu?.Visible == true || dockMenu?.Visible == true || titleScreen?.Visible == true || poiMenu?.Visible == true || skirmishMenu?.Visible == true;
    bool InSystemLayer => !InCombat && zoom >= SystemZoomThreshold;
    string CurrentLayerName => InCombat ? "COMBAT" : InSystemLayer ? "SYSTEM / PILOT" : "GALACTIC";

    bool _showLeftDrawer = false;
    bool _showRightInspector = false;
    PanelContainer? floatingUtilityBar;
    Button? floatPlayBtn, floatSpeedBtn, floatLayerBtn, floatDockBtn, floatInspectorBtn;

    float ActiveLeftWidth => (leftPanel != null && leftPanel.Visible) ? LeftWidth : 0f;
    float ActiveRightWidth => (rightPanel != null && rightPanel.Visible) ? RightWidth : 0f;
    Vector2 Size => GetViewportRect().Size;
    Vector2 Center => new((ActiveLeftWidth + (Size.X - ActiveRightWidth)) / 2f, Size.Y / 2f);
    float WorldRadius => (float)(campaign?.World.Economy.Map.Settings.Radius ?? 450.0);
    float ScaleFactor => Math.Max(0.0001f, Math.Min(Size.X - ActiveLeftWidth - ActiveRightWidth - 48f, Size.Y - 110f) / (2f * WorldRadius) * zoom);
    // World units -> screen px for the local system layer: fit the
    // 15,000-unit diameter at the system threshold, zoom in beyond it.
    float SysScale => Math.Max(0.0001f, Math.Min(Size.X - ActiveLeftWidth - ActiveRightWidth - 48f, Size.Y - 110f) / (2f * (SystemRadius + 500f)) * (float)Math.Clamp(zoom / SystemZoomThreshold, 1.0, 8.0));
    float FollowFactor() => (float)Math.Clamp((zoom - SystemZoomThreshold) / SystemZoomThreshold, 0.0, 1.0);
    // Locked: origin tracks the ship (ramping in past the threshold).
    // Decoupled: origin is a free pan offset, ship movement does not move it.
    Vector2 SystemOrigin(bool playerIsHere) => cameraLocked && playerIsHere
        ? Center - shipPos * SysScale * FollowFactor()
        : Center + sysPan * SysScale;
    Vector2 Pos(double x, double y) => Center + pan + new Vector2((float)x, (float)y) * ScaleFactor;
    Vector2 Pos(StarSystem s) => Pos(s.X, s.Y);

    public override void _Ready()
    {
        isSmokeMode = OS.GetCmdlineUserArgs().Contains("--smoke");
        GetWindow().MinSize = new Vector2I(980, 660);
        if (!isSmokeMode) RestoreWindowState();
        var theme = UiTheme.Create();

        // Procedural deep-space backdrop + celestial shader layer (behind UI & _Draw)
        celestials = new CelestialRenderer();
        AddChild(celestials);

        // Volumetric shader-backed combat explosion pool (above ships/Atlas._Draw, below additive glow & UI)
        explosionShaderPool = new ExplosionShaderPool();
        AddChild(explosionShaderPool);

        // Additive-blended combat light/bloom/plasma/explosion layer (above normal _Draw, below UI)
        combatGlowLayer = new CombatGlowLayer(this);
        AddChild(combatGlowLayer);

        poiMenu = new PopupMenu();
        poiMenu.IdPressed += OnPoiMenuPressed;
        AddChild(poiMenu);

        // Left HUD Sidebar (frosted dark glass)
        leftPanel = new Panel { Size = new(LeftWidth, Size.Y), Theme = theme };
        leftPanel.AddThemeStyleboxOverride("panel", UiTheme.MakeSidebarStyle(isLeft: true));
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

        var titleRow = new HBoxContainer();
        ui.AddChild(titleRow);
        var titleLbl = new Label { Text = "VOIDWRIGHT", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleLbl.AddThemeFontSizeOverride("font_size", 20);
        titleLbl.AddThemeColorOverride("font_color", pale);
        titleRow.AddChild(titleLbl);
        var closeLeftBtn = new Button { Text = "✕", CustomMinimumSize = new(26, 24), FocusMode = Control.FocusModeEnum.None };
        closeLeftBtn.Pressed += () => { _showLeftDrawer = false; RefreshUi(); QueueRedraw(); };
        titleRow.AddChild(closeLeftBtn);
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
        UiTheme.StyleAccentButton(dockBtn, mint);
        fightBtn = AddBtn(ui, "Engage Raiders", ToggleEncounter);
        UiTheme.StyleAccentButton(fightBtn, coral);
        var capitalBtn = AddBtn(ui, "Combat Skirmish...", OpenSkirmishMenu);
        UiTheme.StyleAccentButton(capitalBtn, amber);

        var ioRow = new HBoxContainer();
        ui.AddChild(ioRow);
        var bSave = new Button { Text = "Save", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bSave.Pressed += SaveCampaign;
        var bLoad = new Button { Text = "Reload", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bLoad.Pressed += LoadCampaign;
        ioRow.AddChild(bSave);
        ioRow.AddChild(bLoad);

        // Phase 54: bookmarks quick-jump dropdown (hidden until >=1 bookmark).
        bookmarksOpt = new OptionButton
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new(0, 24),
            Visible = false
        };
        bookmarksOpt.ItemSelected += idx => OnBookmarksSelected(idx);
        ui.AddChild(bookmarksOpt);

        AddBtn(ui, "New Universe...", OpenNewUniverseModal);

        // Phase 62: galaxy map quick-search (hidden during Combat via RefreshUi).
        galaxySearchRow = new HBoxContainer();
        ui.AddChild(galaxySearchRow);
        galaxySearchEdit = new LineEdit
        {
            PlaceholderText = "Find star system...",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        galaxySearchEdit.TextSubmitted += _ => DoGalaxySearch();
        galaxySearchRow.AddChild(galaxySearchEdit);
        var galaxySearchGoBtn = new Button { Text = "Go", CustomMinimumSize = new Vector2(36, 24) };
        galaxySearchGoBtn.Pressed += DoGalaxySearch;
        galaxySearchRow.AddChild(galaxySearchGoBtn);

        var capCard = UiTheme.AddCard(ui, "CAPTAIN & SHIP", cyan);
        capCard.AddChild(dossierLabel);
        var jobCard = UiTheme.AddCard(ui, "ACTIVE CONTRACT", amber);
        jobCard.AddChild(jobLabel);
        jobPlotBtn = new Button { Text = "[Plot Course]", CustomMinimumSize = new Vector2(0, 24), Visible = false };
        UiTheme.StyleAccentButton(jobPlotBtn, amber);
        jobPlotBtn.Pressed += () => { if (_activeContractPlotSystemId >= 0) EngageAutopilotToSystem(_activeContractPlotSystemId); };
        jobCard.AddChild(jobPlotBtn);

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
        obsTelemetryLabel.AddThemeColorOverride("font_color", cyan);
        devDrawer.AddChild(obsTelemetryLabel);

        // Right Context Sidebar (frosted dark glass)
        rightPanel = new Panel
        {
            Position = new(Size.X - RightWidth, 0),
            Size = new(RightWidth, Size.Y),
            Theme = theme,
            Visible = true
        };
        rightPanel.AddThemeStyleboxOverride("panel", UiTheme.MakeSidebarStyle(isLeft: false));
        AddChild(rightPanel);
        rightScroll = new ScrollContainer
        {
            Position = new(10, 10),
            Size = new(RightWidth - 20, Math.Max(100, Size.Y - 20)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightPanel.AddChild(rightScroll);
        var rui = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rui.AddThemeConstantOverride("separation", 6);
        rightScroll.AddChild(rui);

        var rightHeaderRow = new HBoxContainer();
        rui.AddChild(rightHeaderRow);
        var rightTitleLbl = new Label { Text = "INSPECTOR", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightTitleLbl.AddThemeFontSizeOverride("font_size", 11);
        rightTitleLbl.AddThemeColorOverride("font_color", mint);
        rightHeaderRow.AddChild(rightTitleLbl);
        var closeRightBtn = new Button { Text = "✕", CustomMinimumSize = new(26, 22), FocusMode = Control.FocusModeEnum.None };
        closeRightBtn.Pressed += () => { _showRightInspector = false; RefreshUi(); QueueRedraw(); };
        rightHeaderRow.AddChild(closeRightBtn);

        // Compact floating top-left utility bar (replaces permanent left sidebar)
        floatingUtilityBar = new PanelContainer { Position = new(12f, 52f), Visible = false };
        floatingUtilityBar.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(0.043f, 0.075f, 0.133f, 0.88f), UiTheme.BorderSubtle, 1, 6, 6, 4));
        var fRow = new HBoxContainer();
        fRow.AddThemeConstantOverride("separation", 4);
        floatingUtilityBar.AddChild(fRow);
        var menuBtn = new Button { Text = "☰", TooltipText = "Toggle Drawer / Dev Tools", CustomMinimumSize = new(28, 24), FocusMode = Control.FocusModeEnum.None };
        menuBtn.Pressed += () => { _showLeftDrawer = !_showLeftDrawer; RefreshUi(); QueueRedraw(); };
        fRow.AddChild(menuBtn);
        floatPlayBtn = new Button { Text = "Pause", CustomMinimumSize = new(46, 24), FocusMode = Control.FocusModeEnum.None };
        floatPlayBtn.Pressed += TogglePause;
        fRow.AddChild(floatPlayBtn);
        floatSpeedBtn = new Button { Text = "1.5×", CustomMinimumSize = new(38, 24), FocusMode = Control.FocusModeEnum.None };
        floatSpeedBtn.Pressed += () =>
        {
            int next = (speedOpt.Selected + 1) % 4;
            speedOpt.Selected = next;
            ticksPerSec = next switch { 0 => 0.5, 1 => 1.5, 2 => 4.0, _ => 12.0 };
            RefreshUi();
        };
        fRow.AddChild(floatSpeedBtn);
        floatLayerBtn = new Button { Text = "Ship (F)", CustomMinimumSize = new(56, 24), FocusMode = Control.FocusModeEnum.None };
        floatLayerBtn.Pressed += () => { if (InSystemLayer) ZoomToGalaxy(); else ZoomToShip(); };
        fRow.AddChild(floatLayerBtn);
        floatDockBtn = new Button { Text = "Undock (E)", CustomMinimumSize = new(70, 24), FocusMode = Control.FocusModeEnum.None };
        UiTheme.StyleAccentButton(floatDockBtn, mint);
        floatDockBtn.Pressed += ToggleDock;
        fRow.AddChild(floatDockBtn);
        floatInspectorBtn = new Button { Text = "Inspector", CustomMinimumSize = new(64, 24), FocusMode = Control.FocusModeEnum.None };
        floatInspectorBtn.Pressed += () => { _showRightInspector = !_showRightInspector; RefreshUi(); QueueRedraw(); };
        fRow.AddChild(floatInspectorBtn);
        AddChild(floatingUtilityBar);

        // Context A: Docked Station (Market, Contracts, Refit, Enterprise)
        dockedGroup = new VBoxContainer();
        dockedGroup.AddThemeConstantOverride("separation", 6);
        rui.AddChild(dockedGroup);
        stationServicesCard = UiTheme.AddCard(dockedGroup, "STATION SERVICES", mint);
        stationServicesCard.AddChild(stationHeader);
        marketCard = UiTheme.AddCard(dockedGroup, "MARKET", emerald, separation: 3);
        marketBox = new VBoxContainer(); marketBox.AddThemeConstantOverride("separation", 3);
        marketCard.AddChild(marketBox);
        var jobsCard = UiTheme.AddCard(dockedGroup, "SHORTAGE CONTRACTS", amber, separation: 3);
        jobsBox = new VBoxContainer(); jobsBox.AddThemeConstantOverride("separation", 3);
        jobsCard.AddChild(jobsBox);
        refitCard = UiTheme.AddCard(dockedGroup, "REFIT BAY", cyan, separation: 3);
        refitBox = new VBoxContainer(); refitBox.AddThemeConstantOverride("separation", 3);
        refitCard.AddChild(refitBox);
        var entCard = UiTheme.AddCard(dockedGroup, "ENTERPRISE (P7)", mint, separation: 4);
        var er1 = new HBoxContainer(); entCard.AddChild(er1);
        var bFr = new Button { Text = "Freighter (2400)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bFr.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionFreighter(campaign); RefreshUi(); } };
        var bPt = new Button { Text = "Patrol (2800)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bPt.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionPatrol(campaign); RefreshUi(); } };
        er1.AddChild(bFr); er1.AddChild(bPt);
        var er2 = new HBoxContainer(); entCard.AddChild(er2);
        var bMn = new Button { Text = "Build Mine (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bMn.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "mine"); RefreshUi(); } };
        var bRf = new Button { Text = "Refinery (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bRf.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "refinery"); RefreshUi(); } };
        er2.AddChild(bMn); er2.AddChild(bRf);

        // Context B: System Inspector & Bodies (when undocked or inspecting a star)
        intelGroup = new VBoxContainer { Visible = false };
        intelGroup.AddThemeConstantOverride("separation", 6);
        rui.AddChild(intelGroup);
        var sysCard = UiTheme.AddCard(intelGroup, "SYSTEM & ORBITAL BODIES", mint);
        diagram = new SystemDiagram { CustomMinimumSize = new(RightWidth - 48, 140) };
        sysCard.AddChild(diagram);
        sysCard.AddChild(sysHeader);
        sysCard.AddChild(sysBodiesLabel);

        systemEconomyPanel = new SystemEconomyPanel();
        rui.AddChild(systemEconomyPanel);

        var poiCard = UiTheme.AddCard(rui, "POINT OF INTEREST", mint);
        poiInfoLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Text = "Left-click a station, gate or planet for details." };
        poiCard.AddChild(poiInfoLabel);
        poiActionButton = new Button { Text = "Set Destination", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22), Visible = false };
        poiActionButton.Pressed += OnPoiActionPressed;
        poiCard.AddChild(poiActionButton);
        // Phase 54: bookmark toggle for the inspected system, no IntelMenu needed.
        poiBookmarkButton = new Button { Text = "★ Bookmark", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22), Visible = false };
        poiBookmarkButton.Pressed += () =>
        {
            if (campaign?.World.Economy.Player == null || inspectedSystemId < 0) return;
            PlayerActions.ToggleBookmark(campaign.World.Economy, inspectedSystemId);
            RefreshUi();
        };
        poiCard.AddChild(poiBookmarkButton);

        var chronCard = UiTheme.AddCard(rui, "GALACTIC CHRONICLE", dim);
        chronCard.AddChild(chronicleLabel);

        BuildNewUniverseModal(theme);

        // Bottom-center Command Bar + tabbed overlays.
        intelMenu = new IntelMenu();
        intelMenu.OnFocusSystem = FocusSystemOnMap;
        intelMenu.OnAutopilotSystem = EngageAutopilotToSystem;
        intelMenu.Layout(Size);
        AddChild(intelMenu);
        fleetMenu = new FleetMenu();
        fleetMenu.OnFocusSystem = sysId => { fleetMenu.Visible = false; FocusSystemOnMap(sysId); };
        fleetMenu.OnAutopilotSystem = sysId => { fleetMenu.Visible = false; EngageAutopilotToSystem(sysId); };
        fleetMenu.Layout(Size);
        AddChild(fleetMenu);
        dockMenu = new DockMenu();
        dockMenu.OnFlyToStation = stationId =>
        {
            if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
            var econ = campaign.World.Economy;
            var target = econ.GetStation(stationId);
            PlayerActions.Undock(econ);
            autoDest = new("Station", target.Id, -1, -1, target.Name, target.SystemId);
            autoPilot = true;
            ZoomToShip();
            campaign.LastStatus = $"Autopilot engaged -> {target.Name}";
            RefreshUi();
            QueueRedraw();
        };
        dockMenu.OnPlotRouteSystem = EngageAutopilotToSystem;
        dockMenu.Layout(Size);
        AddChild(dockMenu);
        skirmishMenu = new SkirmishMenu();
        skirmishMenu.Layout(Size);
        skirmishMenu.OnLaunch = StartSkirmish;
        AddChild(skirmishMenu);
        commandBar = new PanelContainer { Visible = false };
        commandBar.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.PanelBg, UiTheme.BorderAccent, 1, 6, 10, 6));
        var cmdRow = new HBoxContainer();
        cmdRow.AddThemeConstantOverride("separation", 8);
        commandBar.AddChild(cmdRow);
        cmdIntelBtn = new Button { Text = "[I] Intel", CustomMinimumSize = new(0, 26) };
        cmdIntelBtn.Pressed += ToggleIntelMenu;
        cmdRow.AddChild(cmdIntelBtn);
        cmdMapBtn = new Button { Text = "[M] Map/Flight", CustomMinimumSize = new(0, 26) };
        cmdMapBtn.Pressed += ToggleMapFlight;
        cmdRow.AddChild(cmdMapBtn);
        cmdFleetBtn = new Button { Text = "[L] Fleet", CustomMinimumSize = new(0, 26) };
        cmdFleetBtn.Pressed += () => ToggleFleetTab(0);
        cmdRow.AddChild(cmdFleetBtn);
        cmdFittingsBtn = new Button { Text = "[O] Fittings", CustomMinimumSize = new(0, 26) };
        cmdFittingsBtn.Pressed += () => ToggleFleetTab(1);
        cmdRow.AddChild(cmdFittingsBtn);
        cmdCargoBtn = new Button { Text = "[C] Cargo", CustomMinimumSize = new(0, 26) };
        cmdCargoBtn.Pressed += () => ToggleFleetTab(2);
        cmdRow.AddChild(cmdCargoBtn);
        cmdStationBtn = new Button { Text = "[D] Station", CustomMinimumSize = new(0, 26) };
        cmdStationBtn.Pressed += ToggleDockMenu;
        cmdRow.AddChild(cmdStationBtn);
        cmdMenuBtn = new Button { Text = "[≡] [ESC]", CustomMinimumSize = new(0, 26) };
        cmdMenuBtn.Pressed += () => { if (pauseMenu != null) pauseMenu.Visible = !pauseMenu.Visible; };
        cmdRow.AddChild(cmdMenuBtn);
        AddChild(commandBar);
        LayoutCommandBar();
        BuildMapLayerBar();
        hudOverlay = new HudOverlay();
        AddChild(hudOverlay);
        hudOverlay.Layout(Size);
        pauseMenu = new PauseMenu();
        pauseMenu.OnResume = () => { if (pauseMenu != null) pauseMenu.Visible = false; };
        pauseMenu.OnSave = SaveCampaign;
        pauseMenu.OnLoad = LoadCampaign;
        pauseMenu.OnNewUniverse = () => { if (pauseMenu != null) pauseMenu.Visible = false; OpenNewUniverseModal(); };
        pauseMenu.Layout(Size);
        AddChild(pauseMenu);
        titleScreen = new TitleScreen { Visible = !isSmokeMode };
        titleScreen.OnPlayCampaign = () => { _labMode = false; _observatoryMode = false; StartNewGame(42, systems: 150, shape: "spiral"); };
        titleScreen.OnCombatSkirmish = () => { if (titleScreen != null) titleScreen.Visible = false; _labMode = false; _observatoryMode = false; if (campaign == null) StartNewGame(42, systems: 150, shape: "spiral"); ApplyTitleVisibility(); OpenSkirmishMenu(); };
        titleScreen.OnEconomyObservatory = () => { _labMode = false; _observatoryMode = true; StartNewGame(42, systems: 150, shape: "spiral"); _observatoryMode = true; ZoomToGalaxy(); RefreshUi(); };
        titleScreen.OnGalaxyLab = () => { _labMode = true; _observatoryMode = false; ZoomToGalaxy(); RefreshUi(); };
        AddChild(titleScreen);
        titleScreen.Layout(Size);
        ApplyTitleVisibility();
        pauseMenu.OnReturnToTitle = () => { if (titleScreen != null) { titleScreen.Visible = true; ApplyTitleVisibility(); } };

        GetViewport().SizeChanged += OnResize;
        var userArgs = OS.GetCmdlineUserArgs();
        captureMode = userArgs.Contains("--capture");
        if (captureMode)
        {
            int capIdx = Array.IndexOf(userArgs, "--capture");
            captureOut = capIdx >= 0 && capIdx + 1 < userArgs.Length ? userArgs[capIdx + 1] : ArgStr(userArgs, "--out", "capture.png");
            captureModeName = ArgStr(userArgs, "--capture-mode", "campaign").ToLowerInvariant();
            if (captureModeName is not ("title" or "campaign" or "combat" or "combat_action" or "combat_capital" or "combat_late" or "combat_aar" or "combat_siege" or "combat_explosion" or "intel" or "intel_factions" or "intel_market" or "intel_routes" or "intel_systems" or "intel_corps" or "intel_events" or "intel_codex" or "fleet" or "fleet_ships" or "fleet_composition" or "fleet_fittings" or "fleet_cargo" or "fleet_captain" or "fleet_standing" or "fleet_empire" or "fleet_populated" or "fleet_fittings_populated" or "fleet_cargo_populated" or "dock" or "dock_overview" or "dock_market" or "dock_contracts" or "dock_refit" or "dock_shipyard" or "dock_modules" or "dock_faction" or "dock_info" or "skirmish" or "combat_scorecard" or "system" or "pause" or "galaxy_hover" or "new_universe")) captureModeName = "campaign";
            DisplayServer.WindowSetSize(new Vector2I(1280, 720));
            if (captureModeName == "title")
            {
                if (titleScreen != null) titleScreen.Visible = true;
            }
            else
            {
                if (titleScreen != null) titleScreen.Visible = false;
                StartNewGame(42, systems: 150, shape: "spiral");
                switch (captureModeName)
                {
                    case "combat": ToggleEncounter(); break;
                    case "combat_action":
                        ToggleEncounter();
                        if (campaign?.ActiveEncounter != null)
                        {
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 40; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            if (pl != null) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
                        }
                        break;
                    case "combat_capital":
                        ToggleEncounter();
                        if (campaign != null)
                        {
                            campaign.ActiveEncounter = CombatScenarios.CapitalFleetBattle(42);
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 45; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            combatZoom = 0.55f; _targetCombatZoom = 0.55f; combatFollowPlayer = false;
                            combatCamPos = new Vector2((float)combatWorld.Ships.Average(s => s.X), (float)combatWorld.Ships.Average(s => s.Y));
                        }
                        break;
                    case "combat_late":
                        ToggleEncounter();
                        if (campaign != null)
                        {
                            campaign.ActiveEncounter = CombatScenarios.CapitalFleetBattle(42);
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 200; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            // Final 20 ticks with FX hooks active so fires, smoke,
                            // wrecks and subsystem callouts are populated at capture.
                            for (int i = 0; i < 20; i++) { CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null); UpdateCombatFx(combatWorld, 1f / 30f); }
                            combatZoom = 0.55f; _targetCombatZoom = 0.55f; combatFollowPlayer = false;
                            combatCamPos = new Vector2((float)combatWorld.Ships.Average(s => s.X), (float)combatWorld.Ships.Average(s => s.Y));
                        }
                        break;
                    case "combat_siege":
                        ToggleEncounter();
                        if (campaign != null)
                        {
                            campaign.ActiveEncounter = CombatScenarios.BastionSiege(42);
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 90; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            combatZoom = 0.55f; _targetCombatZoom = 0.55f; combatFollowPlayer = false;
                            combatCamPos = new Vector2((float)combatWorld.Ships.Average(s => s.X), (float)combatWorld.Ships.Average(s => s.Y));
                        }
                        break;
                    case "combat_explosion":
                        ToggleEncounter();
                        if (campaign != null)
                        {
                            campaign.ActiveEncounter = CombatScenarios.BastionSiege(42);
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 90; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            combatZoom = 0.65f; _targetCombatZoom = 0.65f; combatFollowPlayer = false;
                            combatCamPos = new Vector2((float)combatWorld.Ships.Average(s => s.X), (float)combatWorld.Ships.Average(s => s.Y));
                            // Stage 3 explosions at early/mid/late lifecycle for visual audit
                            fxWorld = combatWorld;
                            SpawnExplosion(combatCamPos.X - 240, combatCamPos.Y - 40, 32, isCapital: true);
                            SpawnDebris(combatCamPos.X - 240, combatCamPos.Y - 40, isCapital: true);
                            fxExplosions[^2] = new ExplosionFx { X = combatCamPos.X - 240, Y = combatCamPos.Y - 40, Age = 0.12, Life = 0.8, Radius = 32 };
                            SpawnExplosion(combatCamPos.X + 10, combatCamPos.Y - 20, 38, isCapital: true);
                            SpawnDebris(combatCamPos.X + 10, combatCamPos.Y - 20, isCapital: true);
                            fxExplosions[^2] = new ExplosionFx { X = combatCamPos.X + 10, Y = combatCamPos.Y - 20, Age = 0.34, Life = 0.8, Radius = 38 };
                            SpawnExplosion(combatCamPos.X + 260, combatCamPos.Y - 30, 34, isCapital: false);
                            fxExplosions[^1] = new ExplosionFx { X = combatCamPos.X + 260, Y = combatCamPos.Y - 30, Age = 0.58, Life = 0.8, Radius = 34 };
                        }
                        break;
                    case "combat_aar":
                        ToggleEncounter();
                        if (campaign?.ActiveEncounter != null)
                        {
                            combatWorld = campaign.ActiveEncounter;
                            for (int i = 0; i < 1500 && !CombatEngine.IsBattleOver(combatWorld); i++) CombatEngine.Step(combatWorld);
                            var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            if (pl != null) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
                        }
                        break;
                    case "intel": ToggleIntelMenu(); intelMenu?.SelectTab(0); RefreshUi(); break;
                    case "intel_factions": ToggleIntelMenu(); intelMenu?.SelectTab(0); RefreshUi(); break;
                    case "intel_market": ToggleIntelMenu(); intelMenu?.SelectTab(1); RefreshUi(); break;
                    case "intel_routes": ToggleIntelMenu(); intelMenu?.SelectTab(2); RefreshUi(); break;
                    case "intel_systems": ToggleIntelMenu(); intelMenu?.SelectTab(3); RefreshUi(); break;
                    case "intel_corps": ToggleIntelMenu(); intelMenu?.SelectTab(4); RefreshUi(); break;
                    case "intel_events": ToggleIntelMenu(); intelMenu?.SelectTab(5); RefreshUi(); break;
                    case "intel_codex": ToggleIntelMenu(); intelMenu?.SelectTab(6); RefreshUi(); break;
                    case "fleet": ToggleFleetTab(0); break;
                    case "fleet_ships": ToggleFleetTab(0); break;
                    case "fleet_composition": ToggleFleetTab(0); break;
                    case "fleet_fittings": ToggleFleetTab(1); break;
                    case "fleet_cargo": ToggleFleetTab(2); break;
                    case "fleet_captain": ToggleFleetTab(3); break;
                    case "fleet_standing": ToggleFleetTab(4); break;
                    case "fleet_empire": ToggleFleetTab(5); break;
                    case "fleet_populated": PopulateShowcaseFleet(); ToggleFleetTab(0); break;
                    case "fleet_fittings_populated": PopulateShowcaseFleet(); ToggleFleetTab(1); break;
                    case "fleet_cargo_populated": PopulateShowcaseFleet(); ToggleFleetTab(2); break;
                    case "dock": ToggleDockMenu(); dockMenu?.SelectTab(0); RefreshUi(); break;
                    case "dock_overview": ToggleDockMenu(); dockMenu?.SelectTab(0); RefreshUi(); break;
                    case "dock_market": ToggleDockMenu(); dockMenu?.SelectTab(1); RefreshUi(); break;
                    case "dock_contracts": ToggleDockMenu(); dockMenu?.SelectTab(2); RefreshUi(); break;
                    case "dock_refit": ToggleDockMenu(); dockMenu?.SelectTab(3); RefreshUi(); break;
                    case "dock_shipyard": ToggleDockMenu(); dockMenu?.SelectTab(4); RefreshUi(); break;
                    case "dock_modules": ToggleDockMenu(); dockMenu?.SelectTab(5); RefreshUi(); break;
                    case "dock_faction": ToggleDockMenu(); dockMenu?.SelectTab(6); RefreshUi(); break;
                    case "dock_info": ToggleDockMenu(); dockMenu?.SelectTab(7); RefreshUi(); break;
                    case "system":
                        if (campaign?.World.Economy.Player != null && campaign.World.Economy.Player.DockedStationId.HasValue)
                            PlayerActions.Undock(campaign.World.Economy);
                        ZoomToShip(); RefreshUi(); break;
                    case "combat_scorecard":
                        if (campaign != null)
                        {
                            campaign.ActiveEncounter = CombatScenarios.AsteroidAmbush(42);
                            combatWorld = campaign.ActiveEncounter;
                            var pl0 = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            var fireInp = new PlayerFlightInput(Thrust: false, Brake: false, TurnLeft: false, TurnRight: false, Fire: true, Autofire: true);
                            for (int i = 0; i < 90; i++) CombatEngine.Step(combatWorld, pl0 != null ? fireInp : null);
                            _combatScorecardOpen = true;
                            var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                            if (pl != null) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
                        }
                        break;
                    case "skirmish": if (skirmishMenu != null) { skirmishMenu.Layout(Size); skirmishMenu.Visible = true; } break;
                    case "new_universe": OpenNewUniverseModal(); break;
                    case "pause": TogglePauseMenu(); RefreshUi(); break;
                    case "galaxy_hover": SetupGalaxyHoverCapture(); break;
                }
                if (userArgs.Contains("--capture-pick"))
                {
                    var st = campaign!.World.Economy.Stations.FirstOrDefault(s => s.SystemId == campaign.World.Economy.Player!.CurrentSystemId);
                    if (st != null)
                    {
                        var screenPos = SystemOrigin(true) + LocalStationPos(campaign.World.Economy, st) * SysScale;
                        var hit = PickPoi(campaign.World.Economy, screenPos, campaign.World.Economy.Player!.CurrentSystemId);
                        GD.Print($"PICK TEST station={st.Name} screen={screenPos} SysScale={SysScale} origin={SystemOrigin(true)} hit={(hit == null ? "NULL" : hit.Label)}");
                        capturePickPos = screenPos;
                    }
                }
                if (userArgs.Contains("--capture-autopilot"))
                {
                    var st = campaign!.World.Economy.Stations.FirstOrDefault(s => s.SystemId == campaign.World.Economy.Player!.CurrentSystemId);
                    if (st != null) { autoDest = new("Station", st.Id, -1, -1, st.Name, st.SystemId); autoPilot = true; }
                }
                RefreshUi();
            }
        }
        else
        {
            StartNewGame(42, systems: 150, shape: "spiral");
        }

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

    void PopulateShowcaseFleet()
    {
        if (!captureMode || campaign?.World.Economy.Player == null) return;
        var p = campaign.World.Economy.Player;
        p.Escorts.Clear();
        p.Escorts.Add(new PlayerEscortShip { Id = 1, Name = "VNS Aegis", HullId = "patrol_frigate", DefaultOrder = "Flank", Kills = 3, BattlesSurvived = 3 });
        p.Escorts[0].FittedWeapons[0] = "plasma_lance";
        p.Escorts.Add(new PlayerEscortShip { Id = 2, Name = "VNS Dart", HullId = "interceptor", DefaultOrder = "Intercept", Kills = 6, BattlesSurvived = 5 });
        if (!p.InstalledHullMods.Contains("flux_distributor")) p.InstalledHullMods.Add("flux_distributor");
        p.FittedWeapons[1] = "railgun_mk1";
        p.Cargo[Commodity.Metal] = 6;
        p.Cargo[Commodity.Electronics] = 4;
    }

    static int ArgInt(string[] args, string name, int fallback)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int v) ? v : fallback;
    }
    static string ArgStr(string[] args, string name, string fallback)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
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
        row.AddChild(new Label { Text = name, CustomMinimumSize = new(118, 0) });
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
        if (newUniverseBackdrop != null) newUniverseBackdrop.Size = Size;
        intelMenu?.Layout(Size);
        fleetMenu?.Layout(Size);
        dockMenu?.Layout(Size);
        skirmishMenu?.Layout(Size);
        pauseMenu?.Layout(Size);
        LayoutCommandBar();
        LayoutMapLayerBar();
        UpdateMapLayerBarVisibility();
        hudOverlay?.Layout(Size);
        titleScreen?.Layout(Size);
        ApplyTitleVisibility();
        if (newUniverseCard != null) newUniverseCard.Position = (Size - newUniverseCard.Size) * 0.5f;
        SaveWindowState();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    static readonly int[] UniverseSizes = [15, 80, 150, 250, 400];
    static readonly string[] UniverseShapes = ["spiral", "barred", "ring", "ellipse", "clustered", "irregular"];

    void BuildNewUniverseModal(Theme theme)
    {
        newUniverseBackdrop = new ColorRect
        {
            Color = new Color(0.02f, 0.04f, 0.08f, 0.78f),
            Size = Size,
            Visible = false,
            Theme = theme,
            ZIndex = 50
        };
        AddChild(newUniverseBackdrop);

        newUniverseCard = new Panel
        {
            Size = new Vector2(460, 478),
            Position = (Size - new Vector2(460, 478)) * 0.5f,
            Theme = theme
        };
        newUniverseCard.AddThemeStyleboxOverride("panel", UiTheme.MakeModalStyle());
        newUniverseBackdrop.AddChild(newUniverseCard);

        var pad = new VBoxContainer
        {
            Position = new Vector2(20, 18),
            Size = new Vector2(420, 442)
        };
        pad.AddThemeConstantOverride("separation", 9);
        newUniverseCard.AddChild(pad);

        var header = new Label { Text = "NEW UNIVERSE GENERATOR" };
        header.AddThemeFontSizeOverride("font_size", 18);
        header.AddThemeColorOverride("font_color", cyan);
        pad.AddChild(header);
        var accent = new ColorRect { Color = cyan, CustomMinimumSize = new(0, 2) };
        pad.AddChild(accent);
        var sub = new Label { Text = "Configure procedural star sector and living economy", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        sub.AddThemeFontSizeOverride("font_size", 11);
        sub.AddThemeColorOverride("font_color", dim);
        pad.AddChild(sub);

        // Seed first (with a [Random] roll), then size, shape, preset.
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        nuSeedEdit = new LineEdit { Text = "42", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var rndBtn = new Button { Text = "[Random]", CustomMinimumSize = new(84, 22) };
        rndBtn.Pressed += () => { if (nuSeedEdit != null) nuSeedEdit.Text = Random.Shared.Next(1, 999999).ToString(); };
        seedRow.AddChild(nuSeedEdit);
        seedRow.AddChild(rndBtn);
        AddField(pad, "Seed", seedRow);

        nuSizeOpt = new OptionButton();
        nuSizeOpt.AddItem("15 (Skirmish)");
        nuSizeOpt.AddItem("80 (Sector)");
        nuSizeOpt.AddItem("150 (Galaxy)");
        nuSizeOpt.AddItem("250 (Large)");
        nuSizeOpt.AddItem("400 (Vast)");
        nuSizeOpt.Selected = 2; // 150 default
        nuSizeOpt.ItemSelected += _ => RefreshNewUniverseBriefing();
        AddField(pad, "Galaxy Size", nuSizeOpt);

        nuShapeOpt = new OptionButton();
        foreach (var sh in UniverseShapes) nuShapeOpt.AddItem(sh);
        nuShapeOpt.Selected = 0;
        nuShapeOpt.ItemSelected += _ => RefreshNewUniverseBriefing();
        AddField(pad, "Shape", nuShapeOpt);

        nuPresetOpt = new OptionButton();
        nuPresetOpt.AddItem("Custom");
        foreach (var prName in Presets.Names) nuPresetOpt.AddItem(prName);
        nuPresetOpt.Selected = 0;
        nuPresetOpt.ItemSelected += idx =>
        {
            if (idx > 0 && nuShapeOpt != null)
            {
                var pr = Presets.Create(Presets.Names[(int)idx - 1], 42);
                int si = Array.IndexOf(UniverseShapes, pr.Shape);
                if (si >= 0) nuShapeOpt.Selected = si; // programmatic: no ItemSelected, refresh below
            }
            RefreshNewUniverseBriefing();
        };
        AddField(pad, "Campaign Preset", nuPresetOpt);

        // Live PRESET BRIEFING preview card.
        var briefCard = new PanelContainer();
        briefCard.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderAccent, 1, 6, 12, 10));
        var brief = new VBoxContainer();
        brief.AddThemeConstantOverride("separation", 4);
        briefCard.AddChild(brief);
        var briefTitle = new Label { Text = "PRESET BRIEFING" };
        briefTitle.AddThemeFontSizeOverride("font_size", 11);
        briefTitle.AddThemeColorOverride("font_color", cyan);
        brief.AddChild(briefTitle);
        nuBriefLine1 = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        nuBriefLine1.AddThemeFontSizeOverride("font_size", 12);
        nuBriefLine1.AddThemeColorOverride("font_color", pale);
        brief.AddChild(nuBriefLine1);
        nuBriefLine2 = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        nuBriefLine2.AddThemeFontSizeOverride("font_size", 12);
        nuBriefLine2.AddThemeColorOverride("font_color", dim);
        brief.AddChild(nuBriefLine2);
        pad.AddChild(briefCard);

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        pad.AddChild(spacer);

        var sep = new HSeparator();
        pad.AddChild(sep);
        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 8);
        var cancelBtn = new Button { Text = "[Cancel]", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 32) };
        cancelBtn.Pressed += () => { if (newUniverseBackdrop != null) newUniverseBackdrop.Visible = false; };
        var launchBtn = new Button { Text = "[Generate Universe]", CustomMinimumSize = new(190, 32) };
        UiTheme.StyleAccentButton(launchBtn, UiTheme.MintAccent);
        launchBtn.Pressed += LaunchFromModal;
        actRow.AddChild(cancelBtn);
        actRow.AddChild(launchBtn);
        pad.AddChild(actRow);

        RefreshNewUniverseBriefing();
    }

    // Per-preset starting posture preview. Galaxy Presets only shape the
    // starfield; ship/credits/posture describe the campaign start the
    // briefing advertises (mirrors CampaignEngine's default start).
    static readonly Dictionary<string, (string Ship, int Credits, string Posture, string Flavor)> PresetBriefings = new()
    {
        ["Custom"] = ("Patrol Frigate", 3800, "Balanced patrol", "Open-ended sector, no preset shaping"),
        ["classic"] = ("Patrol Frigate", 3800, "Balanced patrol", "Classic spiral sector, standard routing"),
        ["islands"] = ("Kestrel Freighter", 3200, "Prospector", "Six isolated clusters, long hauls between islands"),
        ["rift"] = ("Patrol Frigate", 3400, "Escort", "Two-armed spiral split by void rifts"),
        ["bar"] = ("Patrol Frigate", 3800, "Balanced patrol", "Dense barred core, compact trade lanes"),
        ["halo"] = ("Kestrel Freighter", 3500, "Courier", "Ring halo with scattered cluster outposts"),
        ["cloud"] = ("Kestrel Freighter", 3200, "Prospector", "Irregular cloud with four void pockets"),
        ["frontier"] = ("Patrol Frigate", 3400, "Escort", "Three-armed frontier, hybrid routing, contested lanes"),
        ["archipelago"] = ("Kestrel Freighter", 3500, "Courier", "Disconnected archipelago, Delaunay lanes, extra links"),
    };

    void RefreshNewUniverseBriefing()
    {
        if (nuBriefLine1 == null || nuBriefLine2 == null) return;
        string key = nuPresetOpt != null && nuPresetOpt.Selected > 0 ? Presets.Names[nuPresetOpt.Selected - 1] : "Custom";
        var b = PresetBriefings.GetValueOrDefault(key, PresetBriefings["Custom"]);
        int sysCount = UniverseSizes[Math.Clamp(nuSizeOpt?.Selected ?? 2, 0, UniverseSizes.Length - 1)];
        string shape = UniverseShapes[Math.Clamp(nuShapeOpt?.Selected ?? 0, 0, UniverseShapes.Length - 1)];
        nuBriefLine1.Text = $"Ship: {b.Ship}  ·  Credits: {b.Credits:N0}  ·  Posture: {b.Posture}";
        nuBriefLine2.Text = $"Sector: {sysCount} systems · {shape} · {b.Flavor}";
    }

    void OpenNewUniverseModal()
    {
        if (newUniverseBackdrop == null || InCombat) return;
        newUniverseBackdrop.Size = Size;
        if (newUniverseCard != null) newUniverseCard.Position = (Size - newUniverseCard.Size) * 0.5f;
        if (nuSeedEdit != null && campaign != null) nuSeedEdit.Text = campaign.Seed.ToString();
        newUniverseBackdrop.Visible = true;
    }

    void LaunchFromModal()
    {
        if (newUniverseBackdrop != null) newUniverseBackdrop.Visible = false;
        int seed = int.TryParse(nuSeedEdit?.Text?.Trim(), out int parsed) ? parsed : Random.Shared.Next(1, 999999);
        int sysCount = UniverseSizes[Math.Clamp(nuSizeOpt?.Selected ?? 2, 0, UniverseSizes.Length - 1)];
        string shape = UniverseShapes[Math.Clamp(nuShapeOpt?.Selected ?? 0, 0, UniverseShapes.Length - 1)];

        Settings? custom = null;
        if (nuPresetOpt != null && nuPresetOpt.Selected > 0)
        {
            var pr = Presets.Create(Presets.Names[nuPresetOpt.Selected - 1], seed);
            var baseScaled = Scenarios.BuildFrontierSettings(seed, sysCount, pr.Shape);
            custom = pr with
            {
                Seed = seed,
                Systems = sysCount,
                Radius = baseScaled.Radius,
                Spacing = baseScaled.Spacing,
                AllowDisconnected = false
            };
        }
        StartNewGame(seed, sysCount, shape, custom);
    }

    void StartNewGame(int gameSeed, int systems = 150, string shape = "spiral", Settings? customSettings = null)
    {
        _activeEncounterIsSkirmish = false;
        combatWorld = null;
        campaign = CampaignEngine.StartNew(gameSeed, systems: systems, hardCap: 18, shape: shape, galaxySettings: customSettings);
        simRunning = true;
        tickAccum = 0;
        zoom = 0.88f; // Start zoomed out viewing the whole universe!
        pan = Vector2.Zero;
        inspectedSystemId = campaign.World.Economy.Player!.CurrentSystemId;
        focusedSystemId = inspectedSystemId;
        hoveredSystemId = -1;
        if (playBtn != null) playBtn.Text = "Pause";
        PlaceShipAtCurrentSystem();
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void PlaceShipAtCurrentSystem()
    {
        ClearEngineTrail();
        shipVel = Vector2.Zero;
        shipAngle = -MathF.PI / 2f;
        if (campaign?.World.Economy.Player?.DockedStationId is int sid)
            shipPos = LocalStationPos(campaign.World.Economy, campaign.World.Economy.GetStation(sid));
        else if (campaign != null)
        {
            // Spawn just inside the first gate ring, facing the star.
            var econ = campaign.World.Economy;
            var player = econ.Player;
            var first = player != null
                ? econ.Map.Lanes.FirstOrDefault(l => l.A == player.CurrentSystemId || l.B == player.CurrentSystemId)
                : null;
            shipPos = first != null && player != null
                ? LocalBeaconPos(econ, player.CurrentSystemId, first.A == player.CurrentSystemId ? first.B : first.A) * 0.92f
                : new Vector2(0, 125);
        }
    }

    void ZoomToGalaxy() { ClearEngineTrail(); zoom = 0.88f; pan = Vector2.Zero; _panGlideTarget = null; sysPan = Vector2.Zero; cameraLocked = true; RefreshUi(); QueueRedraw(); }

    /// <summary>Phase 62: quick-search the first star system whose name
    /// contains the query (case-insensitive) and focus it on the map.</summary>
    void DoGalaxySearch()
    {
        if (campaign == null || galaxySearchEdit == null || InCombat) return;
        string query = galaxySearchEdit.Text.Trim();
        if (string.IsNullOrEmpty(query)) return;
        var match = campaign.World.Economy.Map.Systems
            .FirstOrDefault(s => !string.IsNullOrEmpty(s.Name) && s.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            FocusSystemOnMap(match.Id);
            galaxySearchEdit.ReleaseFocus();
            campaign.LastStatus = $"Located {match.Name}.";
            RefreshUi();
            QueueRedraw();
        }
        else
        {
            campaign.LastStatus = $"No star system matching '{query}'.";
            RefreshUi();
            QueueRedraw();
        }
    }

    /// <summary>IntelMenu <c>[Map]</c> focus: close Intel, leave Local Flight
    /// for the Galactic Map, select the system and centre the camera on it.</summary>
    void FocusSystemOnMap(int systemId)
    {
        if (campaign == null) return;
        var systems = campaign.World.Economy.Map.Systems;
        if (systemId < 0 || systemId >= systems.Length) return;
        if (intelMenu != null) intelMenu.Visible = false;
        ClearEngineTrail();
        autoPilot = false;
        autoDest = null;
        bool wasSystemLayer = InSystemLayer; // transitioning out of Local Flight: snap cleanly
        zoom = 0.88f; // Galactic Map layer (exits Local Flight / InSystemLayer).
        sysPan = Vector2.Zero;
        cameraLocked = true;
        inspectedSystemId = systemId;
        focusedSystemId = systemId;
        hoveredSystemId = -1;
        var s = systems[systemId];
        var targetPan = -new Vector2((float)s.X, (float)s.Y) * ScaleFactor;
        if (wasSystemLayer) { pan = targetPan; _panGlideTarget = null; }
        else _panGlideTarget = targetPan; // glide from current pan in _Process
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }
    /// <summary>Intel <c>[Autopilot]</c>: undock if needed, then plot autopilot
    /// to the first station in <paramref name="systemId"/> (else the gate
    /// leading toward it) and glide into Local Flight.</summary>
    void EngageAutopilotToSystem(int systemId)
    {
        if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
        var econ = campaign.World.Economy;
        if (systemId < 0 || systemId >= econ.Map.Systems.Length) return;
        if (econ.Player.DockedStationId.HasValue)
        {
            PlayerActions.Undock(econ);
            shipPos += new Vector2(200, 0);
            shipVel = new Vector2(28, 0);
        }
        var station = econ.Stations.FirstOrDefault(s => s.SystemId == systemId);
        if (station != null)
            autoDest = new("Station", station.Id, -1, -1, station.Name, systemId);
        else
        {
            int hop = Pathfinding.ShortestSafePath(econ, econ.Player.CurrentSystemId, systemId)?.Systems.ElementAtOrDefault(1) ?? -1;
            if (hop < 0) { campaign.LastStatus = $"Autopilot: no safe route to {SystemDisplayName(econ, systemId)}."; RefreshUi(); QueueRedraw(); return; }
            autoDest = new("Gate", -1, hop, -1, $"Gate to {SystemDisplayName(econ, hop)}", econ.Player.CurrentSystemId);
        }
        autoPilot = true;
        if (!InSystemLayer) ZoomToShip();
        campaign.LastStatus = $"Autopilot engaged -> {SystemDisplayName(econ, systemId)}";
        RefreshUi(); QueueRedraw();
    }

    static string SystemDisplayName(EconomyWorld econ, int systemId) =>
        systemId >= 0 && systemId < econ.Map.Systems.Length && !string.IsNullOrEmpty(econ.Map.Systems[systemId].Name)
            ? econ.Map.Systems[systemId].Name : $"VW-{systemId:D5}";

    void TogglePauseMenu() { if (pauseMenu != null) pauseMenu.Visible = !pauseMenu.Visible; }

    void ZoomToShip()
    {
        if (campaign?.World.Economy.Player == null) return;
        inspectedSystemId = campaign.World.Economy.Player.CurrentSystemId;
        focusedSystemId = inspectedSystemId;
        zoom = 8.0f;
        pan = Vector2.Zero; _panGlideTarget = null;
        sysPan = Vector2.Zero;
        cameraLocked = true;
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void TogglePause()
    {
        simRunning = !simRunning;
        if (playBtn != null) playBtn.Text = simRunning ? "Pause" : "Play";
    }

    // Visual Slice 26: tactical pause freezes only CombatEngine.Step;
    // camera zoom/pan and [1]-[5] fleet orders keep working while paused.
    void ToggleCombatPause()
    {
        if (!InCombat) return;
        _combatPaused = !_combatPaused;
        if (_combatPaused) combatAccum = 0f;
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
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
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    // Phase 60: end a sandbox skirmish without campaign cargo/succession
    // side-effects (unlike CampaignEngine.ResolveEncounter).
    void EndSkirmishEncounter()
    {
        if (campaign != null)
        {
            campaign.ActiveEncounter = null;
            campaign.EncounterSystemId = null;
        }
        combatWorld = null;
        _activeEncounterIsSkirmish = false;
        _combatScorecardOpen = false; _combatRangeOverlay = false;
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void ToggleEncounter()
    {
        if (campaign == null) return;
        if (InCombat)
        {
            if (_activeEncounterIsSkirmish) EndSkirmishEncounter();
            else CampaignEngine.ResolveEncounter(campaign);
            _activeEncounterIsSkirmish = false;
            PlaceShipAtCurrentSystem();
            RefreshUi();
            QueueRedraw();
            return;
        }
        _activeEncounterIsSkirmish = false;
        CampaignEngine.StartEncounter(campaign, "Sector raider distress call", raiderCount: 3);
        combatZoom = 0.85f;
        _targetCombatZoom = combatZoom;
        combatFollowPlayer = true;
        _combatPaused = false;
        _combatScorecardOpen = false; _combatRangeOverlay = false;
        _combatSpeedScale = 1.0f;
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void OpenSkirmishMenu()
    {
        if (skirmishMenu == null) return;
        if (titleScreen != null && titleScreen.Visible) { titleScreen.Visible = false; ApplyTitleVisibility(); }
        skirmishMenu.Layout(Size);
        skirmishMenu.Visible = true;
        UpdateMapLayerBarVisibility();
    }

    void StartSkirmish(string scenarioId, CombatMode mode, string playerHullId, int seed, Dictionary<int, string>? fittedWeapons = null)
    {
        if (campaign == null) StartNewGame(42, systems: 150, shape: "spiral");
        if (campaign == null) return;
        if (InCombat)
        {
            if (_activeEncounterIsSkirmish) EndSkirmishEncounter();
            else CampaignEngine.ResolveEncounter(campaign);
        }
        _activeEncounterIsSkirmish = true;
        _lastSkirmishScenario = scenarioId;
        _lastSkirmishMode = mode;
        _lastSkirmishHull = playerHullId;
        _lastSkirmishSeed = seed;
        _lastSkirmishFittedWeapons = fittedWeapons?.ToDictionary(kv => kv.Key, kv => kv.Value);
        if (skirmishMenu != null) skirmishMenu.Visible = false;
        if (titleScreen != null) titleScreen.Visible = false;
        campaign.ActiveEncounter = scenarioId == "custom_fleet" && skirmishMenu != null
            ? CombatScenarios.CustomBattle(seed, mode, playerHullId, skirmishMenu.GetCustomFriendlyCounts(), skirmishMenu.GetCustomHostileCounts())
            : CombatScenarios.CreateById(scenarioId, seed, mode, playerHullId);
        campaign.EncounterSystemId = campaign.World.Economy.Player?.CurrentSystemId;
        combatWorld = campaign.ActiveEncounter;
        if (fittedWeapons != null && fittedWeapons.Count > 0)
        {
            var playerShip = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (playerShip != null) CombatEngine.ApplyFittedWeapons(playerShip, fittedWeapons);
        }
        combatZoom = 0.85f;
        _targetCombatZoom = combatZoom;
        combatFollowPlayer = true;
        _combatPaused = false;
        _combatScorecardOpen = false; _combatRangeOverlay = false;
        _combatSpeedScale = 1.0f;
        var pl = combatWorld.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
        combatCamPos = pl != null ? new Vector2((float)pl.X, (float)pl.Y) : new Vector2((float)combatWorld.Ships.Average(s => s.X), (float)combatWorld.Ships.Average(s => s.Y));
        campaign.LastStatus = $"Skirmish started: {scenarioId} ({mode}, flagship {playerHullId}, seed {seed}).";
        ApplyTitleVisibility();
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void StartCapitalFleetSkirmish()
    {
        if (campaign == null) return;
        if (InCombat)
        {
            if (_activeEncounterIsSkirmish) EndSkirmishEncounter();
            else CampaignEngine.ResolveEncounter(campaign);
            _activeEncounterIsSkirmish = false;
            PlaceShipAtCurrentSystem();
        }
        campaign.ActiveEncounter = CombatScenarios.CapitalFleetBattle(campaign.Seed ^ campaign.World.Tick);
        campaign.EncounterSystemId = campaign.World.Economy.Player?.CurrentSystemId;
        combatWorld = campaign.ActiveEncounter;
        combatZoom = 0.55f;
        _targetCombatZoom = combatZoom;
        combatFollowPlayer = false;
        _combatPaused = false;
        _combatScorecardOpen = false; _combatRangeOverlay = false;
        _combatSpeedScale = 1.0f;
        combatCamPos = new Vector2((float)campaign.ActiveEncounter.Ships.Average(s => s.X), (float)campaign.ActiveEncounter.Ships.Average(s => s.Y));
        campaign.LastStatus = "Capital Fleet Skirmish started.";
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    // Phase 54: diegetic save/reload confirmation reusing the milestone toast.
    void ShowSaveToast(string title, string detail, Color accent)
    {
        _toastTitle = title;
        _toastDetail = detail;
        _toastAccent = accent;
        _toastDuration = 2.6f;
        _toastTimer = 2.6f;
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void SaveCampaign()
    {
        if (campaign == null || InCombat) { pauseMenu?.SetStatus("No campaign to save."); return; }
        CampaignEngine.Save(campaign, SavePath);
        campaign.LastStatus = $"Saved campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
        pauseMenu?.SetStatus(campaign.LastStatus);
        long credits = PlayerActions.GetPlayerFirm(campaign.World.Economy).Credits;
        ShowSaveToast("CAMPAIGN SAVED", $"Year {campaign.World.CurrentYear} · Tick {campaign.World.Tick} · {credits:N0} cr", emerald);
        RefreshUi();
    }

    void LoadCampaign()
    {
        if (!System.IO.File.Exists(SavePath)) { pauseMenu?.SetStatus("No campaign save found."); return; }
        campaign = CampaignEngine.Load(SavePath);
        inspectedSystemId = campaign.World.Economy.Player!.CurrentSystemId;
        PlaceShipAtCurrentSystem();
        campaign.LastStatus = $"Reloaded campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
        pauseMenu?.SetStatus(campaign.LastStatus);
        // Prime the milestone baseline so PollMilestoneToasts does not clear
        // the CAMPAIGN LOADED toast on the next frame (new EconomyWorld).
        _toastEconomy = campaign.World.Economy;
        _lastMilestoneEventCount = campaign.World.Economy.Events.Count;
        ShowSaveToast("CAMPAIGN LOADED", $"Restored Year {campaign.World.CurrentYear} · Tick {campaign.World.Tick}", cyan);
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    // Phase 54: rebuild the left-sidebar bookmarks dropdown from
    // Player.BookmarkedSystems. Hidden when empty; header item 0 is
    // non-selectable in effect (handler ignores idx <= 0).
    void RefreshBookmarksOpt(EconomyWorld econ)
    {
        if (bookmarksOpt == null) return;
        var ids = econ.Player?.BookmarkedSystems.OrderBy(id => id).ToArray() ?? [];
        string signature = string.Join(",", ids);
        bookmarksOpt.Visible = ids.Length > 0;
        if (ids.Length == 0 || signature == _lastBookmarkSignature) return;
        _lastBookmarkSignature = signature;
        bookmarksOpt.Clear();
        bookmarksOpt.AddItem($"★ Bookmarks ({ids.Length})");
        foreach (int id in ids)
        {
            if (id < 0 || id >= econ.Map.Systems.Length) continue;
            int idx = bookmarksOpt.ItemCount;
            bookmarksOpt.AddItem($"★ {SystemDisplayName(econ, id)}");
            bookmarksOpt.SetItemMetadata(idx, id);
        }
        bookmarksOpt.Selected = 0;
    }

    void OnBookmarksSelected(long idxLong)
    {
        int idx = (int)idxLong;
        if (idx <= 0 || bookmarksOpt == null) return;
        int sysId = (int)bookmarksOpt.GetItemMetadata(idx);
        FocusSystemOnMap(sysId); // glides camera + inspects in right sidebar
        bookmarksOpt.Selected = 0; // reset to header for next jump
    }

    Vector2 LocalStationPos(EconomyWorld w, Station st)
    {
        var inSys = w.Stations.Where(x => x.SystemId == st.SystemId).ToList();
        int idx = Math.Max(0, inSys.FindIndex(x => x.Id == st.Id));
        float angle = -0.6f + idx * 2.1f + (st.Id % 3) * 0.35f;
        float dist = StationRingMin + ((st.Id * 389f) % (StationRingMax - StationRingMin));
        return new Vector2(MathF.Cos(angle) * dist, MathF.Sin(angle) * dist);
    }

    Vector2 LocalBeaconPos(EconomyWorld w, int fromSys, int toSys)
    {
        // Prefer baked-in gate data; legacy maps (Gates == null) derive it.
        var gate = w.Map.Gates?.FirstOrDefault(g => g.SystemId == fromSys
            && ((g.LaneA == fromSys && g.LaneB == toSys) || (g.LaneA == toSys && g.LaneB == fromSys)));
        if (gate != null) return new Vector2(MathF.Cos((float)gate.AngleRad), MathF.Sin((float)gate.AngleRad)) * SystemRadius;
        var a = w.Map.Systems[fromSys];
        var b = w.Map.Systems[toSys];
        var dir = new Vector2((float)(b.X - a.X), (float)(b.Y - a.Y));
        if (dir.LengthSquared() < 1e-4f) dir = Vector2.Right;
        return dir.Normalized() * SystemRadius; // gate ring
    }

    // Same orbit formula as DrawSystemPilotLayer / CelestialRenderer.
    Vector2 PlanetWorldPos(StarSystem sys, OrbitalBody b, double elapsed)
    {
        var bodies = sys.Bodies ?? [];
        double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
        double hzOut = 1.45 * Math.Sqrt(totalLum);
        double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOut * 1.2) : Math.Max(2.0, hzOut * 1.4);
        float r = 500f + 3100f * (float)(Math.Log(1.0 + b.OrbitAu * 3.0) / Math.Log(1.0 + maxAu * 3.0));
        float ang = (float)(sys.Id * 1.7 + b.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, b.OrbitAu), 1.5));
        return new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
    }

    // Next hop toward the destination system, or -1 if already there.
    int AutoNextHop(EconomyWorld econ, AutoPilotDest d)
    {
        int cur = econ.Player!.CurrentSystemId;
        if (cur == d.DestSystemId) return -1;
        var path = Pathfinding.ShortestSafePath(econ, cur, d.DestSystemId);
        return path != null && path.Systems.Length > 1 ? path.Systems[1] : -1;
    }

    Vector2 AutoDestWorldPos(EconomyWorld econ, AutoPilotDest d, double elapsed)
    {
        int hop = AutoNextHop(econ, d);
        if (hop >= 0) return LocalBeaconPos(econ, econ.Player!.CurrentSystemId, hop);
        var sys = econ.Map.Systems[d.DestSystemId];
        return d.Kind switch
        {
            "Station" => LocalStationPos(econ, econ.GetStation(d.StationId)),
            "Gate" => LocalBeaconPos(econ, d.DestSystemId, d.TargetSys),
            _ => PlanetWorldPos(sys, sys.Bodies![d.BodyIndex], elapsed)
        };
    }

    // Nearest PoI to a screen point in the *viewed* system, or null.
    // (Drawing uses focusedSystemId, not necessarily the player's system.)
    AutoPilotDest? PickPoi(EconomyWorld econ, Vector2 screenPos, int viewSysId)
    {
        var p = econ.Player!;
        var local = (screenPos - SystemOrigin(viewSysId == p.CurrentSystemId)) / SysScale;
        var sys = econ.Map.Systems[viewSysId];
        double elapsed = Time.GetTicksMsec() / 1000.0;
        AutoPilotDest? best = null; float bestDist = float.MaxValue;
        foreach (var st in econ.Stations.Where(s => s.SystemId == viewSysId))
        {
            float d = LocalStationPos(econ, st).DistanceTo(local);
            if (d <= DockRadius + 60f && d < bestDist) { best = new("Station", st.Id, -1, -1, st.Name, viewSysId); bestDist = d; }
        }
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId).Select(l => l.A == viewSysId ? l.B : l.A).Distinct())
        {
            float d = LocalBeaconPos(econ, viewSysId, nb).DistanceTo(local);
            if (d <= JumpRadius + 60f && d < bestDist) { best = new("Gate", -1, nb, -1, $"Gate to {econ.Map.Systems[nb].Name}", viewSysId); bestDist = d; }
        }
        foreach (var b in sys.Bodies ?? [])
        {
            if (b.Kind == "belt") continue;
            float d = PlanetWorldPos(sys, b, elapsed).DistanceTo(local);
            if (d <= 160f && d < bestDist) { best = new("Planet", -1, -1, b.Index, $"{b.Kind} @ {b.OrbitAu:F2} AU", viewSysId); bestDist = d; }
        }
        return best;
    }

    void OnPoiActionPressed()
    {
        if (poiActionKind == "PlotAutopilot") EngageAutopilotToSystem(poiActionTargetSys);
        else if (poiActionKind == "Jump") TryJump(poiActionTargetSys);
        else if (poiActionKind == "Dock") ToggleDock();
        else if (poiActionKind == "SetDestination" && poiPick != null) { autoDest = poiPick; campaign!.LastStatus = $"Destination set: {poiPick.Label}. Press P for Auto Pilot."; RefreshUi(); }
    }

    void ShowPoiInfo(AutoPilotDest d)
    {
        var econ = campaign!.World.Economy;
        var p = econ.Player!;
        poiPick = d;
        if (d.Kind == "Station")
        {
            var st = econ.GetStation(d.StationId);
            var stock = string.Join(", ", st.Stock.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Take(4).Select(kv => $"{kv.Value} {kv.Key}"));
            var prod = string.Join(", ", st.Production.Select(r => r.Status));
            poiInfoLabel!.Text = $"{st.Name} ({st.Role})\nOwner: {econ.GetFirm(st.OwnerFirmId).Name}\nStock: {stock}\nProduction: {prod}\nDistance: {LocalStationPos(econ, st).DistanceTo(shipPos):F0} u";
            poiActionKind = "SetDestination"; poiActionButton!.Text = "Set Destination"; poiActionButton.Visible = true;
        }
        else if (d.Kind == "Gate")
        {
            var dest = econ.Map.Systems[d.TargetSys];
            int onLane = econ.Haulers.Count(h => h.ActiveContract != null && h.ActiveContract.Route.Contains(d.DestSystemId) && h.ActiveContract.Route.Contains(d.TargetSys));
            int lastHour = econ.LaneTransitLog.Count(e => e.Tick > econ.Tick - 60 && ((e.From == d.DestSystemId && e.To == d.TargetSys) || (e.From == d.TargetSys && e.To == d.DestSystemId)));
            poiInfoLabel!.Text = $"Gate -> {(string.IsNullOrEmpty(dest.Name) ? $"VW-{dest.Id:D5}" : dest.Name)}\nFuel cost: {PlayerActions.JumpFuelCost(econ, d.DestSystemId, d.TargetSys)}F\nDisrupted: {Pathfinding.IsLaneDisrupted(econ, d.DestSystemId, d.TargetSys)}\nShips on lane now: {onLane}\nTransits (last 60 ticks): {lastHour}";
            poiActionKind = "Jump"; poiActionButton!.Text = "Jump"; poiActionButton.Visible = true;
        }
        else
        {
            var b = econ.Map.Systems[d.DestSystemId].Bodies![d.BodyIndex];
            poiInfoLabel!.Text = $"{b.Kind} @ {b.OrbitAu:F2} AU\nHabitability: {b.Habitability:F2}\nMoons: {b.Moons}";
            poiActionKind = "SetDestination"; poiActionButton!.Text = "Set Destination"; poiActionButton.Visible = true;
        }
    }

    void OnPoiMenuPressed(long id)
    {
        if (id == 1 && poiPick != null) { autoDest = poiPick; campaign!.LastStatus = $"Destination set: {poiPick.Label}. Press P for Auto Pilot."; }
        else if (id == 2) ToggleAutoPilot();
        RefreshUi(); QueueRedraw();
    }
    AutoPilotDest? poiPick;

    void ToggleAutoPilot()
    {
        if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
        if (autoDest == null) { campaign.LastStatus = "No destination set. Right-click a station, gate or planet, then Set Destination."; return; }
        if (!autoPilot && campaign.World.Economy.Player!.DockedStationId.HasValue)
        {
            PlayerActions.Undock(campaign.World.Economy);
            shipPos += new Vector2(200, 0);
            shipVel = new Vector2(28, 0);
            if (!InSystemLayer) ZoomToShip();
        }
        autoPilot = !autoPilot;
        campaign.LastStatus = autoPilot ? $"Auto Pilot engaged -> {autoDest.Label}." : "Auto Pilot disengaged.";
        RefreshUi(); QueueRedraw();
    }

    void ToggleDock()
    {
        if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (p.DockedStationId.HasValue)
        {
            PlayerActions.Undock(econ);
            if (dockMenu != null) dockMenu.Visible = false;
            shipPos += new Vector2(200, 0);
            shipVel = new Vector2(28, 0);
            if (!InSystemLayer) ZoomToShip();
            campaign.LastStatus = "Undocked. Fly with WASD, E to dock, J at jump beacons, Wheel to zoom out.";
            RefreshUi();
            QueueRedraw();
            return;
        }
        var near = econ.Stations.Where(st => st.SystemId == p.CurrentSystemId)
            .FirstOrDefault(st => LocalStationPos(econ, st).DistanceTo(shipPos) <= DockRadius);
        if (near == null)
        {
            campaign.LastStatus = "Zoom in to your system and fly inside a station docking ring to dock (E).";
            QueueRedraw();
            return;
        }
        var (ok, msg) = PlayerActions.Dock(econ, near.Id);
        shipVel = Vector2.Zero;
        shipPos = LocalStationPos(econ, near);
        campaign.LastStatus = msg;
        CampaignEngine.RefreshLocalIntel(campaign);
        if (ok && dockMenu != null)
        {
            CloseOtherMenus(dockMenu);
            dockMenu.SelectTab(0);
            dockMenu.Visible = true;
            dockMenu.Refresh(econ);
        }
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void TryJump(int targetSys)
    {
        if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        // Pre-validate so a bad jump never starts; fuel is deducted on
        // completion by PlayerActions.JumpToSystem.
        if (targetSys == p.CurrentSystemId) { campaign.LastStatus = "Already in that system."; QueueRedraw(); return; }
        if (!econ.Map.Lanes.Any(l => (l.A == p.CurrentSystemId && l.B == targetSys) || (l.B == p.CurrentSystemId && l.A == targetSys)))
        { campaign.LastStatus = "No hyperlane connects to that system."; QueueRedraw(); return; }
        if (Pathfinding.IsLaneDisrupted(econ, p.CurrentSystemId, targetSys))
        { campaign.LastStatus = "Hyperlane is currently blockaded / disrupted!"; QueueRedraw(); return; }
        int fuelCost = PlayerActions.JumpFuelCost(econ, p.CurrentSystemId, targetSys);
        if (p.Fuel < fuelCost) { campaign.LastStatus = $"Insufficient fuel: need {fuelCost}, have {p.Fuel}."; QueueRedraw(); return; }
        jumping = true;
        jumpTransiting = false;
        jumpTargetSys = targetSys;
        jumpRemaining = JumpDurationSeconds;
        shipVel = Vector2.Zero;
        campaign.LastStatus = $"Jump charging... vulnerable for {JumpDurationSeconds:F1}s.";
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void CompleteJump()
    {
        var econ = campaign!.World.Economy;
        int prevSys = econ.Player!.CurrentSystemId;
        int targetSys = jumpTargetSys;
        ClearEngineTrail();
        jumping = false;
        jumpTransiting = false;
        jumpTargetSys = -1;
        var (ok, msg) = PlayerActions.JumpToSystem(econ, targetSys);
        PersistenceChecks.Validate(campaign.World);
        campaign.LastStatus = msg;
        if (ok)
        {
            _warpFlashTimer = 0.45f;
            _arrivalBannerTimer = 3.0f;
            _arrivalSystemId = targetSys;
            var arrivalSys = econ.Map.Systems[targetSys];
            string arrivalName = string.IsNullOrEmpty(arrivalSys.Name) ? $"VW-{arrivalSys.Id:D5}" : arrivalSys.Name;
            _arrivalTitle = SpaceLetters($"ENTERING {arrivalName.ToUpperInvariant()}");
            int ownerId = Simulator.GetSystemOwnerFactionId(econ, targetSys);
            var ownerFaction = ownerId > 0 ? econ.Factions.FirstOrDefault(f => f.Id == ownerId) : null;
            _arrivalSubtitle = ownerFaction != null ? ownerFaction.Name.ToUpperInvariant() : "UNCLAIMED FRONTIER";
            _arrivalEmblemName = ownerFaction != null ? SpriteBank.FactionEmblemName(ownerId) : null;
            var arrivalEvent = econ.ActiveGalaxyEvents.FirstOrDefault(ev => ev.SystemId == targetSys && ev.IsActiveAt(econ.Tick));
            _arrivalEventTag = arrivalEvent != null ? $"EVENT: {arrivalEvent.Kind.ToUpperInvariant()}" : "";
            inspectedSystemId = targetSys;
            focusedSystemId = targetSys;
            // Arrive just inside the paired gate, facing the star.
            shipPos = LocalBeaconPos(econ, targetSys, prevSys) * 0.92f;
            shipVel = Vector2.Zero;
            if (!cameraLocked) sysPan = -shipPos * FollowFactor(); // whip to the exit
            CampaignEngine.RefreshLocalIntel(campaign);
        }
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    bool TitleVisible => titleScreen?.Visible == true;

    /// <summary>While the title screen is up, only the galaxy backdrop and
    /// the centered menu are visible: hide every in-game HUD element.
    /// Restores them (sidebars always, command bar unless in combat) as
    /// soon as the title screen is hidden by a mode-selection callback.</summary>
    void ApplyTitleVisibility()
    {
        bool showLeft = !TitleVisible && (_showLeftDrawer || _labMode);
        bool showRight = !TitleVisible && !InCombat && !InSystemLayer && (_showRightInspector || _labMode);
        if (leftPanel != null) leftPanel.Visible = showLeft;
        if (rightPanel != null) rightPanel.Visible = showRight;
        if (floatingUtilityBar != null)
        {
            floatingUtilityBar.Visible = !TitleVisible && !InCombat && !InSystemLayer;
            floatingUtilityBar.Position = new(ActiveLeftWidth + 12f, 52f);
        }
        if (hudOverlay != null) hudOverlay.Visible = !TitleVisible;
        if (commandBar != null)
        {
            commandBar.Visible = !TitleVisible && !InCombat && !InSystemLayer;
            LayoutCommandBar();
        }
        if (mapLayerBar != null)
        {
            LayoutMapLayerBar();
            mapLayerBar.Visible = !TitleVisible && campaign != null && !InCombat && !InSystemLayer;
        }
    }

    public override void _Process(double delta)
    {
        if (captureMode)
        {
            if (captureFrames == 0 && capturePickPos.HasValue)
            {
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = capturePickPos.Value });
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = capturePickPos.Value });
            }
            if (captureFrames == 2)
                GD.Print($"PICK TEST after synthetic right-click: poiPick={(poiPick == null ? "NULL" : poiPick.Label)} poiMenuVisible={poiMenu?.Visible} status={campaign?.LastStatus ?? "?"}");
            // Frame the system, let shaders warm up, then screenshot + quit.
            SyncCelestials();
            SyncExplosionShaders();
            QueueRedraw();
            combatGlowLayer?.QueueRedraw();
            if (++captureFrames >= 6)
            {
                var img = GetViewport().GetTexture().GetImage();
                var err = img.SavePng(captureOut);
                GD.Print(err == Error.Ok ? $"Capture OK {captureOut}" : $"CAPTURE FAILED {err}");
                GetTree().Quit(err == Error.Ok ? 0 : 1);
            }
            return;
        }
        if (campaign?.World.Economy.Player == null || NewUniverseOpen) return;

        // Title screen: freeze the economy/campaign simulation entirely.
        // Only the (visual-only) backdrop refresh runs.
        if (TitleVisible)
        {
            ApplyTitleVisibility();
            SyncCelestials();
            QueueRedraw();
            return;
        }
        PollMilestoneToasts();
        if (_toastTimer > 0f)
        {
            _toastTimer = Math.Max(0f, _toastTimer - (float)delta);
            QueueRedraw();
        }

        if (_warpFlashTimer > 0f || _arrivalBannerTimer > 0f)
        {
            _warpFlashTimer = Math.Max(0f, _warpFlashTimer - (float)delta);
            _arrivalBannerTimer = Math.Max(0f, _arrivalBannerTimer - (float)delta);
            QueueRedraw();
        }

        // Visual Slice 41: smooth galactic-map camera glide.
        if (_panGlideTarget.HasValue)
        {
            pan = pan.Lerp(_panGlideTarget.Value, MathF.Min(1f, (float)delta * 10f));
            QueueRedraw();
            if (pan.DistanceTo(_panGlideTarget.Value) < 0.5f) { pan = _panGlideTarget.Value; _panGlideTarget = null; }
        }

        if (InCombat)
        {
            combatZoom = Mathf.Lerp(combatZoom, _targetCombatZoom, MathF.Min(1f, (float)delta * 10f));
            var battle = campaign.ActiveEncounter!;
            if (simRunning && !_combatPaused)
            {
                bool shieldKey = Input.IsKeyPressed(Key.X);
                bool systemKey = Input.IsKeyPressed(Key.F);
                var inp = new PlayerFlightInput(
                    Thrust: Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up),
                    Brake: Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down),
                    TurnLeft: Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left),
                    TurnRight: Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right),
                    Fire: Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Shift),
                    Vent: Input.IsKeyPressed(Key.V),
                    ToggleShield: shieldKey && !combatShieldKeyPrev,
                    ActivateSystem: systemKey && !combatSystemKeyPrev,
                    Autofire: _combatAutofire);
                combatShieldKeyPrev = shieldKey;
                combatSystemKeyPrev = systemKey;
                bool focusKey = Input.IsKeyPressed(Key.Z);
                if (focusKey && !combatShieldFocusKeyPrev)
                {
                    var focusPlayer = battle.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                    if (focusPlayer != null)
                    {
                        CombatEngine.CycleShieldFocus(focusPlayer);
                        string label = focusPlayer.ShieldFocus switch { ShieldFocus.Front => "SHIELDS: FRONT", ShieldFocus.Rear => "SHIELDS: REAR", _ => "SHIELDS: BALANCED" };
                        SpawnFloater(focusPlayer.X, focusPlayer.Y, label, cyan);
                    }
                }
                combatShieldFocusKeyPrev = focusKey;
                combatAccum += delta * _combatSpeedScale;
                int steps = 0;
                while (combatAccum >= CombatWorld.Dt && steps < 3)
                {
                    combatAccum -= CombatWorld.Dt;
                    CombatEngine.Step(battle, _combatPlayerAutopilot ? null : inp);
                    steps++;
                }
                if (CombatEngine.IsBattleOver(battle))
                {
                    // Phase 60: keep a finished skirmish encounter alive so
                    // the AAR [Rematch]/[Change Setup]/[Return] buttons can
                    // resolve it cleanly; campaign battles resolve as before.
                    _combatScorecardOpen = false; _combatRangeOverlay = false;
                    if (_activeEncounterIsSkirmish) { SyncExplosionShaders(); QueueRedraw(); combatGlowLayer?.QueueRedraw(); }
                    else
                    {
                        _activeEncounterIsSkirmish = false;
                        CampaignEngine.ResolveEncounter(campaign);
                        PlaceShipAtCurrentSystem();
                        RefreshUi();
                    }
                }
            }
            var pl = battle.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (pl != null && combatFollowPlayer)
                combatCamPos = combatCamPos.Lerp(new Vector2((float)pl.X, (float)pl.Y), MathF.Min(1f, (float)delta * 8f));
            // Combat gets its own backdrop (no system star/planets/asteroids):
            // SyncCelestials hides celestials and sets a distinct tint.
            SyncCelestials();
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

        // Jump phase 1: charge at the gate (vulnerable, ship stays put).
        // Jump phase 2: in-lane transit, camera follows the ship through
        // the warp lane until it emerges at the paired gate.
        if (jumping && !jumpTransiting)
        {
            jumpRemaining -= (float)delta;
            if (jumpRemaining <= 0f)
            {
                jumpTransiting = true;
                jumpTransitRemaining = JumpTransitSeconds;
                campaign.LastStatus = "Jumping — traversing warp lane...";
            }
        }
        else if (jumping && jumpTransiting)
        {
            jumpTransitRemaining -= (float)delta;
            if (jumpTransitRemaining <= 0f) CompleteJump();
        }

        // Inertial 2D flight when zoomed into System layer & undocked
        var p = campaign.World.Economy.Player;
        shipThrusting = false;
        if (InSystemLayer && !p.DockedStationId.HasValue && !jumping)
        {
            float dt = (float)delta;
            bool manual = Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.D)
                || Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.Down) || Input.IsKeyPressed(Key.Right);
            if (manual && autoPilot) { autoPilot = false; campaign.LastStatus = "Auto Pilot disengaged (manual input)."; }
            if (autoPilot && autoDest != null)
            {
                var target = AutoDestWorldPos(campaign.World.Economy, autoDest, Time.GetTicksMsec() / 1000.0);
                float dist = target.DistanceTo(shipPos);
                int hop = AutoNextHop(campaign.World.Economy, autoDest);
                if (hop < 0 && campaign.World.Economy.Player!.CurrentSystemId != autoDest.DestSystemId)
                {
                    autoPilot = false;
                    campaign.LastStatus = $"Auto Pilot: no safe route to {autoDest.Label}.";
                }
                else
                {
                float arrive = hop >= 0 ? JumpRadius : autoDest.Kind switch { "Station" => DockRadius, "Gate" => JumpRadius, _ => 140f };
                if (dist <= arrive)
                {
                    if (hop >= 0) { TryJump(hop); } // keep autoPilot on: resume in the next system
                    else
                    {
                        autoPilot = false;
                        if (autoDest.Kind == "Station") ToggleDock();
                        else if (autoDest.Kind == "Gate") TryJump(autoDest.TargetSys);
                        else campaign.LastStatus = $"Auto Pilot arrived at {autoDest.Label}.";
                    }
                }
                else
                {
                    float desired = MathF.Atan2(target.Y - shipPos.Y, target.X - shipPos.X);
                    float err = MathF.Atan2(MathF.Sin(desired - shipAngle), MathF.Cos(desired - shipAngle));
                    shipAngle += Math.Clamp(err, -(float)p.TurnSpeed * dt, (float)p.TurnSpeed * dt);
                    if (MathF.Abs(err) < 0.4f)
                    {
                        var fwd = new Vector2(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
                        shipVel += fwd * (float)p.ThrustAccel * 2.18f * dt;
                        shipThrusting = true;
                    }
                    else shipVel = shipVel.MoveToward(Vector2.Zero, (float)p.ThrustAccel * 2.18f * 1.15f * dt);
                }
                }
            }
            else
            {
                if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) shipAngle -= (float)p.TurnSpeed * dt;
                if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) shipAngle += (float)p.TurnSpeed * dt;
                var fwd = new Vector2(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
                if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
                {
                    shipVel += fwd * (float)p.ThrustAccel * 2.18f * dt;
                    shipThrusting = true;
                }
                if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
                    shipVel = shipVel.MoveToward(Vector2.Zero, (float)p.ThrustAccel * 2.18f * 1.15f * dt);
            }

            // Cruise scales with engine tier: 120 u/s base, 80/55x tier 2, 110/55x tier 3.
            float maxSpd = LocalCruiseBase * (float)(p.CruiseSpeed / 55.0);
            if (shipVel.Length() > maxSpd) shipVel = shipVel.Normalized() * maxSpd;
            shipVel *= MathF.Pow(0.92f, dt);
            shipPos += shipVel * dt;
            if (shipPos.Length() > SystemRadius + 500f) { shipPos = shipPos.Normalized() * (SystemRadius + 500f); shipVel *= 0.4f; }
            // Rolling 12-point exhaust trail, oldest first.
            if (engineTrail.Count == 0 || engineTrail[^1].DistanceTo(shipPos) > 2f)
            {
                engineTrail.Add(shipPos);
                if (engineTrail.Count > 12) engineTrail.RemoveAt(0);
            }
        }
        else ClearEngineTrail(); // docked / jumping / galactic layer: mode switch
        UpdateHaulerVisuals((float)delta);
        SyncCelestials();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void SyncCelestials()
    {
        if (celestials == null || campaign?.World.Economy.Player == null) return;
        var econ = campaign.World.Economy;
        var p = econ.Player!;

        if (InCombat)
        {
            celestials.UpdateBackdrop(Size, combatCamPos * 2.0f, combatZoom, false, new Color(0.14f, 0.10f, 0.24f), new Color(0.30f, 0.10f, 0.16f), 7.3f);
            celestials.HideCelestials();
            return;
        }

        if (InSystemLayer)
        {
            int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
            bool playerIsHere = viewSysId == p.CurrentSystemId;
            var sys = econ.Map.Systems[viewSysId];
            Vector2 origin = SystemOrigin(playerIsHere);
            Color sc = StarColor(sys.Stars[0].Type);
            Color primaryTint = new(sc.R * 0.30f, sc.G * 0.28f, sc.B * 0.34f);
            Color secondaryTint = new(0.18f + (sys.Id % 5) * 0.03f, 0.10f, 0.26f + (sys.Id % 3) * 0.04f);
            // Pass ship position in world units (not screen-scaled) so zooming never jumps the distant starfield
            Vector2 camOff = (playerIsHere ? shipPos : Vector2.Zero) - sysPan;
            celestials.UpdateBackdrop(Size, camOff, zoom, true, primaryTint, secondaryTint, (sys.Id % 97) * 0.17f);
            if (playerIsHere && jumpTransiting && cameraLocked)
            {
                celestials.HideCelestials();
                float transitProgress = 1f - Math.Clamp(jumpTransitRemaining / JumpTransitSeconds, 0f, 1f);
                Color destCol = (jumpTargetSys >= 0 && jumpTargetSys < econ.Map.Systems.Length)
                    ? StarColor(econ.Map.Systems[jumpTargetSys].Stars[0].Type)
                    : mint;
                celestials.UpdateWarpTransit(Size, Center, transitProgress, sc, destCol);
            }
            else
            {
                celestials.HideWarpTransit();
                celestials.UpdateSystemCelestials(sys, origin, SysScale, Time.GetTicksMsec() / 1000.0, StarColor);
            }
        }
        else
        {
            // Pass camera center in galaxy world units so zooming keeps the nebula/starfield anchored
            Vector2 galWorldOff = -pan / Math.Max(0.001f, ScaleFactor);
            celestials.UpdateBackdrop(Size, galWorldOff, zoom, false, new Color(0.08f, 0.20f, 0.40f), new Color(0.24f, 0.11f, 0.34f), (campaign.World.Seed % 97) * 0.13f);
            celestials.HideCelestials();
        }
    }

    // Phase machine tied to the hauler's real contract:
    //   0 fly to the contract station in this system (if any)
    //   1 dwell at the station (loading/unloading)
    //   2 fly to the gate toward the next leg
    // No contract => fly to a local station and stay there.
    // Sim state is untouched — this is only where the ship is drawn.
    void UpdateHaulerVisuals(float dt)
    {
        var econ = campaign!.World.Economy;
        int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : econ.Player!.CurrentSystemId;
        foreach (var h in econ.Haulers.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (!haulerVisualPos.TryGetValue(h.Id, out var pos))
            {
                pos = HaulerGateTarget(econ, h, viewSysId); // enter via a gate
                haulerVisualSys[h.Id] = viewSysId;
                haulerPhase[h.Id] = 0;
                haulerVisualPos[h.Id] = pos;
            }
            var station = HaulerLocalStation(econ, h, viewSysId);
            int phase = haulerPhase.GetValueOrDefault(h.Id);
            float speed = LocalCruiseBase * (float)(h.Speed / 35.0);
            if (phase == 1)
            {
                if (h.ActiveContract == null) continue; // idle haulers stay docked
                haulerDwell[h.Id] -= dt;
                if (haulerDwell[h.Id] <= 0f) haulerPhase[h.Id] = 2;
                continue;
            }
            Vector2 target = phase == 0 && station != null ? LocalStationPos(econ, station) : HaulerGateTarget(econ, h, viewSysId);
            Vector2 delta = target - pos;
            if (delta.Length() <= Math.Max(40f, speed * dt))
            {
                pos = target;
                haulerPhase[h.Id] = phase == 0 && station != null ? 1 : 2;
                if (haulerPhase[h.Id] == 1) haulerDwell[h.Id] = 2.5f;
                if (haulerPhase[h.Id] == 2 && station == null) haulerPhase[h.Id] = 0; // no local station: loop via gate
            }
            else
            {
                haulerVisualDir[h.Id] = delta.Normalized();
                pos += delta.Normalized() * speed * dt;
            }
            haulerVisualPos[h.Id] = pos;
        }
        // Sim legs complete instantly, but a visual hauler must stay
        // until it physically reaches a gate — never vanish mid-flight.
        foreach (int id in haulerVisualPos.Keys.ToList())
        {
            var h = econ.Haulers.FirstOrDefault(x => x.Id == id);
            if (h == null || !haulerVisualSys.TryGetValue(id, out int sysId) || h.CurrentSystemId == sysId) continue;
            Vector2 gateTarget = HaulerGateTarget(econ, h, sysId);
            var pos = haulerVisualPos[id];
            float speed = LocalCruiseBase * (float)(h.Speed / 35.0);
            Vector2 delta = gateTarget - pos;
            if (delta.Length() <= Math.Max(40f, speed * dt))
            {
                haulerVisualPos.Remove(id);
                haulerPhase.Remove(id);
                haulerDwell.Remove(id);
                haulerVisualDir.Remove(id);
                haulerVisualSys.Remove(id);
            }
            else
            {
                haulerVisualDir[id] = delta.Normalized();
                haulerVisualPos[id] = pos + delta.Normalized() * speed * dt;
            }
        }
    }

    // The contract station only if it is in this system; otherwise null
    // (the hauler should be heading for a gate, not a phantom station).
    Station? HaulerLocalStation(EconomyWorld econ, Hauler h, int viewSysId)
    {
        var c = h.ActiveContract;
        if (c != null)
        {
            var st = econ.Stations.FirstOrDefault(s => s.Id == (c.PickedUp ? c.DestStationId : c.SourceStationId));
            if (st != null && st.SystemId == viewSysId) return st;
            return null;
        }
        var sysStations = econ.Stations.Where(s => s.SystemId == viewSysId).ToList();
        return sysStations.Count > 0 ? sysStations[h.Id % sysStations.Count] : null;
    }

    Vector2 HaulerGateTarget(EconomyWorld econ, Hauler h, int viewSysId)
    {
        var c = h.ActiveContract;
        if (c != null && c.Route.Length > 1 && c.RouteStep < c.Route.Length - 1)
            return LocalBeaconPos(econ, viewSysId, c.Route[c.RouteStep + 1]);
        var first = econ.Map.Lanes.FirstOrDefault(l => l.A == viewSysId || l.B == viewSysId);
        return first != null ? LocalBeaconPos(econ, viewSysId, first.A == viewSysId ? first.B : first.A) : new Vector2(SystemRadius, 0);
    }

    void LayoutCommandBar()
    {
        if (commandBar == null) return;
        float left = ActiveLeftWidth;
        float right = Size.X - ActiveRightWidth;
        float playableW = Math.Max(0f, right - left);
        float w = Math.Min(780f, Math.Max(0f, playableW - 28f));
        float x = left + Math.Max(0f, (playableW - w) / 2f);
        commandBar.Size = new(w, 38);
        commandBar.Position = new(x, Size.Y - 46f);
    }

    void BuildMapLayerBar()
    {
        mapLayerBar = new PanelContainer { Visible = false };
        mapLayerBar.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.PanelBg, UiTheme.BorderSubtle, 1, 6, 8, 6));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        mapLayerBar.AddChild(row);
        mapTerritoryBtn = MakeMapLayerButton(row, "Territory", _showMapTerritory, v => _showMapTerritory = v);
        mapTradeBtn = MakeMapLayerButton(row, "Trade", _showMapTrade, v => _showMapTrade = v);
        mapPatrolsBtn = MakeMapLayerButton(row, "Patrols", _showMapPatrols, v => _showMapPatrols = v);
        mapEventsBtn = MakeMapLayerButton(row, "Events", _showMapEvents, v => _showMapEvents = v);
        AddChild(mapLayerBar);
        LayoutMapLayerBar();
        RefreshMapLayerButtonStyles();
    }

    Button MakeMapLayerButton(HBoxContainer parent, string text, bool initial, Action<bool> setFlag)
    {
        var btn = new Button { Text = text, ToggleMode = true, ButtonPressed = initial, CustomMinimumSize = new(0, 26), FocusMode = Control.FocusModeEnum.None };
        btn.Toggled += pressed => { setFlag(pressed); RefreshMapLayerButtonStyles(); QueueRedraw(); };
        parent.AddChild(btn);
        return btn;
    }

    void RefreshMapLayerButtonStyles()
    {
        StyleMapLayerButton(mapTerritoryBtn, _showMapTerritory);
        StyleMapLayerButton(mapTradeBtn, _showMapTrade);
        StyleMapLayerButton(mapPatrolsBtn, _showMapPatrols);
        StyleMapLayerButton(mapEventsBtn, _showMapEvents);
    }

    static void StyleMapLayerButton(Button? btn, bool on)
    {
        if (btn == null) return;
        btn.AddThemeStyleboxOverride("normal", on
            ? UiTheme.MakeBox(new Color(0.10f, 0.22f, 0.30f, 0.98f), UiTheme.MintAccent, 1, 4, 10, 4)
            : UiTheme.MakeBox(new Color(0.05f, 0.09f, 0.15f, 0.85f), UiTheme.BorderSubtle, 1, 4, 10, 4));
        btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(new Color(0.12f, 0.24f, 0.36f, 0.98f), UiTheme.BorderAccent, 1, 4, 10, 4));
        btn.AddThemeStyleboxOverride("pressed", UiTheme.MakeBox(new Color(0.10f, 0.22f, 0.30f, 0.98f), UiTheme.MintAccent, 1, 4, 10, 4));
        btn.AddThemeStyleboxOverride("focus", UiTheme.MakeBox(new Color(0.12f, 0.24f, 0.36f, 0.98f), UiTheme.BorderAccent, 1, 4, 10, 4));
        btn.AddThemeColorOverride("font_color", on ? UiTheme.MintAccent : UiTheme.TextMuted);
        btn.AddThemeColorOverride("font_hover_color", UiTheme.TextPrimary);
        btn.AddThemeColorOverride("font_pressed_color", UiTheme.MintAccent);
    }

    void LayoutMapLayerBar()
    {
        if (mapLayerBar == null) return;
        const float w = 372f, h = 38f;
        mapLayerBar.Size = new(w, h);
        mapLayerBar.Position = new(Size.X - ActiveRightWidth - w - 14f, 52f);
    }

    void UpdateMapLayerBarVisibility()
    {
        bool anyModal = (intelMenu?.Visible ?? false) || (fleetMenu?.Visible ?? false) || (dockMenu?.Visible ?? false) || (pauseMenu?.Visible ?? false) || (titleScreen?.Visible ?? false) || (skirmishMenu?.Visible ?? false);
        if (mapLayerBar != null)
        {
            LayoutMapLayerBar();
            mapLayerBar.Visible = campaign != null && !InCombat && !InSystemLayer && !anyModal;
        }
    }

    void CloseOtherMenus(PanelContainer? except)
    {
        if (intelMenu != null && intelMenu != except) intelMenu.Visible = false;
        if (fleetMenu != null && fleetMenu != except) fleetMenu.Visible = false;
        if (dockMenu != null && dockMenu != except) dockMenu.Visible = false;
    }

    void ToggleIntelMenu()
    {
        if (intelMenu == null || campaign?.World.Economy.Player == null) return;
        bool show = !intelMenu.Visible;
        CloseOtherMenus(intelMenu);
        intelMenu.Visible = show;
        if (show) intelMenu.Refresh(campaign.World.Economy);
    }

    void ToggleFleetMenu() => ToggleFleetTab(0);

    void ToggleFleetTab(int tab)
    {
        if (fleetMenu == null || campaign?.World.Economy.Player == null) return;
        bool alreadyOpen = fleetMenu.Visible && fleetMenu.GetActiveTab() == tab;
        CloseOtherMenus(fleetMenu);
        fleetMenu.Visible = !alreadyOpen;
        if (!alreadyOpen)
        {
            fleetMenu.Refresh(campaign.World.Economy);
            fleetMenu.SelectTab(tab);
        }
    }

    void ToggleDockMenu()
    {
        if (dockMenu == null || campaign?.World.Economy.Player?.DockedStationId == null) return;
        bool show = !dockMenu.Visible;
        CloseOtherMenus(dockMenu);
        dockMenu.Visible = show;
        if (show) dockMenu.Refresh(campaign.World.Economy);
    }

    void ToggleMapFlight()
    {
        if (InSystemLayer) ZoomToGalaxy(); else ZoomToShip();
    }

    void HandleEscape()
    {
        if (NewUniverseOpen) { if (newUniverseBackdrop != null) newUniverseBackdrop.Visible = false; return; }
        if (intelMenu?.Visible == true || fleetMenu?.Visible == true || dockMenu?.Visible == true || skirmishMenu?.Visible == true)
        {
            if (intelMenu != null) intelMenu.Visible = false;
            if (fleetMenu != null) fleetMenu.Visible = false;
            if (dockMenu != null) dockMenu.Visible = false;
            if (skirmishMenu != null) skirmishMenu.Visible = false;
            return;
        }
        if (pauseMenu != null) pauseMenu.Visible = !pauseMenu.Visible;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey esc && esc.Pressed && !esc.Echo && esc.Keycode == Key.Escape) { HandleEscape(); return; }
        if (e is InputEventMouseButton cancelClick && cancelClick.Pressed && cancelClick.ButtonIndex == MouseButton.Left
            && autoPilot && autoDest != null && !InCombat && !TitleVisible && !AnyModalOpen
            && _lastAutopilotCancelRect.HasPoint(cancelClick.Position))
        {
            autoPilot = false;
            autoDest = null;
            _lastAutopilotCancelRect = default;
            if (campaign != null) campaign.LastStatus = "Auto Pilot disengaged.";
            QueueRedraw();
            return;
        }
        if (campaign?.World.Economy.Player == null || NewUniverseOpen) return;
        if (AnyModalOpen && e is InputEventKey tabKey && tabKey.Pressed && !tabKey.Echo
            && tabKey.Keycode is Key.Bracketleft or Key.Bracketright
            && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            int delta = tabKey.Keycode == Key.Bracketright ? 1 : -1;
            if (dockMenu?.Visible == true) dockMenu.CycleTab(delta);
            else if (fleetMenu?.Visible == true) fleetMenu.CycleTab(delta);
            else if (intelMenu?.Visible == true) intelMenu.CycleTab(delta);
            else return;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (AnyModalOpen) return; // Modals (incl. SkirmishMenu) block map zoom/pan and shortcuts.

        // Phase 62: while a LineEdit has focus (galaxy quick-search, Intel
        // search, Fleet ship rename, ...) never steal single-letter hotkeys.
        if (e is InputEventKey && GetViewport().GuiGetFocusOwner() is LineEdit) return;

        if (e is InputEventKey hk && hk.Pressed && !hk.Echo)
        {
            if (GetViewport().GuiGetFocusOwner() is not LineEdit and not TextEdit)
            {
                if (hk.Keycode == Key.I) { ToggleIntelMenu(); return; }
                if (hk.Keycode == Key.L) { ToggleFleetTab(0); return; }
                if (!InCombat && !TitleVisible && hk.Keycode == Key.O) { ToggleFleetTab(1); return; }
                if (!InCombat && !TitleVisible && hk.Keycode == Key.C) { ToggleFleetTab(2); return; }
                if (hk.Keycode == Key.D && campaign.World.Economy.Player?.DockedStationId.HasValue == true) { ToggleDockMenu(); return; }
            }
        }

        if (InCombat)
        {
            if (e is InputEventKey tk && tk.Pressed && !tk.Echo && tk.Keycode == Key.Tab) { CycleCombatShip(); QueueRedraw(); return; }
            if (e is InputEventKey lk && lk.Pressed && !lk.Echo && lk.Keycode == Key.T) { CycleTargetLock(); QueueRedraw(); return; }
            if (e is InputEventKey gk && gk.Pressed && !gk.Echo && gk.Keycode == Key.G)
            {
                _combatAutofire = !_combatAutofire;
                var pl = combatWorld?.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                if (pl != null) SpawnFloater(pl.X, pl.Y, _combatAutofire ? "AUTOFIRE ON" : "AUTOFIRE OFF", _combatAutofire ? emerald : amber);
                QueueRedraw(); return;
            }
            if (e is InputEventKey pk && pk.Pressed && !pk.Echo && pk.Keycode == Key.P)
            {
                _combatPlayerAutopilot = !_combatPlayerAutopilot;
                var pl = combatWorld?.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
                if (pl != null) SpawnFloater(pl.X, pl.Y, _combatPlayerAutopilot ? "AI AUTOPILOT ON" : "MANUAL HELM", _combatPlayerAutopilot ? cyan : amber);
                QueueRedraw(); return;
            }
            if (e is InputEventKey rk && rk.Pressed && !rk.Echo && rk.Keycode == Key.R) { TryCallPlayerQrfFromHud(); return; }
            if (e is InputEventKey bk && bk.Pressed && !bk.Echo && bk.Keycode == Key.B) { _combatScorecardOpen = !_combatScorecardOpen; QueueRedraw(); return; }
            if (e is InputEventKey nk && nk.Pressed && !nk.Echo && nk.Keycode == Key.N) { _combatRangeOverlay = !_combatRangeOverlay; QueueRedraw(); return; }
            if (e is InputEventKey fk2 && fk2.Pressed && !fk2.Echo && fk2.Keycode is Key.F1 or Key.F2 or Key.F3 or Key.F4 or Key.F5 or Key.F6)
            {
                int idx = (int)(fk2.Keycode - Key.F1);
                ToggleWeaponHoldFire(idx); QueueRedraw(); return;
            }
            // Phase 30: tactical speed via [ / ] and free-cam follow via C / Home.
            // Key.F stays exclusively for the Ship System (see _Process).
            if (e is InputEventKey sk && sk.Pressed && !sk.Echo && sk.Keycode is Key.Bracketleft or Key.Bracketright)
            {
                CycleCombatSpeed(sk.Keycode == Key.Bracketright ? 1 : -1); QueueRedraw(); return;
            }
            if (e is InputEventKey ck2 && ck2.Pressed && !ck2.Echo && ck2.Keycode is Key.C or Key.Home)
            {
                combatFollowPlayer = true; QueueRedraw(); return;
            }
            if (e is InputEventMouseButton mid && mid.ButtonIndex == MouseButton.Middle)
            {
                if (mid.Pressed) combatFollowPlayer = false;
                QueueRedraw(); return;
            }
            if (e is InputEventMouseMotion mm && mm.ButtonMask.HasFlag(MouseButtonMask.Middle))
            {
                combatFollowPlayer = false;
                combatCamPos -= mm.Relative / Math.Max(0.0001f, combatZoom);
                QueueRedraw(); return;
            }
            if (e is InputEventMouseButton lb && lb.Pressed && lb.ButtonIndex == MouseButton.Left)
            {
                if (TryHandleCombatHudClick(lb.Position)) return;
                for (int i = 0; i < _lastWeaponSlotRects.Length; i++)
                    if (_lastWeaponSlotRects[i].HasPoint(lb.Position)) { ToggleWeaponHoldFire(i); QueueRedraw(); return; }
                LockTargetAtScreen(lb.Position); QueueRedraw(); return;
            }
            if (e is InputEventKey fk && fk.Pressed && !fk.Echo)
            {
                FleetOrder? order = fk.Keycode switch
                {
                    Key.Key1 => FleetOrder.Attack,
                    Key.Key2 => FleetOrder.Escort,
                    Key.Key3 => FleetOrder.Flank,
                    Key.Key4 => FleetOrder.Intercept,
                    Key.Key5 => FleetOrder.Retreat,
                    Key.Key6 => FleetOrder.Hold,
                    _ => null
                };
                if (order.HasValue && combatWorld != null) IssueFleetOrder(order.Value);
            }
            if (e is InputEventMouseButton rb && rb.Pressed && rb.ButtonIndex == MouseButton.Right)
            {
                FocusFireAtScreen(rb.Position); QueueRedraw(); return;
            }
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                _targetCombatZoom = Math.Clamp(_targetCombatZoom * (mb.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f), 0.14f, 2.5f);
            else if (e is InputEventKey ck && ck.Pressed && !ck.Echo && ck.Keycode == Key.Space) ToggleCombatPause();
            QueueRedraw();
            return;
        }

        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (p == null) return;
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.Space) { TogglePause(); return; }
            if (k.Keycode == Key.M) { ZoomToGalaxy(); return; }
            if (k.Keycode == Key.F) { ZoomToShip(); return; }
            if (k.Keycode == Key.E) { ToggleDock(); return; }
            if (k.Keycode == Key.P) { ToggleAutoPilot(); return; }
            if (k.Keycode == Key.J && InSystemLayer && !p.DockedStationId.HasValue && !jumping)
            {
                var nbs = econ.Map.Lanes.Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                    .Select(l => l.A == p.CurrentSystemId ? l.B : l.A);
                foreach (int nb in nbs)
                    if (LocalBeaconPos(econ, p.CurrentSystemId, nb).DistanceTo(shipPos) <= JumpRadius) { TryJump(nb); return; }
            }
        }
        else if (e is InputEventMouseMotion m)
        {
            if (InSystemLayer)
            {
                if (m.ButtonMask.HasFlag(MouseButtonMask.Right) && m.Position.X >= ActiveLeftWidth && m.Position.X <= Size.X - ActiveRightWidth)
                {
                    if (cameraLocked)
                    {
                        // First pan decouples: seed sysPan so the origin
                        // does not jump, then free-pan from there.
                        cameraLocked = false;
                        sysPan = -shipPos * FollowFactor();
                    }
                    sysPan += m.Relative / Math.Max(0.0001f, SysScale);
                    QueueRedraw();
                }
            }
            else
            {
                if (m.ButtonMask.HasFlag(MouseButtonMask.Right))
                {
                    _panGlideTarget = null; // manual drag cancels glide
                    pan += m.Relative;
                }
                else if (m.Position.X >= ActiveLeftWidth && m.Position.X <= Size.X - ActiveRightWidth)
                {
                    var nearest = econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(m.Position));
                    hoveredSystemId = nearest != null && Pos(nearest).DistanceTo(m.Position) < 22f ? nearest.Id : -1;
                    RefreshHoverRouteCache(econ);
                }
                else { hoveredSystemId = -1; RefreshHoverRouteCache(econ); }
            }
        }
        else if (e is InputEventMouseButton b)
        {
            if ((intelMenu?.Visible ?? false) || (fleetMenu?.Visible ?? false) || (dockMenu?.Visible ?? false) || (pauseMenu?.Visible ?? false) || (titleScreen?.Visible ?? false) || (skirmishMenu?.Visible ?? false)) return;
            if (b.Position.X < ActiveLeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                _panGlideTarget = null; // manual zoom cancels glide
                bool wasSys = InSystemLayer;
                float old = zoom;
                // Find the system nearest to the mouse pointer BEFORE changing zoom
                var hoveredSys = !wasSys ? econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position)) : null;
                zoom = Math.Clamp(zoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.22f : 1 / 1.22f), 0.45f, InSystemLayer ? 30.0f : 10.0f);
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
            else if (b.ButtonIndex == MouseButton.Right && b.Pressed)
            {
                if (!jumping)
                {
                    if (!InSystemLayer) { campaign.LastStatus = "Zoom into your system (wheel) to set a destination."; RefreshUi(); }
                    else
                    {
                        int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
                        {
                            poiPick = PickPoi(econ, b.Position, viewSysId);
                            if (poiPick != null && poiMenu != null)
                            {
                                poiMenu.Clear();
                                poiMenu.AddItem($"Set Destination: {poiPick.Label}", 1);
                                poiMenu.AddItem(autoPilot ? "Disengage Auto Pilot" : "Toggle Auto Pilot (P)", 2);
                                poiMenu.Popup(new Rect2I((int)b.Position.X, (int)b.Position.Y, 1, 1));
                            }
                            else { campaign.LastStatus = "No point of interest near cursor. Right-click a station, gate or planet."; RefreshUi(); }
                        }
                    }
                }
            }
            else if (b.ButtonIndex == MouseButton.Left && b.Pressed)
            {
                if (InSystemLayer && !AnyModalOpen)
                {
                    foreach (var (rect, stationId) in _systemStationDockRects)
                    {
                        if (rect.HasPoint(b.Position)) { QuickDockAtStation(stationId); return; }
                    }
                }
                if (InSystemLayer && !jumping)
                {
                    int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
                    var hit = PickPoi(econ, b.Position, viewSysId);
                    if (hit != null && viewSysId == p.CurrentSystemId) { ShowPoiInfo(hit); return; }
                }
                else
                {
                    var target = econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position))!;
                    if (Pos(target).DistanceTo(b.Position) <= 18f)
                    {
                        inspectedSystemId = target.Id;
                        _showRightInspector = true;
                        bool adjacent = econ.Map.Lanes.Any(l =>
                            (l.A == p.CurrentSystemId && l.B == target.Id) || (l.B == p.CurrentSystemId && l.A == target.Id));
                        if (adjacent && target.Id != p.CurrentSystemId) TryJump(target.Id);
                        else RefreshUi();
                    }
                    else if (_showRightInspector)
                    {
                        _showRightInspector = false;
                        RefreshUi();
                    }
                }
            }
        }
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void ClearChildren(Node? container)
    {
        if (container == null) return;
        foreach (var child in container.GetChildren()) { container.RemoveChild(child); child.QueueFree(); }
    }

    void RefreshUi()
    {
        ApplyTitleVisibility();
        if (galaxySearchRow != null) galaxySearchRow.Visible = !InCombat;
        if (campaign?.World.Economy != null)
        {
            var econ0 = campaign.World.Economy;
            var hudMode = InCombat ? HudMode.Combat
                : _labMode ? HudMode.Lab
                : _observatoryMode ? HudMode.Obs
                : econ0.Player == null ? HudMode.Obs
                : InSystemLayer ? HudMode.Voyage : HudMode.Campaign;
            int hudSys = econ0.Player?.CurrentSystemId ?? (focusedSystemId >= 0 ? focusedSystemId : inspectedSystemId >= 0 ? inspectedSystemId : 0);
            systemEconomyPanel?.Refresh(econ0, hudSys);
            bool anyModal = NewUniverseOpen || intelMenu?.Visible == true || fleetMenu?.Visible == true || dockMenu?.Visible == true || skirmishMenu?.Visible == true;
            int speedMultiplier = ticksPerSec >= 12.0 ? 12 : ticksPerSec >= 4.0 ? 4 : 1;
            hudOverlay?.Refresh(econ0, hudSys, hudMode, anyModal, paused: !simRunning, speedMultiplier: speedMultiplier, leftInset: ActiveLeftWidth, rightInset: ActiveRightWidth);
            if (floatPlayBtn != null) floatPlayBtn.Text = simRunning ? "Pause" : "Play";
            if (floatSpeedBtn != null) floatSpeedBtn.Text = speedOpt.GetItemText(speedOpt.Selected);
            if (floatLayerBtn != null) floatLayerBtn.Text = InSystemLayer ? "Galaxy (M)" : "Ship (F)";
            if (floatDockBtn != null && econ0.Player != null) floatDockBtn.Text = econ0.Player.DockedStationId.HasValue ? "Undock (E)" : "Dock (E)";
        }
        UpdateMapLayerBarVisibility();
        if (campaign?.World.Economy.Player == null) return;
        var w = campaign.World;
        var econ = w.Economy;
        var p = econ.Player;
        if (p == null) return;
        RefreshTradeArcsCache(econ);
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
            $"Enterprise: {ent.OwnedFreighters} frt ({ent.FreighterDeliveries} del) · {ent.OwnedStations} stn · {ent.OwnedPatrols} pat\n" +
            $"CR {(int)Math.Round(p.CombatReadiness * 100)}%\n" +
            $"Escorts {p.Escorts.Count} - Mods {p.InstalledHullMods.Count}/3\n" +
            $"XP {p.CombatXp} (G{p.GunnerySkill}/S{p.ShieldsSkill}/H{p.HelmSkill})" +
            (p.UnspentSkillPoints > 0 ? $" +{p.UnspentSkillPoints}pt\n" : "\n") +
            (p.CommissionFactionId is int cid && cid > 0 ? $"Comm: {econ.Factions.FirstOrDefault(f => f.Id == cid)?.Code ?? cid.ToString()}" : "");

        if (p.ActiveJob is PlayerJob job)
        {
            jobLabel.AddThemeColorOverride("font_color", job.IsUrgentShortage ? coral : amber);
            jobLabel.Text = $"{(job.IsUrgentShortage ? "[URGENT] " : "")}{job.Delivered}/{job.Quantity} {job.Commodity} -> {job.DestStationName} (+{job.BonusCredits}cr)";
            int destSysId = econ.Stations.FirstOrDefault(s => s.Id == job.DestStationId)?.SystemId ?? -1;
            if (jobPlotBtn != null)
            {
                jobPlotBtn.Visible = destSysId >= 0;
                jobPlotBtn.Text = destSysId >= 0 ? $"[Plot \u2192 {SystemDisplayName(econ, destSysId)}]" : "[Plot Course]";
            }
            _activeContractPlotSystemId = destSysId;
        }
        else if (p.ActiveBounty is { } bounty)
        {
            jobLabel.AddThemeColorOverride("font_color", amber);
            jobLabel.Text = $"BOUNTY: Clear Raiders in {bounty.TargetSystemName} (+{bounty.RewardCredits:N0} cr)";
            if (jobPlotBtn != null)
            {
                jobPlotBtn.Visible = true;
                jobPlotBtn.Text = $"[Plot \u2192 {bounty.TargetSystemName}]";
            }
            _activeContractPlotSystemId = bounty.TargetSystemId;
        }
        else
        {
            jobLabel.AddThemeColorOverride("font_color", dim);
            jobLabel.Text = "None. Dock at a station for shortage contracts.";
            if (jobPlotBtn != null) jobPlotBtn.Visible = false;
            _activeContractPlotSystemId = -1;
        }

        long totalCr = econ.LaborPoolCredits + econ.Firms.Sum(f => f.Credits);
        auditLabel.AddThemeColorOverride("font_color", totalCr == econ.InitialTotalCredits ? emerald : coral);
        auditLabel.Text = $"LEDGER OK · Active {w.ActiveCharacters.Count}/{w.HardCap} · Archived {w.ArchivedCharacters.Count}";
        obsTelemetryLabel.Text = BuildObsTelemetry(econ);

        chronicleLabel.Text = string.Join("\n", w.History.TakeLast(5).Reverse().Select(h => $"[{h.Year}] {h.Summary}"));

        // Phase 54: bookmarks dropdown + POI bookmark toggle for the
        // inspected system (any layer, including the player's own system).
        RefreshBookmarksOpt(econ);
        if (poiBookmarkButton != null)
        {
            bool hasInspected = !InCombat && inspectedSystemId >= 0 && inspectedSystemId < econ.Map.Systems.Length;
            poiBookmarkButton.Visible = hasInspected;
            if (hasInspected)
                poiBookmarkButton.Text = p.BookmarkedSystems.Contains(inspectedSystemId) ? "★ Bookmarked" : "★ Bookmark";
        }

        // Phase 19: inspected non-current system on the galactic map gets
        // a Plot Autopilot action in the POINT OF INTEREST card.
        if (!InCombat && !InSystemLayer && inspectedSystemId >= 0 && inspectedSystemId < econ.Map.Systems.Length && inspectedSystemId != p.CurrentSystemId)
        {
            var targetSys = econ.Map.Systems[inspectedSystemId];
            string targetName = string.IsNullOrEmpty(targetSys.Name) ? $"VW-{targetSys.Id:D5}" : targetSys.Name;
            if (poiInfoLabel != null) poiInfoLabel.Text = $"Inspected: {targetName}\nPlot autopilot to this system from the galactic map.";
            if (poiActionButton != null) { poiActionKind = "PlotAutopilot"; poiActionTargetSys = inspectedSystemId; poiActionButton.Text = $"[Plot Autopilot -> {targetName}]"; poiActionButton.Visible = true; }
        }
        else if (poiActionKind == "PlotAutopilot" && poiActionButton != null)
        {
            poiActionKind = ""; poiActionButton.Visible = false;
        }

        // Remote system view is intel-only: never show station services
        // for a system the player is not in.
        int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
        systemEconomyPanel?.Refresh(econ, viewSysId);
        bool showDocked = !InCombat && p.DockedStationId.HasValue && (!InSystemLayer || viewSysId == p.CurrentSystemId);
        // DockMenu (Station Terminal) supersedes the legacy sidebar cards.
        bool hideLegacyDocked = campaign != null;
        if (stationServicesCard?.GetParent() is Control ssPanel) ssPanel.Visible = !hideLegacyDocked;
        if (marketCard?.GetParent() is Control mkPanel) mkPanel.Visible = !hideLegacyDocked;
        if (refitCard?.GetParent() is Control rfPanel) rfPanel.Visible = !hideLegacyDocked;
        if (dockedGroup != null) dockedGroup.Visible = showDocked;
        if (intelGroup != null) intelGroup.Visible = !showDocked;
        if (commandBar != null) commandBar.Visible = !TitleVisible && !InCombat && !InSystemLayer;
        if (cmdFleetBtn != null) cmdFleetBtn.Visible = !InCombat;
        if (cmdStationBtn != null) cmdStationBtn.Visible = p.DockedStationId.HasValue;
        intelMenu?.Refresh(econ);
        fleetMenu?.Refresh(econ);
        dockMenu?.Refresh(econ);

        if (showDocked)
        {
            var st = econ.GetStation(p.DockedStationId!.Value);
            stationHeader.Text = $"{st.Name} ({st.Role}) — {econ.GetFirm(st.OwnerFirmId).Name}";
            ClearChildren(marketBox); ClearChildren(jobsBox); ClearChildren(refitBox);

            if (marketBox != null)
            {
                var refBtn = new Button { Text = $"Refuel ({p.Fuel}/{p.FuelCapacity})", CustomMinimumSize = new(0, 22) };
                refBtn.Pressed += () => { var (_, m) = PlayerActions.Refuel(econ, 0); PersistenceChecks.Validate(w); if (campaign != null) campaign.LastStatus = m; RefreshUi(); };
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
                        b.Pressed += () => { var (_, m) = PlayerActions.BuyCommodity(econ, cc, 5); PersistenceChecks.Validate(w); if (campaign != null) campaign.LastStatus = m; RefreshUi(); };
                        row.AddChild(b);
                    }
                    if (onBoard > 0 && st.AvailableSpace(c) > 0)
                    {
                        var cc = c;
                        var s = new Button { Text = $"Sell {onBoard} ({PlayerActions.GetStationBuyPrice(st, c)})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
                        s.Pressed += () => { var (_, m) = PlayerActions.SellCommodity(econ, cc, onBoard); PersistenceChecks.Validate(w); if (campaign != null) campaign.LastStatus = m; RefreshUi(); };
                        row.AddChild(s);
                    }
                }
            }
            if (jobsBox != null)
            {
                foreach (var j in PlayerActions.GetAvailableJobs(econ).Take(3))
                {
                    var jc = j;
                    string jobText = $"{(j.IsUrgentShortage ? "! " : "")}{j.Quantity} {j.Commodity} -> {j.DestStationName} (+{j.BonusCredits}cr)";
                    var jb = new Button { Text = jobText, TooltipText = jobText, Disabled = p.ActiveJob != null, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, CustomMinimumSize = new(0, 22) };
                    jb.Pressed += () => { var (_, m) = PlayerActions.AcceptJob(econ, jc); if (campaign != null) campaign.LastStatus = m; RefreshUi(); };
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
                    rb.Pressed += () => { var (_, m) = PlayerActions.BuyRefit(econ, sc); PersistenceChecks.Validate(w); if (campaign != null) campaign.LastStatus = m; RefreshUi(); };
                    refitBox.AddChild(rb);
                }
            }
        }
        else
        {
            int sid = inspectedSystemId >= 0 && inspectedSystemId < econ.Map.Systems.Length ? inspectedSystemId : p.CurrentSystemId;
            var sys = econ.Map.Systems[sid];
            diagram?.SetSystem(sys);
            int age = campaign != null ? CampaignEngine.IntelAge(campaign, sid) : 0;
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

    public override void _Draw()
    {
        if (campaign?.World.Economy.Player == null) return;

        if (InCombat)
        {
            combatWorld = campaign.ActiveEncounter;
            DrawCombat();
        }
        else if (InSystemLayer)
        {
            DrawSystemPilotLayer();
        }
        else
        {
            DrawGalacticLayer();
        }
        DrawArrivalOverlay();
        DrawMilestoneToast();
        DrawAutopilotPill();
    }

    // Visual Slice 42: poll newly appended EconomyWorld.Events for milestone
    // kinds. Baseline is reset whenever the EconomyWorld instance changes
    // (new game / load), so pre-existing events never spam toasts.
    void PollMilestoneToasts()
    {
        var econ = campaign!.World.Economy;
        if (!ReferenceEquals(_toastEconomy, econ))
        {
            _toastEconomy = econ;
            _lastMilestoneEventCount = econ.Events.Count;
            _toastTimer = 0f;
            return;
        }
        if (econ.Events.Count <= _lastMilestoneEventCount) return;
        for (int i = _lastMilestoneEventCount; i < econ.Events.Count; i++)
        {
            var ev = econ.Events[i];
            string? title = ev.Kind switch
            {
                "captain_level_up" => "CAPTAIN LEVEL UP",
                "player_commission" => "FACTION COMMISSION GRANTED",
                "player_bought_escort" => "ESCORT JOINED FLEET",
                "player_hullmod_installed" => "HULL MOD INSTALLED",
                "system_claimed" => "NEW SYSTEM CLAIMED",
                "diplomacy_embargo" => "TRADE EMBARGO DECLARED",
                "galaxy_event" => "GALAXY EVENT",
                _ => null,
            };
            if (title == null) continue;
            _toastTitle = title;
            _toastDetail = ev.Detail;
            _toastAccent = ev.Kind switch
            {
                "captain_level_up" => new Color("ffd166"), // gold
                "player_commission" or "system_claimed" => emerald,
                "player_bought_escort" or "player_hullmod_installed" => cyan,
                "diplomacy_embargo" => coral,
                _ => amber, // galaxy_event
            };
            _toastDuration = 3.2f;
            _toastTimer = 3.2f;
        }
        _lastMilestoneEventCount = econ.Events.Count;
        if (_toastTimer > 0f) QueueRedraw();
    }

    // Phase 50: diegetic autopilot status pill. Pure _Draw, zero Controls.
    // Centered between the side panels; y=50f on the galactic map, y=72f
    // in System view so it sits below the SYSTEM / PILOT header pill.
    void DrawAutopilotPill()
    {
        if (!autoPilot || autoDest == null || InCombat || TitleVisible || AnyModalOpen || campaign == null)
        {
            _lastAutopilotCancelRect = default;
            return;
        }
        var player = campaign.World.Economy.Player;
        if (player == null) { _lastAutopilotCancelRect = default; return; }
        string text = $"AUTOPILOT \u2192 {autoDest.Label}";
        if (autoDest.DestSystemId != player.CurrentSystemId)
        {
            int hops = Pathfinding.ShortestSafePath(campaign.World.Economy, player.CurrentSystemId, autoDest.DestSystemId)?.Systems.Length - 1 ?? -1;
            if (hops >= 0) text += $"  \u00B7  {hops} jump(s)";
        }
        text += "  \u00B7  [WASD] Override";
        var font = ThemeDB.FallbackFont;
        float textW = font.GetStringSize(text, HorizontalAlignment.Left, -1, 12).X;
        const float cancelW = 28f;
        float w = textW + 24f + cancelW;
        const float h = 26f;
        float cx = (ActiveLeftWidth + (Size.X - ActiveRightWidth)) * 0.5f;
        float y = InSystemLayer ? 72f : 50f;
        var rect = new Rect2(cx - w * 0.5f, y, w, h);
        DrawRect(rect, new Color(mint, 0.14f));
        DrawRect(rect, new Color(mint, 0.65f), filled: false, width: 1f);
        DrawString(font, new Vector2(rect.Position.X + 12f, y + 17f), text, fontSize: 12, modulate: new Color(mint, 0.95f));
        _lastAutopilotCancelRect = new Rect2(rect.Position.X + w - cancelW, y, cancelW, h);
        DrawLine(new Vector2(_lastAutopilotCancelRect.Position.X, y), new Vector2(_lastAutopilotCancelRect.Position.X, y + h), new Color(mint, 0.45f), 1f, true);
        DrawString(font, new Vector2(_lastAutopilotCancelRect.Position.X + 9f, y + 17f), "\u00D7", fontSize: 14, modulate: coral);
    }

    // Dark-glass pill near top-center, below the arrival banner when it is
    // active so the two never overlap. Pure _Draw, zero Control allocations.
    void DrawMilestoneToast()
    {
        if (_toastTimer <= 0f || _toastTitle.Length == 0) return;
        float elapsed = _toastDuration - _toastTimer;
        float alpha = Math.Clamp(elapsed / 0.25f, 0f, 1f); // fade-in, first 0.25s
        if (_toastTimer < 0.6f) alpha *= Math.Clamp(_toastTimer / 0.6f, 0f, 1f); // fade-out, last 0.6s
        if (alpha <= 0f) return;
        var font = ThemeDB.FallbackFont;
        float titleW = font.GetStringSize(_toastTitle, HorizontalAlignment.Left, -1, 13).X;
        float detailW = font.GetStringSize(_toastDetail, HorizontalAlignment.Left, -1, 12).X;
        float w = Math.Max(titleW, detailW) + 36f;
        float h = 40f;
        float cx = Size.X * 0.5f;
        float y = _arrivalBannerTimer > 0f ? 162f : 72f; // below arrival banner (y=115) when active
        var rect = new Rect2(cx - w * 0.5f, y, w, h);
        DrawRect(rect, new Color(0.05f, 0.07f, 0.12f, 0.82f * alpha));
        DrawRect(rect, new Color(_toastAccent, 0.45f * alpha), filled: false, width: 1f);
        DrawRect(new Rect2(rect.Position, new Vector2(4f, h)), new Color(_toastAccent, alpha));
        float textX = rect.Position.X + 14f;
        DrawString(font, new Vector2(textX, y + 16f), _toastTitle, fontSize: 13, modulate: new Color(_toastAccent, alpha));
        DrawString(font, new Vector2(textX, y + 32f), _toastDetail, fontSize: 12, modulate: new Color(pale, 0.85f * alpha));
    }

    // Inserts a space between every character ("ENTERING" -> "E N T E R I N G").
    static string SpaceLetters(string text)
    {
        var sb = new StringBuilder(text.Length * 2);
        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(text[i]);
        }
        return sb.ToString();
    }

    // Screen-space warp flash + arrival banner. No Controls are created;
    // all drawing uses cached banner strings and SpriteBank's cache.
    void DrawArrivalOverlay()
    {
        if (_warpFlashTimer > 0f)
        {
            float t = Math.Clamp(_warpFlashTimer / 0.45f, 0f, 1f);
            float intensity = t * t; // quadratic fade
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.75f, 0.97f, 1f, 0.55f * intensity));
            Vector2 centre = Size * 0.5f;
            float maxR = Math.Max(Size.X, Size.Y) * 0.75f;
            DrawCircle(centre, maxR, new Color(0.75f, 0.97f, 1f, 0.22f * intensity));
            DrawCircle(centre, maxR * 0.55f, new Color(0.85f, 0.99f, 1f, 0.30f * intensity));
            DrawCircle(centre, maxR * 0.28f, new Color(1f, 1f, 1f, 0.38f * intensity));
        }
        if (_arrivalBannerTimer <= 0f || _arrivalSystemId < 0) return;
        float elapsed = 3.0f - _arrivalBannerTimer;
        float alpha = Math.Clamp(elapsed / 0.3f, 0f, 1f); // fade-in, first 0.3s
        if (_arrivalBannerTimer < 0.7f) alpha *= Math.Clamp(_arrivalBannerTimer / 0.7f, 0f, 1f); // fade-out, last 0.7s
        if (alpha <= 0f) return;
        var font = ThemeDB.FallbackFont;
        float y = 115f;
        float halfW = Math.Min(Size.X * 0.42f, 420f);
        float cx = Size.X * 0.5f;
        Color rule = new(cyan, 0.55f * alpha);
        DrawLine(new Vector2(cx - halfW, y - 14f), new Vector2(cx + halfW, y - 14f), rule, 1f, true);
        DrawLine(new Vector2(cx - halfW, y + 30f), new Vector2(cx + halfW, y + 30f), rule, 1f, true);
        float titleW = font.GetStringSize(_arrivalTitle, HorizontalAlignment.Left, -1, 22).X;
        DrawString(font, new Vector2(cx - titleW * 0.5f, y + 8f), _arrivalTitle, fontSize: 22, modulate: new Color(0.92f, 0.99f, 1f, alpha));
        // Subtitle row: 20x20 faction emblem + sovereignty name (+ event tag).
        float subY = y + 26f;
        float subW = font.GetStringSize(_arrivalSubtitle, HorizontalAlignment.Left, -1, 12).X;
        float eventW = _arrivalEventTag.Length > 0 ? font.GetStringSize(_arrivalEventTag, HorizontalAlignment.Left, -1, 12).X + 14f : 0f;
        float rowW = ( _arrivalEmblemName != null ? 28f : 0f) + subW + eventW;
        float x = cx - rowW * 0.5f;
        if (_arrivalEmblemName != null)
        {
            var emblem = SpriteBank.Get(_arrivalEmblemName);
            if (emblem != null) DrawTextureRect(emblem, new Rect2(x, subY - 12f, 20f, 20f), tile: false);
            x += 28f;
        }
        DrawString(font, new Vector2(x, subY), _arrivalSubtitle, fontSize: 12, modulate: new Color(pale, alpha));
        x += subW;
        if (eventW > 0f)
        {
            x += 14f;
            DrawString(font, new Vector2(x, subY), _arrivalEventTag, fontSize: 12, modulate: new Color("ffd166", alpha));
        }
    }

    // Phase 19: recompute the hovered jump-route only when the target
    // or the player's current system changes. Safe to call from _Draw:
    // the guard makes repeat calls with unchanged ids a no-op.
    void RefreshHoverRouteCache(EconomyWorld econ)
    {
        var p = econ.Player;
        if (p == null || InCombat || InSystemLayer || AnyModalOpen || hoveredSystemId < 0 || hoveredSystemId >= econ.Map.Systems.Length || hoveredSystemId == p.CurrentSystemId)
        {
            if (_hoverRouteTargetId != -1 || _hoverRoutePath != null) { _hoverRouteTargetId = -1; _hoverRouteStartId = -1; _hoverRoutePath = null; }
            return;
        }
        if (_hoverRouteTargetId == hoveredSystemId && _hoverRouteStartId == p.CurrentSystemId && _hoverRoutePath != null) return;
        _hoverRouteTargetId = hoveredSystemId;
        _hoverRouteStartId = p.CurrentSystemId;
        _hoverRoutePath = Pathfinding.ShortestSafePath(econ, p.CurrentSystemId, hoveredSystemId)?.Systems;
    }

    void DrawHoverRoute(EconomyWorld econ)
    {
        if (InCombat || InSystemLayer || AnyModalOpen || hoveredSystemId < 0 || _hoverRoutePath == null || _hoverRoutePath.Length < 2) return;
        var pts = new Vector2[_hoverRoutePath.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            int id = _hoverRoutePath[i];
            if (id < 0 || id >= econ.Map.Systems.Length) return;
            pts[i] = Pos(econ.Map.Systems[id]);
        }
        var glow = new Color(0.396f, 0.878f, 0.761f, 0.30f);
        var inner = new Color(0.396f, 0.878f, 0.761f, 0.85f);
        for (int i = 0; i + 1 < pts.Length; i++) DrawLine(pts[i], pts[i + 1], glow, 5.5f, true);
        for (int i = 0; i + 1 < pts.Length; i++) DrawLine(pts[i], pts[i + 1], inner, 2.0f, true);
        for (int i = 1; i + 1 < pts.Length; i++) DrawArc(pts[i], 6f, 0, MathF.Tau, 20, inner, 1.5f, true);
    }

    void SetupGalaxyHoverCapture()
    {
        if (campaign?.World.Economy.Player == null) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        zoom = 0.88f; sysPan = Vector2.Zero; cameraLocked = true;
        inspectedSystemId = p.CurrentSystemId; focusedSystemId = p.CurrentSystemId;
        var start = econ.Map.Systems[p.CurrentSystemId];
        pan = -new Vector2((float)start.X, (float)start.Y) * ScaleFactor;
        _panGlideTarget = null;
        int target = -1;
        foreach (var sys in econ.Map.Systems)
        {
            if (sys.Id == p.CurrentSystemId) continue;
            int hops = Pathfinding.ShortestSafePath(econ, p.CurrentSystemId, sys.Id)?.Systems.Length - 1 ?? -1;
            if (hops is 2 or 3) { target = sys.Id; break; }
        }
        hoveredSystemId = target;
        RefreshHoverRouteCache(econ);
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    void DrawGalacticLayer()
    {
        var w = campaign!.World;
        var econ = w.Economy;
        var m = econ.Map;
        var p = econ.Player!;
        float minX = ActiveLeftWidth - 36f, maxX = Size.X - ActiveRightWidth + 36f, minY = -36f, maxY = Size.Y + 36f;
        bool smallMap = m.Systems.Length <= 30;

        // Precompute station hierarchy for clean visual weight & label LOD
        var stationCounts = new Dictionary<int, int>();
        var majorHubSystems = new HashSet<int>();
        var playerOwnedSystems = new HashSet<int>();
        int playerFirmId = PlayerActions.GetPlayerFirm(econ).Id;
        foreach (var st in econ.Stations)
        {
            stationCounts[st.SystemId] = stationCounts.GetValueOrDefault(st.SystemId) + 1;
            if (st.Role == "shipyard" || st.Role == "hub" || stationCounts[st.SystemId] >= 3)
                majorHubSystems.Add(st.SystemId);
            if (st.OwnerFirmId == playerFirmId)
                playerOwnedSystems.Add(st.SystemId);
        }

        // Lane traffic aggregation: count haulers whose active contract
        // route traverses each lane (either direction). Presentation only.
        var laneTraffic = new Dictionary<(int, int), int>();
        foreach (var h in econ.Haulers)
        {
            var route = h.ActiveContract?.Route;
            if (route == null || route.Length < 2) continue;
            for (int ri = 0; ri + 1 < route.Length; ri++)
            {
                var key = (Math.Min(route[ri], route[ri + 1]), Math.Max(route[ri], route[ri + 1]));
                laneTraffic[key] = laneTraffic.GetValueOrDefault(key) + 1;
            }
        }
        // Recent lane transits (last 120 ticks) for shimmering trade corridors.
        var recentTransits = new Dictionary<(int, int), int>();
        foreach (var e in econ.LaneTransitLog)
        {
            if (e.Tick <= econ.Tick - 120 || e.Tick > econ.Tick) continue;
            var key = (Math.Min(e.From, e.To), Math.Max(e.From, e.To));
            recentTransits[key] = recentTransits.GetValueOrDefault(key) + 1;
        }
        // Lanes, flow pulses & blockades (frustum-culled, hierarchical opacity)
        double galTime = Time.GetTicksMsec() / 1000.0;
        for (int li = 0; li < m.Lanes.Length; li++)
        {
            var l = m.Lanes[li];
            var pa = Pos(m.Systems[l.A]);
            var pb = Pos(m.Systems[l.B]);
            if ((pa.X < minX && pb.X < minX) || (pa.X > maxX && pb.X > maxX) ||
                (pa.Y < minY && pb.Y < minY) || (pa.Y > maxY && pb.Y > maxY)) continue;
            bool disrupted = Pathfinding.IsLaneDisrupted(econ, l.A, l.B);
            bool fromPlayer = l.A == p.CurrentSystemId || l.B == p.CurrentSystemId;
            bool fromHover = l.A == hoveredSystemId || l.B == hoveredSystemId;
            int traffic = laneTraffic.GetValueOrDefault((Math.Min(l.A, l.B), Math.Max(l.A, l.B)));
            float trafficBoost = Math.Min(1f, traffic * 0.25f); // 0..1, saturates at 4+ haulers
            Color laneCol = disrupted
                ? coral
                : fromPlayer
                    ? new Color(mint, 0.78f)
                    : fromHover
                        ? new Color(cyan, 0.55f)
                        : new Color("355a84", smallMap ? 0.55f : 0.18f + trafficBoost * 0.28f);
            float laneW = disrupted ? 2.4f : fromPlayer ? 1.8f : fromHover ? 1.4f : 0.85f + trafficBoost * 1.1f;
            DrawLine(pa, pb, laneCol, laneW, true);
            if (!disrupted && (fromPlayer || traffic > 0 || zoom >= 1.4f))
            {
                // Flow pulse scaled by real traffic: busier lanes pulse
                // faster, wider and brighter (flows-only galactic layer).
                float speed = (fromPlayer ? 0.24f : 0.11f) * (1f + trafficBoost * 0.8f);
                float tFlow = (float)((galTime * speed + li * 0.37) % 1.0);
                Vector2 fp = pa.Lerp(pb, tFlow);
                Vector2 fpTail = pa.Lerp(pb, Math.Max(0f, tFlow - 0.08f - trafficBoost * 0.04f));
                Color pulseCol = fromPlayer ? new Color(mint, 0.75f) : new Color(cyan, 0.22f + trafficBoost * 0.48f);
                DrawLine(fpTail, fp, pulseCol, (fromPlayer ? 2.2f : 1.2f) * (1f + trafficBoost * 0.6f), true);
            }
            if (disrupted)
            {
                DrawString(ThemeDB.FallbackFont, (pa + pb) * 0.5f + new Vector2(-24, -6), "BLOCKADE", fontSize: 10, modulate: coral);
                float bt = (float)((galTime * 0.35 + li * 0.29) % 1.0);
                Vector2 bp = pa.Lerp(pb, bt);
                Vector2 bpTail = pa.Lerp(pb, Math.Max(0f, bt - 0.07f));
                float pulseA = 0.55f + 0.35f * MathF.Sin((float)galTime * 5f + li);
                DrawLine(bpTail, bp, new Color(coral, pulseA * 0.7f), 2.2f, true);
                DrawCircle(bp, 3.2f, new Color(coral, pulseA));
                DrawCircle(bp, 1.6f, new Color(1f, 1f, 1f, pulseA));
            }
            else if (_showMapTrade && recentTransits.GetValueOrDefault((Math.Min(l.A, l.B), Math.Max(l.A, l.B))) > 0)
            {
                int recent = recentTransits[(Math.Min(l.A, l.B), Math.Max(l.A, l.B))];
                float load = Math.Min(1f, recent / 8f);
                float bt = (float)((galTime * (0.10f + load * 0.22f) + li * 0.41) % 1.0);
                Vector2 bp = pa.Lerp(pb, bt);
                Vector2 bpTail = pa.Lerp(pb, Math.Max(0f, bt - 0.05f - load * 0.05f));
                Color beadCol = new Color("ffd166");
                DrawLine(bpTail, bp, new Color(beadCol, 0.35f + load * 0.4f), 1.6f + load * 1.2f, true);
                DrawCircle(bp, 2.2f + load * 1.6f, new Color(beadCol, 0.55f + load * 0.4f));
                DrawCircle(bp, 1.1f, new Color(1f, 1f, 1f, 0.85f));
            }
        }

        if (_showMapTerritory)
        {
            // Territory glow: soft low-alpha radial wash behind each
            // sovereign system so faction regions read at a glance.
            foreach (var sys in m.Systems)
            {
                int fid = Simulator.GetSystemOwnerFactionId(econ, sys.Id);
                if (fid <= 0) continue;
                var sp = Pos(sys);
                if (sp.X < minX || sp.X > maxX || sp.Y < minY || sp.Y > maxY) continue;
                Color fc = FactionColor(econ, fid);
                DrawCircle(sp, 30f, new Color(fc, 0.055f));
                DrawCircle(sp, 16f, new Color(fc, 0.085f));
            }
        }

        DrawFactionRegionWatermarks(econ, minX, maxX, minY, maxY);

        if (_showMapTrade)
        {
            // Trade route flow arcs: top 3 cached opportunities only.
            if (w.Tick - _tradeArcsLastTick >= 20) RefreshTradeArcsCache(econ);
            for (int ai = 0; ai < _tradeArcsCache.Count && ai < 3; ai++)
            {
                var opp = _tradeArcsCache[ai];
                if (opp.SourceSystemId < 0 || opp.SourceSystemId >= m.Systems.Length ||
                    opp.DestSystemId < 0 || opp.DestSystemId >= m.Systems.Length ||
                    opp.SourceSystemId == opp.DestSystemId) continue;
                DrawTradeArc(Pos(m.Systems[opp.SourceSystemId]), Pos(m.Systems[opp.DestSystemId]), galTime, ai);
            }
        }

        // Stars & Zoom-Filtered Fog-of-War Intel with screen-space label de-collision
        float starR = Math.Clamp(2.2f + zoom * 1.0f, 2.0f, 4.8f);
        var placedLabelRects = new List<Rect2>(48);
        var labelFont = ThemeDB.FallbackFont;
        foreach (var s in m.Systems)
        {
            Vector2 sp = Pos(s);
            if (sp.X < minX || sp.X > maxX || sp.Y < minY || sp.Y > maxY) continue;
            bool isPlayer = s.Id == p.CurrentSystemId;
            bool isFocus = s.Id == hoveredSystemId || s.Id == inspectedSystemId;
            bool isBookmarked = p.BookmarkedSystems.Contains(s.Id);
            bool isOwned = playerOwnedSystems.Contains(s.Id);
            bool isMajorHub = majorHubSystems.Contains(s.Id);
            bool hasStation = stationCounts.ContainsKey(s.Id);
            bool isPriority = isPlayer || isFocus || isBookmarked || isOwned;
            bool isKey = isPriority || isMajorHub;

            Color sc = StarColor(s.Stars[0].Type);
            int ownerFid = Simulator.GetSystemOwnerFactionId(econ, s.Id);
            if (_showMapTerritory && ownerFid > 0 && !isKey)
                sc = sc.Lerp(FactionColor(econ, ownerFid), 0.45f);

            float r = isKey ? Math.Max(4.2f, starR * 1.25f) : hasStation ? starR : starR * 0.72f;
            // Soft multi-layer star corona glow (restrained on minor systems so hubs pop)
            if (isKey || hasStation)
                DrawCircle(sp, r * (isKey ? 2.8f : 2.1f), new Color(sc, isKey ? 0.14f : 0.06f));
            DrawCircle(sp, r * 1.6f, new Color(sc, isKey ? 0.28f : 0.13f));
            DrawCircle(sp, r, sc);
            DrawCircle(sp, r * 0.48f, new Color(1f, 1f, 1f, isKey ? 0.90f : 0.65f));

            if (isOwned)
            {
                float or = r + 5.5f;
                DrawPolyline([sp + new Vector2(0, -or), sp + new Vector2(or, 0), sp + new Vector2(0, or), sp + new Vector2(-or, 0), sp + new Vector2(0, -or)], emerald, 1.8f, true);
            }
            if (s.Id == hoveredSystemId)
                DrawArc(sp, 11f, 0, MathF.Tau, 20, pale, 1.5f, true);
            if (s.Id == inspectedSystemId && s.Id != hoveredSystemId)
                DrawArc(sp, 11f, 0, MathF.Tau, 20, cyan, 1.6f, true);
            if (p.ActiveBounty is { } bounty && s.Id == bounty.TargetSystemId)
            {
                float pulse = 0.5f + 0.5f * MathF.Sin((float)galTime * 4f);
                var bountyCol = new Color(1f, 0.65f, 0.35f);
                DrawArc(sp, r + 7f + 2f * pulse, 0, MathF.Tau, 32, new Color(bountyCol, 0.9f), 2.2f, true);
                float tagW = labelFont.GetStringSize("BOUNTY", HorizontalAlignment.Left, -1, 11).X;
                DrawString(labelFont, sp + new Vector2(-tagW * 0.5f, -r - 16f), "BOUNTY", fontSize: 11, modulate: amber);
            }
            if (isBookmarked)
            {
                var gold = new Color("ffd75e");
                float ringR = r + 5f;
                DrawArc(sp, ringR, 0, MathF.Tau, 28, gold, 1.8f, true);
                DrawString(labelFont, sp + new Vector2(ringR - 2f, -ringR + 4f), "★", fontSize: 11, modulate: gold);
            }

            // Label LOD: at wide galaxy zoom only priority systems & major hubs
            // are labeled; standard stations appear at 1.55x; frontier at 2.2x.
            bool showLabel = smallMap || isPriority || isMajorHub
                || (hasStation && zoom >= 1.55f)
                || zoom >= 2.2f;
            if (!showLabel) continue;

            string label = string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;
            int fontSize = isKey ? 11 : 10;
            Vector2 textSize = labelFont.GetStringSize(label, HorizontalAlignment.Left, -1, fontSize);
            Vector2 labelPos = sp + new Vector2(r + 5f, 4f);
            var labelRect = new Rect2(labelPos.X - 2f, labelPos.Y - fontSize, textSize.X + 4f, fontSize + 4f);

            // Prevent label collisions (priority systems always draw)
            if (!isPriority)
            {
                bool collides = false;
                for (int ri = 0; ri < placedLabelRects.Count; ri++)
                {
                    if (placedLabelRects[ri].Intersects(labelRect)) { collides = true; break; }
                }
                if (collides) continue;
            }
            placedLabelRects.Add(labelRect);

            if (isKey)
                DrawRect(labelRect, new Color(0.03f, 0.06f, 0.11f, 0.68f));
            DrawString(labelFont, labelPos, label, fontSize: fontSize, modulate: isPriority ? pale : isMajorHub ? new Color(pale, 0.9f) : dim);

            // Only show intel freshness tag on hovered/inspected or deep zoom
            bool showIntel = isFocus || zoom >= 2.2f;
            if (showIntel)
            {
                int age = CampaignEngine.IntelAge(campaign, s.Id);
                string tag = age < 0 ? "UNEXPLORED" : age == 0 ? "LIVE" : $"STALE {age}t";
                DrawString(labelFont, sp + new Vector2(r + 5f, -8f), tag, fontSize: 9, modulate: age < 0 ? dim : age == 0 ? emerald : amber);
            }
        }

        if (_showMapEvents)
        {
        // Galaxy event badges: pulsing outer ring + compact tag per active event.
        foreach (var ev in econ.ActiveGalaxyEvents)
        {
            if (ev.SystemId < 0 || ev.SystemId >= m.Systems.Length || !ev.IsActiveAt(w.Tick)) continue;
            var (badgeColor, badgeTag) = ev.Kind switch
            {
                "resource_boom" => (emerald, "BOOM"),
                "pirate_surge" => (coral, "PIRATES"),
                "trade_fair" => (new Color("ffd166"), "FAIR"),
                "industrial_strike" => (amber, "STRIKE"),
                _ => (default(Color), ""),
            };
            if (badgeTag.Length == 0) continue;
            var esp = Pos(m.Systems[ev.SystemId]);
            if (esp.X < minX || esp.X > maxX || esp.Y < minY || esp.Y > maxY) continue;
            float badgePulse = 17f + 3f * MathF.Sin((float)galTime * 4f + ev.Id);
            DrawArc(esp, badgePulse, 0, MathF.Tau, 32, badgeColor, 2f, true);
            DrawString(labelFont, esp + new Vector2(-16, -20), badgeTag, fontSize: 9, modulate: badgeColor);
        }
        }

        // Stations & pulsing shortage alerts (only draw hexes for hubs/focus or when zoomed in)
        foreach (var st in econ.Stations)
        {
            bool showHex = smallMap || zoom >= 1.35f || majorHubSystems.Contains(st.SystemId)
                || st.SystemId == p.CurrentSystemId || st.SystemId == hoveredSystemId || st.SystemId == inspectedSystemId;
            if (!showHex) continue;
            var sp = Pos(m.Systems[st.SystemId]);
            if (sp.X < minX || sp.X > maxX || sp.Y < minY || sp.Y > maxY) continue;
            bool shortage = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal))
                || st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal));
            Color col = st.Role switch { "mine" => amber, "fuel_depot" => cyan, "refinery" => violet, "factory" => new Color("f082ff"), _ => emerald };
            DrawArc(sp, 8.5f, 0, MathF.Tau, 6, new Color(col, 0.85f), 1.7f, true);
            if (shortage)
            {
                float pulse = 12f + 2.5f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f);
                DrawArc(sp, pulse, 0, MathF.Tau, 24, new Color(coral, 0.85f), 1.6f, true);
            }
        }

        if (_showMapTerritory)
        {
            // Faction sovereignty rings: drawn on major hubs, focus, or zoomed in
            // so wide zoom stays clean and readable.
            foreach (var sys in m.Systems)
            {
                int fid = Simulator.GetSystemOwnerFactionId(econ, sys.Id);
                if (fid <= 0) continue;
                if (!smallMap && zoom < 1.35f && !majorHubSystems.Contains(sys.Id) && sys.Id != hoveredSystemId && sys.Id != inspectedSystemId)
                    continue;
                var sp = Pos(sys);
                if (sp.X < minX || sp.X > maxX || sp.Y < minY || sp.Y > maxY) continue;
                DrawArc(sp, 12.5f, 0, MathF.Tau, 28, new Color(FactionColor(econ, fid), 0.55f), 1.4f, true);
            }
        }

        if (_showMapPatrols)
        {
        // Patrol markers: diamond chevrons interpolated along the
        // current -> target lane by LegProgress.
        foreach (var patrol in econ.Patrols)
        {
            if (patrol.CurrentSystemId < 0 || patrol.CurrentSystemId >= m.Systems.Length) continue;
            Vector2 pp2 = Pos(m.Systems[patrol.CurrentSystemId]);
            if (patrol.TargetSystemId >= 0 && patrol.TargetSystemId < m.Systems.Length && patrol.TargetSystemId != patrol.CurrentSystemId)
                pp2 = pp2.Lerp(Pos(m.Systems[patrol.TargetSystemId]), (float)Math.Clamp(patrol.LegProgress, 0.0, 1.0));
            if (pp2.X < minX || pp2.X > maxX || pp2.Y < minY || pp2.Y > maxY) continue;
            Color pc = patrol.FactionId > 0 ? FactionColor(econ, patrol.FactionId) : mint;
            DrawColoredPolygon([pp2 + new Vector2(0, -6), pp2 + new Vector2(5, 0), pp2 + new Vector2(0, 6), pp2 + new Vector2(-5, 0)], new Color(pc, 0.9f));
            DrawPolyline([pp2 + new Vector2(0, -6), pp2 + new Vector2(5, 0), pp2 + new Vector2(0, 6), pp2 + new Vector2(-5, 0), pp2 + new Vector2(0, -6)], pale, 1f, true);
        }
        }

        // Flows only: no individual ships are ever drawn at galactic
        // zoom (SYSTEM-SCALE-SCOPE.md) — haulers/fleets exist only in
        // the system layer. Lane lines above are the strategic view.

        // Player beacon
        var pp = Pos(m.Systems[p.CurrentSystemId]);
        float pPulse = 15f + 3f * MathF.Sin((float)Time.GetTicksMsec() * 0.006f);
        DrawArc(pp, pPulse, 0, MathF.Tau, 32, mint, 2.4f, true);
        DrawString(ThemeDB.FallbackFont, pp + new Vector2(-18, -18), "YOU", fontSize: 11, modulate: mint);

        // HudOverlay owns the top telemetry bar in Obs/Voyage/Campaign;
        // only Lab (HudOverlay hidden) draws this legacy header.
        if (_labMode && !TitleVisible)
            DrawHudPill(new(ActiveLeftWidth + 14, 12),
                $"{CurrentLayerName}  /  {m.Systems.Length} SYSTEMS ({m.Settings.Shape.ToUpperInvariant()})  /  YEAR {w.CurrentYear}  /  ZOOM {zoom:F2}×",
                mint, UiTheme.BorderSubtle, 11);
        DrawStatusTicker();

        RefreshHoverRouteCache(econ);
        DrawHoverRoute(econ);
        DrawFactionTerritoryLegend(econ);
        DrawSystemTooltip(econ, w);
    }

    // Visual Slice 38: subtle faction region watermarks at each faction's
    // controlled-system centroid. Pure _Draw, zero Control allocations.
    // Drawn after the territory glow and before the stars so stars and
    // lanes stay on top; emblem sits above the letter-spaced label.
    void DrawFactionRegionWatermarks(EconomyWorld econ, float minX, float maxX, float minY, float maxY)
    {
        if (econ == null || !_showMapTerritory || econ.Factions.Count == 0 || InSystemLayer || InCombat || _labMode) return;
        var font = ThemeDB.FallbackFont;
        foreach (var f in econ.Factions)
        {
            double sumX = 0.0, sumY = 0.0;
            int count = 0;
            foreach (var sys in econ.Map.Systems)
            {
                if (Simulator.GetSystemOwnerFactionId(econ, sys.Id) != f.Id) continue;
                sumX += sys.X;
                sumY += sys.Y;
                count++;
            }
            if (count < 2) continue;
            var centroid = Pos(sumX / count, sumY / count);
            if (centroid.X < minX || centroid.X > maxX || centroid.Y < minY || centroid.Y > maxY) continue;
            string? emblemName = SpriteBank.FactionEmblemName(f.Id);
            if (emblemName != null && SpriteBank.Get(emblemName) is Texture2D emblem)
                DrawTextureRect(emblem, new Rect2(centroid + new Vector2(-20f, -50f), new Vector2(40f, 40f)), tile: false, modulate: new Color(1f, 1f, 1f, 0.10f));
            string spaced = SpaceLetters(f.Name.ToUpperInvariant());
            float textW = font.GetStringSize(spaced, HorizontalAlignment.Left, -1, 18).X;
            DrawString(font, new Vector2(centroid.X - textW * 0.5f, centroid.Y + 18f), spaced, fontSize: 18, modulate: new Color(FactionColor(econ, f.Id), 0.20f));
        }
    }

    // Visual Slice 34: bottom-left faction territory legend. Pure _Draw,
    // zero Control allocations. Anchored 12px above the bottom edge at
    // x=16; the comms feed starts at LeftWidth+12, so the card (capped
    // at 236px wide) never overlaps it.
    void DrawFactionTerritoryLegend(EconomyWorld econ)
    {
        bool anyModalOpen = NewUniverseOpen || intelMenu?.Visible == true || fleetMenu?.Visible == true || dockMenu?.Visible == true || titleScreen?.Visible == true || skirmishMenu?.Visible == true;
        if (econ == null || !_showMapTerritory || econ.Factions.Count == 0 || anyModalOpen || InSystemLayer || InCombat || _labMode) return;
        var font = ThemeDB.FallbackFont;
        const float pad = 10f, rowH = 20f, headerH = 20f;
        var counts = new Dictionary<int, int>();
        foreach (var sys in econ.Map.Systems)
        {
            int fid = Simulator.GetSystemOwnerFactionId(econ, sys.Id);
            if (fid > 0) counts[fid] = counts.GetValueOrDefault(fid) + 1;
        }
        float cardW = 180f;
        foreach (var f in econ.Factions)
        {
            float nameW = font.GetStringSize(f.Name, HorizontalAlignment.Left, -1, 11).X;
            float countW = font.GetStringSize($"{counts.GetValueOrDefault(f.Id)} sys", HorizontalAlignment.Left, -1, 11).X;
            cardW = Math.Max(cardW, pad * 2f + 20f + nameW + 8f + countW);
        }
        cardW = Math.Min(cardW, 236f);
        float cardH = pad * 2f + headerH + 4f + econ.Factions.Count * rowH;
        var origin = new Vector2(ActiveLeftWidth + 14f, Math.Max(12f, Size.Y - cardH - 86f));
        var rect = new Rect2(origin, new Vector2(cardW, cardH));
        DrawRect(rect, new Color(0.039f, 0.067f, 0.122f, 0.88f));
        DrawRect(rect, UiTheme.BorderSubtle, filled: false, width: 1f);
        DrawString(font, origin + new Vector2(pad, pad + 13f), "FACTIONS", fontSize: 11, modulate: dim);
        float y = origin.Y + pad + headerH + 4f;
        DrawLine(new Vector2(origin.X + pad, y - 3f), new Vector2(origin.X + cardW - pad, y - 3f), new Color(UiTheme.BorderSubtle, 0.6f), 1f, true);
        foreach (var f in econ.Factions)
        {
            Color accent = FactionColor(econ, f.Id);
            string? emblemName = SpriteBank.FactionEmblemName(f.Id);
            if (emblemName != null && SpriteBank.Get(emblemName) is Texture2D emblem)
                DrawTextureRect(emblem, new Rect2(origin.X + pad, y + 2f, 16f, 16f), tile: false);
            else
                DrawCircle(new Vector2(origin.X + pad + 8f, y + 10f), 4f, accent);
            DrawString(font, new Vector2(origin.X + pad + 20f, y + 13f), f.Name, fontSize: 11, modulate: accent);
            string countText = $"{counts.GetValueOrDefault(f.Id)} sys";
            float countW = font.GetStringSize(countText, HorizontalAlignment.Left, -1, 11).X;
            DrawString(font, new Vector2(origin.X + cardW - pad - countW, y + 13f), countText, fontSize: 11, modulate: pale);
            y += rowH;
        }
    }

    void DrawSystemTooltip(EconomyWorld econ, AutonomyWorld w)
    {
        if (InCombat || InSystemLayer || AnyModalOpen || hoveredSystemId < 0 || hoveredSystemId >= econ.Map.Systems.Length) return;
        var p = econ.Player;
        if (p == null) return;
        var sys = econ.Map.Systems[hoveredSystemId];
        var font = ThemeDB.FallbackFont;
        string displayName = string.IsNullOrEmpty(sys.Name) ? "VW-" + sys.Id.ToString("D5") : sys.Name;
        int ownerId = Simulator.GetSystemOwnerFactionId(econ, sys.Id);
        var faction = ownerId > 0 ? econ.Factions.FirstOrDefault(f => f.Id == ownerId) : null;
        string badge = "[" + (faction != null ? faction.Code : "UNCLAIMED") + "]";
        string line2 = faction != null ? faction.Name : "Unclaimed Frontier";
        Color line2Color = faction != null ? FactionColor(econ, ownerId) : UiTheme.TextMuted;
        var stations = econ.Stations.Where(st => st.SystemId == sys.Id).OrderBy(st => st.Id).ToList();
        string line3 = stations.Count == 0 ? "Uninhabited system"
            : $"{stations.Count} station(s): {string.Join(", ", stations.Select(st => st.Role).Distinct())}";
        string line4; Color line4Color;
        if (hoveredSystemId == p.CurrentSystemId) { line4 = "CURRENT SYSTEM"; line4Color = emerald; }
        else if (_hoverRoutePath != null && _hoverRoutePath.Length >= 2)
        {
            int hops = _hoverRoutePath.Length - 1;
            int fuelNeeded = 0;
            for (int i = 0; i + 1 < _hoverRoutePath.Length; i++) fuelNeeded += PlayerActions.JumpFuelCost(econ, _hoverRoutePath[i], _hoverRoutePath[i + 1]);
            line4 = $"Route: {hops} jump(s) \u00B7 Fuel est: {hops}";
            line4Color = p.Fuel >= fuelNeeded ? cyan : coral;
        }
        else { line4 = "Route: no safe route"; line4Color = coral; }
        const float cardW = 220f, cardH = 84f, pad = 10f;
        Vector2 origin = Pos(sys) + new Vector2(18f, -16f);
        origin.X = Math.Clamp(origin.X, ActiveLeftWidth + 12f, Math.Max(ActiveLeftWidth + 12f, Size.X - ActiveRightWidth - 12f - cardW));
        origin.Y = Math.Clamp(origin.Y, 56f, Math.Max(56f, Size.Y - 96f - cardH));
        var rect = new Rect2(origin, new Vector2(cardW, cardH));
        DrawRect(rect, UiTheme.PanelBg);
        DrawRect(rect, UiTheme.BorderAccent, filled: false, width: 1f);
        float nameW = font.GetStringSize(displayName, HorizontalAlignment.Left, -1, 13).X;
        DrawString(font, new Vector2(origin.X + pad, origin.Y + 23f), displayName, fontSize: 13, modulate: Colors.White);
        DrawString(font, new Vector2(origin.X + pad + nameW + 8f, origin.Y + 23f), badge, fontSize: 13, modulate: faction != null ? FactionColor(econ, ownerId) : UiTheme.TextMuted);
        DrawString(font, new Vector2(origin.X + pad, origin.Y + 39f), line2, fontSize: 11, modulate: line2Color);
        DrawString(font, new Vector2(origin.X + pad, origin.Y + 55f), line3, fontSize: 11, modulate: UiTheme.TextMuted);
        DrawString(font, new Vector2(origin.X + pad, origin.Y + 71f), line4, fontSize: 11, modulate: line4Color);
    }

    void RefreshTradeArcsCache(EconomyWorld econ)
    {
        _tradeArcsCache = EconomyReporting.ComputeTopTradeOpportunities(econ, 3);
        _tradeArcsLastTick = econ.Tick;
    }

    void DrawTradeArc(Vector2 a, Vector2 b, double galTime, int index)
    {
        Vector2 mid = (a + b) * 0.5f;
        Vector2 perp = new Vector2(-(b.Y - a.Y), b.X - a.X).Normalized();
        float bend = Math.Min(36f, a.DistanceTo(b) * 0.18f);
        Vector2 ctrl = mid + perp * bend * (index % 2 == 0 ? 1f : -1f);
        var pts = new Vector2[17];
        for (int i = 0; i < pts.Length; i++)
        {
            float t = i / (float)(pts.Length - 1);
            pts[i] = a.Lerp(ctrl, t).Lerp(ctrl.Lerp(b, t), t);
        }
        DrawPolyline(pts, new Color("ffd166", 0.30f), 1.2f, true);
        // Animated flow dots travelling along the arc.
        for (int d = 0; d < 2; d++)
        {
            float t = (float)((galTime * 0.22 + d * 0.5 + index * 0.17) % 1.0);
            Vector2 dot = a.Lerp(ctrl, t).Lerp(ctrl.Lerp(b, t), t);
            DrawCircle(dot, 2.2f, new Color(cyan, 0.85f));
            DrawCircle(dot, 1.1f, new Color("ffd166", 0.9f));
        }
    }

    static Color FactionColor(EconomyWorld econ, int factionId)
    {
        var f = econ.Factions.FirstOrDefault(x => x.Id == factionId);
        return f?.Code switch
        {
            "CORE" => new("6fa8dc"),   // Core Hegemony: steel-blue
            "RIM" => new("ff8a5c"),    // Rim Syndicate: amber-red
            "GUILD" => new("5de397"),  // Free Guilds: emerald
            _ => factionId switch { 1 => new("6fa8dc"), 2 => new("ff8a5c"), 3 => new("5de397"), _ => new("c9a8ff") }
        };
    }

    static string BuildObsTelemetry(EconomyWorld econ)
    {
        int bankrupt = econ.Firms.Count(f => f.Bankrupt);
        int activeOrders = econ.ProcurementOrders.Count(o => o.IsActive(econ.Tick));
        var tariffPairs = econ.FactionRelations.Where(r => r.TariffBps > 0 || r.Embargo).ToList();
        string pairSummary = tariffPairs.Count == 0 ? "none"
            : string.Join(", ", tariffPairs.Take(4).Select(r =>
                $"{econ.Factions.FirstOrDefault(f => f.Id == r.FactionAId)?.Code ?? r.FactionAId.ToString()}-{econ.Factions.FirstOrDefault(f => f.Id == r.FactionBId)?.Code ?? r.FactionBId.ToString()} {(r.Embargo ? "embargo" : $"tariff {r.TariffBps}bps")}"));
        string text = $"OBSERVATORY TELEMETRY\n" +
            $"FIRMS  Expansions {econ.Expansions} · Auctions {econ.Auctions} · Bailouts {econ.Bailouts} · Bankrupt {bankrupt}\n" +
            $"PROCUREMENT  Active {activeOrders} · Deliveries {econ.ProcurementDeliveries} · Spent {econ.ProcurementCreditsSpent:N0} cr\n" +
            $"DIPLOMACY  Tariff/Embargo pairs {tariffPairs.Count} ({pairSummary}) · Events {econ.DiplomaticEventsCount}\n" +
            $"SECURITY  Patrols {econ.Patrols.Count} · RaidsPrevented {econ.RaidsPrevented} · BlockadesCleared {econ.BlockadesCleared} · PatrolsLost {econ.PatrolsLost}";
        if (econ.ActiveGalaxyEvents.Count > 0 || econ.GalaxyEventsTriggered > 0)
            text += $"\nEVENTS: {econ.ActiveGalaxyEvents.Count} active";
        if (econ.Factions.Count > 0)
        {
            var counts = Simulator.ComputeFactionTerritoryCounts(econ);
            string terr = counts.Count == 0 ? "none" : string.Join(" · ", counts.OrderBy(kv => kv.Key).Select(kv =>
                $"{(econ.Factions.FirstOrDefault(f => f.Id == kv.Key)?.Code ?? econ.Factions.FirstOrDefault(f => f.Id == kv.Key)?.Name ?? kv.Key.ToString())} {kv.Value}"));
            text += $"\nTERRITORY: {terr} · Claimed {econ.SystemsClaimed}";
        }
        var top = EconomyReporting.ComputeTopTradeOpportunities(econ, 3);
        if (top.Count > 0)
            text += "\nTOP TRADES  " + string.Join(" · ", top.Select(o => $"{o.Commodity}: S{o.SourceStationId}→S{o.DestStationId} (+{o.UnitMargin}cr, {o.JumpDistance}j)"));
        return text;
    }

    // Amber status ticker: above the Command Bar (y = Size.Y - 72),
    // clipped to the playable canvas width so it never collides with
    // the Command Bar or the side panels.
    void DrawStatusTicker()
    {
        if (TitleVisible || campaign == null || string.IsNullOrWhiteSpace(campaign.LastStatus)) return;
        float left = ActiveLeftWidth + 14f;
        float maxW = Math.Max(0f, Size.X - ActiveRightWidth - left - 14f);
        if (maxW <= 0f) return;
        string text = campaign.LastStatus;
        var font = ThemeDB.FallbackFont;
        while (text.Length > 1 && font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X + 20f > maxW)
            text = text[..^1];
        if (text.Length < campaign.LastStatus.Length) text = text.TrimEnd() + "…";
        DrawHudPill(new(left, Size.Y - 72f), text, amber, new Color(amber, 0.35f), 11);
    }

    void DrawHudPill(Vector2 pos, string text, Color textColor, Color borderColor, int fontSize = 11)
    {
        var font = ThemeDB.FallbackFont;
        Vector2 sz = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var rect = new Rect2(pos, new Vector2(sz.X + 20f, sz.Y + 10f));
        DrawRect(rect, new Color(0.039f, 0.067f, 0.122f, 0.84f));
        DrawRect(rect, borderColor, filled: false, width: 1f);
        DrawString(font, pos + new Vector2(10f, sz.Y + 3f), text, fontSize: fontSize, modulate: textColor);
    }

    // Rotating segmented docking ring; bright emerald-cyan when in range.
    void DrawDockingRing(Vector2 sp, Color factionColor, bool inRange, double elapsed, int stationId)
    {
        Color col = inRange ? new Color("5de8d8") : new Color(factionColor, 0.55f);
        float rot = (float)elapsed * 0.15f + stationId * 0.7f;
        DrawArc(sp, 54f, 0, MathF.Tau, 48, new Color(col, inRange ? 0.25f : 0.12f), 1f, true);
        for (int seg = 0; seg < 3; seg++)
        {
            float start = rot + seg * (MathF.Tau / 3f);
            DrawArc(sp, 54f, start, start + MathF.Tau / 6f, 16, col, inRange ? 2.6f : 1.6f, true);
        }
    }

    // Small orbital pips for installed station modules, on the ring perimeter.
    void DrawModulePips(Vector2 sp, Station st, double elapsed)
    {
        var modules = st.InstalledModules.Distinct().ToList();
        if (modules.Count == 0) return;
        for (int i = 0; i < modules.Count; i++)
        {
            Color pipColor = modules[i] switch
            {
                "defense_turret" => new Color("ff8a5c"), // coral-amber
                "solar_array" => cyan,
                "storage_bay" => new Color("ffd166"), // gold
                "production_wing" => emerald,
                _ => dim,
            };
            float ang = (float)elapsed * 0.05f + i * (MathF.Tau / modules.Count) + st.Id * 0.3f;
            Vector2 pip = sp + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 66f;
            DrawCircle(pip, 5f, new Color(pipColor, 0.25f));
            DrawCircle(pip, 3f, pipColor);
        }
    }

    // Clamp an off-screen target to the viewport edge and draw a chevron + label.
    void DrawEdgeWaypoint(Vector2 targetScreen, Color col, string label)
    {
        Vector2 rectMin = new(ActiveLeftWidth, 0f);
        Vector2 rectMax = new(Size.X - ActiveRightWidth, Size.Y);
        const float margin = 36f;
        if (targetScreen.X > rectMin.X + margin && targetScreen.X < rectMax.X - margin
            && targetScreen.Y > margin && targetScreen.Y < rectMax.Y - margin) return;
        Vector2 centre = Center;
        Vector2 dir = targetScreen - centre;
        if (dir.LengthSquared() < 1f) return;
        dir = dir.Normalized();
        float t = float.PositiveInfinity;
        if (dir.X > 0.0001f) t = MathF.Min(t, (rectMax.X - margin - centre.X) / dir.X);
        else if (dir.X < -0.0001f) t = MathF.Min(t, (rectMin.X + margin - centre.X) / dir.X);
        if (dir.Y > 0.0001f) t = MathF.Min(t, (rectMax.Y - margin - centre.Y) / dir.Y);
        else if (dir.Y < -0.0001f) t = MathF.Min(t, (margin - centre.Y) / dir.Y);
        if (!float.IsFinite(t) || t <= 0f) return;
        Vector2 edge = centre + dir * t - dir * 14f; // inset so chevron+label stay visible
        Vector2 perp = new(-dir.Y, dir.X);
        DrawPolygon([edge + dir * 9f, edge - dir * 5f + perp * 6f, edge - dir * 5f - perp * 6f], [new Color(col, 0.9f)]);
        DrawString(ThemeDB.FallbackFont, edge + perp * 10f + new Vector2(-34f, 4f), label, fontSize: 10, modulate: col);
    }

    void DrawEdgeWaypoints(EconomyWorld econ, int viewSysId, Vector2 origin)
    {
        foreach (var st in econ.Stations.Where(x => x.SystemId == viewSysId))
        {
            Vector2 local = LocalStationPos(econ, st);
            DrawEdgeWaypoint(origin + local * SysScale, cyan, $"{st.Name} · {local.DistanceTo(shipPos):F0}");
        }
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId)
            .Select(l => l.A == viewSysId ? l.B : l.A))
        {
            Vector2 local = LocalBeaconPos(econ, viewSysId, nb);
            string nbName = string.IsNullOrEmpty(econ.Map.Systems[nb].Name) ? $"VW-{nb:D5}" : econ.Map.Systems[nb].Name;
            DrawEdgeWaypoint(origin + local * SysScale, new Color("b8a8ff"), $"Gate → {nbName} · {local.DistanceTo(shipPos):F0}");
        }
    }

    void DrawSystemPilotLayer()
    {
        _systemStationDockRects.Clear();
        var w = campaign!.World;
        var econ = w.Economy;
        var p = econ.Player!;
        int viewSysId = (focusedSystemId >= 0 && focusedSystemId < econ.Map.Systems.Length) ? focusedSystemId : p.CurrentSystemId;
        bool playerIsHere = viewSysId == p.CurrentSystemId;
        var sys = econ.Map.Systems[viewSysId];
        Vector2 origin = SystemOrigin(playerIsHere);

        // Visual Slice 15: parallax starfield / nebula / dust backdrop.
        Vector2 camWorld = (cameraLocked && playerIsHere) ? shipPos : -sysPan;
        SpaceBackdrop.Draw(this, Size, camWorld, shipVel, viewSysId);

        // Locked-camera warp-lane transit: warp_lane.gdshader renders the tunnel behind us;
        // draw only the centred ship hull, warp engine glow, and transit HUD on top.
        if (playerIsHere && jumpTransiting && cameraLocked)
        {
            Vector2 centre = Center;
            double tNow = Time.GetTicksMsec() / 1000.0;
            float transitProgress = 1f - Math.Clamp(jumpTransitRemaining / JumpTransitSeconds, 0f, 1f);
            float flicker = 0.85f + 0.15f * MathF.Sin((float)tNow * 38f);
            Vector2 fwd = new(1f, 0f);
            Vector2 right = new(0f, 1f);

            // Radiant warp engine glow + twin thruster plume
            DrawCircle(centre - fwd * 22f, 26f * flicker, new Color(cyan, 0.22f));
            DrawCircle(centre - fwd * 20f, 13f * flicker, new Color(mint, 0.45f));
            DrawPolygon([centre - fwd * 18f + right * 8f, centre - fwd * 18f - right * 8f, centre - fwd * (56f + 16f * flicker)], [new Color(cyan, 0.72f)]);
            DrawPolygon([centre - fwd * 18f + right * 4f, centre - fwd * 18f - right * 4f, centre - fwd * (38f + 10f * flicker)], [new Color(1f, 1f, 1f, 0.88f)]);

            // Recognisable player hull (~2x scale)
            Vector2[] hull = [centre + fwd * 30f, centre + fwd * 4f + right * 19f, centre - fwd * 21f + right * 23f, centre - fwd * 17f, centre - fwd * 21f - right * 23f, centre + fwd * 4f - right * 19f];
            DrawColoredPolygon(hull, new Color("355070"));
            DrawPolyline([.. hull, hull[0]], mint, 2.2f, true);
            DrawCircle(centre + fwd * 8f, 5f, cyan);

            // Transit progress bar + destination label
            string destName = (jumpTargetSys >= 0 && jumpTargetSys < econ.Map.Systems.Length && !string.IsNullOrEmpty(econ.Map.Systems[jumpTargetSys].Name))
                ? econ.Map.Systems[jumpTargetSys].Name
                : $"VW-{jumpTargetSys:D5}";
            DrawRect(new Rect2(centre + new Vector2(-120f, 56f), new Vector2(240f, 8f)), new Color(0.05f, 0.10f, 0.18f, 0.88f));
            DrawRect(new Rect2(centre + new Vector2(-120f, 56f), new Vector2(240f * transitProgress, 8f)), mint);
            DrawRect(new Rect2(centre + new Vector2(-120f, 56f), new Vector2(240f, 8f)), UiTheme.BorderAccent, filled: false, width: 1f);
            DrawHudPill(centre + new Vector2(-120f, 70f), $"WARP TRANSIT -> {destName.ToUpperInvariant()}  ({Math.Max(0f, jumpTransitRemaining):F1}s)", mint, UiTheme.BorderSubtle, 11);
            DrawSystemRadar(econ, viewSysId, playerIsHere, sys);
            return;
        }

        // Real Orbital Planets, Belts & Moons!
        // (Deep-space parallax backdrop, central stars, and lit planets are rendered by CelestialRenderer shaders.)
        double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
        double hzOut = 1.45 * Math.Sqrt(totalLum);
        var bodies = sys.Bodies ?? [];
        double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOut * 1.2) : Math.Max(2.0, hzOut * 1.4);
        // AU -> world units: inner planets 500-1800, belt 2000-3500.
        float MapAu(double au) => 500f + 3100f * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));
        double elapsed = Time.GetTicksMsec() / 1000.0;

        // Visual Slice 24: subtle steel-blue orbital chart guides for every
        // body (planets and belts alike), with faint labels when zoomed out.
        foreach (var b in bodies)
        {
            float r = MapAu(b.OrbitAu);
            float orbitPx = r * SysScale;
            if (orbitPx > 4f)
                DrawArc(origin, orbitPx, 0, MathF.Tau, 64, new Color(0.55f, 0.68f, 0.82f, 0.085f), 1f, true);
            if (zoom < 10f && orbitPx > 24f)
            {
                string label = b.Kind == "belt" ? $"BELT {b.Index + 1}" : $"{b.Kind.ToUpperInvariant()} {b.Index + 1}";
                DrawString(ThemeDB.FallbackFont, origin + new Vector2(-24f, -orbitPx - 4f), label, fontSize: 10, modulate: new Color(0.55f, 0.68f, 0.82f, 0.45f));
            }
            if (b.Kind == "belt") continue; // Rendered as instanced 3D-lit asteroids by CelestialRenderer
            // Slow majestic Keplerian orbit (matches CelestialRenderer)
            float ang = (float)(sys.Id * 1.7 + b.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, b.OrbitAu), 1.5));
            Vector2 bp = origin + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r * SysScale;
            float br = b.Kind == "gas" ? 95f : b.Kind == "temperate" ? 64f : 48f;

            // Cosmetic rocky moons: fade in as you zoom closer, actually orbiting their parent planet
            float moonAlpha = Math.Clamp((zoom - 9.0f) / 4.0f, 0f, 1f);
            if (moonAlpha > 0.01f && b.Moons > 0)
            {
                // Lit crescent faces the dominant star by Luminosity/d^2 from
                // the moon's actual position, not always the primary.
                Vector2 toStar = (origin - bp).Normalized();
                float bestW = -1f;
                for (int li = 0; li < sys.Stars.Length; li++)
                {
                    Vector2 sc = CelestialRenderer.StarCenter(sys, li, origin, SysScale, elapsed);
                    float dist = MathF.Max(1f, (sc - bp).Length());
                    float mw = (float)(CelestialRenderer.EffectiveLuminosity(sys.Stars[li]) / (dist * dist));
                    if (mw > bestW) { bestW = mw; toStar = (sc - bp) / dist; }
                }
                for (int mi = 0; mi < Math.Min(b.Moons, 4); mi++)
                {
                    float moonOrbitR = (br + 34f + mi * 22f) * SysScale;
                    float ma = (float)(sys.Id * 0.9 + b.Index * 1.3 + mi * 2.1 + elapsed * (0.14 / (1.0 + mi * 0.65)));
                    Vector2 mp = bp + new Vector2(MathF.Cos(ma), MathF.Sin(ma)) * moonOrbitR;
                    float mr = Math.Clamp((8.5f + (mi % 2) * 3.5f) * SysScale, 1.3f, 5.0f);

                    // Muted rocky shadow + sunward lit crescent
                    DrawCircle(mp, mr, new Color(0.20f, 0.21f, 0.24f, 0.92f * moonAlpha));
                    DrawCircle(mp + toStar * (mr * 0.24f), mr * 0.72f, new Color(0.56f, 0.55f, 0.52f, 0.92f * moonAlpha));
                }
            }
        }

        // Stations & Docking Rings
        foreach (var st in econ.Stations.Where(x => x.SystemId == viewSysId))
        {
            Vector2 sp = origin + LocalStationPos(econ, st) * SysScale;
            bool inRange = playerIsHere && !p.DockedStationId.HasValue && LocalStationPos(econ, st).DistanceTo(shipPos) <= DockRadius;
            int ownerFactionId = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].FactionId : 0;
            Color ringColor = ownerFactionId > 0 ? FactionColor(econ, ownerFactionId) : new Color("8a9bb0"); // steel-slate if neutral
            DrawDockingRing(sp, ringColor, inRange, elapsed, st.Id);
            string roleLower = (st.Role ?? string.Empty).ToLowerInvariant();
            string stationSprite = roleLower.Contains("mine") || roleLower.Contains("extract") ? "station_mine"
                : roleLower.Contains("fuel") ? "station_fuel_depot"
                : roleLower.Contains("shipyard") || roleLower.Contains("refin") ? "station_shipyard"
                : "station_hub";
            Texture2D? stationTex = SpriteBank.Get(stationSprite);
            if (stationTex != null)
                SpriteBank.DrawCentered(this, stationTex, sp, (float)elapsed * 0.04f, 64f);
            else
            {
                DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), new Color("1b2f4d"));
                DrawRect(new Rect2(sp - new Vector2(11, 11), new Vector2(22, 22)), mint, filled: false, width: 2f);
            }
            DrawModulePips(sp, st, elapsed);
            DrawString(ThemeDB.FallbackFont, sp + new Vector2(-40, -18), st.Name, fontSize: 11, modulate: pale);
            if (inRange) DrawHudPill(sp + new Vector2(-36f, 22f), "[E] DOCK", new Color("5de8d8"), new Color("5de8d8", 0.6f), 11);
        }

        // Jump Beacons
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId)
            .Select(l => l.A == viewSysId ? l.B : l.A))
        {
            var bLocal = LocalBeaconPos(econ, viewSysId, nb);
            var bp = origin + bLocal * SysScale;
            bool blocked = Pathfinding.IsLaneDisrupted(econ, viewSysId, nb);
            bool near = playerIsHere && !p.DockedStationId.HasValue && bLocal.DistanceTo(shipPos) <= JumpRadius;
            Color bc = blocked ? coral : near ? mint : cyan;
            Texture2D? gateTex = SpriteBank.Get("jump_gate");
            if (gateTex != null)
            {
                SpriteBank.DrawCentered(this, gateTex, bp, (float)elapsed * 0.15f, 44f);
                // Geometric aperture accent (not a literal gate): dark
                // aperture ring + segmented outer navigation arc + pips.
                DrawArc(bp, 26f, 0, MathF.Tau, 32, new Color(0.02f, 0.05f, 0.09f, 0.85f), 3.5f, true);
                float arcStart = (float)elapsed * 0.6f;
                for (int seg = 0; seg < 3; seg++)
                {
                    float a0 = arcStart + seg * (MathF.Tau / 3f);
                    DrawArc(bp, 30f, a0, a0 + 0.55f, 8, new Color(bc, 0.75f), 1.6f, true);
                }
                for (int pip = 0; pip < 4; pip++)
                {
                    float pa = pip * (MathF.Tau / 4f) + MathF.PI / 4f;
                    DrawCircle(bp + new Vector2(MathF.Cos(pa), MathF.Sin(pa)) * 30f, 1.6f, new Color(bc, 0.9f));
                }
                if (blocked) DrawArc(bp, 22f, 0, MathF.Tau, 24, coral, 2.2f, true);
            }
            else
            {
                DrawArc(bp, 22f, 0, MathF.Tau, 24, bc, near ? 2.2f : 1.3f, true);
            }
            string nbName = string.IsNullOrEmpty(econ.Map.Systems[nb].Name) ? $"VW-{nb:D5}" : econ.Map.Systems[nb].Name;
            DrawString(ThemeDB.FallbackFont, bp + new Vector2(-34, -26), $"{nbName} (Gate) · {PlayerActions.JumpFuelCost(econ, viewSysId, nb)}F", fontSize: 10, modulate: bc);
            if (near && !blocked) DrawString(ThemeDB.FallbackFont, bp + new Vector2(-26, 34), "[J] JUMP", fontSize: 10, modulate: mint);
        }

        // Auto Pilot destination marker + route line.
        if (autoDest != null && playerIsHere)
        {
            double elapsedNow = Time.GetTicksMsec() / 1000.0;
            var destWorld = AutoDestWorldPos(econ, autoDest, elapsedNow);
            var dp = origin + destWorld * SysScale;
            var spDraw = origin + shipPos * SysScale;
            // Visual Slice 29: active Auto-Pilot vector to a station/gate
            // in the current system (or the next gate on a multi-hop route).
            bool autoVector = autoPilot && (autoDest.Kind == "Station" || autoDest.Kind == "Gate")
                && (autoDest.DestSystemId == p.CurrentSystemId || AutoNextHop(econ, autoDest) >= 0);
            if (autoVector)
            {
                float dist = destWorld.DistanceTo(shipPos);
                DrawLine(spDraw, dp, new Color(cyan, 0.35f), 1.5f, true);
                // Animated chevron/dot beads flowing toward the destination.
                Vector2 dir = dp - spDraw;
                float len = dir.Length();
                if (len > 1f)
                {
                    dir /= len;
                    Vector2 perp = new(-dir.Y, dir.X);
                    float spacing = 28f;
                    float offset = (float)(elapsedNow * 60.0) % spacing;
                    for (float d = offset; d < len; d += spacing)
                    {
                        var bead = spDraw + dir * d;
                        DrawCircle(bead, 2f, new Color(cyan, 0.8f));
                        DrawLine(bead - dir * 5f + perp * 4f, bead, new Color(cyan, 0.7f), 1.4f, true);
                        DrawLine(bead - dir * 5f - perp * 4f, bead, new Color(cyan, 0.7f), 1.4f, true);
                    }
                }
                var font = ThemeDB.FallbackFont;
                string autoLabel = $"AUTO \u00B7 {dist:0}u";
                float lw = font.GetStringSize(autoLabel, HorizontalAlignment.Left, -1, 11).X;
                DrawString(font, (spDraw + dp) * 0.5f + new Vector2(-lw / 2f, -8f), autoLabel, fontSize: 11, modulate: cyan);
            }
            else
            {
                DrawLine(spDraw, dp, new Color(mint, 0.35f), 1.5f, true);
            }
            DrawArc(dp, 14f, 0, MathF.Tau, 24, autoPilot ? mint : new Color(mint, 0.5f), 2f, true);
            DrawString(ThemeDB.FallbackFont, dp + new Vector2(-40, -20), autoPilot ? $"AUTO PILOT -> {autoDest.Label}" : $"DEST: {autoDest.Label} (P)" , fontSize: 11, modulate: mint);
        }

        // Visual Slice 25: real NPC haulers in this system only.
        // Positions come from UpdateHaulerVisuals (local cruise speed,
        // every frame) — never from tick state. Haulers without a
        // tracked visual position yet shuttle deterministically between
        // their contract station and a jump-gate anchor (Time + Id).
        int haulerDrawn = 0;
        foreach (var h in econ.Haulers.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (haulerDrawn++ >= 16) break;
            Vector2 local; Vector2 dir;
            if (haulerVisualPos.TryGetValue(h.Id, out var tracked) && haulerVisualSys.TryGetValue(h.Id, out int vs) && vs == viewSysId)
            {
                local = tracked;
                dir = haulerVisualDir.TryGetValue(h.Id, out var vdir) && vdir.LengthSquared() > 1e-6f ? vdir : local.Normalized();
            }
            else
            {
                Vector2 anchorA = HaulerLocalStation(econ, h, viewSysId) is { } hs ? LocalStationPos(econ, hs) : HaulerGateTarget(econ, h, viewSysId);
                Vector2 anchorB = HaulerGateTarget(econ, h, viewSysId);
                float phase = (float)((elapsed * 0.045 + h.Id * 0.37) % 2.0);
                float t = phase < 1.0 ? (float)phase : 2.0f - phase; // ping-pong shuttle
                local = anchorA.Lerp(anchorB, t);
                dir = (anchorB - anchorA).Normalized();
                if (phase >= 1.0) dir = -dir;
                if (dir.LengthSquared() < 1e-6f) dir = Vector2.Right;
            }
            Vector2 hp = origin + local * SysScale;
            Color hc = h.OwnerFirmId == p.FirmId ? mint : h.State == HaulerState.Stranded ? coral : h.State == HaulerState.HeadingToDropoff ? emerald : cyan;
            Texture2D? haulerTex = SpriteBank.Get("hauler_heavy");
            if (haulerTex != null)
                SpriteBank.DrawCentered(this, haulerTex, hp, MathF.Atan2(dir.Y, dir.X) + MathF.PI * 0.5f, 36f);
            else
            {
                Vector2[] hull = [hp + dir * 9f, hp - dir * 7f + new Vector2(-dir.Y, dir.X) * 5f, hp - dir * 7f - new Vector2(-dir.Y, dir.X) * 5f];
                DrawColoredPolygon(hull, hc);
            }
            // Amber thruster dot behind the stern, flickering with Time.
            float flicker = 0.7f + 0.3f * MathF.Sin((float)elapsed * 9f + h.Id * 1.7f);
            DrawCircle(hp - dir * 19f, 2.6f * flicker, new Color(amber, 0.85f));
            DrawArc(hp, 12f, 0, MathF.Tau, 16, new Color(hc, 0.5f), 1.2f, true);
            if (zoom >= 15f) DrawString(ThemeDB.FallbackFont, hp + new Vector2(10, 4), h.CargoQty > 0 ? $"{h.Name} ({h.CargoQty} {h.CargoKind})" : h.Name, fontSize: 9, modulate: new Color(hc, 0.75f));
        }

        // Visual Slice 25: real NPC miners near belt orbital radii,
        // shuttling toward their target station when hauling ore.
        OrbitalBody? beltBody = bodies.FirstOrDefault(b => b.Kind == "belt");
        int minerDrawn = 0;
        foreach (var miner in econ.Miners.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (minerDrawn++ >= 12) break;
            Vector2 local; Vector2 dir;
            Station? targetStation = miner.TargetStationId >= 0 ? econ.Stations.FirstOrDefault(s => s.Id == miner.TargetStationId && s.SystemId == viewSysId) : null;
            if (beltBody != null)
            {
                float beltR = MapAu(beltBody.OrbitAu);
                float beltAng = (float)(sys.Id * 1.7 + beltBody.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, beltBody.OrbitAu), 1.5) + miner.Id * 0.7);
                Vector2 beltPos = new Vector2(MathF.Cos(beltAng), MathF.Sin(beltAng)) * beltR;
                if ((miner.State == MinerState.ToStation || miner.State == MinerState.Unloading) && targetStation != null)
                {
                    local = beltPos.Lerp(LocalStationPos(econ, targetStation), Math.Clamp((float)miner.LegProgress, 0f, 1f));
                    dir = (LocalStationPos(econ, targetStation) - beltPos).Normalized();
                }
                else
                {
                    float wobble = 1f + 0.03f * MathF.Sin((float)elapsed * 0.4f + miner.Id * 2.1f);
                    local = new Vector2(MathF.Cos(beltAng), MathF.Sin(beltAng)) * beltR * wobble;
                    dir = new Vector2(-MathF.Sin(beltAng), MathF.Cos(beltAng));
                }
            }
            else if (targetStation != null)
            {
                local = LocalStationPos(econ, targetStation);
                dir = local.Normalized();
            }
            else continue;
            if (dir.LengthSquared() < 1e-6f) dir = Vector2.Right;
            Vector2 mp = origin + local * SysScale;
            Texture2D? minerTex = SpriteBank.Get("mining_barge");
            if (minerTex != null)
                SpriteBank.DrawCentered(this, minerTex, mp, MathF.Atan2(dir.Y, dir.X) + MathF.PI * 0.5f, 34f);
            else
            {
                Vector2[] hull = [mp + dir * 10f, mp - dir * 8f + new Vector2(-dir.Y, dir.X) * 6f, mp - dir * 8f - new Vector2(-dir.Y, dir.X) * 6f];
                DrawColoredPolygon(hull, amber);
            }
            if (miner.State == MinerState.Loading && beltBody != null)
            {
                // Pulsing golden-cyan mining laser from the forward
                // prongs toward the nearest belt point.
                float beltAng = (float)(sys.Id * 1.7 + beltBody.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, beltBody.OrbitAu), 1.5) + miner.Id * 0.7 + 0.35f);
                Vector2 beltTarget = origin + new Vector2(MathF.Cos(beltAng), MathF.Sin(beltAng)) * MapAu(beltBody.OrbitAu) * 0.92f * SysScale;
                Vector2 perp = new(-dir.Y, dir.X);
                float pulse = 0.55f + 0.45f * MathF.Sin((float)elapsed * 6f + miner.Id * 1.3f);
                foreach (float side in new[] { -6f, 6f })
                {
                    Vector2 prong = mp + dir * 16f + perp * side;
                    DrawLine(prong, beltTarget, new Color(1f, 0.85f, 0.35f, 0.35f + 0.4f * pulse), 3f, true);
                    DrawLine(prong, beltTarget, new Color(0.45f, 0.95f, 1f, 0.45f + 0.45f * pulse), 1.2f, true);
                }
                DrawCircle(beltTarget, 3f + 2f * pulse, new Color(1f, 0.85f, 0.35f, 0.8f));
            }
            DrawArc(mp, 13f, 0, MathF.Tau, 16, new Color(amber, 0.45f), 1.2f, true);
            if (zoom >= 15f) DrawString(ThemeDB.FallbackFont, mp + new Vector2(10, 4), miner.Name, fontSize: 9, modulate: new Color(amber, 0.75f));
        }

        // Visual Slice 25: real faction patrols on wide security orbits.
        int patrolDrawn = 0;
        foreach (var patrol in econ.Patrols.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (patrolDrawn++ >= 8) break;
            float orbitR = 3800f + (patrol.Id % 4) * 650f;
            float pang = (float)(patrol.Id * 2.4 + elapsed * 0.03 * (patrol.FactionId % 2 == 0 ? -1.0 : 1.0));
            Vector2 local = new Vector2(MathF.Cos(pang), MathF.Sin(pang)) * orbitR;
            Vector2 dir = new Vector2(-MathF.Sin(pang), MathF.Cos(pang)) * (patrol.FactionId % 2 == 0 ? -1f : 1f);
            Vector2 fp = origin + local * SysScale;
            Color fc = patrol.FactionId > 0 ? FactionColor(econ, patrol.FactionId) : cyan;
            Texture2D? patrolTex = SpriteBank.Get("patrol_frigate");
            if (patrolTex != null)
                SpriteBank.DrawCentered(this, patrolTex, fp, MathF.Atan2(dir.Y, dir.X) + MathF.PI * 0.5f, 36f);
            else
                DrawCircle(fp, 6f, fc);
            // Cyan thruster glow behind the stern.
            float glow = 0.7f + 0.3f * MathF.Sin((float)elapsed * 8f + patrol.Id * 2.3f);
            DrawCircle(fp - dir * 19f, 4f * glow, new Color(cyan, 0.55f));
            // Faction IFF bracket.
            string iff = patrol.FactionId switch { 1 => "CORE", 2 => "RIM", 3 => "GUILD", _ => "" };
            DrawArc(fp, 22f, 0, MathF.Tau, 24, new Color(fc, 0.65f), 1.4f, true);
            if (zoom >= 15f && iff.Length > 0) DrawString(ThemeDB.FallbackFont, fp + new Vector2(14, 4), iff, fontSize: 9, modulate: new Color(fc, 0.8f));
        }

        // Real delegated fleets in this system only (Phase 2).
        foreach (var fl in w.DelegatedFleets.Where(f => f.CurrentSystemId == viewSysId))
        {
            float ang = (float)(fl.Id * 2.4 + Time.GetTicksMsec() / 1000.0 * 0.01);
            Vector2 centre = new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * 4500f;
            Vector2 fp = origin + centre * SysScale;
            Color fc = fl.FirmId == p.FirmId ? mint : fl.Policy == "Responding" ? amber : cyan;
            Vector2 tangent = new(-MathF.Sin(ang), MathF.Cos(ang));
            Texture2D? patrolTex = zoom >= 15f ? SpriteBank.Get("patrol_frigate") : null;
            if (patrolTex != null)
            {
                SpriteBank.DrawCentered(this, patrolTex, fp, MathF.Atan2(tangent.Y, tangent.X) + MathF.PI * 0.5f, 36f);
                float glow = 0.7f + 0.3f * MathF.Sin((float)elapsed * 8f + fl.Id * 2.1f);
                DrawCircle(fp - tangent * 19f, 3.6f * glow, new Color(fc, 0.55f));
            }
            else
                for (int si = 0; si < Math.Min(fl.Ships, 6); si++)
                    DrawCircle(fp + new Vector2(MathF.Cos(ang + si * 1.1f), MathF.Sin(ang + si * 1.1f)) * 14f, 3f, fc);
            DrawArc(fp, 22f, 0, MathF.Tau, 20, new Color(fc, 0.6f), 1.4f, true);
            if (zoom >= 15f) DrawString(ThemeDB.FallbackFont, fp + new Vector2(14, 4), fl.Policy == "Responding" ? "QRF!" : "PATROL", fontSize: 10, modulate: fc);
        }

        // Player Ship (only drawn when viewing the player's current system; locked transit returns early above)
        if (playerIsHere && !(jumpTransiting && cameraLocked))
        {
            Vector2 spDraw = origin + shipPos * SysScale;
            if (jumping) // charging: ship stays at the gate, vulnerable
            {
                DrawArc(spDraw, 26f, 0, MathF.Tau, 32, coral, 2.4f, true);
                DrawString(ThemeDB.FallbackFont, spDraw + new Vector2(-52, -34), $"JUMPING — VULNERABLE {Math.Max(0f, jumpRemaining):F1}s", fontSize: 11, modulate: coral);
            }
            Vector2 fwd = new(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
            Vector2 right = new(-fwd.Y, fwd.X);
            if (shipThrusting || autoPilot)
            {
                // Tapered exhaust ribbon: oldest (tail) faint/thin -> head bright/thick.
                if (engineTrail.Count > 1)
                {
                    for (int i = 1; i < engineTrail.Count; i++)
                    {
                        float t = (float)i / (engineTrail.Count - 1);
                        DrawLine(origin + engineTrail[i - 1] * SysScale, origin + engineTrail[i] * SysScale,
                            new Color("4db8ff", 0.12f + 0.5f * t), 1f + 3f * t, true);
                    }
                }
                // Twin thruster plumes behind the Kestrel's rear nozzles.
                double plumeElapsed = Time.GetTicksMsec() / 1000.0;
                float flicker = 0.85f + 0.15f * MathF.Sin((float)plumeElapsed * 38f);
                foreach (float side in new[] { -4.5f, 4.5f })
                {
                    Vector2 nozzle = spDraw - fwd * 9f + right * side;
                    DrawPolygon([nozzle + right * 2.2f, nozzle - right * 2.2f, spDraw - fwd * (22f + 6f * flicker) + right * side], [new Color("4db8ff", 0.75f)]);
                    DrawPolygon([nozzle + right * 1.1f, nozzle - right * 1.1f, spDraw - fwd * (14f + 4f * flicker) + right * side], [new Color(1f, 1f, 1f, 0.88f)]);
                }
            }
            Texture2D? playerTex = SpriteBank.Get("kestrel_freighter");
            if (playerTex != null)
                SpriteBank.DrawCentered(this, playerTex, spDraw, shipAngle + MathF.PI * 0.5f, 48f);
            else
            {
                Vector2[] hull = [spDraw + fwd * 14f, spDraw + fwd * 2f + right * 9f, spDraw - fwd * 10f + right * 11f, spDraw - fwd * 8f, spDraw - fwd * 10f - right * 11f, spDraw + fwd * 2f - right * 9f];
                DrawColoredPolygon(hull, new Color("355070"));
                DrawPolyline([.. hull, hull[0]], mint, 1.8f, true);
                DrawCircle(spDraw + fwd * 4f, 2.6f, cyan);
            }
        }

        if (playerIsHere) DrawEdgeWaypoints(econ, viewSysId, origin);

        string sysLabel = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        string headerText = playerIsHere
            ? $"SYSTEM / PILOT  /  {sysLabel.ToUpperInvariant()}  /  SPEED {shipVel.Length():F0} u/s  (RIGHT-DRAG PAN · F CENTER)"
            : $"REMOTE SYSTEM  /  {sysLabel.ToUpperInvariant()}  (PRESS F TO RETURN TO YOUR SHIP · SCROLL OUT FOR GALAXY)";
        if (!TitleVisible)
            DrawHudPill(new(ActiveLeftWidth + 14, 50), headerText, playerIsHere ? mint : amber, playerIsHere ? UiTheme.BorderSubtle : new Color(amber, 0.45f), 11);
        DrawSystemStationStrip(econ, viewSysId);
        DrawStatusTicker();
        DrawSystemRadar(econ, viewSysId, playerIsHere, sys);
        DrawFlightInstrumentPanel(econ, viewSysId, playerIsHere);
    }

    // Phase 84: compact top-right quick-dock strip for stations in the
    // viewed system. Pure _Draw only; clickable [Dock] rects are recorded
    // in _systemStationDockRects for the left-click handler in _Input.
    void DrawSystemStationStrip(EconomyWorld econ, int viewSysId)
    {
        if (AnyModalOpen || InCombat) return;
        var p = econ.Player;
        if (p == null) return;
        var stations = econ.Stations.Where(s => s.SystemId == viewSysId).Take(5).ToList();
        if (stations.Count == 0) return;
        const float panelW = 212f, headerH = 22f, rowH = 30f;
        float panelX = Size.X - RightWidth - 224f;
        float panelY = TopBarHeight + 12f;
        var panel = new Rect2(new Vector2(panelX, panelY), new Vector2(panelW, headerH + stations.Count * rowH + 6f));
        DrawRect(panel, HudPanelBg);
        DrawRect(panel, HudBorder, filled: false, width: 1f);
        var font = ThemeDB.FallbackFont;
        DrawString(font, panel.Position + new Vector2(8f, 15f), "SYSTEM STATIONS", fontSize: 10, modulate: cyan);
        for (int i = 0; i < stations.Count; i++)
        {
            var st = stations[i];
            float rowY = panelY + headerH + i * rowH;
            string name = st.Name;
            if (font.GetStringSize(name, HorizontalAlignment.Left, -1, 11).X > 138f)
            {
                while (name.Length > 1 && font.GetStringSize(name + "…", HorizontalAlignment.Left, -1, 11).X > 138f)
                    name = name[..^1].TrimEnd();
                name += "…";
            }
            DrawString(font, new Vector2(panelX + 8f, rowY + 13f), name, fontSize: 11, modulate: pale);
            DrawString(font, new Vector2(panelX + 8f, rowY + 26f), (st.Role ?? "station").ToUpperInvariant(), fontSize: 9, modulate: dim);
            bool dockedHere = p.DockedStationId == st.Id;
            var pill = new Rect2(new Vector2(panelX + panelW - 60f, rowY + 5f), new Vector2(52f, 20f));
            if (dockedHere)
            {
                DrawRect(pill, new Color(emerald, 0.18f));
                DrawRect(pill, emerald, filled: false, width: 1f);
                float w = font.GetStringSize("[Docked]", HorizontalAlignment.Left, -1, 10).X;
                DrawString(font, pill.Position + new Vector2((pill.Size.X - w) / 2f, 14f), "[Docked]", fontSize: 10, modulate: emerald);
            }
            else
            {
                DrawRect(pill, new Color(cyan, 0.12f));
                DrawRect(pill, cyan, filled: false, width: 1f);
                float w = font.GetStringSize("[Dock]", HorizontalAlignment.Left, -1, 10).X;
                DrawString(font, pill.Position + new Vector2((pill.Size.X - w) / 2f, 14f), "[Dock]", fontSize: 10, modulate: cyan);
                _systemStationDockRects.Add((pill, st.Id));
            }
        }
    }

    void QuickDockAtStation(int stationId)
    {
        if (campaign?.World.Economy.Player == null || InCombat || jumping) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        var st = econ.Stations.FirstOrDefault(s => s.Id == stationId);
        if (st == null) return;
        if (st.SystemId != p.CurrentSystemId)
        {
            campaign.LastStatus = "Fly to this system to dock.";
            RefreshUi();
            QueueRedraw();
            return;
        }
        if (p.DockedStationId == stationId)
        {
            if (dockMenu != null) { CloseOtherMenus(dockMenu); dockMenu.SelectTab(0); dockMenu.Visible = true; dockMenu.Refresh(econ); }
            RefreshUi();
            QueueRedraw();
            return;
        }
        var (ok, msg) = PlayerActions.Dock(econ, stationId);
        shipVel = Vector2.Zero;
        shipPos = LocalStationPos(econ, st);
        campaign.LastStatus = msg;
        CampaignEngine.RefreshLocalIntel(campaign);
        if (ok && dockMenu != null)
        {
            CloseOtherMenus(dockMenu);
            dockMenu.SelectTab(0);
            dockMenu.Visible = true;
            dockMenu.Refresh(econ);
        }
        RefreshUi();
        SyncExplosionShaders();
        QueueRedraw();
        combatGlowLayer?.QueueRedraw();
    }

    // Visual Slice 33: bottom-left flight instrument strip for Local Flight.
    // Pure _Draw calls only; no Control allocations. Hidden when any modal
    // menu is open, in combat, in lab mode, or viewing a remote system.
    void DrawFlightInstrumentPanel(EconomyWorld econ, int viewSysId, bool playerIsHere)
    {
        if (_labMode || InCombat || !playerIsHere) return;
        if (NewUniverseOpen || intelMenu?.Visible == true || fleetMenu?.Visible == true
            || dockMenu?.Visible == true || pauseMenu?.Visible == true || titleScreen?.Visible == true || skirmishMenu?.Visible == true) return;
        var p = econ.Player;
        if (p == null) return;
        const float panelW = 224f, panelH = 110f;
        // Bottom-aligned with System Radar (Size.Y - 228f - 150f = Size.Y - 78f bottom edge).
        var origin = new Vector2(ActiveLeftWidth + 12f, Size.Y - 188f);
        var rect = new Rect2(origin, new Vector2(panelW, panelH));
        DrawRect(rect, UiTheme.PanelBg);
        DrawRect(rect, UiTheme.BorderSubtle, filled: false, width: 1f);
        var font = ThemeDB.FallbackFont;
        var thumb = new Rect2(origin + new Vector2(8f, 8f), new Vector2(26f, 26f));
        DrawRect(thumb, new Color(0.09f, 0.14f, 0.22f, 0.95f));
        DrawRect(thumb, UiTheme.BorderSubtle, filled: false, width: 1f);
        if (SpriteBank.Get("kestrel_freighter") is Texture2D tex)
            SpriteBank.DrawCentered(this, tex, thumb.GetCenter(), 0f, 26f);
        DrawString(font, origin + new Vector2(40f, 18f), p.ShipName, fontSize: 12, modulate: pale);
        int headingDeg = (int)Math.Round(((shipAngle * 180.0 / Math.PI) % 360.0 + 360.0) % 360.0);
        string headingText = $"{headingDeg:000}°";
        float headingW = font.GetStringSize(headingText, HorizontalAlignment.Left, -1, 10).X;
        DrawString(font, origin + new Vector2(panelW - headingW - 8f, 18f), headingText, fontSize: 10, modulate: cyan);
        float maxSpeed = LocalCruiseBase * (float)(p.CruiseSpeed / 55.0);
        float speedFrac = maxSpeed > 0 ? Math.Clamp(shipVel.Length() / maxSpeed, 0f, 1f) : 0f;
        DrawHudBar(new Vector2(origin.X + 10f, origin.Y + 44f), panelW - 20f, speedFrac, cyan, "SPD", $"{shipVel.Length():0}/{maxSpeed:0}");
        bool lowFuel = p.Fuel < 15;
        Color fuelFill = lowFuel
            ? new Color(amber, 0.55f + 0.45f * MathF.Sin((float)(Time.GetTicksMsec() / 1000.0) * 6f))
            : new Color(0.36f, 0.78f, 1f);
        float fuelFrac = p.FuelCapacity > 0 ? Math.Clamp((float)p.Fuel / p.FuelCapacity, 0f, 1f) : 0f;
        DrawHudBar(new Vector2(origin.X + 10f, origin.Y + 62f), panelW - 20f, fuelFrac, fuelFill, "FUEL", $"{p.Fuel}/{p.FuelCapacity}");
        float cargoFrac = p.CargoCapacity > 0 ? Math.Clamp((float)p.CargoUsed / p.CargoCapacity, 0f, 1f) : 0f;
        DrawHudBar(new Vector2(origin.X + 10f, origin.Y + 80f), panelW - 20f, cargoFrac, new Color(0.72f, 0.85f, 0.35f), "CARGO", $"{p.CargoUsed}/{p.CargoCapacity}");
        bool nearGate = !p.DockedStationId.HasValue && econ.Map.Lanes
            .Where(l => l.A == viewSysId || l.B == viewSysId)
            .Select(l => l.A == viewSysId ? l.B : l.A)
            .Any(nb => !Pathfinding.IsLaneDisrupted(econ, viewSysId, nb) && LocalBeaconPos(econ, viewSysId, nb).DistanceTo(shipPos) <= JumpRadius);
        string pillText;
        Color pillCol;
        if (p.DockedStationId.HasValue) { pillText = "DOCKED"; pillCol = emerald; }
        else if (nearGate) { pillText = "JUMP READY [J]"; pillCol = cyan; }
        else if (autoPilot) { pillText = "AUTOPILOT"; pillCol = amber; }
        else { pillText = "CRUISE"; pillCol = dim; }
        var pillRect = new Rect2(origin + new Vector2(8f, 92f), new Vector2(panelW - 16f, 16f));
        DrawRect(pillRect, new Color(pillCol, 0.18f));
        DrawRect(pillRect, pillCol, filled: false, width: 1f);
        float pillTextW = font.GetStringSize(pillText, HorizontalAlignment.Left, -1, 10).X;
        DrawString(font, pillRect.Position + new Vector2((pillRect.Size.X - pillTextW) / 2f, 12f), pillText, fontSize: 10, modulate: pillCol);
    }

    // Visual Slice 28: 150x150 dark-glass tactical system radar, bottom-right
    // of Local Flight only (InSystemLayer already excludes Combat/Galactic;
    // _labMode forces galaxy zoom). Pure _Draw calls, zero Control allocations.
    void DrawSystemRadar(EconomyWorld econ, int viewSysId, bool playerIsHere, StarSystem sys)
    {
        if (_labMode || InCombat) return;
        const float size = 150f;
        var origin = new Vector2(Size.X - ActiveRightWidth - size - 16f, Size.Y - size - 16f - 62f);
        var rect = new Rect2(origin, new Vector2(size, size));
        DrawRect(rect, HudPanelBg);
        DrawRect(rect, HudBorder, filled: false, width: 1f);
        var font = ThemeDB.FallbackFont;
        DrawString(font, origin + new Vector2(8f, 13f), "SYSTEM RADAR", fontSize: 9, modulate: dim);
        var center = origin + new Vector2(75f, 82f);
        const float plotR = 62f;
        // Max orbital/gate radius in this system, so every object fits.
        var bodies = sys.Bodies ?? [];
        double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
        double hzOut = 1.45 * Math.Sqrt(totalLum);
        double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOut * 1.2) : Math.Max(2.0, hzOut * 1.4);
        float MapAu(double au) => 500f + 3100f * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));
        float maxR = 0f;
        foreach (var b in bodies) maxR = Math.Max(maxR, MapAu(b.OrbitAu));
        foreach (var st in econ.Stations.Where(x => x.SystemId == viewSysId)) maxR = Math.Max(maxR, LocalStationPos(econ, st).Length());
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId).Select(l => l.A == viewSysId ? l.B : l.A))
            maxR = Math.Max(maxR, LocalBeaconPos(econ, viewSysId, nb).Length());
        foreach (var patrol in econ.Patrols.Where(x => x.CurrentSystemId == viewSysId)) maxR = Math.Max(maxR, 3800f + (patrol.Id % 4) * 650f);
        if (playerIsHere) maxR = Math.Max(maxR, shipPos.Length());
        if (maxR <= 0f) maxR = SystemRadius;
        float scale = plotR / maxR;
        Vector2 Plot(Vector2 world)
        {
            var p = center + world * scale;
            float d = p.DistanceTo(center);
            return d > plotR ? center + (p - center) / d * plotR : p;
        }
        var ringCol = new Color(cyan, 0.25f);
        DrawArc(center, plotR, 0, MathF.Tau, 48, ringCol, 1f, true);
        DrawArc(center, plotR * 0.5f, 0, MathF.Tau, 48, ringCol, 1f, true);
        DrawLine(center + new Vector2(-plotR, 0), center + new Vector2(plotR, 0), new Color(cyan, 0.18f), 1f, true);
        DrawLine(center + new Vector2(0, -plotR), center + new Vector2(0, plotR), new Color(cyan, 0.18f), 1f, true);
        // Central star: warm gold dot.
        DrawCircle(center, 3.5f, new Color("ffd166"));
        // Stations: 4x4 faction-colored squares.
        foreach (var st in econ.Stations.Where(x => x.SystemId == viewSysId))
        {
            int ownerFactionId = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].FactionId : 0;
            Color col = ownerFactionId > 0 ? FactionColor(econ, ownerFactionId) : new Color("8a9bb0");
            var p = Plot(LocalStationPos(econ, st));
            DrawRect(new Rect2(p - new Vector2(2f, 2f), new Vector2(4f, 4f)), col);
        }
        // Jump gates: cyan-violet diamonds.
        var gateCol = new Color(0.55f, 0.75f, 1f);
        foreach (int nb in econ.Map.Lanes.Where(l => l.A == viewSysId || l.B == viewSysId).Select(l => l.A == viewSysId ? l.B : l.A))
        {
            var p = Plot(LocalBeaconPos(econ, viewSysId, nb));
            DrawPolygon([p + new Vector2(0, -3.5f), p + new Vector2(3.5f, 0), p + new Vector2(0, 3.5f), p + new Vector2(-3.5f, 0)], [gateCol]);
        }
        double elapsed = Time.GetTicksMsec() / 1000.0;
        // Patrols: tiny cyan dots on their security orbits.
        int patrolDrawn = 0;
        foreach (var patrol in econ.Patrols.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (patrolDrawn++ >= 8) break;
            float orbitR = 3800f + (patrol.Id % 4) * 650f;
            float pang = (float)(patrol.Id * 2.4 + elapsed * 0.03 * (patrol.FactionId % 2 == 0 ? -1.0 : 1.0));
            DrawCircle(Plot(new Vector2(MathF.Cos(pang), MathF.Sin(pang)) * orbitR), 1.8f, cyan);
        }
        // Haulers/miners: tiny muted amber/slate dots.
        int haulerDrawn = 0;
        foreach (var h in econ.Haulers.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (haulerDrawn++ >= 16) break;
            Vector2 local = haulerVisualPos.TryGetValue(h.Id, out var tracked) && haulerVisualSys.TryGetValue(h.Id, out int vs) && vs == viewSysId
                ? tracked : HaulerGateTarget(econ, h, viewSysId);
            DrawCircle(Plot(local), 1.5f, new Color("8a9bb0"));
        }
        OrbitalBody? beltBody = bodies.FirstOrDefault(b => b.Kind == "belt");
        int minerDrawn = 0;
        foreach (var miner in econ.Miners.Where(x => x.CurrentSystemId == viewSysId))
        {
            if (minerDrawn++ >= 12) break;
            Vector2 local;
            if (beltBody != null)
            {
                float beltAng = (float)(sys.Id * 1.7 + beltBody.Index * 2.399963 + elapsed * 0.002 / Math.Pow(Math.Max(0.35, beltBody.OrbitAu), 1.5) + miner.Id * 0.7);
                local = new Vector2(MathF.Cos(beltAng), MathF.Sin(beltAng)) * MapAu(beltBody.OrbitAu);
            }
            else if (miner.TargetStationId >= 0 && econ.Stations.FirstOrDefault(s => s.Id == miner.TargetStationId && s.SystemId == viewSysId) is { } ts)
                local = LocalStationPos(econ, ts);
            else continue;
            DrawCircle(Plot(local), 1.5f, new Color(amber, 0.7f));
        }
        // Player ship: bright white-cyan directional triangle along heading.
        if (playerIsHere)
        {
            var p = Plot(shipPos);
            Vector2 fwd = new(MathF.Cos(shipAngle), MathF.Sin(shipAngle));
            Vector2 right = new(-fwd.Y, fwd.X);
            DrawPolygon([p + fwd * 6f, p - fwd * 4f + right * 4f, p - fwd * 4f - right * 4f], [new Color(0.85f, 0.98f, 1f)]);
        }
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
            for (int li = 0; li < sys.Stars.Length; li++)
            {
                Vector2 sc = li == 0 ? center : center + new Vector2(MathF.Cos(li == 1 ? -0.6f : 2.4f), MathF.Sin(li == 1 ? -0.6f : 2.4f)) * 18f;
                DrawCircle(sc, li == 0 ? 6f : 3.5f, StarColor(sys.Stars[li].Type));
            }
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

using Godot;
using Voidwright;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Globalization;
using System.Text;

public enum AppMode { Lab, Observatory, Voyage, Combat, World, Campaign }

public partial class Atlas : Node2D
{
    const float LeftWidth = 256f;
    const float RightWidth = 296f;

    AppMode mode = AppMode.Lab;
    Button? btnLab, btnObs, btnVoy, btnCbt, btnWld, btnCmp;
    VBoxContainer? labGroup, obsGroup, voyageGroup, combatGroup, worldGroup, campaignGroup;
    VBoxContainer? labRightGroup, obsRightGroup, voyageRightGroup, combatRightGroup, worldRightGroup, campaignRightGroup;

    // Galaxy Lab controls
    readonly OptionButton preset = new(), shape = new(), routing = new(), overlay = new();
    readonly LineEdit seed = new(), count = new(), spacing = new(), radius = new(),
        arms = new(), armWidth = new(), curvature = new(), coreFrac = new(), interArm = new(),
        clusters = new(), clusterFrac = new(), clusterRad = new(), voids = new(), voidRad = new(),
        maxLane = new(), extraLinks = new(), resAbundance = new();
    readonly CheckBox allowSplit = new() { Text = "Allow disconnected", ButtonPressed = false };
    readonly CheckBox showLanes = new() { Text = "Show lanes", ButtonPressed = true };
    readonly CheckBox showRegions = new() { Text = "Show regions", ButtonPressed = true };
    readonly Label statusLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label sysTitle = new(), sysMeta = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label sysBodyList = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    readonly Color mint = new("65e0c2"), pale = new("e5efff"), dim = new("94aac6"),
        coral = new("ff7a7a"), amber = new("ffb347"), violet = new("b88cff"), emerald = new("5de397"),
        cyan = new("5cc8ff");

    ColorRect? leftPanel, rightPanel;
    ScrollContainer? leftScroll, rightScroll;
    SystemDiagram? diagram;
    FileDialog? loadDialog, saveDialog;
    Map? map;
    TopologyReport? topo;
    HashSet<int> bridgeSet = new(), chokeSet = new(), deadEndSet = new();
    int selected = -1;
    Vector2 pan;
    float zoom = 1;

    static readonly string[] Overlays = ["None", "Density", "Metals", "Hydrogen", "Rare minerals", "Organics", "Centrality", "Topology"];

    float ActiveRightWidth => (rightPanel != null && rightPanel.Visible) ? RightWidth : 0f;
    Vector2 Size => GetViewportRect().Size;
    Vector2 Center => new((LeftWidth + (Size.X - ActiveRightWidth)) / 2f, Size.Y / 2f);
    Map? ActiveDisplayMap => mode switch
    {
        AppMode.Lab => map,
        AppMode.Observatory => obsWorld?.Map,
        AppMode.Voyage => voyageWorld?.Map,
        AppMode.World => autoWorld?.Economy.Map,
        AppMode.Campaign => campaign?.World.Economy.Map,
        _ => map
    };
    float WorldRadius => (float)(ActiveDisplayMap?.Settings.Radius ?? 1000.0);
    float ScaleFactor => Math.Max(0.0001f, Math.Min(Size.X - LeftWidth - ActiveRightWidth - 44f, Size.Y - 110f) / (2f * WorldRadius) * zoom);
    Vector2 Pos(double x, double y) => Center + pan + new Vector2((float)x, (float)y) * ScaleFactor;
    Vector2 Pos(StarSystem s) => Pos(s.X, s.Y);

    public override void _Ready()
    {
        GetWindow().MinSize = new Vector2I(1040, 720);
        var compactTheme = new Theme { DefaultFontSize = 12 };

        // Left sidebar
        leftPanel = new ColorRect { Color = new("101d31"), Size = new(LeftWidth, Size.Y), Theme = compactTheme };
        AddChild(leftPanel);
        leftScroll = new ScrollContainer
        {
            Position = new(10, 10),
            Size = new(LeftWidth - 20, Math.Max(100, Size.Y - 20)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        leftPanel.AddChild(leftScroll);
        var rootUi = new VBoxContainer { CustomMinimumSize = new(LeftWidth - 32, 0) };
        rootUi.AddThemeConstantOverride("separation", 5);
        leftScroll.AddChild(rootUi);

        AddTitle(rootUi, "VOIDWRIGHT", 20, pale);
        AddTitle(rootUi, "P1–P6 UNIFIED WORKBENCH", 11, mint);

        // Mode selector bar (2 compact rows for 6 clean modes)
        var modeRow1 = new HBoxContainer();
        rootUi.AddChild(modeRow1);
        btnLab = MakeModeBtn("Lab", () => SetMode(AppMode.Lab));
        btnObs = MakeModeBtn("Obs", () => SetMode(AppMode.Observatory));
        btnVoy = MakeModeBtn("Voyage", () => SetMode(AppMode.Voyage));
        modeRow1.AddChild(btnLab);
        modeRow1.AddChild(btnObs);
        modeRow1.AddChild(btnVoy);

        var modeRow2 = new HBoxContainer();
        rootUi.AddChild(modeRow2);
        btnCbt = MakeModeBtn("Combat", () => SetMode(AppMode.Combat));
        btnWld = MakeModeBtn("World", () => SetMode(AppMode.World));
        btnCmp = MakeModeBtn("Campaign", () => SetMode(AppMode.Campaign));
        modeRow2.AddChild(btnCbt);
        modeRow2.AddChild(btnWld);
        modeRow2.AddChild(btnCmp);

        labGroup = new VBoxContainer();
        labGroup.AddThemeConstantOverride("separation", 4);
        rootUi.AddChild(labGroup);
        BuildLabLeftUi(labGroup);

        obsGroup = new VBoxContainer { Visible = false };
        obsGroup.AddThemeConstantOverride("separation", 5);
        rootUi.AddChild(obsGroup);
        BuildObservatoryLeftUi(obsGroup);

        voyageGroup = new VBoxContainer { Visible = false };
        voyageGroup.AddThemeConstantOverride("separation", 5);
        rootUi.AddChild(voyageGroup);
        BuildVoyageLeftUi(voyageGroup);

        combatGroup = new VBoxContainer { Visible = false };
        combatGroup.AddThemeConstantOverride("separation", 5);
        rootUi.AddChild(combatGroup);
        BuildCombatLeftUi(combatGroup);

        worldGroup = new VBoxContainer { Visible = false };
        worldGroup.AddThemeConstantOverride("separation", 5);
        rootUi.AddChild(worldGroup);
        BuildWorldLeftUi(worldGroup);

        campaignGroup = new VBoxContainer { Visible = false };
        campaignGroup.AddThemeConstantOverride("separation", 5);
        rootUi.AddChild(campaignGroup);
        BuildCampaignLeftUi(campaignGroup);

        // Right inspector / docked station drawer
        rightPanel = new ColorRect
        {
            Color = new("101d31"),
            Position = new(Size.X - RightWidth, 0),
            Size = new(RightWidth, Size.Y),
            Theme = compactTheme,
            Visible = false
        };
        AddChild(rightPanel);
        rightScroll = new ScrollContainer
        {
            Position = new(10, 10),
            Size = new(RightWidth - 20, Math.Max(100, Size.Y - 20)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        rightPanel.AddChild(rightScroll);
        var rRoot = new VBoxContainer { CustomMinimumSize = new(RightWidth - 32, 0) };
        rRoot.AddThemeConstantOverride("separation", 5);
        rightScroll.AddChild(rRoot);

        labRightGroup = new VBoxContainer();
        labRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(labRightGroup);
        BuildLabRightUi(labRightGroup);

        obsRightGroup = new VBoxContainer { Visible = false };
        obsRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(obsRightGroup);
        BuildObservatoryRightUi(obsRightGroup);

        voyageRightGroup = new VBoxContainer { Visible = false };
        voyageRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(voyageRightGroup);
        BuildVoyageRightUi(voyageRightGroup);

        combatRightGroup = new VBoxContainer { Visible = false };
        combatRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(combatRightGroup);
        BuildCombatRightUi(combatRightGroup);

        worldRightGroup = new VBoxContainer { Visible = false };
        worldRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(worldRightGroup);
        BuildWorldRightUi(worldRightGroup);

        campaignRightGroup = new VBoxContainer { Visible = false };
        campaignRightGroup.AddThemeConstantOverride("separation", 5);
        rRoot.AddChild(campaignRightGroup);
        BuildCampaignRightUi(campaignRightGroup);

        ApplySettings(new Settings());
        GetViewport().SizeChanged += OnResize;
        Generate();
        UpdateModeButtons();

        if (OS.GetCmdlineUserArgs().Contains("--smoke"))
        {
            if (map == null || topo == null) throw new Exception("Generation failed");
            Checks.Validate(map);
            SelectSystem(0);
            StartObservatory("minimal");
            Simulator.Run(obsWorld!, 10, verifyEveryTick: true);
            RefreshObservatoryUi();
            StartVoyage("minimal");
            Simulator.Run(voyageWorld!, 10, verifyEveryTick: true);
            RefreshVoyageUi();
            StartCombat();
            CombatEngine.Run(combatWorld!, 20);
            RefreshCombatUi();
            StartAutonomyWorld();
            AutonomyEngine.Run(autoWorld!, 10, verifyEveryTick: true);
            RefreshWorldUi();
            StartCampaign(42);
            CampaignEngine.Step(campaign!);
            RefreshCampaignUi();
            SetMode(AppMode.Lab);
            GD.Print($"Atlas OK {map.Systems.Length} stars / {map.Lanes.Length} lanes");
        }
    }

    Button MakeModeBtn(string text, Action onPress)
    {
        var b = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        b.Pressed += onPress;
        return b;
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

    void BuildLabLeftUi(VBoxContainer ui)
    {
        preset.AddItem("Custom");
        foreach (var p in Presets.Names) preset.AddItem(p);
        preset.ItemSelected += idx =>
        {
            if (idx <= 0) return;
            int currentSeed = int.TryParse(seed.Text, out int parsed) ? parsed : 42;
            ApplySettings(Presets.Create(Presets.Names[idx - 1], currentSeed));
            Generate();
        };
        foreach (var sh in Settings.Shapes) shape.AddItem(sh);
        foreach (var rt in Settings.RoutingModes) routing.AddItem(rt);
        foreach (var ov in Overlays) overlay.AddItem(ov);
        overlay.ItemSelected += _ => QueueRedraw();

        AddField(ui, "Preset", preset);
        AddField(ui, "Seed", seed);
        AddField(ui, "Systems", count);
        AddField(ui, "Shape", shape);
        AddField(ui, "Spacing", spacing);
        AddField(ui, "Radius", radius);
        AddField(ui, "Arms", arms);
        AddField(ui, "Arm width", armWidth);
        AddField(ui, "Curvature", curvature);
        AddField(ui, "Core frac", coreFrac);
        AddField(ui, "Inter-arm", interArm);
        AddField(ui, "Clusters", clusters);
        AddField(ui, "Cluster frac", clusterFrac);
        AddField(ui, "Cluster rad", clusterRad);
        AddField(ui, "Voids", voids);
        AddField(ui, "Void rad", voidRad);
        AddField(ui, "Routing", routing);
        AddField(ui, "Max lane", maxLane);
        AddField(ui, "Extra links", extraLinks);
        ui.AddChild(allowSplit);
        AddField(ui, "Resources", resAbundance);
        AddField(ui, "Overlay", overlay);

        var genRow = new HBoxContainer();
        ui.AddChild(genRow);
        var genBtn = new Button { Text = "Generate", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        genBtn.Pressed += Generate;
        var rndBtn = new Button { Text = "Random", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        rndBtn.Pressed += () => { seed.Text = Random.Shared.Next().ToString(); Generate(); };
        genRow.AddChild(genBtn);
        genRow.AddChild(rndBtn);

        AddBtn(ui, "Fit galaxy", Fit);

        var togRow = new HBoxContainer();
        ui.AddChild(togRow);
        showLanes.Toggled += _ => QueueRedraw();
        showRegions.Toggled += _ => QueueRedraw();
        togRow.AddChild(showLanes);
        togRow.AddChild(showRegions);

        var ioRow = new HBoxContainer();
        ui.AddChild(ioRow);
        var loadBtn = new Button { Text = "Load JSON", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        var saveBtn = new Button { Text = "Save JSON", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        ioRow.AddChild(loadBtn);
        ioRow.AddChild(saveBtn);

        loadDialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; Voidwright Snapshot JSON"]
        };
        loadDialog.FileSelected += LoadSnapshot;
        AddChild(loadDialog);
        loadBtn.Pressed += () => loadDialog.PopupCenteredRatio(0.6f);

        saveDialog = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.SaveFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; Voidwright Snapshot JSON"]
        };
        saveDialog.FileSelected += SaveSnapshot;
        AddChild(saveDialog);
        saveBtn.Pressed += () => saveDialog.PopupCenteredRatio(0.6f);

        AddTitle(ui, "TOPOLOGY & STATUS", 11, mint);
        ui.AddChild(statusLabel);
    }

    void BuildLabRightUi(VBoxContainer rui)
    {
        var rHead = new HBoxContainer();
        rui.AddChild(rHead);
        sysTitle.AddThemeFontSizeOverride("font_size", 15);
        sysTitle.AddThemeColorOverride("font_color", pale);
        sysTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        rHead.AddChild(sysTitle);
        var closeBtn = new Button { Text = "×", CustomMinimumSize = new(24, 22) };
        closeBtn.Pressed += () => { selected = -1; if (rightPanel != null) rightPanel.Visible = false; QueueRedraw(); };
        rHead.AddChild(closeBtn);

        diagram = new SystemDiagram { CustomMinimumSize = new(RightWidth - 34, 156) };
        rui.AddChild(diagram);
        rui.AddChild(sysMeta);
        AddTitle(rui, "STARS & ORBITAL BODIES", 11, mint);
        rui.AddChild(sysBodyList);
    }

    void SetMode(AppMode next)
    {
        mode = next;
        if (labGroup != null) labGroup.Visible = mode == AppMode.Lab;
        if (obsGroup != null) obsGroup.Visible = mode == AppMode.Observatory;
        if (voyageGroup != null) voyageGroup.Visible = mode == AppMode.Voyage;
        if (combatGroup != null) combatGroup.Visible = mode == AppMode.Combat;
        if (worldGroup != null) worldGroup.Visible = mode == AppMode.World;
        if (campaignGroup != null) campaignGroup.Visible = mode == AppMode.Campaign;
        if (labRightGroup != null) labRightGroup.Visible = mode == AppMode.Lab;
        if (obsRightGroup != null) obsRightGroup.Visible = mode == AppMode.Observatory;
        if (voyageRightGroup != null) voyageRightGroup.Visible = mode == AppMode.Voyage;
        if (combatRightGroup != null) combatRightGroup.Visible = mode == AppMode.Combat;
        if (worldRightGroup != null) worldRightGroup.Visible = mode == AppMode.World;
        if (campaignRightGroup != null) campaignRightGroup.Visible = mode == AppMode.Campaign;

        if (mode == AppMode.Lab)
        {
            if (rightPanel != null) rightPanel.Visible = selected >= 0;
        }
        else if (mode == AppMode.Observatory)
        {
            if (obsWorld == null) StartObservatory("frontier");
            if (rightPanel != null) rightPanel.Visible = true;
            RefreshObservatoryUi();
            Fit();
        }
        else if (mode == AppMode.Voyage)
        {
            if (voyageWorld == null) StartVoyage("frontier");
            if (rightPanel != null) rightPanel.Visible = true;
            RefreshVoyageUi();
            Fit();
        }
        else if (mode == AppMode.Combat)
        {
            if (combatWorld == null) StartCombat();
            if (rightPanel != null) rightPanel.Visible = true;
            RefreshCombatUi();
        }
        else if (mode == AppMode.World)
        {
            if (autoWorld == null) StartAutonomyWorld();
            if (rightPanel != null) rightPanel.Visible = true;
            RefreshWorldUi();
            Fit();
        }
        else if (mode == AppMode.Campaign)
        {
            if (campaign == null) StartCampaign(42);
            if (rightPanel != null) rightPanel.Visible = true;
            RefreshCampaignUi();
        }
        UpdateModeButtons();
        QueueRedraw();
    }

    void UpdateModeButtons()
    {
        if (btnLab != null) btnLab.Modulate = mode == AppMode.Lab ? mint : pale;
        if (btnObs != null) btnObs.Modulate = mode == AppMode.Observatory ? mint : pale;
        if (btnVoy != null) btnVoy.Modulate = mode == AppMode.Voyage ? mint : pale;
        if (btnCbt != null) btnCbt.Modulate = mode == AppMode.Combat ? mint : pale;
        if (btnWld != null) btnWld.Modulate = mode == AppMode.World ? mint : pale;
        if (btnCmp != null) btnCmp.Modulate = mode == AppMode.Campaign ? mint : pale;
    }

    public override void _Process(double delta)
    {
        if (mode == AppMode.Observatory) ProcessObservatory(delta);
        else if (mode == AppMode.Voyage) ProcessVoyage(delta);
        else if (mode == AppMode.Combat) ProcessCombat(delta);
        else if (mode == AppMode.World) ProcessWorld(delta);
        else if (mode == AppMode.Campaign) ProcessCampaign(delta);
    }

    void OnResize()
    {
        if (leftPanel != null) leftPanel.Size = new(LeftWidth, Size.Y);
        if (leftScroll != null) leftScroll.Size = new(LeftWidth - 20, Math.Max(100, Size.Y - 20));
        if (rightPanel != null)
        {
            rightPanel.Position = new(Size.X - RightWidth, 0);
            rightPanel.Size = new(RightWidth, Size.Y);
        }
        if (rightScroll != null) rightScroll.Size = new(RightWidth - 20, Math.Max(100, Size.Y - 20));
        QueueRedraw();
    }

    void ApplySettings(Settings s)
    {
        seed.Text = s.Seed.ToString(CultureInfo.InvariantCulture);
        count.Text = s.Systems.ToString(CultureInfo.InvariantCulture);
        shape.Selected = Math.Max(0, Array.IndexOf(Settings.Shapes, s.Shape));
        spacing.Text = s.Spacing.ToString(CultureInfo.InvariantCulture);
        radius.Text = s.Radius.ToString(CultureInfo.InvariantCulture);
        arms.Text = s.Arms.ToString(CultureInfo.InvariantCulture);
        armWidth.Text = s.ArmWidth.ToString(CultureInfo.InvariantCulture);
        curvature.Text = s.Curvature.ToString(CultureInfo.InvariantCulture);
        coreFrac.Text = s.CoreFraction.ToString(CultureInfo.InvariantCulture);
        interArm.Text = s.InterArmFraction.ToString(CultureInfo.InvariantCulture);
        clusters.Text = s.Clusters.ToString(CultureInfo.InvariantCulture);
        clusterFrac.Text = s.ClusterFraction.ToString(CultureInfo.InvariantCulture);
        clusterRad.Text = s.ClusterRadius.ToString(CultureInfo.InvariantCulture);
        voids.Text = s.Voids.ToString(CultureInfo.InvariantCulture);
        voidRad.Text = s.VoidRadius.ToString(CultureInfo.InvariantCulture);
        routing.Selected = Math.Max(0, Array.IndexOf(Settings.RoutingModes, s.Routing));
        maxLane.Text = s.MaxLaneLength.ToString(CultureInfo.InvariantCulture);
        extraLinks.Text = s.ExtraLinks.ToString(CultureInfo.InvariantCulture);
        allowSplit.ButtonPressed = s.AllowDisconnected;
        resAbundance.Text = s.ResourceAbundance.ToString(CultureInfo.InvariantCulture);
    }

    Settings ReadSettings()
    {
        static double Real(LineEdit e) => double.Parse(e.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
        static int Int(LineEdit e) => int.Parse(e.Text, CultureInfo.InvariantCulture);
        return new Settings(
            Seed: Int(seed),
            Systems: Int(count),
            Shape: Settings.Shapes[Math.Clamp(shape.Selected, 0, Settings.Shapes.Length - 1)],
            Spacing: Real(spacing),
            Arms: Int(arms),
            Radius: Real(radius),
            ArmWidth: Real(armWidth),
            Curvature: Real(curvature),
            CoreFraction: Real(coreFrac),
            InterArmFraction: Real(interArm),
            Clusters: Int(clusters),
            ClusterFraction: Real(clusterFrac),
            ClusterRadius: Real(clusterRad),
            Voids: Int(voids),
            VoidRadius: Real(voidRad),
            Routing: Settings.RoutingModes[Math.Clamp(routing.Selected, 0, Settings.RoutingModes.Length - 1)],
            MaxLaneLength: Real(maxLane),
            ExtraLinks: Real(extraLinks),
            AllowDisconnected: allowSplit.ButtonPressed,
            ResourceAbundance: Real(resAbundance)
        );
    }

    void Fit() { pan = Vector2.Zero; zoom = 1; QueueRedraw(); }

    void InstallMap(Map next, string? banner = null)
    {
        map = next;
        topo = Topology.Analyze(map);
        bridgeSet = new HashSet<int>(topo.BridgeLaneIndices);
        chokeSet = new HashSet<int>(topo.ChokepointSystemIds);
        deadEndSet = new HashSet<int>(topo.DeadEndSystemIds);
        selected = -1;
        if (mode == AppMode.Lab && rightPanel != null) rightPanel.Visible = false;
        var sum = topo.Summary;
        statusLabel.AddThemeColorOverride("font_color", pale);
        statusLabel.Text = (banner != null ? banner + "\n" : "") +
            $"Components: {sum.Components} (max {sum.LargestComponentSize})\n" +
            $"Bridges: {sum.Bridges} · Chokepoints: {sum.Chokepoints}\n" +
            $"Dead ends: {sum.DeadEnds} · Isolated: {sum.IsolatedSystems}\n" +
            $"Lane len: {sum.MeanLaneLength:F1} avg / {sum.MaxLaneLength:F1} max\n" +
            $"Viable starts: {sum.ViableStartSystems}/{sum.Systems}";
        Fit();
    }

    void ShowError(string message)
    {
        statusLabel.AddThemeColorOverride("font_color", coral);
        statusLabel.Text = $"Diagnostic: {message}";
    }

    void Generate()
    {
        try { InstallMap(Generator.Create(ReadSettings())); }
        catch (Exception e) { ShowError(e.Message); }
    }

    void LoadSnapshot(string path)
    {
        try
        {
            var loaded = Snapshots.Load(path);
            ApplySettings(loaded.Settings);
            preset.Selected = 0;
            InstallMap(loaded, $"Loaded {System.IO.Path.GetFileName(path)} (v{loaded.Version})");
        }
        catch (Exception e) { ShowError($"Load failed: {e.Message}"); }
    }

    void SaveSnapshot(string path)
    {
        if (map == null) return;
        try
        {
            Snapshots.Save(map, path);
            statusLabel.AddThemeColorOverride("font_color", mint);
            statusLabel.Text = $"Saved {System.IO.Path.GetFileName(path)}.";
        }
        catch (Exception e) { ShowError($"Save failed: {e.Message}"); }
    }

    void SelectSystem(int id)
    {
        if (map == null || id < 0 || id >= map.Systems.Length) return;
        selected = id;
        var s = map.Systems[id];
        string label = string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;
        sysTitle.Text = $"{label}  (VW-{s.Id:D5})";

        int routes = map.Lanes.Count(l => l.A == s.Id || l.B == s.Id);
        double cent = topo != null ? topo.Centrality[s.Id] * 100.0 : 0.0;
        var tags = new List<string>();
        if (chokeSet.Contains(s.Id)) tags.Add("CHOKEPOINT");
        if (deadEndSet.Contains(s.Id)) tags.Add("DEAD END");
        if (s.Stars.Length > 1) tags.Add(s.Stars.Length == 2 ? "BINARY" : "TRINARY");
        if (s.ClusterId is int cid) tags.Add($"CLUSTER #{cid}");

        var res = s.Resources;
        string resLine = res != null
            ? $"Metals {res.Metals} · H2 {res.Hydrogen} · Rare {res.RareMinerals} · Bio {res.Organics}"
            : $"Ore index {s.Ore}/100";

        sysMeta.Text =
            (tags.Count > 0 ? string.Join(" · ", tags) + "\n" : "") +
            $"Coords ({s.X:F1}, {s.Y:F1}) · Routes {routes} · Hub {cent:F0}%\n" +
            resLine;

        var sb = new StringBuilder();
        for (int i = 0; i < s.Stars.Length; i++)
        {
            var st = s.Stars[i];
            sb.AppendLine($"★ {st.Type}  {st.MassSolar:F2}M☉  {st.TemperatureK}K  {st.LuminositySolar:F2}L☉  Rad {st.Radiation:F1}×");
        }
        if (s.Bodies is { Length: > 0 })
        {
            sb.AppendLine();
            foreach (var b in s.Bodies)
            {
                string hab = b.Habitability > 0 ? $" · Hab {(int)(b.Habitability * 100)}%" : "";
                string moons = b.Moons > 0 ? $" · {b.Moons}m" : "";
                sb.AppendLine($"#{b.Index} {b.Kind} @ {b.OrbitAu:F2} AU · {b.TemperatureK}K · {b.Atmosphere}{hab}{moons}");
                sb.AppendLine($"   M:{b.Deposits.Metals}  H:{b.Deposits.Hydrogen}  R:{b.Deposits.RareMinerals}  O:{b.Deposits.Organics}");
            }
        }
        else
        {
            sb.AppendLine($"\nPlanets (legacy count): {s.Planets}");
        }
        sysBodyList.Text = sb.ToString().TrimEnd();
        diagram?.SetSystem(s);
        if (mode == AppMode.Lab && rightPanel != null) rightPanel.Visible = true;
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (mode == AppMode.Observatory) { HandleObservatoryInput(e); return; }
        if (mode == AppMode.Voyage) { HandleVoyageInput(e); return; }
        if (mode == AppMode.Combat) { HandleCombatInput(e); return; }
        if (mode == AppMode.World) { HandleWorldInput(e); return; }
        if (mode == AppMode.Campaign) { HandleCampaignInput(e); return; }

        if (map == null) return;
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
                var s = map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position))!;
                if (Pos(s).DistanceTo(b.Position) > 14f) return;
                SelectSystem(s.Id);
                return;
            }
        }
        else return;
        QueueRedraw();
    }

    internal static Color StarColor(string type) => type switch
    {
        "O"  => new("9bb8ff"),
        "B"  => new("b5d0ff"),
        "A"  => new("dce8ff"),
        "F"  => new("f6f4e8"),
        "G"  => new("ffe7a3"),
        "K"  => new("ffbd73"),
        "M"  => new("ff8a6b"),
        "WD" => new("c9f6ff"),
        "NS" => new("c79dff"),
        "BH" => new("ff9e5e"),
        _    => new("e5efff")
    };

    public override void _Draw()
    {
        if (mode == AppMode.Observatory) { DrawObservatory(); return; }
        if (mode == AppMode.Voyage) { DrawVoyage(); return; }
        if (mode == AppMode.Combat) { DrawCombat(); return; }
        if (mode == AppMode.World) { DrawWorld(); return; }
        if (mode == AppMode.Campaign) { DrawCampaign(); return; }

        if (map == null) return;
        string ov = Overlays[Math.Clamp(overlay.Selected, 0, Overlays.Length - 1)];

        if (ov == "Density")
        {
            const int bins = 24;
            int[,] counts = new int[bins, bins];
            int maxCount = 1;
            double r = map.Settings.Radius;
            foreach (var s in map.Systems)
            {
                int bx = Math.Clamp((int)((s.X + r) / (2 * r) * bins), 0, bins - 1);
                int by = Math.Clamp((int)((s.Y + r) / (2 * r) * bins), 0, bins - 1);
                int c = ++counts[bx, by];
                if (c > maxCount) maxCount = c;
            }
            double step = 2 * r / bins;
            float cellPx = (float)step * ScaleFactor;
            for (int bx = 0; bx < bins; bx++)
                for (int by = 0; by < bins; by++)
                {
                    if (counts[bx, by] == 0) continue;
                    float t = counts[bx, by] / (float)maxCount;
                    DrawRect(new Rect2(Pos(-r + bx * step, -r + by * step), new Vector2(cellPx, cellPx)),
                        new Color(mint, 0.04f + 0.24f * t));
                }
        }

        if (showRegions.ButtonPressed)
        {
            DrawArc(Pos(0, 0), WorldRadius * ScaleFactor, 0, MathF.Tau, 96, new Color(dim, .22f), 1f, true);
            foreach (var c in map.Clusters)
            {
                var p = Pos(c.X, c.Y);
                float cr = (float)c.Radius * ScaleFactor;
                DrawCircle(p, cr, new Color(mint, .05f));
                DrawArc(p, cr, 0, MathF.Tau, 48, new Color(mint, .45f), 1.2f, true);
            }
            foreach (var v in map.Voids)
            {
                var p = Pos(v.X, v.Y);
                float vr = (float)v.Radius * ScaleFactor;
                DrawCircle(p, vr, new Color(coral, .06f));
                DrawArc(p, vr, 0, MathF.Tau, 48, new Color(coral, .55f), 1.2f, true);
            }
        }

        if (showLanes.ButtonPressed)
        {
            for (int idx = 0; idx < map.Lanes.Length; idx++)
            {
                var e = map.Lanes[idx];
                bool active = e.A == selected || e.B == selected;
                bool isBridge = ov == "Topology" && bridgeSet.Contains(idx);
                Color col = active ? mint : isBridge ? amber : e.Kind switch
                {
                    "gate" => new("4a89bd"),
                    "local" => new("367d6e"),
                    "jump" => new("5c4a82"),
                    _ => new("294160")
                };
                float width = active || isBridge ? 2.0f : e.Kind == "gate" ? 1.3f : 1.0f;
                DrawLine(Pos(map.Systems[e.A]), Pos(map.Systems[e.B]), col, width, true);
            }
        }

        float baseR = Math.Clamp(45f / MathF.Sqrt(map.Systems.Length) * MathF.Sqrt(zoom), 1.3f, 5f);
        foreach (var s in map.Systems)
        {
            Vector2 p = Pos(s);
            if (p.X < LeftWidth - 10 || p.X > Size.X - ActiveRightWidth + 10 || !GetViewportRect().HasPoint(p)) continue;

            if (ov is "Metals" or "Hydrogen" or "Rare minerals" or "Organics" && s.Resources != null)
            {
                (float val, Color oc) = ov switch
                {
                    "Metals" => (s.Resources.Metals / 100f, amber),
                    "Hydrogen" => (s.Resources.Hydrogen / 100f, cyan),
                    "Rare minerals" => (s.Resources.RareMinerals / 100f, violet),
                    _ => (s.Resources.Organics / 100f, emerald)
                };
                if (val > 0.08f)
                    DrawCircle(p, baseR * (2.5f + 5.5f * val), new Color(oc, 0.06f + 0.34f * val));
            }
            else if (ov == "Centrality" && topo != null)
            {
                float cVal = (float)topo.Centrality[s.Id];
                if (cVal > 0.15f)
                    DrawCircle(p, baseR * (2.5f + 6f * cVal), new Color(amber, 0.08f + 0.35f * cVal));
            }
            else if (ov == "Topology")
            {
                if (chokeSet.Contains(s.Id))
                    DrawArc(p, baseR + 4.5f, 0, MathF.Tau, 20, coral, 1.4f, true);
                else if (deadEndSet.Contains(s.Id))
                    DrawArc(p, baseR + 3.5f, 0, MathF.Tau, 16, new Color("66c2ff"), 1.2f, true);
            }

            Color c = StarColor(s.Stars[0].Type);
            DrawCircle(p, baseR * 2.2f, new Color(c, .13f));
            if (s.Stars[0].Type == "BH")
            {
                DrawArc(p, baseR * 1.4f, 0, MathF.Tau, 20, c, 1.4f, true);
                DrawCircle(p, baseR * 0.9f, new Color("080d17"));
            }
            else
            {
                DrawCircle(p, baseR, c);
            }
            if (s.Id == selected) DrawArc(p, 11, 0, MathF.Tau, 36, mint, 2, true);
        }

        if (ov == "Centrality" && topo != null)
        {
            foreach (var hub in topo.Summary.TopHubs)
            {
                var hp = Pos(map.Systems[hub.SystemId]);
                if (hp.X > LeftWidth && hp.X < Size.X - ActiveRightWidth)
                    DrawString(ThemeDB.FallbackFont, hp + new Vector2(8, -6), hub.Name, fontSize: 12, modulate: amber);
            }
        }

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"SEED {map.Settings.Seed}  /  {map.Settings.Shape.ToUpperInvariant()}  /  {map.Settings.Routing.ToUpperInvariant()}  /  {map.Systems.Length:N0} SYS  /  {map.Lanes.Length:N0} LANES",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "Wheel zoom  ·  Right-drag pan  ·  Left-click system to inspect",
            fontSize: 12, modulate: dim);
    }

    sealed partial class SystemDiagram : Control
    {
        StarSystem? sys;
        public void SetSystem(StarSystem s) { sys = s; QueueRedraw(); }

        public override void _Draw()
        {
            var rect = new Rect2(Vector2.Zero, Size);
            DrawRect(rect, new Color("0a1322"));
            DrawRect(rect, new Color("253b59"), filled: false, width: 1f);
            if (sys == null) return;

            Vector2 center = Size / 2f;
            float maxR = Math.Min(Size.X, Size.Y) * 0.45f;
            double totalLum = Math.Max(0.001, sys.Stars.Sum(st => st.LuminositySolar));
            double hzInner = 0.72 * Math.Sqrt(totalLum);
            double hzOuter = 1.45 * Math.Sqrt(totalLum);

            var bodies = sys.Bodies ?? [];
            double maxAu = bodies.Length > 0 ? Math.Max(bodies[^1].OrbitAu, hzOuter * 1.2) : Math.Max(2.0, hzOuter * 1.4);
            float MapAu(double au) => 16f + (maxR - 16f) * (float)(Math.Log(1.0 + au * 3.0) / Math.Log(1.0 + maxAu * 3.0));

            if (sys.Stars[0].Type != "BH")
            {
                float rIn = MapAu(hzInner);
                float rOut = MapAu(hzOuter);
                float mid = (rIn + rOut) * 0.5f;
                float thick = Math.Max(2f, rOut - rIn);
                DrawArc(center, mid, 0, MathF.Tau, 48, new Color("4be38a", 0.14f), thick, true);
            }

            for (int i = 0; i < sys.Stars.Length; i++)
            {
                var st = sys.Stars[i];
                Vector2 offset = i == 0 ? Vector2.Zero : new Vector2(i == 1 ? 8f : -7f, i == 1 ? -5f : 6f);
                float sr = i == 0 ? 6.5f : 3.5f;
                Color sc = StarColor(st.Type);
                DrawCircle(center + offset, sr * 1.9f, new Color(sc, 0.2f));
                DrawCircle(center + offset, sr, sc);
            }

            foreach (var b in bodies)
            {
                float r = MapAu(b.OrbitAu);
                if (b.Kind == "belt")
                {
                    DrawArc(center, r, 0, MathF.Tau, 40, new Color("8da0b8", 0.35f), 2.5f, true);
                    continue;
                }
                DrawArc(center, r, 0, MathF.Tau, 48, new Color("2a415e", 0.6f), 1f, true);
                float angle = (float)((sys.Id * 1.7 + b.Index * 2.399963) % MathF.Tau);
                Vector2 bp = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * r;
                Color bc = b.Kind switch
                {
                    "molten" => new("ff7347"),
                    "rocky" => new("c4a882"),
                    "temperate" => new("5be0a0"),
                    "gas" => new("e8b878"),
                    "ice" => new("9be0ff"),
                    "rogue" => new("a28cff"),
                    _ => new("cfd9e8")
                };
                float br = b.Kind == "gas" ? 4.8f : b.Kind == "temperate" ? 3.6f : 2.8f;
                DrawCircle(bp, br, bc);
                for (int m = 0; m < Math.Min(b.Moons, 4); m++)
                {
                    float ma = angle + 0.8f + m * 1.5f;
                    DrawCircle(bp + new Vector2(MathF.Cos(ma), MathF.Sin(ma)) * (br + 2.8f), 1.0f, new Color("d6e2f0"));
                }
            }
        }
    }
}

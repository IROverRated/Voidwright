using Godot;
using Voidwright;
using System.Globalization;

public partial class Atlas : Node2D
{
    const float PanelWidth = 248f;
    readonly OptionButton preset = new(), shape = new();
    readonly LineEdit seed = new(), count = new(), spacing = new(), radius = new(),
        arms = new(), armWidth = new(), curvature = new(), coreFrac = new(), interArm = new(),
        clusters = new(), clusterFrac = new(), clusterRad = new(), voids = new(), voidRad = new();
    readonly CheckBox showLanes = new() { Text = "Show lanes", ButtonPressed = true };
    readonly CheckBox showRegions = new() { Text = "Show regions", ButtonPressed = true };
    readonly CheckBox showDensity = new() { Text = "Density overlay", ButtonPressed = false };
    readonly Label info = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Color mint = new("65e0c2"), pale = new("e5efff"), dim = new("94aac6"), coral = new("ff7a7a");
    ColorRect? panel;
    ScrollContainer? scroll;
    FileDialog? loadDialog, saveDialog;
    Map? map;
    int selected = -1;
    Vector2 pan;
    float zoom = 1;

    Vector2 Size => GetViewportRect().Size;
    Vector2 Center => new((Size.X + PanelWidth) / 2f, Size.Y / 2f);
    float WorldRadius => (float)(map?.Settings.Radius ?? 1000.0);
    float ScaleFactor => Math.Max(0.0001f, Math.Min(Size.X - PanelWidth - 36f, Size.Y - 120f) / (2f * WorldRadius) * zoom);
    Vector2 Pos(double x, double y) => Center + pan + new Vector2((float)x, (float)y) * ScaleFactor;
    Vector2 Pos(StarSystem s) => Pos(s.X, s.Y);

    public override void _Ready()
    {
        GetWindow().MinSize = new Vector2I(960, 700);
        panel = new ColorRect { Color = new("101d31"), Size = new(PanelWidth, Size.Y) };
        panel.Theme = new Theme { DefaultFontSize = 12 };
        AddChild(panel);
        scroll = new ScrollContainer
        {
            Position = new(12, 12),
            Size = new(PanelWidth - 24, Math.Max(100, Size.Y - 24)),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        panel.AddChild(scroll);
        var ui = new VBoxContainer { CustomMinimumSize = new(PanelWidth - 36, 0) };
        ui.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(ui);

        void Title(string text, int size, Color c)
        {
            var label = new Label { Text = text };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", c);
            ui.AddChild(label);
        }
        void Field(string name, Control control)
        {
            var row = new HBoxContainer();
            ui.AddChild(row);
            row.AddChild(new Label { Text = name, CustomMinimumSize = new(82, 0) });
            control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            control.CustomMinimumSize = new(0, 22);
            row.AddChild(control);
        }
        void ActionButton(string name, Action f)
        {
            var button = new Button { Text = name, CustomMinimumSize = new(0, 24) };
            button.Pressed += f;
            ui.AddChild(button);
        }

        Title("VOIDWRIGHT", 20, pale);
        Title("GALAXY LAB  /  02", 11, mint);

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

        Field("Preset", preset);
        Field("Seed", seed);
        Field("Systems", count);
        Field("Shape", shape);
        Field("Spacing", spacing);
        Field("Radius", radius);
        Field("Arms", arms);
        Field("Arm width", armWidth);
        Field("Curvature", curvature);
        Field("Core frac", coreFrac);
        Field("Inter-arm", interArm);
        Field("Clusters", clusters);
        Field("Cluster frac", clusterFrac);
        Field("Cluster rad", clusterRad);
        Field("Voids", voids);
        Field("Void rad", voidRad);

        ActionButton("Generate", Generate);
        ActionButton("Random seed", () => { seed.Text = Random.Shared.Next().ToString(); Generate(); });
        ActionButton("Fit galaxy", Fit);

        showLanes.Toggled += _ => QueueRedraw();
        showRegions.Toggled += _ => QueueRedraw();
        showDensity.Toggled += _ => QueueRedraw();
        ui.AddChild(showLanes);
        ui.AddChild(showRegions);
        ui.AddChild(showDensity);

        var ioRow = new HBoxContainer();
        ui.AddChild(ioRow);
        var loadBtn = new Button { Text = "Load JSON", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var saveBtn = new Button { Text = "Save JSON", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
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

        Title("INSPECTOR", 14, mint);
        ui.AddChild(info);

        ApplySettings(new Settings());
        GetViewport().SizeChanged += OnResize;
        Generate();

        if (OS.GetCmdlineUserArgs().Contains("--smoke"))
        {
            if (map == null) throw new Exception("Generation failed");
            Checks.Validate(map);
            GD.Print($"Atlas OK {map.Systems.Length} stars / {map.Lanes.Length} lanes");
        }
    }

    void OnResize()
    {
        if (panel != null) panel.Size = new(PanelWidth, Size.Y);
        if (scroll != null) scroll.Size = new(PanelWidth - 24, Math.Max(100, Size.Y - 24));
        QueueRedraw();
    }

    void ApplySettings(Settings s)
    {
        seed.Text = s.Seed.ToString(CultureInfo.InvariantCulture);
        count.Text = s.Systems.ToString(CultureInfo.InvariantCulture);
        int shapeIdx = Array.IndexOf(Settings.Shapes, s.Shape);
        shape.Selected = shapeIdx >= 0 ? shapeIdx : 0;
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
            VoidRadius: Real(voidRad)
        );
    }

    void Fit() { pan = Vector2.Zero; zoom = 1; QueueRedraw(); }

    void Generate()
    {
        try
        {
            map = Generator.Create(ReadSettings());
            selected = -1;
            info.Text = "Select a star to inspect its properties.";
            Fit();
        }
        catch (Exception e) { info.Text = e.Message; }
    }

    void LoadSnapshot(string path)
    {
        try
        {
            map = Snapshots.Load(path);
            ApplySettings(map.Settings);
            preset.Selected = 0;
            selected = -1;
            info.Text = $"Loaded {System.IO.Path.GetFileName(path)} (v{map.Version}).";
            Fit();
        }
        catch (Exception e) { info.Text = $"Load failed: {e.Message}"; }
    }

    void SaveSnapshot(string path)
    {
        if (map == null) return;
        try
        {
            Snapshots.Save(map, path);
            info.Text = $"Saved {System.IO.Path.GetFileName(path)}.";
        }
        catch (Exception e) { info.Text = $"Save failed: {e.Message}"; }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (map == null) return;
        if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right)) pan += m.Relative;
        else if (e is InputEventMouseButton b && b.Pressed)
        {
            if (b.Position.X < PanelWidth) return;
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
                selected = s.Id;
                string starsText = string.Join("+", s.Stars.Select(st => st.Type));
                string clusterText = s.ClusterId is int cid ? $"Cluster #{cid}" : "None";
                int routes = map.Lanes.Count(l => l.A == s.Id || l.B == s.Id);
                info.Text = $"VW-{s.Id:D5}  /  Class {starsText}\nPlanets   {s.Planets}\nOre index   {s.Ore}/100\nRoutes   {routes}\nCluster   {clusterText}\nX {s.X:F1}    Y {s.Y:F1}";
            }
        }
        else return;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (map == null) return;

        if (showDensity.ButtonPressed)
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
                    var topLeft = Pos(-r + bx * step, -r + by * step);
                    DrawRect(new Rect2(topLeft, new Vector2(cellPx, cellPx)), new Color(mint, 0.04f + 0.24f * t));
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
            foreach (var e in map.Lanes)
            {
                bool active = e.A == selected || e.B == selected;
                DrawLine(Pos(map.Systems[e.A]), Pos(map.Systems[e.B]), active ? mint : new Color("294160"), active ? 2 : 1, true);
            }
        }

        foreach (var s in map.Systems)
        {
            Vector2 p = Pos(s);
            if (p.X < PanelWidth - 10 || !GetViewportRect().HasPoint(p)) continue;
            Color c = s.Stars[0].Type switch { "M" => new("ff997a"), "K" => new("ffcb85"), "A" => new("95ceff"), _ => pale };
            float r = Math.Clamp(45f / MathF.Sqrt(map.Systems.Length) * MathF.Sqrt(zoom), 1.3f, 5f);
            DrawCircle(p, r * 2.3f, new Color(c, .13f));
            DrawCircle(p, r, c);
            if (s.Id == selected) DrawArc(p, 11, 0, Mathf.Tau, 36, mint, 2, true);
        }

        DrawString(ThemeDB.FallbackFont, new(PanelWidth + 24, 34),
            $"SEED {map.Settings.Seed}   /   {map.Settings.Shape.ToUpperInvariant()}   /   {map.Systems.Length:N0} SYSTEMS   /   {map.Lanes.Length:N0} LANES   /   {map.Clusters.Length} CLUSTERS   /   {map.Voids.Length} VOIDS",
            fontSize: 15, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(PanelWidth + 24, Size.Y - 22),
            "Wheel to zoom   ·   Right-drag to pan   ·   Click a star to inspect",
            fontSize: 15, modulate: dim);
    }
}

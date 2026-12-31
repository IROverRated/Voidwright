using Godot;

/// <summary>
/// Centered dark-glass system menu opened with <c>ESC</c> (or the Command
/// Bar menu button). Pure presentation: all actions are delegated through
/// the <c>On*</c> callbacks wired by <see cref="Atlas"/>. Every control is
/// parented via <c>AddChild</c> in the constructor so no orphaned
/// <see cref="Object"/> instances leak in headless smoke mode.
/// </summary>
public sealed partial class PauseMenu : PanelContainer
{
    public Action? OnResume;
    public Action? OnSave;
    public Action? OnLoad;
    public Action? OnNewUniverse;
    public Action? OnReturnToTitle;

    readonly Label _status;
    readonly PanelContainer _controlsBox;

    public PauseMenu()
    {
        Visible = false;
        MouseFilter = Control.MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(360, 0);

        var style = UiTheme.MakeBox(
            new Color(0.051f, 0.090f, 0.161f, 0.96f),
            UiTheme.BorderAccent, borderWidth: 2, radius: 8, padH: 18, padV: 16);
        style.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        style.ShadowSize = 18;
        AddThemeStyleboxOverride("panel", style);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        root.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        AddChild(root);

        var title = new Label { Text = "VOIDWRIGHT", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
        root.AddChild(title);

        var subtitle = new Label { Text = "SYSTEM MENU", HorizontalAlignment = HorizontalAlignment.Center };
        subtitle.AddThemeFontSizeOverride("font_size", 11);
        subtitle.AddThemeColorOverride("font_color", UiTheme.TextMuted);
        root.AddChild(subtitle);

        var sep = new HSeparator();
        root.AddChild(sep);

        var resumeBtn = MakeButton("Resume");
        resumeBtn.Pressed += () => { Visible = false; OnResume?.Invoke(); };
        root.AddChild(resumeBtn);

        var saveBtn = MakeButton("Save Campaign");
        saveBtn.Pressed += () => { SetStatus("Saving campaign…"); OnSave?.Invoke(); };
        root.AddChild(saveBtn);

        var loadBtn = MakeButton("Load Campaign");
        loadBtn.Pressed += () => { SetStatus("Loading campaign…"); OnLoad?.Invoke(); };
        root.AddChild(loadBtn);

        var newBtn = MakeButton("New Universe");
        newBtn.Pressed += () => { Visible = false; OnNewUniverse?.Invoke(); };
        root.AddChild(newBtn);

        var controlsBox = new PanelContainer { Visible = false };
        _controlsBox = controlsBox;
        controlsBox.AddThemeStyleboxOverride("panel",
            UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 8));
        var controlsBtn = MakeButton("Controls & Hotkeys");
        controlsBtn.Pressed += () => controlsBox.Visible = !controlsBox.Visible;
        root.AddChild(controlsBtn);

        var controls = new VBoxContainer();
        controls.AddThemeConstantOverride("separation", 3);
        controlsBox.AddChild(controls);
        foreach (string line in new[]
        {
            "GALAXY & MENUS",
            "I — Galaxy Intel & Codex",
            "L — Fleet Composition",
            "O — Ship Fittings",
            "C — Cargo & Manifest",
            "D — Station Services",
            "[ / ] — Cycle Modal Tabs",
            "M — Galaxy/System Layer",
            "F — Center on Ship",
            "E — Dock / Undock",
            "Esc — Close / Pause Menu",
            "COMBAT",
            "WASD — Fly",
            "E / Shift — Manual Fire",
            "G — Autofire",
            "T / Left-Click — Lock Target",
            "Right-Click — Focus Target / Tactical Rally",
            "F1–F4 / Click Slot — Hold-Fire",
            "Z / Click Shield — Shield Focus",
            "R — Call QRF",
            "B — Battle Scorecard",
            "N — Range Rings Overlay",
            "[ / ] — Combat Speed (0.5×–1.5×)",
            "Middle-Drag / C — Free Cam / Follow",
            "Tab — Switch Ship",
            "V — Vent",
            "X — Shields",
            "F — System",
            "1–6 — Fleet Orders",
            "Space — Tactical Pause",
            "Wheel — Zoom",
        })
        {
            var lbl = new Label { Text = line };
            lbl.AddThemeFontSizeOverride("font_size", 11);
            lbl.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
            controls.AddChild(lbl);
        }
        root.AddChild(controlsBox);

        var titleBtn = MakeButton("Return to Title");
        titleBtn.Pressed += () => { Visible = false; OnReturnToTitle?.Invoke(); };
        root.AddChild(titleBtn);

        var quitBtn = MakeButton("Quit to Desktop");
        quitBtn.Pressed += () => GetTree().Quit();
        root.AddChild(quitBtn);

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        root.AddChild(spacer);

        _status = new Label
        {
            Text = "Game paused — system menu open.",
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _status.AddThemeFontSizeOverride("font_size", 11);
        _status.AddThemeColorOverride("font_color", UiTheme.TextMuted);
        root.AddChild(_status);
    }

    static Button MakeButton(string text)
    {
        return new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 32),
            FocusMode = Control.FocusModeEnum.None,
        };
    }

    /// <summary>Centres the menu on the viewport, keeping it on-screen.</summary>
    public void Layout(Vector2 viewportSize)
    {
        float w = Math.Min(360f, Math.Max(280f, viewportSize.X - 32f));
        float h = Math.Min(600f, Math.Max(240f, viewportSize.Y - 32f));
        Size = new Vector2(w, h);
        Position = new Vector2((viewportSize.X - w) / 2f, (viewportSize.Y - h) / 2f);
    }

    public void SetStatus(string text) => _status.Text = text;
}

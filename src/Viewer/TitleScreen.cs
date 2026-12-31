using Godot;

/// <summary>
/// Visual Slice 23: atmospheric title / main-menu landing overlay.
/// Floats over the live animated galaxy backdrop: a subtle full-rect
/// vignette plus a centred dark-glass card. Pure presentation — mode
/// switches are delegated through the <c>On*</c> callbacks wired by
/// <see cref="Atlas"/>. Every control is parented via <c>AddChild</c>
/// in the constructor so headless smoke mode leaks nothing.
/// </summary>
public sealed partial class TitleScreen : Control
{
    public Action? OnPlayCampaign;
    public Action? OnCombatSkirmish;
    public Action? OnEconomyObservatory;
    public Action? OnGalaxyLab;

    ColorRect vignette;
    CenterContainer center;

    public override void _Ready()
    {
        Layout(GetViewportRect().Size);
        GetViewport().SizeChanged += OnResize;
    }

    void OnResize() => Layout(GetViewportRect().Size);

    /// <summary>Procedural starfield + nebula glow drawn behind the
    /// vignette and card, plus subtle cyan corner brackets framing the
    /// viewport. Deterministic hash-based, so it is stable per size.</summary>
    public override void _Draw()
    {
        if (Size.X <= 0f || Size.Y <= 0f) return;
        // Nebula glows (indigo / teal / rose), soft concentric falloff.
        var glows = new[]
        {
            (new Vector2(Size.X * 0.18f, Size.Y * 0.22f), 300f, new Color(0.23f, 0.20f, 0.55f)),
            (new Vector2(Size.X * 0.85f, Size.Y * 0.30f), 260f, new Color(0.15f, 0.45f, 0.45f)),
            (new Vector2(Size.X * 0.70f, Size.Y * 0.85f), 280f, new Color(0.55f, 0.25f, 0.35f)),
        };
        foreach (var (pos, radius, tint) in glows)
        {
            DrawCircle(pos, radius, new Color(tint, 0.035f));
            DrawCircle(pos, radius * 0.55f, new Color(tint, 0.05f));
        }
        // Deterministic starfield: 12px grid, hash-gated density.
        for (int gx = 0; gx < (int)(Size.X / 12f) + 1; gx++)
        for (int gy = 0; gy < (int)(Size.Y / 12f) + 1; gy++)
        {
            uint h = unchecked((uint)(gx * 374761393 + gy * 668265263 + 42));
            h ^= h >> 13; h *= 1274126177u; h ^= h >> 16;
            if (h % 100u >= 34u) continue; // ~1/3 of cells hold a star
            float fx = ((h >> 8) & 0xFFu) / 255f * 12f;
            float fy = ((h >> 16) & 0xFFu) / 255f * 12f;
            float alpha = 0.25f + ((h >> 24) & 0xFFu) / 255f * 0.45f;
            DrawCircle(new Vector2(gx * 12f + fx, gy * 12f + fy), 1.1f, new Color(0.85f, 0.88f, 0.95f, alpha));
        }
        // Cyan corner brackets, inset from the viewport edges.
        const float inset = 18f, len = 36f, width = 2f;
        var bracket = new Color(UiTheme.BorderAccent, 0.65f);
        DrawLine(new Vector2(inset, inset), new Vector2(inset + len, inset), bracket, width, true);
        DrawLine(new Vector2(inset, inset), new Vector2(inset, inset + len), bracket, width, true);
        DrawLine(new Vector2(Size.X - inset - len, inset), new Vector2(Size.X - inset, inset), bracket, width, true);
        DrawLine(new Vector2(Size.X - inset, inset), new Vector2(Size.X - inset, inset + len), bracket, width, true);
        DrawLine(new Vector2(inset, Size.Y - inset - len), new Vector2(inset, Size.Y - inset), bracket, width, true);
        DrawLine(new Vector2(inset, Size.Y - inset), new Vector2(inset + len, Size.Y - inset), bracket, width, true);
        DrawLine(new Vector2(Size.X - inset, Size.Y - inset - len), new Vector2(Size.X - inset, Size.Y - inset), bracket, width, true);
        DrawLine(new Vector2(Size.X - inset - len, Size.Y - inset), new Vector2(Size.X - inset, Size.Y - inset), bracket, width, true);
    }

    /// <summary>Fill the whole viewport. The parent (<see cref="Atlas"/>) is
    /// a Node2D, not a Control, so FullRect anchors do nothing — size and
    /// position must be set explicitly, and the CenterContainer must be
    /// sized too or the card stays at the top-left corner.</summary>
    public void Layout(Vector2 viewSize)
    {
        Position = Vector2.Zero;
        Size = viewSize;
        QueueRedraw();
        if (vignette != null)
        {
            vignette.Position = Vector2.Zero;
            vignette.Size = viewSize;
        }
        if (center != null)
        {
            center.Position = Vector2.Zero;
            center.Size = viewSize;
        }
    }

    public TitleScreen()
    {
        // No FullRect anchors: the parent is a Node2D, so anchors do
        // nothing and conflict with the explicit Position/Size in Layout().
        MouseFilter = MouseFilterEnum.Stop;

        vignette = new ColorRect
        {
            Color = new Color(0.02f, 0.04f, 0.08f, 0.55f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(vignette);

        center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(420, 0) };
        var cardStyle = UiTheme.MakeBox(
            new Color(0.051f, 0.090f, 0.161f, 0.92f),
            UiTheme.BorderAccent, borderWidth: 2, radius: 10, padH: 28, padV: 24);
        cardStyle.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        cardStyle.ShadowSize = 24;
        card.AddThemeStyleboxOverride("panel", cardStyle);
        center.AddChild(card);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        card.AddChild(root);

        var title = new Label
        {
            Text = "V O I D W R I G H T",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
        var accent = new ColorRect { Color = UiTheme.BorderAccent, CustomMinimumSize = new Vector2(0, 2) };
        root.AddChild(accent);
        root.AddChild(title);

        var tagline = new Label
        {
            Text = "LIVING GALAXY · TACTICAL COMMAND",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        tagline.AddThemeFontSizeOverride("font_size", 11);
        tagline.AddThemeColorOverride("font_color", UiTheme.TextMuted);
        root.AddChild(tagline);

        var emblems = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        emblems.AddThemeConstantOverride("separation", 16);
        root.AddChild(emblems);
        foreach (string name in new[] { "faction_core", "faction_rim", "faction_guild" })
        {
            if (SpriteBank.Get(name) is Texture2D tex)
            {
                emblems.AddChild(new TextureRect
                {
                    Texture = tex,
                    CustomMinimumSize = new Vector2(28, 28),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                    MouseFilter = MouseFilterEnum.Ignore,
                });
            }
            else
            {
                var placeholder = new PanelContainer { CustomMinimumSize = new Vector2(28, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                placeholder.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 14, 0, 0));
                emblems.AddChild(placeholder);
            }
        }

        var sep = new HSeparator();
        root.AddChild(sep);

        var playBtn = MakeButton("Play Campaign", primary: true);
        playBtn.Pressed += () => { Visible = false; OnPlayCampaign?.Invoke(); };
        root.AddChild(playBtn);

        var skirmishBtn = MakeButton("Combat Skirmish");
        skirmishBtn.Pressed += () => OnCombatSkirmish?.Invoke();
        root.AddChild(skirmishBtn);

        var obsBtn = MakeButton("Economy Observatory");
        obsBtn.Pressed += () => { Visible = false; OnEconomyObservatory?.Invoke(); };
        root.AddChild(obsBtn);

        var labBtn = MakeButton("Galaxy Lab");
        labBtn.Pressed += () => { Visible = false; OnGalaxyLab?.Invoke(); };
        root.AddChild(labBtn);

        var quitBtn = MakeButton("Quit");
        quitBtn.Pressed += () => GetTree().Quit();
        root.AddChild(quitBtn);

        var footer = new Label
        {
            Text = "Voidwright · Tactical Space Sim",
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        footer.AddThemeFontSizeOverride("font_size", 10);
        footer.AddThemeColorOverride("font_color", UiTheme.TextMuted);
        root.AddChild(footer);
    }

    static Button MakeButton(string text, bool primary = false)
    {
        var btn = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 36),
            FocusMode = Control.FocusModeEnum.None,
        };
        if (primary)
        {
            UiTheme.StyleAccentButton(btn, UiTheme.BorderAccent);
        }
        else
        {
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(0.082f, 0.145f, 0.243f, 0.92f), new Color(0.180f, 0.310f, 0.467f, 0.85f), 1, 4, 8, 4));
            btn.AddThemeStyleboxOverride("hover", UiTheme.MakeBox(new Color(0.114f, 0.208f, 0.345f, 0.98f), UiTheme.BorderAccent, 1, 4, 8, 4));
            btn.AddThemeStyleboxOverride("pressed", UiTheme.MakeBox(new Color(0.055f, 0.106f, 0.184f, 1.0f), UiTheme.MintAccent, 1, 4, 8, 4));
            btn.AddThemeStyleboxOverride("focus", UiTheme.MakeBox(new Color(0.114f, 0.208f, 0.345f, 0.98f), UiTheme.BorderAccent, 1, 4, 8, 4));
            btn.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", UiTheme.MintAccent);
        }
        return btn;
    }
}

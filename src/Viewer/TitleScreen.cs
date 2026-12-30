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

    public TitleScreen()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;

        var vignette = new ColorRect
        {
            Color = new Color(0.01f, 0.02f, 0.05f, 0.45f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        vignette.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(vignette);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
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
        skirmishBtn.Pressed += () => { Visible = false; OnCombatSkirmish?.Invoke(); };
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
            Text = "Voidwright · Prototype v0.4",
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

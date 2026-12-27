using Godot;

/// <summary>
/// Procedural dark naval-sci-fi UI Theme and reusable StyleBox/card helpers for Voidwright.
/// Zero external texture dependencies; works identically in gl_compatibility and headless smoke mode.
/// </summary>
public static class UiTheme
{
    public static readonly Color PanelBg = new(0.043f, 0.075f, 0.133f, 0.88f);
    public static readonly Color CardBg = new(0.063f, 0.110f, 0.192f, 0.82f);
    public static readonly Color BorderSubtle = new(0.145f, 0.255f, 0.392f, 0.75f);
    public static readonly Color BorderAccent = new(0.360f, 0.784f, 1.000f, 0.85f);
    public static readonly Color MintAccent = new(0.396f, 0.878f, 0.761f, 1.0f);
    public static readonly Color TextPrimary = new(0.900f, 0.941f, 1.000f, 1.0f);
    public static readonly Color TextMuted = new(0.580f, 0.667f, 0.776f, 1.0f);

    public static StyleBoxFlat MakeBox(
        Color bg,
        Color border,
        int borderWidth = 1,
        int radius = 5,
        int padH = 8,
        int padV = 5)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV,
            AntiAliasing = true
        };
        return sb;
    }

    public static StyleBoxFlat MakeSidebarStyle(bool isLeft)
    {
        var sb = new StyleBoxFlat
        {
            BgColor = PanelBg,
            BorderColor = BorderSubtle,
            BorderWidthRight = isLeft ? 1 : 0,
            BorderWidthLeft = isLeft ? 0 : 1,
            BorderWidthTop = 0,
            BorderWidthBottom = 0,
            ShadowColor = new Color(0f, 0f, 0f, 0.38f),
            ShadowSize = 10
        };
        return sb;
    }

    public static StyleBoxFlat MakeModalStyle()
    {
        var sb = MakeBox(new Color(0.051f, 0.090f, 0.161f, 0.96f), BorderAccent, borderWidth: 1, radius: 8, padH: 14, padV: 12);
        sb.ShadowColor = new Color(0f, 0f, 0f, 0.55f);
        sb.ShadowSize = 18;
        return sb;
    }

    public static Theme Create()
    {
        var theme = new Theme { DefaultFontSize = 11 };

        // Buttons
        var btnNormal = MakeBox(new Color(0.082f, 0.145f, 0.243f, 0.92f), new Color(0.180f, 0.310f, 0.467f, 0.85f), 1, 4, 8, 4);
        var btnHover = MakeBox(new Color(0.114f, 0.208f, 0.345f, 0.98f), BorderAccent, 1, 4, 8, 4);
        var btnPressed = MakeBox(new Color(0.055f, 0.106f, 0.184f, 1.0f), MintAccent, 1, 4, 8, 4);
        var btnDisabled = MakeBox(new Color(0.051f, 0.086f, 0.145f, 0.55f), new Color(0.12f, 0.18f, 0.26f, 0.45f), 1, 4, 8, 4);

        foreach (string type in new[] { "Button", "OptionButton" })
        {
            theme.SetStylebox("normal", type, btnNormal);
            theme.SetStylebox("hover", type, btnHover);
            theme.SetStylebox("pressed", type, btnPressed);
            theme.SetStylebox("disabled", type, btnDisabled);
            theme.SetStylebox("focus", type, btnHover);
            theme.SetColor("font_color", type, TextPrimary);
            theme.SetColor("font_hover_color", type, Colors.White);
            theme.SetColor("font_pressed_color", type, MintAccent);
            theme.SetColor("font_disabled_color", type, new Color(0.45f, 0.52f, 0.62f, 0.7f));
        }

        // LineEdit
        var editNormal = MakeBox(new Color(0.047f, 0.082f, 0.145f, 0.95f), BorderSubtle, 1, 4, 8, 4);
        var editFocus = MakeBox(new Color(0.059f, 0.106f, 0.184f, 1.0f), BorderAccent, 1, 4, 8, 4);
        theme.SetStylebox("normal", "LineEdit", editNormal);
        theme.SetStylebox("focus", "LineEdit", editFocus);
        theme.SetColor("font_color", "LineEdit", TextPrimary);

        // PopupMenu (for OptionButton dropdowns)
        var popPanel = MakeBox(new Color(0.055f, 0.098f, 0.173f, 0.98f), BorderSubtle, 1, 5, 4, 4);
        var popHover = MakeBox(new Color(0.122f, 0.227f, 0.376f, 0.95f), BorderAccent, 0, 3, 6, 3);
        theme.SetStylebox("panel", "PopupMenu", popPanel);
        theme.SetStylebox("hover", "PopupMenu", popHover);
        theme.SetColor("font_color", "PopupMenu", TextPrimary);
        theme.SetColor("font_hover_color", "PopupMenu", Colors.White);

        // Labels
        theme.SetColor("font_color", "Label", TextPrimary);

        // Slim dark scrollbar
        var scrollBg = MakeBox(new Color(0.03f, 0.05f, 0.09f, 0.45f), Colors.Transparent, 0, 3, 2, 2);
        var grabber = MakeBox(new Color(0.20f, 0.34f, 0.50f, 0.75f), Colors.Transparent, 0, 3, 2, 2);
        var grabberHover = MakeBox(new Color(0.32f, 0.56f, 0.78f, 0.95f), Colors.Transparent, 0, 3, 2, 2);
        theme.SetStylebox("scroll", "VScrollBar", scrollBg);
        theme.SetStylebox("grabber", "VScrollBar", grabber);
        theme.SetStylebox("grabber_highlight", "VScrollBar", grabberHover);
        theme.SetStylebox("grabber_pressed", "VScrollBar", grabberHover);

        // PanelContainer default card style
        theme.SetStylebox("panel", "PanelContainer", MakeBox(CardBg, BorderSubtle, 1, 5, 8, 6));

        return theme;
    }

    public static VBoxContainer AddCard(VBoxContainer parent, string title, Color titleColor, int separation = 4)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        parent.AddChild(card);

        var inner = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        inner.AddThemeConstantOverride("separation", separation);
        card.AddChild(inner);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        inner.AddChild(header);

        var bar = new ColorRect { Color = titleColor, CustomMinimumSize = new Vector2(3, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        header.AddChild(bar);

        var lbl = new Label { Text = title };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        lbl.AddThemeColorOverride("font_color", titleColor);
        header.AddChild(lbl);

        return inner;
    }

    public static void StyleAccentButton(Button btn, Color accent)
    {
        var normal = MakeBox(new Color(accent.R * 0.16f, accent.G * 0.16f, accent.B * 0.16f, 0.92f), new Color(accent.R, accent.G, accent.B, 0.65f), 1, 4, 8, 4);
        var hover = MakeBox(new Color(accent.R * 0.25f, accent.G * 0.25f, accent.B * 0.25f, 0.98f), accent, 1, 4, 8, 4);
        var pressed = MakeBox(new Color(accent.R * 0.12f, accent.G * 0.12f, accent.B * 0.12f, 1.0f), Colors.White, 1, 4, 8, 4);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeColorOverride("font_color", new Color(Mathf.Lerp(accent.R, 1f, 0.55f), Mathf.Lerp(accent.G, 1f, 0.55f), Mathf.Lerp(accent.B, 1f, 0.55f)));
    }
}

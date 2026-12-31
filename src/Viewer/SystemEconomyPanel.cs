using Godot;
using Voidwright.Economy;

/// <summary>
/// Right-hand System Viewer economy panel: sovereignty header plus one
/// card per station in the inspected system. Rebuilt from scratch on
/// every <see cref="Refresh"/> — all children are created fresh and
/// parented immediately, and stale children are RemoveChild + QueueFree'd,
/// so no unparented Godot objects are ever held.
/// </summary>
public sealed partial class SystemEconomyPanel : VBoxContainer
{
    static readonly Color Green = new("5de397");
    static readonly Color Amber = new("ffb347");
    static readonly Color Coral = new("ff7a7a");
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");

    public SystemEconomyPanel()
    {
        Visible = false;
        AddThemeConstantOverride("separation", 6);
    }

    public void Refresh(EconomyWorld? econ, int systemId)
    {
        foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        if (econ == null || systemId < 0 || systemId >= econ.Map.Systems.Length)
        {
            Visible = false;
            return;
        }
        Visible = true;

        var stations = econ.Stations.Where(s => s.SystemId == systemId).OrderBy(s => s.Id).ToList();
        BuildSovereigntyHeader(econ, systemId, stations);
        if (stations.Count == 0)
        {
            var empty = new Label { Text = "No stations in this system" };
            empty.AddThemeColorOverride("font_color", Muted);
            AddChild(empty);
            return;
        }
        bool anyHidden = false;
        foreach (var st in stations)
        {
            if (econ.Player != null && !PlayerActions.CanViewStationMarket(econ, st))
            {
                BuildCompactStationCard(econ, st);
                anyHidden = true;
            }
            else BuildStationCard(econ, st);
        }
        if (anyHidden)
        {
            var hint = new Label { Text = "Dock or unlock Faction Market Intel for live stock." };
            hint.AddThemeColorOverride("font_color", Muted);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            AddChild(hint);
        }
    }

    void BuildSovereigntyHeader(EconomyWorld econ, int systemId, List<Station> stations)
    {
        int ownerFactionId = Simulator.GetSystemOwnerFactionId(econ, systemId);
        var faction = econ.Factions.FirstOrDefault(f => f.Id == ownerFactionId);
        Color accent = FactionColor(econ, ownerFactionId);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, accent, borderWidth: 1, radius: 5, padH: 8, padV: 6));
        AddChild(card);
        var inner = new HBoxContainer();
        inner.AddThemeConstantOverride("separation", 6);
        card.AddChild(inner);

        string? emblem = SpriteBank.FactionEmblemName(ownerFactionId);
        Texture2D? tex = emblem != null ? SpriteBank.Get(emblem) : null;
        if (tex != null)
        {
            var icon = new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(20, 20),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            inner.AddChild(icon);
        }
        else
        {
            var bar = new ColorRect { Color = accent, CustomMinimumSize = new Vector2(3, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            inner.AddChild(bar);
        }

        var nameLbl = new Label { Text = faction?.Name ?? "Unclaimed Frontier", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nameLbl.AddThemeFontSizeOverride("font_size", 12);
        nameLbl.AddThemeColorOverride("font_color", Primary);
        inner.AddChild(nameLbl);

        int patrols = econ.Patrols.Count(p => p.CurrentSystemId == systemId);
        if (patrols > 0)
        {
            var pLbl = new Label { Text = $"Patrols: {patrols}" };
            pLbl.AddThemeColorOverride("font_color", Muted);
            inner.AddChild(pLbl);
        }
    }

    void BuildCompactStationCard(EconomyWorld econ, Station st)
    {
        int ownerFactionId = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].FactionId : 0;
        Color accent = FactionColor(econ, ownerFactionId);
        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var style = UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, borderWidth: 1, radius: 5, padH: 8, padV: 6);
        style.BorderWidthLeft = 3;
        style.BorderColor = accent;
        card.AddThemeStyleboxOverride("panel", style);
        AddChild(card);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        card.AddChild(row);
        Texture2D? tex = SpriteBank.Get(StationSpriteName(st.Role));
        if (tex != null)
        {
            row.AddChild(new TextureRect { Texture = tex, CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        }
        else row.AddChild(new ColorRect { Color = accent, CustomMinimumSize = new Vector2(20, 20), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        info.AddThemeConstantOverride("separation", 1);
        row.AddChild(info);
        var nameLbl = new Label
        {
            Text = st.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        nameLbl.AddThemeFontSizeOverride("font_size", 12);
        nameLbl.AddThemeColorOverride("font_color", Primary);
        info.AddChild(nameLbl);
        string ownerName = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].Name : "Unknown";
        var subLbl = new Label
        {
            Text = $"{st.Role} · {ownerName}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        subLbl.AddThemeFontSizeOverride("font_size", 11);
        subLbl.AddThemeColorOverride("font_color", Muted);
        info.AddChild(subLbl);
    }

    void BuildStationCard(EconomyWorld econ, Station st)
    {
        int ownerFactionId = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].FactionId : 0;
        Color accent = FactionColor(econ, ownerFactionId);

        var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var style = UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, borderWidth: 1, radius: 5, padH: 8, padV: 6);
        style.BorderWidthLeft = 3;
        style.BorderColor = accent;
        card.AddThemeStyleboxOverride("panel", style);
        AddChild(card);

        var inner = new VBoxContainer();
        inner.AddThemeConstantOverride("separation", 4);
        card.AddChild(inner);

        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        inner.AddChild(head);

        Texture2D? tex = SpriteBank.Get(StationSpriteName(st.Role));
        if (tex != null)
        {
            var icon = new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(28, 28),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            head.AddChild(icon);
        }
        else
        {
            var placeholder = new ColorRect { Color = accent, CustomMinimumSize = new Vector2(28, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            head.AddChild(placeholder);
        }

        var titleBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        titleBox.AddThemeConstantOverride("separation", 1);
        head.AddChild(titleBox);
        var nameLbl = new Label { Text = st.Name };
        nameLbl.AddThemeFontSizeOverride("font_size", 12);
        nameLbl.AddThemeColorOverride("font_color", Primary);
        titleBox.AddChild(nameLbl);
        var roleLbl = new Label { Text = st.Role };
        roleLbl.AddThemeColorOverride("font_color", Muted);
        titleBox.AddChild(roleLbl);

        if (st.RationingActive)
        {
            var badge = new Label { Text = "RATIONING" };
            badge.AddThemeFontSizeOverride("font_size", 10);
            badge.AddThemeColorOverride("font_color", Amber);
            badge.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Amber, 0.15f), Amber, 1, 3, 6, 2));
            badge.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(badge);
        }

        string ownerName = st.OwnerFirmId >= 0 && st.OwnerFirmId < econ.Firms.Count ? econ.Firms[st.OwnerFirmId].Name : "Unknown";
        var meta = new Label { Text = $"Owner: {ownerName}" + (st.Population > 0 ? $"  ·  Pop: {st.Population}" : "") };
        meta.AddThemeColorOverride("font_color", Muted);
        inner.AddChild(meta);

        foreach (var c in CommodityCatalog.All)
        {
            int cap = st.GetCapacity(c);
            if (cap <= 0) continue;
            inner.AddChild(BuildStockBar(st, c, st.GetStock(c), cap));
        }

        if (st.InstalledModules.Count > 0)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);
            inner.AddChild(row);
            foreach (var moduleId in st.InstalledModules)
            {
                SpriteBank.AddIcon(row, SpriteBank.StationModuleIconName(moduleId), 16);
                var badge = new Label { Text = $"[{ModuleBadge(moduleId)}]" };
                badge.AddThemeFontSizeOverride("font_size", 10);
                badge.AddThemeColorOverride("font_color", UiTheme.MintAccent);
                badge.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(UiTheme.MintAccent, 0.12f), UiTheme.MintAccent, 1, 3, 5, 2));
                row.AddChild(badge);
            }
        }
    }

    static Control BuildStockBar(Station st, Commodity c, int qty, int cap)
    {
        double ratio = cap > 0 ? (double)qty / cap : 0.0;
        Color fill = ratio > 0.5 ? Green : ratio >= 0.2 ? Amber : Coral;

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        SpriteBank.AddCommodityIcon(row, c, 16);
        var nameLbl = new Label { Text = c.ToString(), CustomMinimumSize = new Vector2(68, 0), ClipText = true };
        nameLbl.AddThemeColorOverride("font_color", Primary);
        row.AddChild(nameLbl);

        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = cap,
            Value = qty,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 10),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        bar.AddThemeStyleboxOverride("background", UiTheme.MakeBox(new Color(0.03f, 0.05f, 0.09f, 0.9f), UiTheme.BorderSubtle, 1, 3, 0, 0));
        bar.AddThemeStyleboxOverride("fill", UiTheme.MakeBox(fill, fill, 0, 3, 0, 0));
        row.AddChild(bar);

        var qtyLbl = new Label { Text = $"{qty}/{cap}" };
        qtyLbl.AddThemeColorOverride("font_color", Muted);
        row.AddChild(qtyLbl);
        return row;
    }

    static string StationSpriteName(string? role)
    {
        string r = (role ?? string.Empty).ToLowerInvariant();
        return r.Contains("mine") || r.Contains("extract") ? "station_mine"
            : r.Contains("fuel") ? "station_fuel_depot"
            : r.Contains("shipyard") || r.Contains("refin") ? "station_shipyard"
            : "station_hub";
    }

    static string ModuleBadge(string moduleId) => moduleId.ToLowerInvariant() switch
    {
        "storage_bay" => "STORAGE",
        "production_wing" => "PROD",
        "solar_array" => "SOLAR",
        "defense_turret" => "TURRET",
        _ => moduleId.ToUpperInvariant().Replace('_', ' ')
    };

    static Color FactionColor(EconomyWorld econ, int factionId)
    {
        var f = econ.Factions.FirstOrDefault(x => x.Id == factionId);
        return f?.Code switch
        {
            "CORE" => new("6fa8dc"),
            "RIM" => new("ff8a5c"),
            "GUILD" => new("5de397"),
            _ => factionId switch { 1 => new("6fa8dc"), 2 => new("ff8a5c"), 3 => new("5de397"), _ => new("c9a8ff") }
        };
    }
}

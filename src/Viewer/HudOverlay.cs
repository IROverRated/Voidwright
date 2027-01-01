using Godot;
using System;
using System.Collections.Generic;
using Voidwright.Economy;

/// <summary>Viewer modes for the top-center telemetry bar / comms feed.</summary>
public enum HudMode { Obs, Voyage, Campaign, Lab, Combat }

/// <summary>
/// Visual Slice 9: top-center sector telemetry bar and bottom-left
/// diegetic comms event feed.
///
/// Ownership rule: every <see cref="Control"/> is <c>AddChild</c>ed
/// immediately when created. Persistent chrome (the two panels and their
/// containers) is built once in the constructor; dynamic content (identity
/// row, pills, feed lines) is rebuilt fresh on every <see cref="Refresh"/>
/// with <c>RemoveChild</c> + <c>QueueFree</c> for the previous children,
/// so no unparented Godot objects are ever held.
/// </summary>
public sealed partial class HudOverlay : Control
{
    float _leftInset = 0f;
    float _rightInset = 0f;

    static readonly Color Gold = new("ffb347");
    static readonly Color Cyan = new("5cc8ff");
    static readonly Color Violet = new("b88cff");
    static readonly Color Emerald = new("5de397");
    static readonly Color Mint = new("65e0c2");

    static readonly HashSet<string> NotableKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "firm_expansion", "firm_auction", "firm_bailout",
        "diplomacy_embargo", "diplomacy_detente", "diplomacy_treaty",
        "galaxy_event", "patrol_built", "patrol_cleared_blockade",
        "system_claimed", "player_commission", "captain_level_up",
        "player_bought_escort", "player_hullmod_installed", "bounty_completed",
    };

    readonly PanelContainer _topBar = new();
    readonly HBoxContainer _topRow = new();
    readonly HBoxContainer _identity = new();
    readonly HBoxContainer _pills = new();
    readonly PanelContainer _feed = new();
    readonly VBoxContainer _feedBox = new();

    Vector2 _viewport;

    public HudOverlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;

        _topBar.AddThemeStyleboxOverride("panel",
            UiTheme.MakeBox(new Color(0.043f, 0.075f, 0.133f, 0.88f), UiTheme.BorderAccent, 1, 6, 10, 6));
        _topBar.MouseFilter = MouseFilterEnum.Ignore;
        _topRow.AddThemeConstantOverride("separation", 10);
        _topRow.MouseFilter = MouseFilterEnum.Ignore;
        _identity.AddThemeConstantOverride("separation", 6);
        _identity.MouseFilter = MouseFilterEnum.Ignore;
        _pills.AddThemeConstantOverride("separation", 6);
        _pills.MouseFilter = MouseFilterEnum.Ignore;
        _topRow.AddChild(_identity);
        _topRow.AddChild(_pills);
        _topBar.AddChild(_topRow);
        AddChild(_topBar);

        _feed.AddThemeStyleboxOverride("panel",
            UiTheme.MakeBox(new Color(0.043f, 0.075f, 0.133f, 0.72f), UiTheme.BorderSubtle, 1, 5, 10, 6));
        _feed.MouseFilter = MouseFilterEnum.Ignore;
        _feedBox.AddThemeConstantOverride("separation", 3);
        _feedBox.MouseFilter = MouseFilterEnum.Ignore;
        _feed.AddChild(_feedBox);
        AddChild(_feed);

        _topBar.Visible = false;
        _feed.Visible = false;
    }

    /// <summary>Repositions both panels for a viewport resize.</summary>
    public void Layout(Vector2 viewportSize, float leftInset = 0f, float rightInset = 0f)
    {
        _viewport = viewportSize;
        _leftInset = leftInset;
        _rightInset = rightInset;
        Position = Vector2.Zero;
        Size = viewportSize;
        // Re-centre strictly inside the playable canvas rect
        // [_leftInset .. viewportSize.X - _rightInset] at y = 8.
        _topBar.Position = new Vector2(CentredX(viewportSize, _topBar.Size.X), 8f);
        _feed.Position = new Vector2(_leftInset + 12f, Math.Max(0f, viewportSize.Y - _feed.Size.Y - 12f));
    }

    public void Refresh(EconomyWorld? world, int currentSystemId, HudMode mode, bool anyModalOpen, bool paused = false, int speedMultiplier = 1, float leftInset = 0f, float rightInset = 0f)
    {
        _leftInset = leftInset;
        _rightInset = rightInset;
        bool showBar = world != null && mode is not (HudMode.Lab or HudMode.Combat);
        _topBar.Visible = showBar;
        if (!showBar)
        {
            _feed.Visible = false;
            return;
        }

        ClearChildren(_identity);
        ClearChildren(_pills);
        BuildIdentity(world!, currentSystemId);
        if (mode == HudMode.Voyage)
        {
            // Local-view (InSystemLayer): pilot-focused top bar. Galaxy
            // telemetry pills are redundant with the bottom-left pilot HUD
            // (SPD/FUEL/CARGO), so show only system identity + map hint.
            AddPill("[M] Galaxy Map", Cyan);
        }
        else
        {
            if (world!.Player != null) BuildPlayerPills(world);
            else BuildObsPills(world);
            // Visual Slice 34: live sim-speed pill at the right end of the bar.
            // Amber when paused, cyan when running.
            AddPill(paused ? "PAUSED" : $"{Math.Max(1, speedMultiplier)}×", paused ? Gold : Cyan);
        }

        // Fit to content, then centre on the top edge between the side panels.
        _topBar.ResetSize();
        float avail = Math.Max(200f, _viewport.X - _leftInset - _rightInset - 32f);
        if (_topBar.Size.X > avail) _topBar.Size = new Vector2(avail, _topBar.Size.Y);
        _topBar.Position = new Vector2(CentredX(_viewport, _topBar.Size.X), 8f);

        RefreshFeed(world!, anyModalOpen);
    }

    float CentredX(Vector2 viewportSize, float width)
    {
        float left = _leftInset;
        float right = viewportSize.X - _rightInset;
        return left + Math.Max(0f, (right - left - width) / 2f);
    }

    void RefreshFeed(EconomyWorld world, bool anyModalOpen)
    {
        ClearChildren(_feedBox);
        if (anyModalOpen)
        {
            _feed.Visible = false;
            return;
        }
        var notable = new List<SimEvent>();
        for (int i = world.Events.Count - 1; i >= 0 && notable.Count < 3; i--)
            if (NotableKinds.Contains(world.Events[i].Kind)) notable.Add(world.Events[i]);
        if (notable.Count == 0)
        {
            _feed.Visible = false;
            return;
        }
        foreach (var ev in notable)
        {
            var (tag, color) = TagFor(ev.Kind);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 6);
            var tagLbl = new Label { Text = $"[{tag}]", MouseFilter = MouseFilterEnum.Ignore };
            tagLbl.AddThemeFontSizeOverride("font_size", 11);
            tagLbl.AddThemeColorOverride("font_color", color);
            row.AddChild(tagLbl);
            string detail = ev.Detail.Length > 110 ? ev.Detail[..110] + "…" : ev.Detail;
            var detailLbl = new Label { Text = detail, MouseFilter = MouseFilterEnum.Ignore };
            detailLbl.AddThemeFontSizeOverride("font_size", 11);
            detailLbl.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
            row.AddChild(detailLbl);
            _feedBox.AddChild(row);
        }
        _feed.Visible = true;
        _feed.ResetSize();
        _feed.Position = new Vector2(_leftInset + 12f, Math.Max(0f, _viewport.Y - _feed.Size.Y - 12f));
    }

    void BuildIdentity(EconomyWorld world, int currentSystemId)
    {
        string sysName = "Unknown";
        if (currentSystemId >= 0 && currentSystemId < world.Map.Systems.Length)
        {
            var sys = world.Map.Systems[currentSystemId];
            sysName = string.IsNullOrEmpty(sys.Name) ? $"VW-{sys.Id:D5}" : sys.Name;
        }
        int ownerId = currentSystemId >= 0 ? Simulator.GetSystemOwnerFactionId(world, currentSystemId) : 0;
        var faction = ownerId > 0 ? world.Factions.FirstOrDefault(f => f.Id == ownerId) : null;

        var emblemName = faction != null ? SpriteBank.FactionEmblemName(faction.Id) : null;
        if (emblemName != null && SpriteBank.Get(emblemName) is Texture2D tex)
        {
            var emblem = new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(20, 20),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            _identity.AddChild(emblem);
        }
        var nameLbl = new Label { Text = sysName, MouseFilter = MouseFilterEnum.Ignore };
        nameLbl.AddThemeFontSizeOverride("font_size", 13);
        nameLbl.AddThemeColorOverride("font_color", UiTheme.TextPrimary);
        _identity.AddChild(nameLbl);
        var sep = new Label { Text = "·", MouseFilter = MouseFilterEnum.Ignore };
        sep.AddThemeColorOverride("font_color", UiTheme.TextMuted);
        _identity.AddChild(sep);
        var facLbl = new Label { Text = faction?.Name ?? "Unclaimed Frontier", MouseFilter = MouseFilterEnum.Ignore };
        facLbl.AddThemeFontSizeOverride("font_size", 11);
        facLbl.AddThemeColorOverride("font_color", faction != null ? Cyan : UiTheme.TextMuted);
        _identity.AddChild(facLbl);
    }

    void BuildPlayerPills(EconomyWorld world)
    {
        var p = world.Player!;
        long credits = PlayerActions.GetPlayerFirm(world).Credits;
        AddPill($"CREDITS {credits:N0}", Gold);
        AddPill($"FUEL {p.Fuel}/{p.FuelCapacity}", Cyan);
        AddPill($"CARGO {p.CargoUsed}/{p.CargoCapacity}", Mint);
        AddPill($"CR {(int)Math.Round(p.CombatReadiness * 100)}%", Emerald);
        AddPill($"ESCORTS {p.Escorts.Count}", Violet);
        AddPill($"TICK {world.Tick}", UiTheme.TextMuted);
    }

    void BuildObsPills(EconomyWorld world)
    {
        AddPill($"STATIONS {world.Stations.Count}", Cyan);
        AddPill($"HAULERS {world.Haulers.Count}", Mint);
        AddPill($"PATROLS {world.Patrols.Count}", Emerald);
        AddPill($"DELIVERIES {world.TotalDeliveries}", Gold);
        AddPill($"TICK {world.Tick}", UiTheme.TextMuted);
    }

    void AddPill(string text, Color accent)
    {
        var pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        pill.AddThemeStyleboxOverride("panel",
            UiTheme.MakeBox(new Color(accent.R, accent.G, accent.B, 0.12f), new Color(accent.R, accent.G, accent.B, 0.65f), 1, 9, 8, 3));
        var lbl = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        lbl.AddThemeFontSizeOverride("font_size", 11);
        lbl.AddThemeColorOverride("font_color", accent);
        pill.AddChild(lbl);
        _pills.AddChild(pill);
    }

    static (string Tag, Color Color) TagFor(string kind) => kind.ToLowerInvariant() switch
    {
        "firm_expansion" or "firm_auction" or "firm_bailout" => ("ECON", Gold),
        "diplomacy_embargo" or "diplomacy_detente" or "diplomacy_treaty" => ("DIPLO", Violet),
        "galaxy_event" or "system_claimed" => ("EVENT", Cyan),
        "patrol_built" or "patrol_cleared_blockade" => ("SEC", Emerald),
        "player_commission" or "captain_level_up" or "player_bought_escort" or "player_hullmod_installed" => ("FLEET", Mint),
        _ => ("INFO", UiTheme.TextMuted),
    };

    static void ClearChildren(Control container)
    {
        foreach (var child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }
}

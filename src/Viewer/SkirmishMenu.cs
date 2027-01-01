using Godot;
using Voidwright.Combat;

/// <summary>
/// Combat Skirmish setup modal: scenario cards, arena-mode toggle,
/// player flagship hull selector and a live flagship preview.
/// Styled with <see cref="UiTheme"/> like <see cref="FleetMenu"/>.
/// </summary>
public sealed partial class SkirmishMenu : PanelContainer
{
    static readonly Color Emerald = new("5de397");
    static readonly Color Cyan = new("5cc8ff");
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");
    static readonly Color Violet = new("b88cff");
    static readonly Color Gold = new("ffd166");

    public Action<string, CombatMode, string, int, Dictionary<int, string>?>? OnLaunch;

    static readonly (string Id, string Title, string Description, string Count)[] Scenarios =
    [
        ("convoy_ambush", "Convoy Ambush", "Escort a light freighter convoy against corsair raiders", "5v5 + QRF"),
        ("capital_fleet", "Capital Fleet Battle", "6v6 combined-arms clash with Bastion Carrier, Cruisers & Destroyers", "6v6"),
        ("destroyer_wolfpack", "Destroyer Wolfpack", "High-speed Lancer strike squadrons and interceptor wings", "5v6"),
        ("frigate_duel", "Frigate Duel", "Close-quarters tactical duel in a bounded arena", "2v2"),
        ("bastion_siege", "Bastion Siege", "Lead a Lancer strike force against a fortified Raider Carrier group", "5v4+Wings"),
        ("asteroid_ambush", "Asteroid Ambush", "4v4 close-quarters clash through a dense 12-asteroid belt", "4v4 · Cover"),
        ("custom_fleet", "Custom Fleet Battle", "Set exact ship counts per hull on both sides (stress-test limits)", "Custom"),
    ];

    static readonly (string HullId, string ShortName, int DefFriendly, int DefHostile)[] CustomHulls =
    [
        ("interceptor", "Interceptor", 4, 4),
        ("patrol_frigate", "Frigate", 2, 2),
        ("raider_corvette", "Corvette", 1, 2),
        ("destroyer_lancer", "Destroyer", 1, 1),
        ("cruiser_heavy", "Cruiser", 1, 1),
        ("carrier_bastion", "Carrier", 0, 1),
    ];

    static readonly string[] HullIds =
        ["interceptor", "patrol_frigate", "raider_corvette", "destroyer_lancer", "cruiser_heavy", "carrier_bastion", "kestrel_freighter"];

    // (Name, primary, secondary, PD). Factory Fit has no fitted weapons.
    static readonly (string Name, string? Primary, string? Secondary, string? Pd)[] Loadouts =
    [
        ("Factory Fit", null, null, null),
        ("Brawler", "scatter_cannon", "plasma_cannon", "flak_cannon"),
        ("Long-Range Rail", "railgun_mk1", "missile_salvo", "pd_laser"),
        ("Tachyon Beam", "tachyon_lance", "pulse_laser", "pd_laser"),
        ("Siege Torpedo", "siege_torpedo", "railgun_mk1", "flak_cannon"),
        ("Siege", "tachyon_lance", "siege_torpedo", "heavy_flak"),
    ];

    readonly VBoxContainer _root = new();
    readonly Button[] _scenarioButtons = new Button[Scenarios.Length];
    readonly LineEdit _seedEdit = new();
    readonly Button _continuousBtn = new();
    readonly Button _arenaBtn = new();
    readonly OptionButton _hullOption = new();
    readonly OptionButton _loadoutOption = new();
    readonly VBoxContainer _preview = new();
    readonly PanelContainer _customFleetCard = new();
    readonly Dictionary<string, SpinBox> _friendlySpins = new();
    readonly Dictionary<string, SpinBox> _hostileSpins = new();
    readonly Label _customTotalLbl = new();

    public Dictionary<string, int> GetCustomFriendlyCounts() => _friendlySpins.ToDictionary(kv => kv.Key, kv => (int)kv.Value.Value);
    public Dictionary<string, int> GetCustomHostileCounts() => _hostileSpins.ToDictionary(kv => kv.Key, kv => (int)kv.Value.Value);

    string _scenarioId = "convoy_ambush";
    CombatMode _mode = CombatMode.Continuous;
    string _playerHullId = "patrol_frigate";
    int _loadoutIndex = 0;

    public string SelectedScenarioId => _scenarioId;
    public CombatMode SelectedMode => _mode;
    public string SelectedPlayerHullId => _playerHullId;

    public SkirmishMenu()
    {
        Visible = false;
        MouseFilter = Control.MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.MakeModalStyle());
        _root.AddThemeConstantOverride("separation", 8);
        AddChild(_root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        _root.AddChild(header);
        var title = new Label { Text = "COMBAT SKIRMISH SETUP" };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", Cyan);
        header.AddChild(title);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddChild(spacer);
        var close = new Button { Text = "[×] Close", CustomMinimumSize = new(0, 26) };
        close.Pressed += () => Visible = false;
        header.AddChild(close);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        columns.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _root.AddChild(columns);

        // Left column: scenarios + arena mode.
        var left = new VBoxContainer();
        left.AddThemeConstantOverride("separation", 6);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(left);
        left.AddChild(MakeLabel("SCENARIO SELECTION", Cyan, 12));
        for (int i = 0; i < Scenarios.Length; i++)
        {
            int idx = i;
            var s = Scenarios[i];
            var btn = new Button
            {
                Text = $"{s.Title}  [{s.Count}]\n{s.Description}",
                CustomMinimumSize = new(0, 52),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Left,
            };
            btn.Pressed += () => SelectScenario(idx);
            _scenarioButtons[i] = btn;
            left.AddChild(btn);
        }
        left.AddChild(MakeLabel("ARENA MODE", Violet, 12));
        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 6);
        left.AddChild(modeRow);
        _continuousBtn.Text = "Continuous Space";
        _continuousBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _continuousBtn.CustomMinimumSize = new(0, 30);
        _continuousBtn.Pressed += () => SetMode(CombatMode.Continuous);
        modeRow.AddChild(_continuousBtn);
        _arenaBtn.Text = "Bounded Arena";
        _arenaBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _arenaBtn.CustomMinimumSize = new(0, 30);
        _arenaBtn.Pressed += () => SetMode(CombatMode.Arena);
        modeRow.AddChild(_arenaBtn);
        left.AddChild(MakeLabel("SEED", Violet, 12));
        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 6);
        left.AddChild(seedRow);
        _seedEdit.Text = "42";
        _seedEdit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _seedEdit.CustomMinimumSize = new(0, 30);
        seedRow.AddChild(_seedEdit);
        var randomSeedBtn = new Button { Text = "[Random]", CustomMinimumSize = new(84, 30) };
        randomSeedBtn.Pressed += () => _seedEdit.Text = Random.Shared.Next(1, 999999).ToString();
        seedRow.AddChild(randomSeedBtn);

        // Right column: flagship selector + live preview.
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(right);
        right.AddChild(MakeLabel("PLAYER FLAGSHIP", Cyan, 12));
        _hullOption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _hullOption.CustomMinimumSize = new(0, 30);
        foreach (string id in HullIds)
        {
            _hullOption.AddItem(HullCatalog.Get(id).DisplayName, (int)_hullOption.ItemCount);
            if (id == _playerHullId) _hullOption.Selected = (int)_hullOption.ItemCount - 1;
        }
        _hullOption.ItemSelected += idx =>
        {
            _playerHullId = HullIds[(int)idx];
            RefreshPreview();
        };
        right.AddChild(_hullOption);

        right.AddChild(MakeLabel("WEAPON LOADOUT", Gold, 12));
        _loadoutOption.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _loadoutOption.CustomMinimumSize = new(0, 30);
        foreach (var loadout in Loadouts)
            _loadoutOption.AddItem(loadout.Name, (int)_loadoutOption.ItemCount);
        _loadoutOption.Selected = _loadoutIndex;
        _loadoutOption.ItemSelected += idx =>
        {
            _loadoutIndex = (int)idx;
            RefreshPreview();
        };
        right.AddChild(_loadoutOption);

        var previewCard = new PanelContainer();
        previewCard.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, Cyan, 1, 6, 10, 8));
        previewCard.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _preview.AddThemeConstantOverride("separation", 6);
        previewCard.AddChild(_preview);
        right.AddChild(previewCard);

        // Custom Fleet Composer card (shown when Custom Fleet Battle is selected)
        _customFleetCard.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, Gold, 1, 6, 10, 8));
        _customFleetCard.Visible = false;
        var cfBox = new VBoxContainer();
        cfBox.AddThemeConstantOverride("separation", 4);
        _customFleetCard.AddChild(cfBox);
        var cfHdr = new HBoxContainer();
        cfHdr.AddChild(MakeLabel("CUSTOM FLEET COUNTS", Gold, 11));
        var cfSp = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cfHdr.AddChild(cfSp);
        _customTotalLbl.AddThemeFontSizeOverride("font_size", 10);
        _customTotalLbl.AddThemeColorOverride("font_color", Cyan);
        cfHdr.AddChild(_customTotalLbl);
        cfBox.AddChild(cfHdr);

        var colHdr = new HBoxContainer();
        colHdr.AddChild(new Label { Text = "Hull", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        colHdr.AddChild(new Label { Text = "Friendly", CustomMinimumSize = new(74, 0), HorizontalAlignment = HorizontalAlignment.Center });
        colHdr.AddChild(new Label { Text = "Hostile", CustomMinimumSize = new(74, 0), HorizontalAlignment = HorizontalAlignment.Center });
        cfBox.AddChild(colHdr);

        foreach (var ch in CustomHulls)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var nm = MakeLabel(ch.ShortName, Primary, 11);
            nm.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(nm);

            var fSpin = new SpinBox { MinValue = 0, MaxValue = 60, Step = 1, Value = ch.DefFriendly, CustomMinimumSize = new(74, 24) };
            fSpin.ValueChanged += _ => RefreshCustomTotals();
            _friendlySpins[ch.HullId] = fSpin;
            row.AddChild(fSpin);

            var hSpin = new SpinBox { MinValue = 0, MaxValue = 60, Step = 1, Value = ch.DefHostile, CustomMinimumSize = new(74, 24) };
            hSpin.ValueChanged += _ => RefreshCustomTotals();
            _hostileSpins[ch.HullId] = hSpin;
            row.AddChild(hSpin);

            cfBox.AddChild(row);
        }
        right.AddChild(_customFleetCard);
        RefreshCustomTotals();

        // Footer.
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 8);
        _root.AddChild(footer);
        var cancel = new Button { Text = "Cancel", CustomMinimumSize = new(0, 32) };
        cancel.Pressed += () => Visible = false;
        footer.AddChild(cancel);
        var fSpacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        footer.AddChild(fSpacer);
        var launch = new Button { Text = "Launch Skirmish", CustomMinimumSize = new(150, 32) };
        UiTheme.StyleAccentButton(launch, Emerald);
        launch.Pressed += () => OnLaunch?.Invoke(_scenarioId, _mode, _playerHullId, int.TryParse(_seedEdit.Text?.Trim(), out int parsedSeed) ? parsedSeed : 42, BuildFittedWeapons());
        footer.AddChild(launch);

        SelectScenario(0);
        RefreshPreview();
    }

    public void Layout(Vector2 viewportSize)
    {
        float w = Math.Min(820f, Math.Max(360f, viewportSize.X - 40f));
        float h = Math.Min(650f, Math.Max(340f, viewportSize.Y - 32f));
        Size = new Vector2(w, h);
        Position = new Vector2((viewportSize.X - w) / 2f, Math.Max(8f, (viewportSize.Y - h) / 2f));
    }

    void RefreshCustomTotals()
    {
        int f = 1 + _friendlySpins.Values.Sum(s => (int)s.Value);
        int h = _hostileSpins.Values.Sum(s => (int)s.Value);
        _customTotalLbl.Text = $"Total: {f} vs {h} (incl. flagship)";
    }

    void SelectScenario(int index)
    {
        _scenarioId = Scenarios[index].Id;
        _customFleetCard.Visible = _scenarioId == "custom_fleet";
        if (_scenarioId == "frigate_duel") _mode = CombatMode.Arena;
        for (int i = 0; i < _scenarioButtons.Length; i++)
        {
            if (i == index)
            {
                _scenarioButtons[i].AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                _scenarioButtons[i].AddThemeColorOverride("font_color", Colors.White);
            }
            else
            {
                _scenarioButtons[i].RemoveThemeStyleboxOverride("normal");
                _scenarioButtons[i].RemoveThemeColorOverride("font_color");
            }
        }
        RefreshModeButtons();
    }

    void SetMode(CombatMode mode)
    {
        _mode = mode;
        RefreshModeButtons();
    }

    void RefreshModeButtons()
    {
        StyleModeButton(_continuousBtn, _mode == CombatMode.Continuous);
        StyleModeButton(_arenaBtn, _mode == CombatMode.Arena);
    }

    static void StyleModeButton(Button btn, bool active)
    {
        if (active)
        {
            btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
            btn.AddThemeColorOverride("font_color", Colors.White);
        }
        else
        {
            btn.RemoveThemeStyleboxOverride("normal");
            btn.RemoveThemeColorOverride("font_color");
        }
    }

    void RefreshPreview()
    {
        foreach (var child in _preview.GetChildren()) { _preview.RemoveChild(child); child.QueueFree(); }
        HullDef hull;
        try { hull = HullCatalog.Get(_playerHullId); }
        catch { hull = HullCatalog.PatrolFrigate; }

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 10);
        _preview.AddChild(top);
        var tex = SpriteBank.Get(SpriteBank.HullSpriteName(hull.Id));
        if (tex != null)
        {
            var frame = new PanelContainer { CustomMinimumSize = new Vector2(100, 100) };
            frame.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(0.04f, 0.07f, 0.12f, 0.95f), UiTheme.BorderAccent, 1, 6, 4, 4));
            frame.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(96, 96),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            });
            top.AddChild(frame);
        }
        else
        {
            top.AddChild(MakeLabel($"[{hull.Id}]", Muted, 12));
        }

        var info = new VBoxContainer();
        info.AddThemeConstantOverride("separation", 4);
        info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(info);
        info.AddChild(MakeLabel(hull.DisplayName, Primary, 14));
        var pills = new HBoxContainer();
        pills.AddThemeConstantOverride("separation", 6);
        pills.AddChild(MakePill(hull.Role.ToUpperInvariant(), Cyan));
        pills.AddChild(MakePill($"SYS: {hull.ShipSystem}", Violet));
        info.AddChild(pills);
        info.AddChild(MakeLabel($"SHD {hull.MaxShield:0} · ARM {hull.MaxArmor:0} · HULL {hull.MaxHull:0} · SPD {hull.MaxSpeed:0} · FLUX {hull.MaxFlux:0}", Muted, 12));
        info.AddChild(MakeLabel($"MASS {hull.Mass:0}t", Cyan, 11));
        info.AddChild(MakeLabel(HullCatalog.RoleDoctrine(hull), Cyan, 11));

        _preview.AddChild(MakeLabel("WEAPON HARDPOINTS", Gold, 12));
        var fitted = BuildFittedWeapons(hull);
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            var hp = hull.Hardpoints[i];
            string name = hp.Name;
            WeaponArchetype archetype = hp.Archetype;
            double damage = hp.Damage;
            double range = hp.Range;
            if (fitted != null && fitted.TryGetValue(i, out var weaponId) && WeaponCatalog.TryGet(weaponId) is WeaponDef w)
            {
                name = w.Name;
                archetype = w.Archetype;
                damage = w.Damage;
                range = w.Range;
            }
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            row.AddChild(MakePill(ArchetypeBadge(archetype), Cyan));
            row.AddChild(MakeLabel(name, Primary, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(spacer);
            row.AddChild(MakeLabel($"DMG {damage:0} · RNG {range:0}", Muted, 11));
            _preview.AddChild(row);
        }
    }

    /// <summary>Hardpoint index -> weapon id for the selected loadout, or
    /// null for Factory Fit. Non-PD slots cycle primary/secondary; PD
    /// slots take the preset's PD weapon (mirrors DockMenu presets).</summary>
    Dictionary<int, string>? BuildFittedWeapons() => BuildFittedWeapons(HullCatalog.Get(_playerHullId));

    Dictionary<int, string>? BuildFittedWeapons(HullDef hull)
    {
        var loadout = Loadouts[Math.Clamp(_loadoutIndex, 0, Loadouts.Length - 1)];
        if (loadout.Primary == null) return null;
        var fitted = new Dictionary<int, string>();
        int nonPd = 0;
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            var hp = hull.Hardpoints[i];
            bool isPd = hp.WeaponKind == "pd" || hp.Archetype is WeaponArchetype.PointDefense or WeaponArchetype.FlakCannon;
            if (loadout.Name == "Siege")
            {
                // Phase W8: kind-aware heavy-ordnance fit — missile mounts
                // take siege torpedoes, ballistic mounts railguns, other
                // (energy) mounts tachyon lances, PD mounts heavy flak.
                fitted[i] = isPd ? loadout.Pd!
                    : hp.WeaponKind == "missile" || hp.Archetype == WeaponArchetype.MissileSalvo ? loadout.Secondary!
                    : hp.WeaponKind == "ballistic" ? "railgun_mk1"
                    : loadout.Primary!;
            }
            else
            {
                fitted[i] = isPd ? loadout.Pd! : (nonPd % 2 == 0 ? loadout.Primary : loadout.Secondary!);
            }
            if (!isPd) nonPd++;
        }
        return fitted;
    }

    static string ArchetypeBadge(WeaponArchetype archetype) => archetype switch
    {
        WeaponArchetype.Railgun => "RAIL",
        WeaponArchetype.BeamLance => "BEAM",
        WeaponArchetype.MissileSalvo => "MSL",
        WeaponArchetype.Autocannon => "AUTO",
        WeaponArchetype.PulseLaser => "PLS",
        WeaponArchetype.PointDefense => "PD",
        WeaponArchetype.FlakCannon => "FLK",
        WeaponArchetype.PlasmaCannon => "PLS",
        _ => "AUTO",
    };

    static Label MakeLabel(string text, Color color, int size = 12)
    {
        var lbl = new Label { Text = text };
        lbl.AddThemeFontSizeOverride("font_size", size);
        lbl.AddThemeColorOverride("font_color", color);
        return lbl;
    }

    static Label MakePill(string text, Color color, int size = 11)
    {
        var pill = MakeLabel(text, Colors.White, size);
        pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.35f), color, 1, 8, 8, 2));
        return pill;
    }
}

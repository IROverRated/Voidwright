using Godot;
using Voidwright.Combat;
using Voidwright.Economy;

/// <summary>
/// Tabbed Station Services overlay: Overview, Market, Contracts, Refit,
/// Shipyard, Modules, Faction Desk, Station Info. Styled with <see cref="UiTheme"/>.
/// Dynamic controls are created fresh inside <see cref="Rebuild"/> and freed
/// on the next rebuild; only persistent chrome is held as fields.
/// <see cref="Refresh"/> is a no-op while hidden.
/// </summary>
public sealed partial class DockMenu : PanelContainer
{
    static readonly Color Emerald = new("5de397");
    static readonly Color Coral = new("ff7a7a");
    static readonly Color Amber = new("ffb347");
    static readonly Color Violet = new("b88cff");
    static readonly Color Cyan = new("5cc8ff");
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");
    static readonly Color Gold = new("ffd166");
    static readonly Color Mint = new("63e6be");

    static readonly string[] TabNames = { "Overview", "Market", "Contracts", "Refit", "Shipyard", "Modules", "Faction Desk", "Station Info" };
    static readonly string[] EscortHulls = { "interceptor", "patrol_frigate", "raider_corvette", "destroyer_lancer", "cruiser_heavy", "carrier_bastion" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Label _title = new();
    readonly Label _status = new();
    readonly Button[] _tabButtons = new Button[8];

    public Action<int>? OnFlyToStation { get; set; }
    public Action<int>? OnPlotRouteSystem { get; set; }

    EconomyWorld? _world;
    int _activeTab;
    int _refitShipIndex = 0;
    // Phase 79: market quick-filter. 0 = All, 1 = In Cargo, 2 = Deals (<= base price).
    int _marketFilter = 0;
    // Phase 86: shipyard role filter. 0 = All, 1 = Escorts, 2 = Capitals, 3 = Freighters.
    int _shipyardFilter = 0;

    public DockMenu()
    {
        Visible = false;
        // Reset the market filter on each modal open; preserve it across
        // Refresh() calls (trades, tab rebuilds) while the modal stays open.
        VisibilityChanged += () => { if (Visible) { _marketFilter = 0; _shipyardFilter = 0; } };
        MouseFilter = Control.MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.MakeModalStyle());
        _root.AddThemeConstantOverride("separation", 8);
        AddChild(_root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        _root.AddChild(header);
        _title.Text = "STATION SERVICES";
        _title.AddThemeFontSizeOverride("font_size", 16);
        _title.AddThemeColorOverride("font_color", Cyan);
        header.AddChild(_title);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddChild(spacer);
        var hint = new Label { Text = "Tabs: [ / ] · Close: [Esc]", HorizontalAlignment = HorizontalAlignment.Right, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        hint.AddThemeFontSizeOverride("font_size", 11);
        hint.AddThemeColorOverride("font_color", Muted);
        header.AddChild(hint);
        var close = new Button { Text = "[×] Close", CustomMinimumSize = new(0, 26) };
        close.Pressed += () => Visible = false;
        header.AddChild(close);

        _tabRow.AddThemeConstantOverride("separation", 6);
        _root.AddChild(_tabRow);
        for (int i = 0; i < TabNames.Length; i++)
        {
            int tab = i;
            var btn = new Button { Text = TabNames[i], SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 28) };
            btn.AddThemeFontSizeOverride("font_size", 11);
            btn.Pressed += () => SelectTab(tab);
            _tabButtons[i] = btn;
            _tabRow.AddChild(btn);
        }

        _scroll.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _root.AddChild(_scroll);
        _body.AddThemeConstantOverride("separation", 6);
        _body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _scroll.AddChild(_body);

        _status.Text = "";
        _status.AddThemeFontSizeOverride("font_size", 12);
        _status.AddThemeColorOverride("font_color", Muted);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _root.AddChild(_status);

        SelectTab(0);
    }

    public void Layout(Vector2 viewportSize)
    {
        float w = Math.Min(960f, Math.Max(360f, viewportSize.X - 40f));
        float h = Math.Min(600f, Math.Max(260f, viewportSize.Y - 90f));
        Size = new Vector2(w, h);
        Position = new Vector2((viewportSize.X - w) / 2f, Math.Max(8f, (viewportSize.Y - h) / 2f - 20f));
    }

    public void SelectTab(int tab)
    {
        _activeTab = Math.Clamp(tab, 0, TabNames.Length - 1);
        for (int i = 0; i < _tabButtons.Length; i++)
        {
            var btn = _tabButtons[i];
            if (i == _activeTab)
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
        Rebuild();
    }

    public void CycleTab(int delta)
    {
        SelectTab((_activeTab + delta + TabNames.Length) % TabNames.Length);
    }

    public void Refresh(EconomyWorld? world)
    {
        if (!Visible) return;
        _world = world;
        Rebuild();
    }

    void SetStatus(string text, bool ok)
    {
        _status.Text = text;
        _status.AddThemeColorOverride("font_color", ok ? Emerald : Coral);
    }

    Station? DockedStation(EconomyWorld world) =>
        world.Player?.DockedStationId is int sid ? world.GetStation(sid) : null;

    void Rebuild()
    {
        foreach (var child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }
        if (_world == null || _world.Player == null)
        {
            _title.Text = "STATION SERVICES";
            AddNote("No active player ship.");
            return;
        }
        var station = DockedStation(_world);
        _title.Text = station != null ? $"STATION SERVICES — {station.Name}" : "STATION SERVICES";
        if (station == null)
        {
            AddNote("Not docked at a station.");
            return;
        }
        BuildPortBanner(_world, station);
        switch (_activeTab)
        {
            case 0: BuildOverview(_world, station); break;
            case 1: BuildMarket(_world, station); break;
            case 2: BuildContracts(_world, station); break;
            case 3: BuildRefit(_world, station); break;
            case 4: BuildShipyard(_world, station); break;
            case 5: BuildModules(_world, station); break;
            case 6: BuildFactionDesk(_world, station); break;
            default: BuildStationInfo(_world, station); break;
        }
    }

    // ---- shared helpers ----

    Label MakeLabel(string text, Color color, int size = 12, bool autowrap = false)
    {
        var lbl = new Label { Text = text };
        lbl.AddThemeFontSizeOverride("font_size", size);
        lbl.AddThemeColorOverride("font_color", color);
        if (autowrap) lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return lbl;
    }

    Label MakePill(string text, Color color, int size = 11)
    {
        var pill = MakeLabel(text, Colors.White, size);
        pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.35f), color, 1, 8, 8, 2));
        pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return pill;
    }

    ProgressBar MakeBar(double value, double max, Color color, int height = 10)
    {
        var bar = new ProgressBar
        {
            MinValue = 0, MaxValue = Math.Max(1.0, max), Value = Math.Clamp(value, 0, Math.Max(1.0, max)),
            ShowPercentage = false, CustomMinimumSize = new Vector2(0, height)
        };
        bar.AddThemeStyleboxOverride("background", UiTheme.MakeBox(new Color(0.05f, 0.09f, 0.15f, 0.9f), UiTheme.BorderSubtle, 1, 3, 0, 0));
        bar.AddThemeStyleboxOverride("fill", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.85f), Colors.Transparent, 0, 3, 0, 0));
        return bar;
    }

    void AddSection(string title, Color color)
    {
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        _body.AddChild(header);
        header.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(3, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        header.AddChild(MakeLabel(title, color, 12));
    }

    void AddSectionTo(Control parent, string title, Color color)
    {
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        parent.AddChild(header);
        header.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(3, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        header.AddChild(MakeLabel(title, color, 12));
    }

    void AddNote(string text) => _body.AddChild(MakeLabel(text, Muted, 12, autowrap: true));

    static PanelContainer MakeCard(Control content, Color? border = null)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, border ?? UiTheme.BorderSubtle, 1, 5, 10, 8));
        card.AddChild(content);
        return card;
    }

    void AddCard(Control content, Color? border = null) => _body.AddChild(MakeCard(content, border));
    static void AddCardTo(Control parent, Control content, Color? border = null) => parent.AddChild(MakeCard(content, border));

    static void AddFactionEmblem(Control parent, int factionId, int size = 28)
    {
        string? name = SpriteBank.FactionEmblemName(factionId);
        if (name == null) return;
        var tex = SpriteBank.Get(name);
        if (tex == null) return;
        parent.AddChild(new TextureRect
        {
            Texture = tex, CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        });
    }

    void AddSpritePreview(Control parent, string spriteName, int size = 64)
    {
        var tex = SpriteBank.Get(spriteName);
        if (tex != null)
            parent.AddChild(new TextureRect
            {
                Texture = tex, CustomMinimumSize = new Vector2(size, size),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        else parent.AddChild(MakeLabel($"[{spriteName}]", Muted, 11));
    }

    /// <summary>Framed sprite preview (PanelContainer + CenterContainer).</summary>
    void AddFramedSprite(Control parent, string spriteName, int size)
    {
        var frame = new PanelContainer();
        frame.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(0.04f, 0.07f, 0.12f, 0.95f), UiTheme.BorderAccent, 1, 6, 10, 10));
        frame.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var center = new CenterContainer();
        frame.AddChild(center);
        AddSpritePreview(center, spriteName, size);
        parent.AddChild(frame);
    }

    static string StationSpriteName(string role)
    {
        string r = role.ToLowerInvariant();
        return r.Contains("mine") || r.Contains("extract") ? "station_mine"
            : r.Contains("fuel") ? "station_fuel_depot"
            : r.Contains("shipyard") || r.Contains("refin") ? "station_shipyard"
            : "station_hub";
    }

    static string SystemName(EconomyWorld world, int systemId) =>
        systemId >= 0 && systemId < world.Map.Systems.Length
            ? (string.IsNullOrEmpty(world.Map.Systems[systemId].Name) ? $"VW-{systemId:D5}" : world.Map.Systems[systemId].Name)
            : $"System {systemId}";

    static string CostText(int metal, int hullParts, int electronics, long credits) =>
        $"{metal} Metal · {hullParts} HullParts · {electronics} Electronics · {credits:N0} cr";

    static HullDef FlagshipHull(PlayerShip p)
    {
        try { return HullCatalog.Get(string.IsNullOrWhiteSpace(p.HullId) ? "kestrel_freighter" : p.HullId); }
        catch { return HullCatalog.KestrelFreighter; }
    }

    static double HullDps(HullDef hull) => hull.Hardpoints.Sum(hp => hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks)));

    Label DeltaTag(string label, double value, double flagshipValue)
    {
        double delta = value - flagshipValue;
        string sign = delta > 0.5 ? $" (+{delta:0})" : delta < -0.5 ? $" ({delta:0})" : "";
        return MakeLabel($"{label} {value:0}{sign}", delta > 0.5 ? Emerald : delta < -0.5 ? Coral : Muted, 12);
    }

    static string ArchetypeBadge(WeaponArchetype a) => a switch
    {
        WeaponArchetype.Railgun => "RAIL", WeaponArchetype.BeamLance => "BEAM",
        WeaponArchetype.MissileSalvo => "MSL", WeaponArchetype.Autocannon => "AUTO",
        WeaponArchetype.PulseLaser => "PLS", WeaponArchetype.PointDefense => "PD",
        WeaponArchetype.FlakCannon => "FLK", WeaponArchetype.PlasmaCannon => "PLS",
        WeaponArchetype.IonDisruptor => "ION", _ => "AUTO"
    };

    /// <summary>Color-coded material/credit availability check. Shows raw
    /// station stock via <see cref="Station.GetStock"/> (the stock the
    /// purchase actions draw from), not reservation-adjusted availability.</summary>
    HBoxContainer CostCheckLabel(EconomyWorld world, Station station, int metal, int hullParts, int electronics, long credits)
    {
        var p = world.Player!;
        long playerCredits = world.GetFirm(p.FirmId).Credits;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        AddCostToken(row, $"{metal} Metal (have {station.GetStock(Commodity.Metal)})", station.GetStock(Commodity.Metal) >= metal);
        AddCostToken(row, $"{hullParts} HullParts (have {station.GetStock(Commodity.HullParts)})", station.GetStock(Commodity.HullParts) >= hullParts);
        AddCostToken(row, $"{electronics} Electronics (have {station.GetStock(Commodity.Electronics)})", station.GetStock(Commodity.Electronics) >= electronics);
        AddCostToken(row, $"{credits:N0} cr (have {playerCredits:N0})", playerCredits >= credits);
        return row;
    }

    void AddCostToken(HBoxContainer parent, string text, bool ok)
    {
        var lbl = MakeLabel(text, ok ? Emerald : Coral, 11);
        lbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        parent.AddChild(lbl);
    }

    static bool CanAfford(EconomyWorld world, Station station, int metal, int hullParts, int electronics, long credits)
    {
        var p = world.Player!;
        return station.GetStock(Commodity.Metal) >= metal
            && station.GetStock(Commodity.HullParts) >= hullParts
            && station.GetStock(Commodity.Electronics) >= electronics
            && world.GetFirm(p.FirmId).Credits >= credits;
    }

    /// <summary>Adds [Refuel +10] / [Refuel Full] buttons with cost preview and disabled state.</summary>
    void AddRefuelButtons(Control parent, EconomyWorld world, Station station)
    {
        var p = world.Player!;
        int missing = p.FuelCapacity - p.Fuel;
        int fuelAvail = station.AvailableToSell(Commodity.Fuel);
        int price = PlayerActions.GetStationSellPrice(station, Commodity.Fuel);
        var plus10 = new Button { Text = "[Refuel +10]", CustomMinimumSize = new(0, 26), Disabled = missing <= 0 || fuelAvail <= 0 };
        plus10.Pressed += () => { var (ok, msg) = PlayerActions.Refuel(world, 10); SetStatus(msg, ok); Refresh(world); };
        parent.AddChild(plus10);
        string fullText = missing <= 0 ? "[Refuel Full] — Full" : fuelAvail <= 0 ? "[Refuel Full] — No Fuel" : $"[Refuel Full] ({missing} · {missing * price:N0} cr)";
        var full = new Button { Text = fullText, CustomMinimumSize = new(0, 26), Disabled = missing <= 0 || fuelAvail <= 0 };
        int qty = missing;
        full.Pressed += () => { var (ok, msg) = PlayerActions.Refuel(world, qty); SetStatus(msg, ok); Refresh(world); };
        parent.AddChild(full);
    }

    // ---- Port Banner ----

    void BuildPortBanner(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var owner = world.GetFirm(station.OwnerFirmId);
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(0.04f, 0.07f, 0.13f, 0.88f), UiTheme.BorderAccent, 1, 6, 10, 8));
        _body.AddChild(card);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        card.AddChild(row);
        var tex = SpriteBank.Get(StationSpriteName(station.Role));
        if (tex != null)
            row.AddChild(new TextureRect
            {
                Texture = tex, CustomMinimumSize = new Vector2(44, 44),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        else row.AddChild(MakeLabel("[station]", Muted, 11));
        AddFactionEmblem(row, owner.FactionId, 24);
        var center = new VBoxContainer();
        center.AddThemeConstantOverride("separation", 2);
        center.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(center);
        center.AddChild(MakeLabel(station.Name, Colors.White, 15));
        center.AddChild(MakeLabel($"{station.Role} · {owner.Name} · {SystemName(world, station.SystemId)}", Muted, 11));
        if (station.Population > 0) center.AddChild(MakeLabel($"Population: {station.Population:N0}", Muted, 11));
        if (station.RationingActive)
        {
            var badge = MakeLabel("RATIONING", Colors.White, 11);
            badge.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.35f), Amber, 1, 8, 8, 2));
            center.AddChild(badge);
        }
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 3);
        right.CustomMinimumSize = new Vector2(190, 0);
        row.AddChild(right);
        right.AddChild(MakeLabel($"{world.GetFirm(p.FirmId).Credits:N0} cr", new Color("ffd75e"), 13));
        var fuelBar = MakeBar(p.Fuel, Math.Max(1, p.FuelCapacity), Amber, 8);
        fuelBar.CustomMinimumSize = new Vector2(170, 8);
        right.AddChild(fuelBar);
        right.AddChild(MakeLabel($"Fuel {p.Fuel}/{p.FuelCapacity}", Muted, 11));
        var cargoBar = MakeBar(p.CargoUsed, Math.Max(1, p.CargoCapacity), Cyan, 8);
        cargoBar.CustomMinimumSize = new Vector2(170, 8);
        right.AddChild(cargoBar);
        right.AddChild(MakeLabel($"Cargo {p.CargoUsed}/{p.CargoCapacity}", Muted, 11));
        var undock = new Button { Text = "[Undock]", CustomMinimumSize = new(0, 26) };
        undock.Pressed += () => { PlayerActions.Undock(world); Visible = false; };
        right.AddChild(undock);
    }

    // ---- Tab 0: Overview ----

    void BuildOverview(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        _body.AddChild(columns);
        var left = new VBoxContainer();
        left.AddThemeConstantOverride("separation", 6);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        left.SizeFlagsStretchRatio = 1f;
        columns.AddChild(left);
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        right.SizeFlagsStretchRatio = 1f;
        columns.AddChild(right);

        // Left: Docking & Maintenance
        var maint = new VBoxContainer();
        maint.AddThemeConstantOverride("separation", 4);
        maint.AddChild(MakeLabel("DOCKING & MAINTENANCE", Cyan, 12));
        maint.AddChild(MakeLabel($"Fuel {p.Fuel}/{p.FuelCapacity}", Primary, 12));
        var fuelBar = MakeBar(p.Fuel, Math.Max(1, p.FuelCapacity), Amber, 12);
        fuelBar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        maint.AddChild(fuelBar);
        if (world.Map != null)
            maint.AddChild(MakeLabel($"Jump Range: {p.Fuel} fuel · {FleetMenu.CountReachableSystems(world)}/{world.Map.Systems.Length} systems reachable", Cyan, 12));
        var refuelRow = new HBoxContainer();
        refuelRow.AddThemeConstantOverride("separation", 8);
        maint.AddChild(refuelRow);
        AddRefuelButtons(refuelRow, world, station);
        var (repairCost, _, _) = PlayerActions.EstimateFleetRepairCost(world);
        bool affordable = repairCost > 0 && world.GetFirm(p.FirmId).Credits >= repairCost;
        var repairBtn = new Button
        {
            Text = repairCost <= 0 ? "[Fleet Optimal 100%]" : $"[Repair & Restore CR ({repairCost:N0} cr)]",
            CustomMinimumSize = new(0, 26), Disabled = !affordable, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        repairBtn.Pressed += () => { var (ok, msg) = PlayerActions.RepairAndRestoreFleet(world); SetStatus(msg, ok); Refresh(world); };
        var serviceRow = new HBoxContainer();
        serviceRow.AddThemeConstantOverride("separation", 8);
        maint.AddChild(serviceRow);
        serviceRow.AddChild(repairBtn);
        int missingFuel = Math.Max(0, p.FuelCapacity - p.Fuel);
        int fuelAvail = station.AvailableToSell(Commodity.Fuel);
        int fuelToBuy = Math.Min(missingFuel, fuelAvail);
        int fuelPrice = PlayerActions.GetStationSellPrice(station, Commodity.Fuel);
        long fuelCost = (long)fuelToBuy * fuelPrice;
        long totalServiceCost = fuelCost + repairCost;
        long credits = world.GetFirm(p.FirmId).Credits;
        bool needsService = fuelToBuy > 0 || repairCost > 0;
        bool canAffordAny = (fuelToBuy > 0 && credits >= fuelPrice) || (repairCost > 0 && credits >= repairCost);
        var fullServiceBtn = new Button
        {
            Text = !needsService ? "[Full Service \u2014 Ready]" : $"[Full Service ({totalServiceCost:N0} cr)]",
            CustomMinimumSize = new(0, 26), Disabled = !needsService || !canAffordAny, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (!fullServiceBtn.Disabled) UiTheme.StyleAccentButton(fullServiceBtn, Emerald);
        fullServiceBtn.Pressed += () => { var (ok, msg) = PlayerActions.FullServiceAtStation(world); SetStatus(msg, ok); Refresh(world); };
        serviceRow.AddChild(fullServiceBtn);
        var hull = FlagshipHull(p);
        double armor = p.InstalledHullMods.Contains("heavy_armor") ? hull.MaxArmor * 1.35 : hull.MaxArmor;
        maint.AddChild(MakeLabel($"Flagship: {p.ShipName} ({p.HullName})", Primary, 12, autowrap: true));
        maint.AddChild(MakeLabel($"Readiness: {p.CombatReadiness * 100:0}% CR · Shield {hull.MaxShield:0} · Armor {armor:0} · Hull {hull.MaxHull:0}", Muted, 12, autowrap: true));
        maint.AddChild(MakeLabel($"Escorts: {p.Escorts.Count} · Cargo Hold: {p.CargoUsed}/{p.CargoCapacity} · Hull Mods: {p.InstalledHullMods.Count}/3", Muted, 12, autowrap: true));
        AddCardTo(left, maint);

        // Left: Quick-Jump Grid
        var jumpCard = new VBoxContainer();
        jumpCard.AddThemeConstantOverride("separation", 4);
        jumpCard.AddChild(MakeLabel("STATION SERVICES", Cyan, 12));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        jumpCard.AddChild(grid);
        int commodityCount = CommodityCatalog.All.Count(c => station.GetCapacity(c) > 0 || station.Quotes.Any(q => q.Commodity == c));
        var owner = world.GetFirm(station.OwnerFirmId);
        int standing = owner.FactionId > 0 ? p.GetStanding(owner.FactionId) : 0;
        AddJumpButton(grid, "Market", $"· {commodityCount} commodities", 1);
        AddJumpButton(grid, "Contracts", p.ActiveJob != null || p.ActiveBounty != null ? "· Active assignment" : "· Board open", 2);
        AddJumpButton(grid, "Refit", $"· {p.InstalledHullMods.Count}/3 hull mods", 3);
        AddJumpButton(grid, "Shipyard", $"· {EscortHulls.Length} hulls", 4);
        AddJumpButton(grid, "Modules", $"· {station.InstalledModules.Count} installed", 5);
        AddJumpButton(grid, "Faction Desk", owner.FactionId > 0 ? $"· Standing {standing:+#;-#;0}" : "· No faction", 6);
        AddCardTo(left, jumpCard);

        // Right: Contracts & Opportunities
        var contracts = new VBoxContainer();
        contracts.AddThemeConstantOverride("separation", 4);
        contracts.AddChild(MakeLabel("STATION CONTRACTS & OPPORTUNITIES", Amber, 12));
        if (p.ActiveJob is PlayerJob active)
        {
            contracts.AddChild(MakeLabel($"ACTIVE: {active.Delivered}/{active.Quantity} {active.Commodity} → {active.DestStationName} (+{active.BonusCredits} cr)", Amber, 12, autowrap: true));
            contracts.AddChild(MakeLabel($"Deadline tick {active.DeadlineTick}", Muted, 11));
        }
        AddBountyRow(contracts, world, station);
        var local = PlayerActions.GetAvailableJobs(world)
            .Where(j => j.DestStationId == station.Id || j.IsUrgentShortage)
            .Take(3).ToList();
        if (local.Count == 0 && p.ActiveJob == null)
            contracts.AddChild(MakeLabel("No local contracts available. Trade or check shortage demands below.", Muted, 12, autowrap: true));
        foreach (var job in local)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var desc = MakeLabel($"{(job.IsUrgentShortage ? "[URGENT] " : "")}{job.Quantity} {job.Commodity} → {job.DestStationName} (+{job.BonusCredits} cr)", Primary, 12, autowrap: true);
            desc.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(desc);
            var accept = new Button { Text = "[Accept]", CustomMinimumSize = new Vector2(78, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Disabled = p.ActiveJob != null };
            var captured = job;
            accept.Pressed += () => { var (ok, msg) = PlayerActions.AcceptJob(world, captured); SetStatus(msg, ok); Refresh(world); };
            row.AddChild(accept);
            contracts.AddChild(row);
        }
        var shortages = station.Demands.Where(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal)).Take(2).ToList();
        foreach (var d in shortages)
            contracts.AddChild(MakeLabel($"Shortage: {d.Commodity} (target {d.TargetStock}, stock {station.GetStock(d.Commodity)})", Coral, 11, autowrap: true));
        AddCardTo(right, contracts);

        // Right: Operations Summary
        var ops = new VBoxContainer();
        ops.AddThemeConstantOverride("separation", 3);
        ops.AddChild(MakeLabel("STATION OPERATIONS", Cyan, 12));
        var faction = world.Factions.FirstOrDefault(f => f.Id == owner.FactionId);
        ops.AddChild(MakeLabel($"Owner Firm: {owner.Name}", Primary, 12));
        ops.AddChild(MakeLabel($"Faction: {faction?.Name ?? "Independent"}", Muted, 12));
        ops.AddChild(MakeLabel($"Population: {station.Population:N0}", Muted, 12));
        if (station.RationingActive) ops.AddChild(MakeLabel("RATIONING ACTIVE", Amber, 12));
        ops.AddChild(MakeLabel($"Production lines: {station.Production.Count}", Muted, 12));
        ops.AddChild(MakeLabel($"Installed Modules: {station.InstalledModules.Count}", Muted, 12));
        AddCardTo(right, ops);

        // Phase 17: sibling stations in the same system, quick-fly targets.
        var siblings = world.Stations.Where(s => s.SystemId == station.SystemId && s.Id != station.Id).ToList();
        if (siblings.Count > 0)
        {
            var sibCard = new VBoxContainer();
            sibCard.AddThemeConstantOverride("separation", 4);
            sibCard.AddChild(MakeLabel("OTHER STATIONS IN SYSTEM", Mint, 12));
            foreach (var sib in siblings)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 6);
                var tex = SpriteBank.Get(StationSpriteName(sib.Role));
                if (tex != null)
                    row.AddChild(new TextureRect
                    {
                        Texture = tex, CustomMinimumSize = new Vector2(24, 24),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
                    });
                var info = new VBoxContainer();
                info.AddThemeConstantOverride("separation", 1);
                info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var head = new HBoxContainer();
                head.AddThemeConstantOverride("separation", 6);
                head.AddChild(MakeLabel(sib.Name, Primary, 12));
                head.AddChild(MakePill(sib.Role, Cyan));
                info.AddChild(head);
                var best = CommodityCatalog.All.OrderByDescending(c => sib.GetStock(c)).FirstOrDefault();
                info.AddChild(MakeLabel(sib.GetStock(best) > 0 || sib.GetCapacity(best) > 0 ? $"{best} {sib.GetStock(best)}/{sib.GetCapacity(best)}" : "No stock", Muted, 11));
                row.AddChild(info);
                var fly = new Button { Text = "[Undock & Fly]", CustomMinimumSize = new Vector2(100, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                UiTheme.StyleAccentButton(fly, Mint);
                int sibId = sib.Id;
                fly.Pressed += () => { Visible = false; OnFlyToStation?.Invoke(sibId); };
                row.AddChild(fly);
                sibCard.AddChild(row);
            }
            AddCardTo(right, sibCard);
        }
    }

    void AddBountyRow(VBoxContainer parent, EconomyWorld world, Station station)
    {
        var p = world.Player!;
        if (p.ActiveBounty is { } active)
        {
            var banner = MakeLabel($"ACTIVE BOUNTY: Clear Raiders in {active.TargetSystemName} (+{active.RewardCredits:N0} cr, +{active.StandingBonus} standing)", Colors.White, 12, autowrap: true);
            banner.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.35f), Emerald, 1, 8, 8, 2));
            parent.AddChild(banner);
            return;
        }
        if (PlayerActions.GetStationBounty(world, station) is { } offer)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            var desc = MakeLabel($"[BOUNTY] Clear Raiders in {offer.TargetSystemName} (+{offer.RewardCredits:N0} cr · +{offer.StandingBonus} standing)", Amber, 12, autowrap: true);
            desc.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(desc);
            var accept = new Button { Text = "[Accept Bounty]", CustomMinimumSize = new Vector2(118, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            accept.Pressed += () => { var (ok, msg) = PlayerActions.AcceptBounty(world); SetStatus(msg, ok); Refresh(world); };
            row.AddChild(accept);
            parent.AddChild(row);
        }
    }

    void AddBountyCard(EconomyWorld world, Station station)
    {
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 4);
        card.AddChild(MakeLabel("RAIDER BOUNTY", Amber, 12));
        AddBountyRow(card, world, station);
        if (card.GetChildCount() == 1) card.AddChild(MakeLabel("No faction bounty available at this station.", Muted, 12, autowrap: true));
        AddCard(card);
    }

    void AddJumpButton(GridContainer grid, string title, string badge, int tab)
    {
        var btn = new Button { Text = $"{title}\n{badge}", CustomMinimumSize = new Vector2(0, 44), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        btn.Pressed += () => SelectTab(tab);
        grid.AddChild(btn);
    }

    // ---- Tab 2: Contracts ----

    void BuildContracts(EconomyWorld world, Station station)
    {
        var p = world.Player!;

        // ACTIVE ASSIGNMENTS
        AddSection("ACTIVE ASSIGNMENTS", Amber);
        bool anyActive = false;
        if (p.ActiveJob is PlayerJob active)
        {
            anyActive = true;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(head, active.Commodity, 20);
            head.AddChild(MakeLabel($"CARGO DELIVERY: {active.Quantity} {active.Commodity}", Primary, 12));
            head.AddChild(MakePill(active.IsUrgentShortage ? "URGENT" : "STANDARD", active.IsUrgentShortage ? Amber : Cyan));
            card.AddChild(head);
            int remaining = Math.Max(0, active.Quantity - active.Delivered);
            card.AddChild(MakeLabel($"Deliver to {active.DestStationName} ({SystemName(world, active.DestSystemId)}) — {active.Delivered}/{active.Quantity} delivered, {remaining} remaining", Muted, 12, autowrap: true));
            card.AddChild(MakeLabel($"Bonus payout: +{active.BonusCredits:N0} cr · Deadline tick {active.DeadlineTick}", Emerald, 12));
            var btnRow = new HBoxContainer();
            btnRow.AddThemeConstantOverride("separation", 6);
            var abandon = new Button { Text = "[Abandon]", CustomMinimumSize = new Vector2(90, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            UiTheme.StyleAccentButton(abandon, Coral);
            abandon.Pressed += () => { p.ActiveJob = null; SetStatus("Delivery contract abandoned.", true); Refresh(world); };
            btnRow.AddChild(abandon);
            var plot = new Button { Text = "[Plot Dest]", CustomMinimumSize = new Vector2(88, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            UiTheme.StyleAccentButton(plot, Mint);
            int destSysId = world.Stations.FirstOrDefault(s => s.Id == active.DestStationId)?.SystemId ?? -1;
            plot.Pressed += () => { Visible = false; OnPlotRouteSystem?.Invoke(destSysId); };
            btnRow.AddChild(plot);
            card.AddChild(btnRow);
            AddCard(card);
        }
        if (p.ActiveBounty is { } activeBounty)
        {
            anyActive = true;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            AddFactionEmblem(head, activeBounty.IssuerFactionId, 24);
            head.AddChild(MakeLabel("ACTIVE RAIDER BOUNTY", Primary, 12));
            card.AddChild(head);
            card.AddChild(MakeLabel($"Clear Raiders in {activeBounty.TargetSystemName}", Muted, 12, autowrap: true));
            var rewards = new HBoxContainer();
            rewards.AddThemeConstantOverride("separation", 10);
            rewards.AddChild(MakeLabel($"+{activeBounty.RewardCredits:N0} cr", Gold, 12));
            rewards.AddChild(MakeLabel($"+{activeBounty.StandingBonus} standing", Emerald, 12));
            card.AddChild(rewards);
            var btnRow = new HBoxContainer();
            btnRow.AddThemeConstantOverride("separation", 6);
            var abandon = new Button { Text = "[Abandon Bounty]", CustomMinimumSize = new Vector2(130, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            UiTheme.StyleAccentButton(abandon, Coral);
            abandon.Pressed += () => { p.ActiveBounty = null; SetStatus("Raider bounty abandoned.", true); Refresh(world); };
            btnRow.AddChild(abandon);
            var plot = new Button { Text = "[Plot Target]", CustomMinimumSize = new Vector2(100, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            UiTheme.StyleAccentButton(plot, Mint);
            plot.Pressed += () => { Visible = false; OnPlotRouteSystem?.Invoke(activeBounty.TargetSystemId); };
            btnRow.AddChild(plot);
            card.AddChild(btnRow);
            AddCard(card);
        }
        if (!anyActive) AddNote("No active assignments. Accept a bounty or delivery contract below.");

        // RAIDER BOUNTIES
        AddSection("RAIDER BOUNTIES", Amber);
        if (PlayerActions.GetStationBounty(world, station) is { } offer)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            AddFactionEmblem(head, offer.IssuerFactionId, 28);
            head.AddChild(MakeLabel("RAIDER BOUNTY", Primary, 12));
            head.AddChild(MakePill("FACTION", Amber));
            card.AddChild(head);
            card.AddChild(MakeLabel($"Clear Raiders in {offer.TargetSystemName}", Muted, 12, autowrap: true));
            var rewards = new HBoxContainer();
            rewards.AddThemeConstantOverride("separation", 10);
            rewards.AddChild(MakeLabel($"+{offer.RewardCredits:N0} cr", Gold, 12));
            rewards.AddChild(MakeLabel($"+{offer.StandingBonus} standing", Emerald, 12));
            card.AddChild(rewards);
            var accept = new Button { Text = "[Accept Bounty]", CustomMinimumSize = new Vector2(130, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, Disabled = p.ActiveBounty != null };
            UiTheme.StyleAccentButton(accept, Amber);
            accept.Pressed += () => { var (ok, msg) = PlayerActions.AcceptBounty(world); SetStatus(msg, ok); Refresh(world); };
            card.AddChild(accept);
            AddCard(card);
        }
        else AddNote("No faction bounty available at this station.");

        // URGENT CARGO DELIVERY CONTRACTS
        AddSection("URGENT CARGO DELIVERY CONTRACTS", Cyan);
        var jobs = PlayerActions.GetAvailableJobs(world).Take(6).ToList();
        if (jobs.Count == 0) AddNote("No delivery contracts available right now.");
        foreach (var job in jobs)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(head, job.Commodity, 20);
            head.AddChild(MakeLabel($"{job.Quantity} {job.Commodity}", Primary, 12));
            head.AddChild(MakePill(job.IsUrgentShortage ? "URGENT" : "STANDARD", job.IsUrgentShortage ? Amber : Cyan));
            card.AddChild(head);
            card.AddChild(MakeLabel($"Deliver to {job.DestStationName} ({SystemName(world, job.DestSystemId)})", Muted, 12, autowrap: true));
            card.AddChild(MakeLabel($"+{job.BonusCredits:N0} cr", Emerald, 12));
            var btnRow = new HBoxContainer();
            btnRow.AddThemeConstantOverride("separation", 6);
            var accept = new Button { Text = "[Accept Contract]", CustomMinimumSize = new Vector2(140, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, Disabled = p.ActiveJob != null };
            UiTheme.StyleAccentButton(accept, Cyan);
            var captured = job;
            accept.Pressed += () => { var (ok, msg) = PlayerActions.AcceptJob(world, captured); SetStatus(msg, ok); Refresh(world); };
            btnRow.AddChild(accept);
            var plot = new Button { Text = "[Plot Dest]", CustomMinimumSize = new Vector2(88, 26), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
            UiTheme.StyleAccentButton(plot, Mint);
            int plotDestSystemId = job.DestSystemId;
            plot.Pressed += () => { Visible = false; OnPlotRouteSystem?.Invoke(plotDestSystemId); };
            btnRow.AddChild(plot);
            card.AddChild(btnRow);
            AddCard(card);
        }
    }

    // ---- Tab 1: Market (BuildMarket) ----

    void BuildMarket(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        _body.AddChild(top);
        top.AddChild(MakeLabel($"Fuel {p.Fuel}/{p.FuelCapacity}", Amber, 12));
        var fuelBar = MakeBar(p.Fuel, Math.Max(1, p.FuelCapacity), Amber, 8);
        fuelBar.CustomMinimumSize = new Vector2(90, 8);
        top.AddChild(fuelBar);
        AddRefuelButtons(top, world, station);
        top.AddChild(MakeLabel($"Cargo {p.CargoUsed}/{p.CargoCapacity}", Cyan, 12));
        var cargoBar = MakeBar(p.CargoUsed, Math.Max(1, p.CargoCapacity), Cyan, 8);
        cargoBar.CustomMinimumSize = new Vector2(90, 8);
        top.AddChild(cargoBar);
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        top.AddChild(spacer);
        top.AddChild(MakeLabel($"{world.GetFirm(p.FirmId).Credits:N0} cr", Gold, 13));

        BuildBestExportBanner(world, station);

        // Phase 79: quick-filter pills directly below the best-export banner.
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(filterRow);
        string[] filterLabels = { "[All]", "[In Cargo]", "[Deals \u2264avg]" };
        for (int i = 0; i < filterLabels.Length; i++)
        {
            int filter = i;
            var pill = new Button { Text = filterLabels[i], CustomMinimumSize = new Vector2(0, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            pill.AddThemeFontSizeOverride("font_size", 11);
            if (filter == _marketFilter)
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Colors.White);
            }
            else
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(0.08f, 0.14f, 0.24f, 0.92f), UiTheme.BorderSubtle, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Muted);
            }
            pill.Pressed += () => { _marketFilter = filter; Refresh(world); };
            filterRow.AddChild(pill);
        }

        // Aligned header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        _body.AddChild(header);
        AddHeaderCell(header, "COMMODITY", 128);
        AddHeaderCell(header, "STOCK", 115);
        AddHeaderCell(header, "TREND", 74);
        AddHeaderCell(header, "BUY", 64);
        AddHeaderCell(header, "SELL", 64);
        AddHeaderCell(header, "HELD", 48);
        var tradeHead = MakeLabel("TRADE", Cyan, 11);
        tradeHead.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(tradeHead);

        bool any = false;
        int shown = 0;
        foreach (var c in CommodityCatalog.All)
        {
            if (station.GetCapacity(c) <= 0 && !station.Quotes.Any(q => q.Commodity == c)) continue;
            any = true;
            // Phase 79: quick-filter predicates.
            if (_marketFilter == 1 && p.GetCargo(c) <= 0) continue;
            if (_marketFilter == 2)
            {
                int baseP = CommodityCatalog.BasePrice(c);
                if (station.AvailableToSell(c) <= 0 || baseP <= 0
                    || PlayerActions.GetStationSellPrice(station, c) > baseP) continue;
            }
            shown++;
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 6);
            AddCard(card);
            // Commodity (128)
            var commCell = new HBoxContainer();
            commCell.AddThemeConstantOverride("separation", 4);
            commCell.CustomMinimumSize = new Vector2(128, 0);
            SpriteBank.AddCommodityIcon(commCell, c, 20);
            var nameBox = new VBoxContainer();
            nameBox.AddThemeConstantOverride("separation", 0);
            nameBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            nameBox.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var nameLbl = MakeLabel(c.ToString(), Primary, 12);
            nameLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            nameLbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            nameBox.AddChild(nameLbl);
            // Phase 79: gold CONTRACT badge for the active contract's commodity.
            // PlayerShip has no ActiveContract; ActiveJob is the player's
            // active delivery contract (its Commodity is the contract good).
            if (p.ActiveJob != null && p.ActiveJob.Commodity == c)
            {
                var badge = MakeLabel("CONTRACT", Gold, 10);
                badge.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                badge.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                nameBox.AddChild(badge);
            }
            commCell.AddChild(nameBox);
            card.AddChild(commCell);
            // Stock (115)
            var stockCell = new HBoxContainer();
            stockCell.AddThemeConstantOverride("separation", 4);
            stockCell.CustomMinimumSize = new Vector2(115, 0);
            var bar = MakeBar(station.GetStock(c), Math.Max(1, station.GetCapacity(c)), Emerald, 8);
            bar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            stockCell.AddChild(bar);
            stockCell.AddChild(MakeLabel($"{station.GetStock(c)}/{station.GetCapacity(c)}", Muted, 11));
            card.AddChild(stockCell);
            // Trend (74)
            var series = new List<double>();
            foreach (var snapshot in world.PriceHistory)
                if (snapshot.MeanBuyPrices.TryGetValue(c.ToString(), out double price)) series.Add(price);
            if (series.Count >= 2)
            {
                var spark = new PriceSparkline();
                spark.CustomMinimumSize = new Vector2(74, 22);
                spark.SetSeries(series.ToArray());
                card.AddChild(spark);
            }
            else
            {
                var flat = MakeLabel("—", Muted, 12);
                flat.CustomMinimumSize = new Vector2(74, 0);
                card.AddChild(flat);
            }
            // Prices: buy price with a vs-galaxy-average (base price) badge below it.
            var buyCell = new VBoxContainer();
            buyCell.AddThemeConstantOverride("separation", 1);
            buyCell.CustomMinimumSize = new Vector2(64, 0);
            int buyPrice = PlayerActions.GetStationSellPrice(station, c);
            buyCell.AddChild(MakeLabel($"{buyPrice}", Emerald, 12));
            int basePrice = CommodityCatalog.BasePrice(c);
            string badgeText; Color badgeColor;
            if (basePrice > 0 && buyPrice <= basePrice * 0.92)
            { badgeText = $"-{Math.Round((1.0 - (double)buyPrice / basePrice) * 100):0}%"; badgeColor = Emerald; }
            else if (basePrice > 0 && buyPrice >= basePrice * 1.08)
            { badgeText = $"+{Math.Round(((double)buyPrice / basePrice - 1.0) * 100):0}%"; badgeColor = Coral; }
            else { badgeText = "~avg"; badgeColor = Muted; }
            buyCell.AddChild(MakeLabel(badgeText, badgeColor, 11));
            card.AddChild(buyCell);
            var sellLbl = MakeLabel($"{PlayerActions.GetStationBuyPrice(station, c)}", Amber, 12);
            sellLbl.CustomMinimumSize = new Vector2(64, 0);
            card.AddChild(sellLbl);
            // Held
            int held = p.GetCargo(c);
            var heldLbl = MakeLabel($"{held}", held > 0 ? Cyan : Muted, 12);
            heldLbl.CustomMinimumSize = new Vector2(48, 0);
            card.AddChild(heldLbl);
            // Trade buttons (ExpandFill)
            var trade = new HBoxContainer();
            trade.AddThemeConstantOverride("separation", 4);
            trade.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.AddChild(trade);
            int unitPrice = PlayerActions.GetStationSellPrice(station, c);
            int maxBuy = unitPrice > 0 ? (int)Math.Min(station.AvailableToSell(c), Math.Min(p.CargoFree, world.GetFirm(p.FirmId).Credits / unitPrice)) : 0;
            AddTradeButton(trade, world, c, 1, true, false);
            AddTradeButton(trade, world, c, 5, true, false);
            var maxBtn = new Button { Text = "[Max]", CustomMinimumSize = new Vector2(52, 26), Disabled = maxBuy <= 0 };
            int mb = maxBuy; Commodity mc = c;
            maxBtn.Pressed += () => { var (ok, msg) = PlayerActions.BuyCommodity(world, mc, mb); SetStatus(msg, ok); Refresh(world); };
            trade.AddChild(maxBtn);
            AddTradeButton(trade, world, c, 1, false, false);
            AddTradeButton(trade, world, c, 5, false, false);
            var allBtn = new Button { Text = "[All]", CustomMinimumSize = new Vector2(52, 26), Disabled = held <= 0 };
            int ha = held; Commodity ac = c;
            allBtn.Pressed += () => { var (ok, msg) = PlayerActions.SellCommodity(world, ac, ha); SetStatus(msg, ok); Refresh(world); };
            trade.AddChild(allBtn);
        }
        if (shown == 0)
        {
            if (_marketFilter != 0) AddNote("No commodities match the active filter.");
            else if (!any) AddNote("No commodities are traded at this station.");
        }
        BuildCargoHoldCard(world, station);
    }

    /// <summary>Phase 56: single most profitable local export from this
    /// station, rendered as a 1-row emerald banner above the commodity
    /// table. Hidden when no destination beats the local buy price.</summary>
    void BuildBestExportBanner(EconomyWorld world, Station station)
    {
        Commodity bestCommodity = default;
        Station? bestDest = null;
        int bestBuyPrice = 0;
        int bestSellPrice = 0;
        int bestProfit = 0;
        foreach (var c in CommodityCatalog.All)
        {
            if (station.GetStock(c) <= 0) continue;
            int buyPrice = PlayerActions.GetStationSellPrice(station, c);
            foreach (var dest in world.Stations)
            {
                if (dest.Id == station.Id || dest.GetCapacity(c) <= 0) continue;
                int sellPrice = PlayerActions.GetStationBuyPrice(dest, c);
                int profit = sellPrice - buyPrice;
                if (profit > bestProfit)
                {
                    bestProfit = profit;
                    bestCommodity = c;
                    bestDest = dest;
                    bestBuyPrice = buyPrice;
                    bestSellPrice = sellPrice;
                }
            }
        }
        if (bestProfit <= 0 || bestDest == null) return;
        var banner = new PanelContainer();
        banner.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(Emerald.R, Emerald.G, Emerald.B, 0.12f), Emerald, 1, 5, 10, 6));
        _body.AddChild(banner);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        banner.AddChild(row);
        SpriteBank.AddCommodityIcon(row, bestCommodity, 18);
        var heading = MakeLabel("BEST EXPORT:", Emerald, 12);
        heading.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(heading);
        var detail = MakeLabel($"Buy {bestCommodity} ({bestBuyPrice} cr) \u2192 Sell at {bestDest.Name} ({SystemName(world, bestDest.SystemId)}) for {bestSellPrice} cr (+{bestProfit} cr/u)", Primary, 12);
        detail.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        detail.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(detail);
        var plot = new Button { Text = "[Plot Route]", CustomMinimumSize = new Vector2(88, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        UiTheme.StyleAccentButton(plot, Mint);
        int destSystemId = bestDest.SystemId;
        plot.Pressed += () => { Visible = false; OnPlotRouteSystem?.Invoke(destSystemId); };
        row.AddChild(plot);
    }

    /// <summary>Phase 38: quick-sell strip for the player's cargo hold,
    /// below the commodity trading table.</summary>
    void BuildCargoHoldCard(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var held = CommodityCatalog.All
            .Select(c => (Commodity: c, Qty: p.GetCargo(c)))
            .Where(h => h.Qty > 0)
            .ToList();
        var traded = held
            .Where(h => station.GetCapacity(h.Commodity) > 0
                && PlayerActions.GetStationBuyPrice(station, h.Commodity) > 0)
            .ToList();

        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 6);
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        header.AddChild(new ColorRect { Color = Amber, CustomMinimumSize = new Vector2(3, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        header.AddChild(MakeLabel("YOUR CARGO HOLD", Amber, 12));
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddChild(spacer);
        if (traded.Count > 0)
        {
            var sellAll = new Button { Text = "[Sell All Traded Cargo]", CustomMinimumSize = new Vector2(0, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            UiTheme.StyleAccentButton(sellAll, Amber);
            var snapshot = traded.ToList();
            sellAll.Pressed += () =>
            {
                bool anyOk = false;
                string lastMsg = "";
                foreach (var h in snapshot)
                {
                    var (ok, msg) = PlayerActions.SellCommodity(world, h.Commodity, h.Qty);
                    if (ok) anyOk = true;
                    lastMsg = msg;
                }
                SetStatus(anyOk ? "Sold all traded cargo." : lastMsg, anyOk);
                Refresh(world);
            };
            header.AddChild(sellAll);
        }
        card.AddChild(header);

        if (p.CargoUsed == 0 || held.Count == 0)
        {
            card.AddChild(MakeLabel("Hold empty — buy surplus commodities above to trade across systems.", Muted, 12, autowrap: true));
        }
        else
        {
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 6);
            flow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.AddChild(flow);
            foreach (var h in held)
            {
                var pill = new PanelContainer();
                pill.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.12f), UiTheme.BorderSubtle, 1, 8, 8, 4));
                pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 4);
                SpriteBank.AddCommodityIcon(row, h.Commodity, 18);
                row.AddChild(MakeLabel($"{h.Commodity} ×{h.Qty}", Primary, 12));
                if (station.GetCapacity(h.Commodity) > 0 && PlayerActions.GetStationBuyPrice(station, h.Commodity) > 0)
                {
                    int sellPrice = PlayerActions.GetStationBuyPrice(station, h.Commodity);
                    var sell = new Button
                    {
                        Text = $"[Sell All (+{(long)h.Qty * sellPrice:N0} cr)]",
                        CustomMinimumSize = new Vector2(0, 24),
                        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
                    };
                    UiTheme.StyleAccentButton(sell, Amber);
                    Commodity cc = h.Commodity; int qty = h.Qty;
                    sell.Pressed += () => { var (ok, msg) = PlayerActions.SellCommodity(world, cc, qty); SetStatus(msg, ok); Refresh(world); };
                    row.AddChild(sell);
                }
                else
                {
                    row.AddChild(MakeLabel("(Not traded here)", Muted, 11));
                }
                pill.AddChild(row);
                flow.AddChild(pill);
            }
        }
        AddCard(card);
    }

    void AddHeaderCell(HBoxContainer parent, string text, float width)
    {
        var lbl = MakeLabel(text, Cyan, 11);
        lbl.CustomMinimumSize = new Vector2(width, 0);
        parent.AddChild(lbl);
    }

    void AddTradeButton(HBoxContainer parent, EconomyWorld world, Commodity c, int qty, bool buy, bool _)
    {
        var btn = new Button { Text = buy ? $"[+{qty}]" : $"[-{qty}]", CustomMinimumSize = new Vector2(44, 26) };
        Commodity cc = c; int q = qty;
        btn.Pressed += () =>
        {
            var (ok, msg) = buy ? PlayerActions.BuyCommodity(world, cc, q) : PlayerActions.SellCommodity(world, cc, q);
            SetStatus(msg, ok);
            Refresh(world);
        };
        parent.AddChild(btn);
    }

    // ---- Tab 3: Refit ----

    void BuildRefit(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        _refitShipIndex = Math.Clamp(_refitShipIndex, 0, p.Escorts.Count);
        bool isFlagship = _refitShipIndex == 0;
        PlayerEscortShip? selectedEscort = isFlagship ? null : p.Escorts[_refitShipIndex - 1];
        HullDef hull;
        try { hull = isFlagship ? FlagshipHull(p) : HullCatalog.Get(selectedEscort!.HullId); }
        catch { hull = isFlagship ? FlagshipHull(p) : HullCatalog.PatrolFrigate; }
        string shipName = isFlagship ? p.ShipName : selectedEscort!.Name;
        var fittedWeapons = isFlagship ? p.FittedWeapons : selectedEscort!.FittedWeapons;
        // Ship selector strip: Flagship + one button per escort.
        var selector = new HBoxContainer();
        selector.AddThemeConstantOverride("separation", 6);
        _body.AddChild(selector);
        for (int i = 0; i <= p.Escorts.Count; i++)
        {
            int idx = i;
            string label = i == 0 ? $"{p.ShipName} [FLAG]" : $"{p.Escorts[i - 1].Name} [{p.Escorts[i - 1].HullId}]";
            var btn = new Button { Text = label, CustomMinimumSize = new(0, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (i == _refitShipIndex) UiTheme.StyleAccentButton(btn, Cyan);
            btn.Pressed += () => { _refitShipIndex = idx; Rebuild(); };
            selector.AddChild(btn);
        }
        AddRefitTelemetryStrip(world, hull, fittedWeapons, isFlagship);
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        _body.AddChild(columns);
        var left = new VBoxContainer();
        left.AddThemeConstantOverride("separation", 6);
        left.CustomMinimumSize = new Vector2(270, 0);
        columns.AddChild(left);
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(right);

        var flagship = new VBoxContainer();
        flagship.AddThemeConstantOverride("separation", 4);
        AddFramedSprite(flagship, SpriteBank.HullSpriteName(hull.Id), 96);
        flagship.AddChild(MakeLabel(shipName, Primary, 13));
        flagship.AddChild(MakeLabel(hull.DisplayName, Muted, 12));
        flagship.AddChild(MakeLabel(isFlagship ? $"Hull Mod Slots: {p.InstalledHullMods.Count}/3" : "Standard Factory Fit", Cyan, 12));
        bool hasArmor = isFlagship && p.InstalledHullMods.Contains("heavy_armor");
        bool hasFlux = isFlagship && p.InstalledHullMods.Contains("flux_distributor");
        bool hasThrusters = isFlagship && p.InstalledHullMods.Contains("auxiliary_thrusters");
        flagship.AddChild(MakeLabel($"Shield: {hull.MaxShield:0}", Muted, 12));
        flagship.AddChild(MakeLabel($"Armor: {(hasArmor ? hull.MaxArmor * 1.35 : hull.MaxArmor):0}" + (hasArmor ? " (+35%)" : ""), hasArmor ? Emerald : Muted, 12));
        flagship.AddChild(MakeLabel($"Hull: {hull.MaxHull:0}", Muted, 12));
        flagship.AddChild(MakeLabel($"Flux Cap/Diss: {hull.MaxFlux:0} / {(hasFlux ? hull.FluxDissipation * 1.2 : hull.FluxDissipation):0}" + (hasFlux ? " (+20%)" : ""), hasFlux ? Emerald : Muted, 12));
        flagship.AddChild(MakeLabel($"Speed/Turn: {(hasThrusters ? hull.MaxSpeed * 1.2 : hull.MaxSpeed):0} / {(hasThrusters ? hull.TurnRate * 1.2 : hull.TurnRate):0.0}" + (hasThrusters ? " (+20%)" : ""), hasThrusters ? Emerald : Muted, 12));
        AddCardTo(left, flagship);

        AddQuickLoadoutPresets(right, world, hull, fittedWeapons, isFlagship, selectedEscort, shipName);

        AddSectionTo(right, "WEAPON HARDPOINTS", Cyan);
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            var factory = hull.Hardpoints[i];
            string? fittedId = fittedWeapons.GetValueOrDefault(i);
            WeaponDef? fitted = fittedId == null ? null : WeaponCatalog.TryGet(fittedId);
            bool custom = fitted != null;
            var current = custom ? factory.WithWeapon(fitted!) : factory;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel($"Hardpoint #{i + 1}", Primary, 12));
            head.AddChild(MakePill(ArchetypeBadge(current.Archetype), Cyan));
            head.AddChild(MakeLabel(current.Name, Primary, 12));
            if (custom) head.AddChild(MakePill("CUSTOM", Emerald));
            card.AddChild(head);
            card.AddChild(MakeLabel($"DMG {current.Damage:0}x{current.BurstCount} · RNG {current.Range:0}u · CD {current.CooldownTicks / 30.0:0.0}s · SPD {current.ProjectileSpeed:0}" + (current.SplashRadius > 0 ? $" · SPLASH {current.SplashRadius:0}u" : "") + (current.BeamDurationTicks > 0 ? " · BEAM" : ""), Muted, 12));
            var controls = new HBoxContainer();
            controls.AddThemeConstantOverride("separation", 6);
            var weaponSelector = new OptionButton { CustomMinimumSize = new Vector2(280, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (var w in WeaponCatalog.All)
            {
                weaponSelector.AddItem($"{w.Name} ({ArchetypeBadge(w.Archetype)} · {w.CreditCost:N0} cr)", WeaponCatalog.All.ToList().IndexOf(w));
                weaponSelector.SetItemMetadata(weaponSelector.ItemCount - 1, w.Id);
                if (custom && w.Id == fittedId) weaponSelector.Selected = weaponSelector.ItemCount - 1;
            }
            controls.AddChild(weaponSelector);
            var fit = new Button { Text = "[Fit]", CustomMinimumSize = new Vector2(64, 28) };
            int hpIndex = i;
            fit.Pressed += () =>
            {
                string id = (string)weaponSelector.GetItemMetadata(weaponSelector.Selected);
                var w = WeaponCatalog.TryGet(id);
                if (w == null) { SetStatus($"Unknown weapon '{id}'.", false); return; }
                var (ok, msg) = isFlagship
                    ? PlayerActions.FitFlagshipWeapon(world, hpIndex, w.Id, w.CreditCost)
                    : PlayerActions.FitEscortWeapon(world, selectedEscort!.Id, hpIndex, w.Id, w.CreditCost);
                SetStatus(msg, ok); Refresh(world);
            };
            controls.AddChild(fit);
            card.AddChild(controls);
            AddCardTo(right, card);
        }

        AddSectionTo(right, "HULL MODS", Amber);
        if (!isFlagship)
        {
            right.AddChild(MakeLabel("Hull mods currently apply to Flagship only.", Muted, 12, autowrap: true));
        }
        foreach (var mod in isFlagship ? HullModCatalog.All : Array.Empty<HullModSpec>())
        {
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 8);
            SpriteBank.AddIcon(card, SpriteBank.HullModIconName(mod.Id), 24);
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 2);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            info.AddChild(MakeLabel(mod.Name, Primary, 12));
            info.AddChild(MakeLabel(mod.Summary, Muted, 12, autowrap: true));
            info.AddChild(CostCheckLabel(world, station, mod.MetalCost, mod.HullPartsCost, mod.ElectronicsCost, mod.CreditCost));
            card.AddChild(info);
            if (p.InstalledHullMods.Contains(mod.Id))
            {
                var pill = MakePill("INSTALLED", Emerald);
                pill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                card.AddChild(pill);
                var remove = new Button { Text = "[Remove]", CustomMinimumSize = new Vector2(74, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                UiTheme.StyleAccentButton(remove, Coral);
                string modId = mod.Id;
                remove.Pressed += () => { var (ok, msg) = PlayerActions.RemoveHullMod(world, modId); SetStatus(msg, ok); Refresh(world); };
                card.AddChild(remove);
            }
            else
            {
                var install = new Button { Text = "[Install]", CustomMinimumSize = new Vector2(84, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Disabled = p.InstalledHullMods.Count >= 3 };
                string modId = mod.Id;
                install.Pressed += () => { var (ok, msg) = PlayerActions.InstallHullMod(world, modId); SetStatus(msg, ok); Refresh(world); };
                card.AddChild(install);
            }
            AddCardTo(right, card);
        }
    }

    /// <summary>Phase 86: live fitted firepower/flux telemetry for the
    /// selected ship. Rebuilt by <see cref="Refresh"/> after every weapon
    /// fit or preset, so it always reflects custom fits and hull mods.</summary>
    void AddRefitTelemetryStrip(EconomyWorld world, HullDef hull, IReadOnlyDictionary<int, string> fittedWeapons, bool isFlagship)
    {
        var p = world.Player!;
        bool hasFlux = isFlagship && p.InstalledHullMods.Contains("flux_distributor");
        bool hasTargeting = isFlagship && p.InstalledHullMods.Contains("targeting_core");
        bool hasMissileRacks = isFlagship && p.InstalledHullMods.Contains("missile_racks");
        double fittedDps = 0;
        double maxRange = 0;
        int customCount = 0;
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            var factory = hull.Hardpoints[i];
            HardpointDef effective = factory;
            if (fittedWeapons.TryGetValue(i, out var fittedId) && WeaponCatalog.TryGet(fittedId) is WeaponDef fitted)
            {
                effective = factory.WithWeapon(fitted);
                customCount++;
            }
            int burst = effective.BurstCount + (hasMissileRacks && effective.WeaponKind == "missile" ? 1 : 0);
            fittedDps += effective.Damage * burst * (30.0 / Math.Max(1, effective.CooldownTicks));
            double range = effective.Range * (hasTargeting && effective.WeaponKind != "pd" ? 1.15 : 1.0);
            maxRange = Math.Max(maxRange, range);
        }
        double fluxDiss = hasFlux ? hull.FluxDissipation * 1.2 : hull.FluxDissipation;
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 6));
        _body.AddChild(card);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        card.AddChild(row);
        AddTelemetryCell(row, $"FITTED DPS: {fittedDps:0} DPS", Cyan);
        AddTelemetryCell(row, $"FLUX DISS: {fluxDiss:0}/s", hasFlux ? Emerald : Primary);
        AddTelemetryCell(row, $"MAX RANGE: {maxRange:0}u", hasTargeting ? Emerald : Primary);
        AddTelemetryCell(row, $"HARDPOINTS: {customCount}/{hull.Hardpoints.Length} custom", customCount > 0 ? Gold : Muted);
    }

    void AddTelemetryCell(HBoxContainer parent, string text, Color color)
    {
        var lbl = MakeLabel(text, color, 11);
        lbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        lbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        parent.AddChild(lbl);
    }

    static bool IsPdHardpoint(HardpointDef hp) =>
        hp.WeaponKind == "pd" || hp.Archetype is WeaponArchetype.PointDefense or WeaponArchetype.FlakCannon;

    /// <summary>Target weapon id for a preset on a hardpoint. Non-PD slots
    /// cycle primary/secondary; PD slots always take the preset's PD weapon.
    /// The Siege preset is kind-aware: missile mounts take the secondary
    /// (siege torpedo), ballistic mounts railguns, other mounts the primary
    /// (tachyon lance), PD mounts heavy flak.</summary>
    static string PresetTargetId(HardpointDef hp, int nonPdIndex, string primaryId, string secondaryId, string pdId, bool siege = false)
    {
        if (IsPdHardpoint(hp)) return pdId;
        if (siege)
            return hp.WeaponKind == "missile" || hp.Archetype == WeaponArchetype.MissileSalvo ? secondaryId
                : hp.WeaponKind == "ballistic" ? "railgun_mk1" : primaryId;
        return nonPdIndex % 2 == 0 ? primaryId : secondaryId;
    }

    /// <summary>Hardpoints whose effective weapon differs from the preset
    /// target, paired with the weapon to fit. Factory mounts count as
    /// differing (no fitted id), so a preset always prices a fresh fit.</summary>
    static List<(int Index, WeaponDef Weapon)> PresetChanges(HullDef hull, IReadOnlyDictionary<int, string> fittedWeapons, string primaryId, string secondaryId, string pdId, bool siege = false)
    {
        var changes = new List<(int, WeaponDef)>();
        int nonPd = 0;
        for (int i = 0; i < hull.Hardpoints.Length; i++)
        {
            string targetId = PresetTargetId(hull.Hardpoints[i], nonPd, primaryId, secondaryId, pdId, siege);
            if (!IsPdHardpoint(hull.Hardpoints[i])) nonPd++;
            string? currentId = fittedWeapons.TryGetValue(i, out var id) && WeaponCatalog.TryGet(id) != null ? id : null;
            if (currentId == targetId) continue;
            if (WeaponCatalog.TryGet(targetId) is WeaponDef w) changes.Add((i, w));
        }
        return changes;
    }

    void AddQuickLoadoutPresets(VBoxContainer parent, EconomyWorld world, HullDef hull, Dictionary<int, string> fittedWeapons, bool isFlagship, PlayerEscortShip? selectedEscort, string shipName)
    {
        AddSectionTo(parent, "QUICK LOADOUT PRESETS", Gold);
        var strip = new HBoxContainer();
        strip.AddThemeConstantOverride("separation", 6);
        parent.AddChild(strip);
        var presets = new[]
        {
            ("Brawler", "light_autocannon", "plasma_cannon", "flak_cannon", false),
            ("Rail", "railgun_mk1", "missile_salvo", "pd_laser", false),
            ("Beam", "plasma_lance", "pulse_laser", "pd_laser", false),
            ("Siege", "tachyon_lance", "siege_torpedo", "heavy_flak", true),
        };
        foreach (var (presetName, primaryId, secondaryId, pdId, siege) in presets)
        {
            var changes = PresetChanges(hull, fittedWeapons, primaryId, secondaryId, pdId, siege);
            long total = changes.Sum(c => c.Weapon.CreditCost);
            var btn = new Button
            {
                Text = total > 0 ? $"{presetName} ({total:N0}cr)" : $"{presetName} (Fitted)",
                CustomMinimumSize = new(0, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = changes.Count == 0
                    ? $"{shipName} already has the {presetName} preset fitted."
                    : $"Fit {changes.Count} hardpoint(s) on {shipName} for {total:N0} cr total."
            };
            string name = presetName; string pri = primaryId; string sec = secondaryId; string pd = pdId; bool isSiege = siege;
            bool flag = isFlagship; PlayerEscortShip? escort = selectedEscort; string sname = shipName;
            btn.Pressed += () => ApplyLoadoutPreset(world, hull, fittedWeapons, flag, escort, sname, name, pri, sec, pd, isSiege);
            strip.AddChild(btn);
        }
        var reset = new Button
        {
            Text = "Factory Reset",
            CustomMinimumSize = new(0, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = $"Clear custom fits on {shipName} and restore factory hull mounts (0 cr)."
        };
        Dictionary<int, string> dict = fittedWeapons; string rname = shipName;
        reset.Pressed += () =>
        {
            dict.Clear();
            SetStatus($"Factory reset applied to {rname}: factory hull mounts restored (free).", true);
            Refresh(world);
        };
        strip.AddChild(reset);
    }

    void ApplyLoadoutPreset(EconomyWorld world, HullDef hull, IReadOnlyDictionary<int, string> fittedWeapons, bool isFlagship, PlayerEscortShip? selectedEscort, string shipName, string presetName, string primaryId, string secondaryId, string pdId, bool siege = false)
    {
        var changes = PresetChanges(hull, fittedWeapons, primaryId, secondaryId, pdId, siege);
        long total = changes.Sum(c => c.Weapon.CreditCost);
        long credits = world.GetFirm(world.Player!.FirmId).Credits;
        if (credits < total)
        {
            SetStatus($"Need {total:N0} cr for the {presetName} preset on {shipName} (have {credits:N0} cr).", false);
            return;
        }
        foreach (var (hpIndex, weapon) in changes)
        {
            var (ok, msg) = isFlagship
                ? PlayerActions.FitFlagshipWeapon(world, hpIndex, weapon.Id, weapon.CreditCost)
                : PlayerActions.FitEscortWeapon(world, selectedEscort!.Id, hpIndex, weapon.Id, weapon.CreditCost);
            if (!ok) { SetStatus(msg, false); Refresh(world); return; }
        }
        SetStatus($"Applied {presetName} preset to {shipName}.", true);
        Refresh(world);
    }

    // ---- Tab 4: Shipyard ----

    void BuildShipyard(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        if (p.Escorts.Count > 0)
        {
            AddSection("COMMISSIONED ESCORTS (SELL / DECOMMISSION)", Coral);
            foreach (var escort in p.Escorts.ToList())
            {
                HullDef hull;
                try { hull = HullCatalog.Get(escort.HullId); } catch { hull = HullCatalog.PatrolFrigate; }
                long resale = PlayerActions.EscortResaleValue(escort);
                var card = new HBoxContainer();
                card.AddThemeConstantOverride("separation", 10);
                AddSpritePreview(card, SpriteBank.HullSpriteName(hull.Id), 40);
                var center = new VBoxContainer();
                center.AddThemeConstantOverride("separation", 2);
                center.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var head = new HBoxContainer();
                head.AddThemeConstantOverride("separation", 6);
                head.AddChild(MakeLabel(escort.Name, Primary, 13));
                head.AddChild(MakeLabel(hull.DisplayName, Muted, 12));
                center.AddChild(head);
                center.AddChild(MakeLabel($"Hull {escort.HullFraction * 100:0}%  ·  CR {escort.CombatReadiness * 100:0}%  ·  Order: {escort.DefaultOrder}", Muted, 12));
                center.AddChild(MakeLabel($"+{resale:N0} cr", Emerald, 12));
                card.AddChild(center);
                var sell = new Button { Text = $"[Decommission (+{resale:N0} cr)]", CustomMinimumSize = new Vector2(190, 32), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                UiTheme.StyleAccentButton(sell, Coral);
                int escortId = escort.Id;
                sell.Pressed += () => { var (ok, msg) = PlayerActions.SellEscortShip(world, escortId); SetStatus(msg, ok); Refresh(world); };
                card.AddChild(sell);
                AddCard(card);
            }
        }
        // Phase 86: role filter pills, matching the Market filter pills.
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(filterRow);
        string[] filterLabels = { "[All]", "[Escorts]", "[Capitals]", "[Freighters]" };
        for (int i = 0; i < filterLabels.Length; i++)
        {
            int filter = i;
            var pill = new Button { Text = filterLabels[i], CustomMinimumSize = new Vector2(0, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            pill.AddThemeFontSizeOverride("font_size", 11);
            if (filter == _shipyardFilter)
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Colors.White);
            }
            else
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(0.08f, 0.14f, 0.24f, 0.92f), UiTheme.BorderSubtle, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Muted);
            }
            pill.Pressed += () => { _shipyardFilter = filter; Refresh(world); };
            filterRow.AddChild(pill);
        }
        AddSection("ESCORT HULLS", Cyan);
        int shownHulls = 0;
        foreach (var hullId in EscortHulls)
        {
            HullDef hull;
            try { hull = HullCatalog.Get(hullId); } catch { continue; }
            if (!MatchesShipyardFilter(hull, _shipyardFilter)) continue;
            shownHulls++;
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 10);
            AddFramedSprite(card, SpriteBank.HullSpriteName(hullId), 64);
            var center = new VBoxContainer();
            center.AddThemeConstantOverride("separation", 3);
            center.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel(hull.DisplayName, Primary, 13));
            var rolePill = MakePill(hull.Role.ToUpperInvariant(), Cyan);
            rolePill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            head.AddChild(rolePill);
            var sysPill = MakePill($"SYS: {hull.ShipSystem}", Violet);
            sysPill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            head.AddChild(sysPill);
            center.AddChild(head);
            var flagship = FlagshipHull(world.Player!);
            var stats = new HBoxContainer();
            stats.AddThemeConstantOverride("separation", 8);
            stats.AddChild(MakeLabel($"DPS {HullDps(hull):0}", Gold, 12));
            stats.AddChild(DeltaTag("SHD", hull.MaxShield, flagship.MaxShield));
            stats.AddChild(DeltaTag("ARM", hull.MaxArmor, flagship.MaxArmor));
            stats.AddChild(DeltaTag("HULL", hull.MaxHull, flagship.MaxHull));
            stats.AddChild(DeltaTag("SPD", hull.MaxSpeed, flagship.MaxSpeed));
            stats.AddChild(DeltaTag("FLUX", hull.MaxFlux, flagship.MaxFlux));
            center.AddChild(stats);
            center.AddChild(MakeLabel($"MASS {hull.Mass:0}t", Cyan, 11));
            center.AddChild(MakeLabel(HullCatalog.RoleDoctrine(hull), Cyan, 11, autowrap: true));
            string weapons = "Weapons: " + string.Join(" · ", hull.Hardpoints.Select(hp => $"{hp.Name} ({ArchetypeBadge(hp.Archetype)})"));
            center.AddChild(MakeLabel(weapons, Muted, 12, autowrap: true));
            center.AddChild(CostCheckLabel(world, station, 4, 3, 2, 600));
            card.AddChild(center);
            var commission = new Button { Text = "[Commission]", CustomMinimumSize = new Vector2(118, 32), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Disabled = !CanAfford(world, station, 4, 3, 2, 600) };
            UiTheme.StyleAccentButton(commission, Cyan);
            string id = hullId;
            commission.Pressed += () => { var (ok, msg) = PlayerActions.BuyEscortShip(world, id); SetStatus(msg, ok); Refresh(world); };
            card.AddChild(commission);
            AddCard(card);
        }
        if (shownHulls == 0) AddNote("No hulls match the active filter.");
        AddNote($"Escort cost is fixed: 600 cr plus 4 Metal, 3 HullParts and 2 Electronics from {station.Name}.");
    }

    static bool MatchesShipyardFilter(HullDef hull, int filter) => filter switch
    {
        1 => hull.Role is "fighter" or "corvette" or "frigate" or "destroyer",
        2 => hull.Role is "cruiser" or "carrier",
        3 => hull.Role == "freighter",
        _ => true
    };

    // ---- Tab 5: Modules ----

    static string ModuleDisplayName(string id) => id switch
    {
        "storage_bay" => "Storage Bay",
        "production_wing" => "Production Wing",
        "solar_array" => "Solar Array",
        "defense_turret" => "Defense Turret",
        _ => id
    };

    static string ModuleDescription(string id) => id switch
    {
        "storage_bay" => "Expands station stock capacity for all commodities.",
        "production_wing" => "Boosts production output and cycle efficiency.",
        "solar_array" => "Cuts fuel and energy overhead for station operations.",
        "defense_turret" => "Strengthens station security against hostile incursions.",
        _ => ""
    };

    void BuildModules(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        bool owns = p.FirmId == station.OwnerFirmId;
        var owner = world.GetFirm(station.OwnerFirmId);
        var banner = new PanelContainer();
        banner.AddThemeStyleboxOverride("panel", owns
            ? UiTheme.MakeBox(new Color(Emerald.R, Emerald.G, Emerald.B, 0.12f), Emerald, 1, 5, 10, 6)
            : UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.10f), Amber, 1, 5, 10, 6));
        _body.AddChild(banner);
        var bannerLabel = MakeLabel(owns
            ? $"PLAYER-OWNED FACILITY \u00B7 {station.InstalledModules.Count}/4 modules installed \u00B7 Build upgrades below using station stock & credits."
            : $"OWNED BY {owner.Name.ToUpperInvariant()} \u00B7 Module construction requires station ownership. Build your own Mine (3,200 cr) or Refinery (3,200 cr) via the right sidebar ENTERPRISE panel.",
            owns ? Colors.White : Primary, 12, autowrap: true);
        bannerLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        banner.AddChild(bannerLabel);
        AddSection("STATION MODULES", Cyan);
        foreach (var mod in StationModules.All)
        {
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 8);
            SpriteBank.AddIcon(card, SpriteBank.StationModuleIconName(mod.Id), 24);
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 2);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var nameRow = new HBoxContainer();
            nameRow.AddThemeConstantOverride("separation", 6);
            nameRow.AddChild(MakeLabel(ModuleDisplayName(mod.Id), Primary, 12));
            var statPill = ModuleStatPill(mod.Id);
            if (statPill != null) nameRow.AddChild(statPill);
            info.AddChild(nameRow);
            info.AddChild(MakeLabel(ModuleDescription(mod.Id), Muted, 12, autowrap: true));
            info.AddChild(CostCheckLabel(world, station, mod.MetalCost, mod.HullPartsCost, mod.ElectronicsCost, mod.CreditCost));
            card.AddChild(info);
            if (station.InstalledModules.Contains(mod.Id))
            {
                var pill = MakePill("INSTALLED", Emerald);
                pill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
                card.AddChild(pill);
            }
            else
            {
                var build = new Button { Text = "[Build]", CustomMinimumSize = new Vector2(84, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Disabled = !owns };
                string modId = mod.Id;
                build.Pressed += () =>
                {
                    bool ok = Simulator.TryInstallStationModule(world, station, modId);
                    SetStatus(ok ? $"Built {ModuleDisplayName(modId)} at {station.Name}." : $"Cannot build {ModuleDisplayName(modId)}: insufficient owner funds or materials.", ok);
                    Refresh(world);
                };
                card.AddChild(build);
            }
            AddCard(card);
        }
    }

    Label? ModuleStatPill(string id)
    {
        Label? pill = id switch
        {
            "storage_bay" => MakePill("+40% CAPACITY", Cyan),
            "production_wing" => MakePill("+25% OUTPUT", Emerald),
            "solar_array" => MakePill("-30% FUEL OVERHEAD", Amber),
            "defense_turret" => MakePill("+SECURITY / RAID DEFENSE", Violet),
            _ => null
        };
        if (pill != null) pill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        return pill;
    }

    // ---- Tab 6: Faction Desk ----

    void BuildFactionDesk(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var owner = world.GetFirm(station.OwnerFirmId);
        int factionId = owner.FactionId;
        var faction = world.Factions.FirstOrDefault(f => f.Id == factionId);
        AddSection("OWNING FACTION", Cyan);
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 4);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        AddFactionEmblem(head, factionId, 32);
        SpriteBank.AddFramedPortrait(head, SpriteBank.FactionPortraitName(factionId), 72);
        head.AddChild(MakeLabel(faction != null ? $"{faction.Name}  [{faction.Code}]" : $"Independent / Firm {owner.Id} ({owner.Name})", Primary, 13));
        card.AddChild(head);
        if (faction == null)
        {
            card.AddChild(MakeLabel("This station has no faction owner; no commission is available here.", Muted, 12, autowrap: true));
            AddCard(card);
            return;
        }
        int standing = p.GetStanding(factionId);
        var standingBar = new ProgressBar { MinValue = -100, MaxValue = 100, Value = standing, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) };
        standingBar.AddThemeStyleboxOverride("background", UiTheme.MakeBox(new Color(0.05f, 0.09f, 0.15f, 0.9f), UiTheme.BorderSubtle, 1, 3, 0, 0));
        standingBar.AddThemeStyleboxOverride("fill", UiTheme.MakeBox(new Color(standing >= 0 ? Emerald : Coral), Colors.Transparent, 0, 3, 0, 0));
        card.AddChild(standingBar);
        card.AddChild(MakeLabel($"Standing: {standing:+#;-#;0}  (-100..+100)", standing >= 0 ? Emerald : Coral, 12));
        card.AddChild(MakeLabel($"Commission requires standing +25. Total stipends received: {p.TotalStipendsReceived:N0} cr.", Muted, 12));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        if (p.CommissionFactionId == factionId)
        {
            var resign = new Button { Text = "[Resign Commission]", CustomMinimumSize = new(0, 26) };
            resign.Pressed += () => { var (ok, msg) = PlayerActions.ResignCommission(world); SetStatus(msg, ok); Refresh(world); };
            row.AddChild(resign);
        }
        else
        {
            var accept = new Button { Text = "[Accept Commission]", CustomMinimumSize = new(0, 26) };
            int fid = factionId;
            accept.Pressed += () => { var (ok, msg) = PlayerActions.AcceptCommission(world, fid); SetStatus(msg, ok); Refresh(world); };
            row.AddChild(accept);
        }
        card.AddChild(row);
        AddCard(card);
        AddBountyCard(world, station);

        // 4-tier Market Intel ladder
        AddSection("MARKET INTEL", Violet);
        int currentTier = p.GetMarketIntelTier(factionId);
        for (int tier = 1; tier <= 4; tier++)
        {
            var (reqStanding, cost) = PlayerActions.MarketIntelRequirement(tier);
            var rowCard = new HBoxContainer();
            rowCard.AddThemeConstantOverride("separation", 8);
            rowCard.AddChild(MakeLabel($"Tier {tier}", Primary, 12));
            rowCard.AddChild(MakeLabel(PlayerShip.MarketIntelTierLabel(tier), Muted, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            rowCard.AddChild(spacer);
            if (tier <= currentTier)
            {
                rowCard.AddChild(MakePill("UNLOCKED", Emerald));
            }
            else if (tier == currentTier + 1)
            {
                bool canUpgrade = standing >= reqStanding && world.GetFirm(p.FirmId).Credits >= cost;
                rowCard.AddChild(MakePill($"NEXT · {reqStanding}+ · {cost:N0} cr", Cyan));
                var upgrade = new Button { Text = "[Upgrade]", CustomMinimumSize = new Vector2(84, 28), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, Disabled = !canUpgrade };
                int fid = factionId;
                upgrade.Pressed += () => { var (ok, msg) = PlayerActions.UpgradeMarketIntel(world, fid); SetStatus(msg, ok); Refresh(world); };
                rowCard.AddChild(upgrade);
            }
            else
            {
                rowCard.AddChild(MakePill($"LOCKED · {reqStanding}+ · {cost:N0} cr", Muted));
            }
            AddCard(rowCard);
        }
    }

    // ---- Tab 7: Station Info ----

    void BuildStationInfo(EconomyWorld world, Station station)
    {
        var owner = world.GetFirm(station.OwnerFirmId);
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        _body.AddChild(columns);
        var left = new VBoxContainer();
        left.AddThemeConstantOverride("separation", 6);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(left);
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(right);

        var stockCard = new VBoxContainer();
        stockCard.AddThemeConstantOverride("separation", 4);
        stockCard.AddChild(MakeLabel("STOCK", Cyan, 12));
        bool anyStock = false;
        foreach (var c in CommodityCatalog.All)
        {
            int cap = station.GetCapacity(c);
            if (cap <= 0) continue;
            anyStock = true;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(row, c, 18);
            var nameLbl = MakeLabel(c.ToString(), Primary, 12);
            nameLbl.CustomMinimumSize = new Vector2(90, 0);
            row.AddChild(nameLbl);
            var bar = MakeBar(station.GetStock(c), cap, Emerald, 10);
            bar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(bar);
            row.AddChild(MakeLabel($"{station.GetStock(c)}/{cap}", Muted, 12));
            stockCard.AddChild(row);
        }
        if (!anyStock) stockCard.AddChild(MakeLabel("No stock capacities configured.", Muted, 12));
        AddCardTo(left, stockCard);

        var modCard = new VBoxContainer();
        modCard.AddThemeConstantOverride("separation", 4);
        modCard.AddChild(MakeLabel("INSTALLED MODULES", Cyan, 12));
        if (station.InstalledModules.Count == 0) modCard.AddChild(MakeLabel("No modules installed.", Muted, 12));
        foreach (var modId in station.InstalledModules)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddIcon(row, SpriteBank.StationModuleIconName(modId), 18);
            row.AddChild(MakeLabel(ModuleDisplayName(modId), Primary, 12));
            modCard.AddChild(row);
        }
        AddCardTo(left, modCard);

        var prodCard = new VBoxContainer();
        prodCard.AddThemeConstantOverride("separation", 4);
        prodCard.AddChild(MakeLabel("PRODUCTION CHAINS", Cyan, 12));
        if (station.Production.Count == 0) prodCard.AddChild(MakeLabel("No production rules.", Muted, 12));
        foreach (var r in station.Production)
        {
            bool starved = r.Inputs.Any(i => station.GetStock(i.Commodity) < i.Quantity);
            bool outputFull = r.Status.StartsWith("Paused: Output storage full", StringComparison.Ordinal);
            bool paused = r.Status.StartsWith("Paused", StringComparison.Ordinal);
            string pillText; Color pillColor;
            if (starved || r.Status.StartsWith("Missing", StringComparison.Ordinal)) { pillText = "STARVED"; pillColor = Coral; }
            else if (outputFull) { pillText = "WAITING"; pillColor = Amber; }
            else if (paused) { pillText = "STALLED"; pillColor = Amber; }
            else { pillText = "ACTIVE"; pillColor = Emerald; }

            var chain = new VBoxContainer();
            chain.AddThemeConstantOverride("separation", 4);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            var nameLbl = MakeLabel(r.Name, Primary, 12);
            nameLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            head.AddChild(nameLbl);
            var pill = MakePill(pillText, pillColor);
            pill.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            head.AddChild(pill);
            chain.AddChild(head);

            var flow = new HBoxContainer();
            flow.AddThemeConstantOverride("separation", 6);
            if (r.Inputs.Length == 0)
            {
                flow.AddChild(MakeLabel("extraction", Muted, 12));
            }
            else
            {
                foreach (var i in r.Inputs)
                {
                    bool ok = station.GetStock(i.Commodity) >= i.Quantity;
                    var token = new HBoxContainer();
                    token.AddThemeConstantOverride("separation", 4);
                    SpriteBank.AddCommodityIcon(token, i.Commodity, 18);
                    token.AddChild(MakeLabel(ok ? $"{i.Quantity} {i.Commodity}" : $"{i.Quantity} {i.Commodity} (low)", ok ? Emerald : Coral, 12));
                    flow.AddChild(token);
                }
            }
            var arrow = MakeLabel("→", Cyan, 14);
            arrow.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            flow.AddChild(arrow);
            foreach (var o in r.Outputs)
            {
                var token = new HBoxContainer();
                token.AddThemeConstantOverride("separation", 4);
                SpriteBank.AddCommodityIcon(token, o.Commodity, 18);
                token.AddChild(MakeLabel($"{o.Quantity} {o.Commodity}", Primary, 12));
                flow.AddChild(token);
            }
            chain.AddChild(flow);
            chain.AddChild(MakeLabel($"{r.TicksPerCycle} ticks/cycle · {r.CyclesCompleted} cycles completed", Muted, 11));
            if (starved)
            {
                string missing = string.Join(", ", r.Inputs.Where(i => station.GetStock(i.Commodity) < i.Quantity)
                    .Select(i => $"{i.Commodity} (have {station.GetStock(i.Commodity)}, need {i.Quantity})"));
                chain.AddChild(MakeLabel($"Missing input: {missing}", pillColor, 11, autowrap: true));
            }
            else if (paused)
                chain.AddChild(MakeLabel(r.Status, pillColor, 11, autowrap: true));
            AddCardTo(prodCard, chain, pillColor);
        }
        AddCardTo(right, prodCard);

        var demandCard = new VBoxContainer();
        demandCard.AddThemeConstantOverride("separation", 4);
        demandCard.AddChild(MakeLabel("DEMANDS", Cyan, 12));
        if (station.Demands.Count == 0) demandCard.AddChild(MakeLabel("No demands.", Muted, 12));
        foreach (var d in station.Demands)
        {
            bool shortage = d.Status.StartsWith("Shortage", StringComparison.Ordinal);
            int stock = station.GetStock(d.Commodity);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(row, d.Commodity, 18);
            var nameLbl = MakeLabel(d.Commodity.ToString(), Primary, 12);
            nameLbl.CustomMinimumSize = new Vector2(90, 0);
            row.AddChild(nameLbl);
            var bar = MakeBar(stock, Math.Max(1, d.TargetStock), shortage ? Coral : Emerald, 10);
            bar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(bar);
            row.AddChild(MakeLabel($"{stock}/{d.TargetStock}", shortage ? Coral : Muted, 12));
            var pill = MakePill(shortage ? "SHORTAGE" : "SUPPLIED", shortage ? Coral : Emerald);
            pill.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(pill);
            demandCard.AddChild(row);
            demandCard.AddChild(MakeLabel($"consume {d.ConsumePerCycle}/{d.TicksPerCycle} ticks · {d.Status}", shortage ? Coral : Muted, 11, autowrap: true));
        }
        demandCard.AddChild(MakeLabel($"{station.Name} · {station.Role} · Owner: {owner.Name} · {SystemName(world, station.SystemId)}" + (station.Population > 0 ? $" · Pop: {station.Population:N0}" : "") + (station.RationingActive ? " · RATIONING" : ""), Muted, 11, autowrap: true));
        AddCardTo(right, demandCard);
    }
}

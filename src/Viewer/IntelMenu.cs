using Godot;
using Voidwright.Combat;
using Voidwright.Economy;

/// <summary>
/// Tabbed Galaxy Intel overlay: Factions &amp; Diplomacy, Market &amp; Trade,
/// Corporations, and Events &amp; Security. Styled with <see cref="UiTheme"/>.
/// <see cref="Refresh"/> is a no-op while hidden, so a closed menu costs
/// nothing on UI refresh ticks.
/// </summary>
public sealed partial class IntelMenu : PanelContainer
{
    static readonly Color Emerald = new("5de397");
    static readonly Color Coral = new("ff7a7a");
    static readonly Color Amber = new("ffb347");
    static readonly Color Violet = new("b88cff");
    static readonly Color Cyan = new("5cc8ff");
    static readonly Color Gold = new("ffd75e");
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");

    static readonly string[] TabNames = { "Factions", "Market", "Trade Routes", "Systems", "Corporations", "Events", "Codex" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly HBoxContainer _dirSearchBar = new();
    readonly LineEdit _dirSearchText = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Button[] _tabButtons = new Button[7];

    EconomyWorld? _world;
    int _activeTab;
    int _codexSection = 0;
    int _dirFilterFaction = -1;
    bool _dirStationsOnly = false;
    bool _dirBookmarkedOnly = false;
    Commodity? _marketFilterCommodity = null;
    // Phase 81: Chronicle category filter. 0 = All, 1 = Combat, 2 = Economy, 3 = Politics, 4 = Player.
    int _eventFilter = 0;
    // Phase 88: Codex live search + weapon damage-type filter (null = All).
    string _codexQuery = "";
    DamageType? _codexDamageFilter = null;
    bool _codexRestoreFocus = false;

    /// <summary>Invoked with a system id when a <c>[Map]</c> button is pressed.</summary>
    public Action<int>? OnFocusSystem { get; set; }

    /// <summary>Invoked with a system id when an <c>[Autopilot]</c> button is pressed.</summary>
    public Action<int>? OnAutopilotSystem { get; set; }

    public IntelMenu()
    {
        Visible = false;
        // Reset the Chronicle filter on each modal open; preserve it across
        // Refresh() calls while the modal stays open.
        VisibilityChanged += () => { if (Visible) { _eventFilter = 0; _codexQuery = ""; _codexDamageFilter = null; } };
        MouseFilter = Control.MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.MakeModalStyle());
        _root.AddThemeConstantOverride("separation", 8);
        AddChild(_root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        _root.AddChild(header);
        var title = new Label { Text = "GALAXY INTEL" };
        title.AddThemeFontSizeOverride("font_size", 16);
        title.AddThemeColorOverride("font_color", Cyan);
        header.AddChild(title);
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
        // Persistent Systems Directory search bar: lives outside _body so
        // Rebuild() (which frees _body children) never destroys the LineEdit
        // or drops focus/caret while typing. Only _body is rebuilt on change.
        _dirSearchBar.AddThemeConstantOverride("separation", 6);
        _dirSearchBar.Visible = false;
        _root.AddChild(_dirSearchBar);
        _dirSearchBar.AddChild(MakeLabel("Filter:", Cyan, 12));
        _dirSearchText.PlaceholderText = "Filter by system name...";
        _dirSearchText.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _dirSearchText.CustomMinimumSize = new Vector2(0, 26);
        _dirSearchText.TextChanged += text => { _dirSearchText.Text = text; Rebuild(); };
        _dirSearchBar.AddChild(_dirSearchText);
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

        SelectTab(0);
    }

    /// <summary>Centres the panel on the viewport, above the Command Bar.</summary>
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
        _dirSearchBar.Visible = _activeTab == 3;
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

    /// <summary>Rebuilds the active tab. Zero work while hidden.</summary>
    public void Refresh(EconomyWorld? world)
    {
        if (!Visible) return;
        _world = world;
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }
        if (_world == null)
        {
            AddNote("No active economy world.");
            return;
        }
        switch (_activeTab)
        {
            case 0: BuildFactions(_world); break;
            case 1: BuildMarket(_world); break;
            case 2: BuildTradeRoutes(_world); break;
            case 3: BuildSystemsDirectory(_world); break;
            case 4: BuildCorporations(_world); break;
            case 5: BuildEvents(_world); break;
            case 6: BuildCodex(_world); break;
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

    void AddSection(string title, Color color)
    {
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 6);
        _body.AddChild(header);
        header.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(3, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
        header.AddChild(MakeLabel(title, color, 12));
    }

    void AddNote(string text) => _body.AddChild(MakeLabel(text, Muted, 12, autowrap: true));

    /// <summary>Compact <c>[Map]</c> button; added to <paramref name="parent"/> immediately.</summary>
    /// <summary>Compact mint <c>[Autopilot]</c> button; closes Intel on press.</summary>
    void AddAutopilotButton(Control parent, int systemId, string text = "[Autopilot]")
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(86, 22),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        UiTheme.StyleAccentButton(btn, Emerald);
        btn.Pressed += () => { Visible = false; OnAutopilotSystem?.Invoke(systemId); };
        parent.AddChild(btn);
    }

    void AddMapButton(Control parent, int systemId)
    {
        var btn = new Button
        {
            Text = "[Map]",
            CustomMinimumSize = new Vector2(52, 22),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        UiTheme.StyleAccentButton(btn, Cyan);
        btn.Pressed += () => OnFocusSystem?.Invoke(systemId);
        parent.AddChild(btn);
    }

    static void AddFactionEmblem(Control parent, int factionId)
    {
        string? name = SpriteBank.FactionEmblemName(factionId);
        if (name == null) return;
        var tex = SpriteBank.Get(name);
        if (tex == null) return;
        parent.AddChild(new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new Vector2(28, 28),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        });
    }

    /// <summary>Two-column row: muted key, primary value.</summary>
    void AddRow(string key, string value, Color valueColor)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var k = MakeLabel(key, Muted, 12);
        k.CustomMinimumSize = new Vector2(220, 0);
        row.AddChild(k);
        row.AddChild(MakeLabel(value, valueColor, 12));
        _body.AddChild(row);
    }

    void AddCard(Control content)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 8));
        card.AddChild(content);
        _body.AddChild(card);
    }

    static Color FactionColor(int factionId, string code) => code switch
    {
        "CORE" => new("6fa8dc"),
        "RIM" => new("ff8a5c"),
        "GUILD" => new("5de397"),
        _ => factionId switch { 1 => new("6fa8dc"), 2 => new("ff8a5c"), 3 => new("5de397"), _ => new("c9a8ff") }
    };

    static string FactionName(EconomyWorld world, int id) =>
        world.Factions.FirstOrDefault(f => f.Id == id)?.Name ?? $"Faction {id}";

    static string FactionCode(EconomyWorld world, int id) =>
        world.Factions.FirstOrDefault(f => f.Id == id)?.Code ?? id.ToString();

    static string SystemName(EconomyWorld world, int systemId) =>
        systemId >= 0 && systemId < world.Map.Systems.Length
            ? (string.IsNullOrEmpty(world.Map.Systems[systemId].Name) ? $"VW-{systemId:D5}" : world.Map.Systems[systemId].Name)
            : $"System {systemId}";

    static string StationName(EconomyWorld world, int stationId) =>
        stationId >= 0 && stationId < world.Stations.Count ? world.Stations[stationId].Name : $"Station {stationId}";

    // ---- Tab 1: Factions & Diplomacy ----

    void BuildFactions(EconomyWorld world)
    {
        AddSection("FACTIONS", Cyan);
        if (world.Factions.Count == 0) AddNote("No factions in this galaxy.");
        var territory = Simulator.ComputeFactionTerritoryCounts(world);
        foreach (var f in world.Factions.OrderBy(f => f.Id))
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            AddFactionEmblem(head, f.Id);
            SpriteBank.AddFramedPortrait(head, SpriteBank.FactionPortraitName(f.Id), 44);
            head.AddChild(new ColorRect { Color = FactionColor(f.Id, f.Code), CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
            head.AddChild(MakeLabel($"{f.Name}  [{f.Code}]", Primary, 13));
            if (world.Player != null && world.Player.CommissionFactionId == f.Id)
                head.AddChild(MakeLabel("COMMISSIONED", Amber, 11));
            int firstSystem = world.Map.Systems.FirstOrDefault(s => Simulator.GetSystemOwnerFactionId(world, s.Id) == f.Id)?.Id ?? -1;
            if (firstSystem >= 0) AddMapButton(head, firstSystem);
            card.AddChild(head);
            int stations = world.Stations.Count(st => st.OwnerFirmId >= 0 && st.OwnerFirmId < world.Firms.Count && world.Firms[st.OwnerFirmId].FactionId == f.Id);
            card.AddChild(MakeLabel($"Systems controlled: {territory.GetValueOrDefault(f.Id)}   ·   Stations: {stations}", Muted, 12));
            if (world.Player != null)
            {
                int standing = world.Player.GetStanding(f.Id);
                card.AddChild(MakeLabel($"Player standing: {standing:+#;-#;0}", standing >= 0 ? Emerald : Coral, 12));
                card.AddChild(MakeLabel($"Intel: {PlayerShip.MarketIntelTierLabel(world.Player.GetMarketIntelTier(f.Id))}", Cyan, 12));
            }
            AddCard(card);
        }

        AddSection("DIPLOMACY MATRIX", Violet);
        var factions = world.Factions.OrderBy(f => f.Id).ToList();
        if (factions.Count < 2)
        {
            AddNote("Diplomacy matrix needs at least two factions.");
        }
        else
        {
            var grid = new GridContainer { Columns = 1 + factions.Count };
            grid.AddThemeConstantOverride("h_separation", 4);
            grid.AddThemeConstantOverride("v_separation", 4);
            grid.AddChild(new Control { CustomMinimumSize = new Vector2(64, 22) });
            foreach (var col in factions)
            {
                var h = MakeLabel(col.Code, FactionColor(col.Id, col.Code), 12);
                h.HorizontalAlignment = HorizontalAlignment.Center;
                h.CustomMinimumSize = new Vector2(84, 22);
                h.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                grid.AddChild(h);
            }
            foreach (var rowFaction in factions)
            {
                var rh = MakeLabel(rowFaction.Code, FactionColor(rowFaction.Id, rowFaction.Code), 12);
                rh.HorizontalAlignment = HorizontalAlignment.Center;
                rh.CustomMinimumSize = new Vector2(64, 44);
                rh.VerticalAlignment = VerticalAlignment.Center;
                grid.AddChild(rh);
                foreach (var colFaction in factions)
                {
                    if (rowFaction.Id == colFaction.Id)
                    {
                        var diag = new PanelContainer();
                        diag.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(Muted.R, Muted.G, Muted.B, 0.08f), UiTheme.BorderSubtle, 1, 4, 6, 4));
                        diag.CustomMinimumSize = new Vector2(84, 44);
                        diag.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                        var d = MakeLabel("—", Muted, 14);
                        d.HorizontalAlignment = HorizontalAlignment.Center;
                        d.VerticalAlignment = VerticalAlignment.Center;
                        d.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
                        diag.AddChild(d);
                        grid.AddChild(diag);
                        continue;
                    }
                    var rel = world.GetRelation(rowFaction.Id, colFaction.Id);
                    (string status, Color statusColor) = rel.Embargo ? ("EMBARGO", Coral)
                        : rel.Standing >= 25 ? ("ALLY", Emerald)
                        : rel.Standing >= 5 ? ("TRADE", Cyan)
                        : rel.Standing >= -20 ? ("NEUTRAL", Muted)
                        : ("TENSE", Amber);
                    var cell = new PanelContainer();
                    cell.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(statusColor.R, statusColor.G, statusColor.B, 0.12f), statusColor, 1, 4, 6, 4));
                    cell.CustomMinimumSize = new Vector2(84, 44);
                    cell.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    var lbl = MakeLabel($"{rel.Standing:+#;-#;0}\n{status} · {rel.TariffBps / 100.0:F1}%", statusColor, 11);
                    lbl.HorizontalAlignment = HorizontalAlignment.Center;
                    lbl.VerticalAlignment = VerticalAlignment.Center;
                    lbl.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
                    cell.AddChild(lbl);
                    grid.AddChild(cell);
                }
            }
            _body.AddChild(grid);
        }
        if (world.FactionRelations.Count == 0) AddNote("No faction relations recorded.");
        foreach (var r in world.FactionRelations.OrderBy(r => r.FactionAId).ThenBy(r => r.FactionBId))
            AddNote($"{FactionCode(world, r.FactionAId)} ↔ {FactionCode(world, r.FactionBId)}: standing {r.Standing:+#;-#;0} · tariff {r.TariffBps / 100.0:F1}% · {r.DeliveriesCompleted} cross-faction deliveries{(r.Embargo ? " · EMBARGO" : "")}");
    }

    // ---- Tab 2: Market & Trade ----

    void BuildMarket(EconomyWorld world)
    {
        AddSection("COMMODITY FILTER", Cyan);
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 4);
        _body.AddChild(filterRow);
        void AddCommodityFilterButton(string text, Commodity? commodity)
        {
            bool active = _marketFilterCommodity == commodity;
            var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 26), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (active)
            {
                btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                btn.AddThemeColorOverride("font_color", Colors.White);
            }
            btn.Pressed += () => { _marketFilterCommodity = commodity; Rebuild(); };
            filterRow.AddChild(btn);
        }
        AddCommodityFilterButton("[All]", null);
        foreach (var commodity in CommodityCatalog.All)
            AddCommodityFilterButton(commodity.ToString(), commodity);
        if (_marketFilterCommodity is Commodity filtered)
        {
            BuildMarketCommodityComparison(world, filtered);
            return;
        }
        AddSection("TOP TRADE OPPORTUNITIES", Emerald);
        var opps = EconomyReporting.ComputeTopTradeOpportunities(world, 10);
        if (opps.Count == 0) AddNote("No profitable trade routes right now.");
        foreach (var o in opps)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(head, o.Commodity, 18);
            head.AddChild(MakeLabel($"{o.Commodity}   {StationName(world, o.SourceStationId)} → {StationName(world, o.DestStationId)}", Primary, 12));
            card.AddChild(head);
            card.AddChild(MakeLabel($"Buy {o.BuyPrice} cr/u  →  Sell {o.SellPrice} cr/u   ·   +{o.UnitMargin} cr/u   ·   {o.JumpDistance} jump(s)   ·   qty {o.AvailableQty}", Emerald, 12));
            AddMapButton(card, o.SourceSystemId);
            AddCard(card);
        }

        AddSection("COMMODITY PRICE TRENDS", Amber);
        foreach (var commodity in CommodityCatalog.All)
        {
            var series = new List<double>();
            foreach (var snapshot in world.PriceHistory)
                if (snapshot.MeanBuyPrices.TryGetValue(commodity.ToString(), out double price))
                    series.Add(price);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(row, commodity, 18);
            var nameLabel = MakeLabel(commodity.ToString(), Primary, 12);
            nameLabel.CustomMinimumSize = new Vector2(110, 0);
            row.AddChild(nameLabel);
            var sparkline = new PriceSparkline();
            sparkline.SetSeries(series.ToArray());
            row.AddChild(sparkline);
            if (series.Count == 0)
            {
                row.AddChild(MakeLabel("— cr", Muted, 12));
                row.AddChild(MakeLabel("0%", Muted, 12));
            }
            else
            {
                double latest = series[^1];
                row.AddChild(MakeLabel($"{latest:0.0} cr", Primary, 12));
                double pct = series.Count >= 2 && series[0] != 0
                    ? (latest - series[0]) / series[0] * 100.0 : 0.0;
                int rounded = (int)Math.Round(pct);
                string badge = rounded > 0 ? $"+{rounded}%" : $"{rounded}%";
                Color badgeColor = latest > series[0] * 1.03 ? Amber
                    : latest < series[0] * 0.97 ? Emerald : Muted;
                row.AddChild(MakeLabel(badge, badgeColor, 12));
            }
            _body.AddChild(row);
        }

        AddSection("LATEST MEAN BUY PRICES", Cyan);
        if (world.PriceHistory.Count == 0) AddNote("No price history yet.");
        else
        {
            var latest = world.PriceHistory[^1];
            foreach (var kv in latest.MeanBuyPrices.OrderBy(kv => kv.Key))
                AddRow(kv.Key, $"{kv.Value:F2} cr/u", Primary);
        }
    }

    void BuildMarketCommodityComparison(EconomyWorld world, Commodity commodity)
    {
        var bestBuy = world.Stations
            .Where(st => st.GetStock(commodity) > 0)
            .OrderBy(st => PlayerActions.GetStationSellPrice(st, commodity))
            .ThenBy(st => st.Name, StringComparer.Ordinal)
            .Take(6).ToList();
        var bestSell = world.Stations
            .Where(st => st.GetCapacity(commodity) > 0)
            .OrderByDescending(st => PlayerActions.GetStationBuyPrice(st, commodity))
            .ThenBy(st => st.Name, StringComparer.Ordinal)
            .Take(6).ToList();
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 8);
        _body.AddChild(columns);
        AddStationPriceColumn(columns, world, commodity, $"BEST BUY (CHEAPEST) — {commodity}", Emerald, bestBuy,
            st => PlayerActions.GetStationSellPrice(st, commodity), "No stations with stock.");
        AddStationPriceColumn(columns, world, commodity, $"BEST SELL (HIGHEST) — {commodity}", Gold, bestSell,
            st => PlayerActions.GetStationBuyPrice(st, commodity), "No stations with capacity.");
    }

    void AddStationPriceColumn(Control parent, EconomyWorld world, Commodity commodity, string title, Color accent, List<Station> stations,
        Func<Station, int> priceFor, string emptyNote)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 8));
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 4);
        card.AddChild(col);
        col.AddChild(MakeLabel(title, accent, 12));
        if (stations.Count == 0) col.AddChild(MakeLabel(emptyNote, Muted, 12, autowrap: true));
        foreach (var st in stations)
        {
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel(st.Name, Primary, 12));
            head.AddChild(MakeLabel(SystemName(world, st.SystemId), Muted, 12));
            row.AddChild(head);
            var detail = new HBoxContainer();
            detail.AddThemeConstantOverride("separation", 6);
            detail.AddChild(MakeLabel($"Stock {st.GetStock(commodity)} / {st.GetCapacity(commodity)}", Muted, 12));
            detail.AddChild(MakeLabel($"{priceFor(st)} cr/u", accent, 12));
            row.AddChild(detail);
            var actions = new HBoxContainer();
            actions.AddThemeConstantOverride("separation", 6);
            row.AddChild(actions);
            AddMapButton(actions, st.SystemId);
            AddAutopilotButton(actions, st.SystemId);
            col.AddChild(row);
        }
        parent.AddChild(card);
    }

    // ---- Tab 2: Trade Routes ----

    void BuildTradeRoutes(EconomyWorld world)
    {
        AddSection("GALACTIC TRADE ROUTE FINDER", Emerald);
        var opps = EconomyReporting.ComputeTopTradeOpportunities(world, 15);
        if (opps.Count == 0) AddNote("No profitable trade routes right now.");
        foreach (var o in opps)
        {
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 8);
            var commCell = new HBoxContainer();
            commCell.AddThemeConstantOverride("separation", 4);
            commCell.CustomMinimumSize = new Vector2(130, 0);
            SpriteBank.AddCommodityIcon(commCell, o.Commodity, 18);
            commCell.AddChild(MakeLabel(o.Commodity.ToString(), Primary, 12));
            card.AddChild(commCell);
            var route = MakeLabel($"{SystemName(world, o.SourceSystemId)} → {SystemName(world, o.DestSystemId)}", Primary, 12);
            route.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            card.AddChild(route);
            card.AddChild(MakeLabel($"Buy {o.BuyPrice} → Sell {o.SellPrice} cr/u", Muted, 12));
            var pill = MakeLabel($"+{o.UnitMargin} cr/u", Colors.White, 11);
            pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Emerald.R, Emerald.G, Emerald.B, 0.35f), Emerald, 1, 8, 8, 2));
            pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            card.AddChild(pill);
            var originBtn = new Button { Text = "[Origin]", CustomMinimumSize = new Vector2(64, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            UiTheme.StyleAccentButton(originBtn, Cyan);
            int srcSys = o.SourceSystemId; originBtn.Pressed += () => OnFocusSystem?.Invoke(srcSys);
            card.AddChild(originBtn);
            var destBtn = new Button { Text = "[Dest]", CustomMinimumSize = new Vector2(52, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            UiTheme.StyleAccentButton(destBtn, Cyan);
            int dstSys = o.DestSystemId; destBtn.Pressed += () => OnFocusSystem?.Invoke(dstSys);
            card.AddChild(destBtn);
            AddAutopilotButton(card, srcSys, "[Go Origin]");
            AddAutopilotButton(card, dstSys, "[Go Dest]");
            AddCard(card);
        }
    }

    // ---- Tab 3: Systems Directory ----

    void BuildSystemsDirectory(EconomyWorld world)
    {
        AddSection("SYSTEMS DIRECTORY", Cyan);
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(filterRow);
        void AddFilterButton(string text, int factionId)
        {
            var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 26), Disabled = _dirFilterFaction == factionId };
            btn.Pressed += () => { _dirFilterFaction = factionId; Rebuild(); };
            filterRow.AddChild(btn);
        }
        AddFilterButton("[All]", -1);
        foreach (var f in world.Factions.OrderBy(f => f.Id))
            AddFilterButton($"[{f.Code}]", f.Id);
        AddFilterButton("[Unclaimed]", 0);
        var stationsBtn = new Button { Text = _dirStationsOnly ? "[Stations Only ✓]" : "[Stations Only]", CustomMinimumSize = new Vector2(0, 26), Disabled = _dirStationsOnly };
        stationsBtn.Pressed += () => { _dirStationsOnly = !_dirStationsOnly; Rebuild(); };
        filterRow.AddChild(stationsBtn);
        var bookmarkedBtn = new Button { Text = _dirBookmarkedOnly ? "[★ Bookmarked ✓]" : "[★ Bookmarked]", CustomMinimumSize = new Vector2(0, 26) };
        if (_dirBookmarkedOnly)
        {
            bookmarkedBtn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Gold.R, Gold.G, Gold.B, 0.22f), Gold, 1, 4, 8, 4));
            bookmarkedBtn.AddThemeColorOverride("font_color", Colors.White);
        }
        bookmarkedBtn.Pressed += () => { _dirBookmarkedOnly = !_dirBookmarkedOnly; Rebuild(); };
        filterRow.AddChild(bookmarkedBtn);

        int origin = world.Player?.CurrentSystemId ?? 0;
        var dist = new Dictionary<int, int> { [origin] = 0 };
        var queue = new Queue<int>(); queue.Enqueue(origin);
        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            foreach (var lane in world.Map.Lanes)
            {
                int next = lane.A == cur ? lane.B : lane.B == cur ? lane.A : -1;
                if (next >= 0 && !dist.ContainsKey(next)) { dist[next] = dist[cur] + 1; queue.Enqueue(next); }
            }
        }
        var rows = new List<(int SysId, int FactionId, int StationCount, string Roles)>();
        foreach (var sys in world.Map.Systems)
        {
            if (!string.IsNullOrEmpty(_dirSearchText.Text)
                && !SystemName(world, sys.Id).Contains(_dirSearchText.Text, StringComparison.OrdinalIgnoreCase)) continue;
            int fid = Simulator.GetSystemOwnerFactionId(world, sys.Id);
            if (_dirFilterFaction >= 0 && fid != _dirFilterFaction) continue;
            if (_dirBookmarkedOnly && !(world.Player?.BookmarkedSystems.Contains(sys.Id) ?? false)) continue;
            var stations = world.Stations.Where(st => st.SystemId == sys.Id).ToList();
            if (_dirStationsOnly && stations.Count == 0) continue;
            string roles = string.Join(", ", stations.Select(st => st.Role).Distinct());
            rows.Add((sys.Id, fid, stations.Count, roles));
        }
        rows.Sort((a, b) =>
        {
            int da = dist.GetValueOrDefault(a.SysId, int.MaxValue), db = dist.GetValueOrDefault(b.SysId, int.MaxValue);
            int cmp = da.CompareTo(db); return cmp != 0 ? cmp : b.StationCount.CompareTo(a.StationCount);
        });
        _body.AddChild(MakeLabel($"Showing {Math.Min(40, rows.Count)} of {rows.Count} systems", Muted, 12));
        foreach (var r in rows.Take(40))
        {
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 8);
            AddFactionEmblem(card, r.FactionId);
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 2);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel(SystemName(world, r.SysId), Primary, 12));
            var faction = world.Factions.FirstOrDefault(f => f.Id == r.FactionId);
            head.AddChild(MakeLabel(faction != null ? $"[{faction.Code}]" : "[Unclaimed]", r.FactionId > 0 ? FactionColor(r.FactionId, faction?.Code ?? "") : Muted, 11));
            info.AddChild(head);
            info.AddChild(MakeLabel(r.StationCount > 0 ? $"{r.StationCount} station(s) ({r.Roles})" : "No stations", Muted, 12, autowrap: true));
            card.AddChild(info);
            string jumpText = !dist.TryGetValue(r.SysId, out int d) ? "Unreachable" : d == 0 ? "HERE" : d == 1 ? "1 jump" : $"{d} jumps";
            var pill = MakeLabel(jumpText, Colors.White, 11);
            pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.35f), Cyan, 1, 8, 8, 2));
            pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            card.AddChild(pill);
            bool bookmarked = world.Player?.BookmarkedSystems.Contains(r.SysId) ?? false;
            var bookmarkBtn = new Button
            {
                Text = bookmarked ? "★" : "☆",
                CustomMinimumSize = new Vector2(28, 24),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            bookmarkBtn.AddThemeColorOverride("font_color", bookmarked ? Gold : Muted);
            int bookmarkSysId = r.SysId;
            bookmarkBtn.Pressed += () => { PlayerActions.ToggleBookmark(world, bookmarkSysId); Rebuild(); };
            card.AddChild(bookmarkBtn);
            AddMapButton(card, r.SysId);
            if (r.SysId != world.Player?.CurrentSystemId) AddAutopilotButton(card, r.SysId);
            AddCard(card);
        }
        if (rows.Count == 0) AddNote("No systems match the current filter.");
    }

    // ---- Tab 4: Corporations ----

    void BuildCorporations(EconomyWorld world)
    {
        AddSection("CORPORATE LEADERBOARD", Amber);
        var ranked = world.Firms.Select(f =>
        {
            int stations = world.Stations.Count(st => st.OwnerFirmId == f.Id);
            int haulers = world.Haulers.Count(h => h.OwnerFirmId == f.Id)
                + world.HaulerPools.Where(p => p.OwnerFirmId == f.Id).Sum(p => p.Count);
            int patrols = world.Patrols.Count(p => p.OwnerFirmId == f.Id);
            long assets = f.Credits + stations * 1500L + haulers * 800L;
            return (Firm: f, Stations: stations, Haulers: haulers, Patrols: patrols, Assets: assets);
        }).OrderByDescending(r => r.Assets).ThenBy(r => r.Firm.Id).ToList();
        if (ranked.Count == 0) AddNote("No firms in this galaxy.");
        int rank = 0;
        foreach (var r in ranked)
        {
            rank++;
            var firm = r.Firm;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            Color rankColor = rank == 1 ? Gold : rank == 2 ? Cyan : Muted;
            var rankPill = MakeLabel($"#{rank}", Colors.White, 11);
            rankPill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(rankColor.R, rankColor.G, rankColor.B, 0.35f), rankColor, 1, 8, 8, 2));
            rankPill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(rankPill);
            if (firm.FactionId > 0) AddFactionEmblem(head, firm.FactionId);
            head.AddChild(MakeLabel(firm.Name, Primary, 12));
            var factionPill = MakeLabel(firm.FactionId > 0 ? FactionCode(world, firm.FactionId) : "INDEPENDENT", Colors.White, 11);
            Color factionPillColor = firm.FactionId > 0 ? FactionColor(firm.FactionId, FactionCode(world, firm.FactionId)) : Muted;
            factionPill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(factionPillColor.R, factionPillColor.G, factionPillColor.B, 0.35f), factionPillColor, 1, 8, 8, 2));
            factionPill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            head.AddChild(factionPill);
            if (firm.Bankrupt)
            {
                var pill = MakeLabel("BANKRUPT", Colors.White, 11);
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Coral.R, Coral.G, Coral.B, 0.35f), Coral, 1, 8, 8, 2));
                pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                head.AddChild(pill);
            }
            var firstStation = world.Stations.FirstOrDefault(st => st.OwnerFirmId == firm.Id);
            if (firstStation != null)
            {
                var hqBtn = new Button { Text = "[HQ Map]", CustomMinimumSize = new Vector2(64, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                UiTheme.StyleAccentButton(hqBtn, Cyan);
                int hqSystem = firstStation.SystemId;
                hqBtn.Pressed += () => OnFocusSystem?.Invoke(hqSystem);
                head.AddChild(hqBtn);
            }
            card.AddChild(head);
            card.AddChild(MakeLabel($"Credits: {firm.Credits:N0} cr   ·   Stations: {r.Stations}   ·   Haulers: {r.Haulers}   ·   Patrols: {r.Patrols}   ·   Assets: {r.Assets:N0} cr", firm.Bankrupt ? Coral : Muted, 12));
            AddCard(card);
        }

        AddSection("GOVERNMENT PROCUREMENT ORDERS", Cyan);
        var active = world.ProcurementOrders.Where(o => o.IsActive(world.Tick)).ToList();
        if (active.Count == 0) AddNote("No active procurement orders.");
        foreach (var o in active)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddCommodityIcon(head, o.Commodity, 18);
            head.AddChild(MakeLabel($"{StationName(world, o.StationId)} — {o.Commodity}", Primary, 12));
            card.AddChild(head);
            card.AddChild(MakeLabel($"Delivered {o.QuantityDelivered}/{o.QuantityRequested}   ·   {o.UnitPrice} cr/u (×{o.PriceMultiplier:F2})   ·   Expires tick {o.ExpiryTick}", Muted, 12));
            AddCard(card);
        }
    }

    // ---- Tab 4: Events & Security ----

    void BuildEvents(EconomyWorld world)
    {
        AddSection("GALACTIC SECURITY TELEMETRY", Cyan);
        var banner = new PanelContainer();
        banner.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 8));
        var stats = new HBoxContainer();
        stats.AddThemeConstantOverride("separation", 8);
        banner.AddChild(stats);
        void AddStat(string label, string value, Color color)
        {
            var mini = new PanelContainer();
            mini.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.10f), new Color(color.R, color.G, color.B, 0.55f), 1, 4, 10, 6));
            mini.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 2);
            mini.AddChild(col);
            col.AddChild(MakeLabel(label, Muted, 10));
            col.AddChild(MakeLabel(value, color, 14));
            stats.AddChild(mini);
        }
        AddStat("ACTIVE PATROLS", world.Patrols.Count.ToString(), Emerald);
        AddStat("ACTIVE HAULERS", world.Haulers.Count.ToString(), Cyan);
        AddStat("TOTAL DELIVERIES", $"{world.TotalDeliveries:N0}", Gold);
        AddStat("PATROLS LOST / SALVAGE", $"{world.PatrolsLost} lost · {world.TotalSalvageUnitsRecovered} salv", Amber);
        _body.AddChild(banner);

        BuildChronicle(world);

        AddSection("GALAXY EVENTS", Amber);
        var active = world.ActiveGalaxyEvents.Where(ev => ev.IsActiveAt(world.Tick)).ToList();
        if (active.Count == 0) AddNote("No active galaxy events.");
        foreach (var ev in active)
        {
            Color badgeColor = ev.Kind.ToUpperInvariant() switch
            {
                "BOOM" => Emerald,
                "PIRATES" => Coral,
                "FAIR" => Amber,
                "STRIKE" => Violet,
                _ => Cyan
            };
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel(ev.Kind.ToUpperInvariant(), badgeColor, 12));
            head.AddChild(MakeLabel(SystemName(world, ev.SystemId), Primary, 12));
            head.AddChild(MakeLabel($"{Math.Max(0, ev.EndTick - world.Tick)} tick(s) left", Muted, 12));
            AddMapButton(head, ev.SystemId);
            card.AddChild(head);
            if (!string.IsNullOrWhiteSpace(ev.Detail))
                card.AddChild(MakeLabel(ev.Detail, Muted, 12, autowrap: true));
            AddCard(card);
        }

        AddSection("SECTOR SECURITY", Cyan);
        AddRow("Active patrols", world.Patrols.Count.ToString(), Primary);
        AddRow("Patrols built", world.PatrolsBuilt.ToString(), Primary);
        AddRow("Raids prevented", world.RaidsPrevented.ToString(), Emerald);
        AddRow("Blockades cleared", world.BlockadesCleared.ToString(), Emerald);
        AddRow("Piracy incidents", world.PiracyIncidents.ToString(), world.PiracyIncidents > 0 ? Coral : Primary);
        AddRow("Patrols lost", world.PatrolsLost.ToString(), Primary);
        AddRow("Rationing colonies", world.Stations.Count(st => st.RationingActive).ToString(), Primary);

        AddSection("SIMULATION CONTROLS", Violet);
        // Fresh buttons per rebuild: Rebuild() QueueFree()s every _body
        // child, so reusing field-held buttons would re-parent freed nodes.
        var eventsToggleBtn = new Button
        {
            Text = $"Galaxy Events: {(world.EnableGalaxyEvents ? "ON" : "OFF")}",
            CustomMinimumSize = new Vector2(0, 26)
        };
        eventsToggleBtn.Pressed += OnEventsToggle;
        _body.AddChild(eventsToggleBtn);

        var piracyToggleBtn = new Button
        {
            Text = $"Piracy: {PiracyLabel(world.PiracyRate)}",
            CustomMinimumSize = new Vector2(0, 26)
        };
        piracyToggleBtn.Pressed += OnPiracyCycle;
        _body.AddChild(piracyToggleBtn);
    }

    static bool ContainsAny(string text, string[] keywords)
    {
        foreach (var kw in keywords)
            if (text.Contains(kw, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Phase 81: classify a Chronicle event into 1=Combat, 2=Economy,
    /// 3=Politics, 4=Player (0 = unclassified) from Kind/Detail keywords.</summary>
    static int EventCategory(SimEvent ev)
    {
        string text = ev.Kind + " " + ev.Detail;
        if (ContainsAny(text, new[] { "raider", "combat", "battle", "bounty", "patrol", "destroyed", "ambush", "attack", "pirate" })) return 1;
        if (ContainsAny(text, new[] { "trade", "shortage", "market", "price", "factory", "mine", "refinery", "freighter", "hauler", "station", "shipyard", "production" })) return 2;
        if (ContainsAny(text, new[] { "war", "truce", "treaty", "diplomacy", "faction", "alliance", "embargo", "standing", "border" })) return 3;
        if (ContainsAny(text, new[] { "player", "commission", "stipend", "promoted", "captain", "flagship" })) return 4;
        return 0;
    }

    void BuildChronicle(EconomyWorld world)
    {
        AddSection("CHRONICLE", Amber);
        var filtered = world.Events
            .Where(ev => _eventFilter == 0 || EventCategory(ev) == _eventFilter)
            .Reverse().Take(30).ToList();
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(filterRow);
        string[] filterLabels = { "[All]", "[Combat]", "[Economy]", "[Politics]", "[Player]" };
        for (int i = 0; i < filterLabels.Length; i++)
        {
            int filter = i;
            var pill = new Button { Text = filterLabels[i], CustomMinimumSize = new Vector2(0, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            pill.AddThemeFontSizeOverride("font_size", 11);
            if (filter == _eventFilter)
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Colors.White);
            }
            else
            {
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(0.08f, 0.14f, 0.24f, 0.92f), UiTheme.BorderSubtle, 1, 4, 8, 4));
                pill.AddThemeColorOverride("font_color", Muted);
            }
            pill.Pressed += () => { _eventFilter = filter; Rebuild(); };
            filterRow.AddChild(pill);
        }
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        filterRow.AddChild(spacer);
        var countLbl = MakeLabel($"Showing {filtered.Count} of {world.Events.Count} events", Muted, 11);
        countLbl.HorizontalAlignment = HorizontalAlignment.Right;
        countLbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        filterRow.AddChild(countLbl);
        if (filtered.Count == 0)
        {
            AddNote("No events recorded in this category yet.");
            return;
        }
        foreach (var ev in filtered)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            card.AddChild(MakeLabel($"[t={ev.Tick}] {ev.Kind}", Cyan, 11));
            card.AddChild(MakeLabel(ev.Detail, Primary, 12, autowrap: true));
            AddCard(card);
        }
    }

    Label MakePill(string text, Color color, int size = 11)
    {
        var pill = MakeLabel(text, Colors.White, size);
        pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.35f), color, 1, 8, 8, 2));
        pill.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return pill;
    }

    static string ArchetypeBadge(WeaponArchetype a) => a switch
    {
        WeaponArchetype.Railgun => "RAIL", WeaponArchetype.BeamLance => "BEAM",
        WeaponArchetype.MissileSalvo => "MSL", WeaponArchetype.Autocannon => "AUTO",
        WeaponArchetype.PulseLaser => "PLS", WeaponArchetype.PointDefense => "PD",
        WeaponArchetype.FlakCannon => "FLK", WeaponArchetype.PlasmaCannon => "PLS",
        WeaponArchetype.IonDisruptor => "ION", _ => "AUTO"
    };

    static string DamageTypePill(DamageType d) => d switch
    {
        DamageType.Kinetic => "KIN", DamageType.Energy => "NRG",
        DamageType.HighExplosive => "HE", DamageType.Fragmentation => "FRAG", _ => "KIN"
    };

    static string ShipSystemPill(ShipSystemKind s) => s switch
    {
        ShipSystemKind.PhaseCloak => "PHASE CLOAK", ShipSystemKind.FortressShield => "FORTRESS SHIELD",
        ShipSystemKind.BurnDrive => "BURN DRIVE", ShipSystemKind.FlareLauncher => "FLARE LAUNCHER", _ => "NONE"
    };

    static double HullDps(HullDef hull) => hull.Hardpoints.Sum(hp => hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks)));

    // ---- Tab 6: Codex (Ship Hulls, Weapons & Hull Mods) ----

    void BuildCodex(EconomyWorld world)
    {
        AddSection("CODEX — SHIP & WEAPON ENCYCLOPEDIA", Cyan);
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(filterRow);
        void AddCodexFilter(string text, int section)
        {
            bool active = _codexSection == section;
            var btn = new Button { Text = text, CustomMinimumSize = new Vector2(0, 26), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (active)
            {
                btn.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                btn.AddThemeColorOverride("font_color", Colors.White);
            }
            btn.Pressed += () => { _codexSection = section; Rebuild(); };
            filterRow.AddChild(btn);
        }
        AddCodexFilter($"Ship Hulls ({HullCatalogIds.Length})", 0);
        AddCodexFilter($"Weapons ({WeaponCatalog.All.Length})", 1);
        AddCodexFilter($"Hull Mods ({HullModCatalog.All.Length})", 2);
        // Phase 88: live search + (Weapons only) damage-type filter pills.
        var searchRow = new HBoxContainer();
        searchRow.AddThemeConstantOverride("separation", 6);
        _body.AddChild(searchRow);
        var search = new LineEdit
        {
            PlaceholderText = "Search codex...",
            Text = _codexQuery,
            CustomMinimumSize = new Vector2(220, 26),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        search.TextChanged += text => { _codexQuery = text; _codexRestoreFocus = true; Rebuild(); };
        searchRow.AddChild(search);
        if (_codexRestoreFocus)
        {
            _codexRestoreFocus = false;
            search.GrabFocus();
            search.CaretColumn = _codexQuery.Length;
        }
        if (!string.IsNullOrEmpty(_codexQuery))
        {
            var clear = new Button { Text = "[Clear]", CustomMinimumSize = new Vector2(0, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            clear.Pressed += () => { _codexQuery = ""; Rebuild(); };
            searchRow.AddChild(clear);
        }
        if (_codexSection == 1)
        {
            searchRow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            (string Label, DamageType? Type)[] pills =
            {
                ("[All]", null), ("[KIN]", DamageType.Kinetic), ("[NRG]", DamageType.Energy),
                ("[HE]", DamageType.HighExplosive), ("[FRAG]", DamageType.Fragmentation)
            };
            foreach (var (label, type) in pills)
            {
                bool active = _codexDamageFilter == type;
                var pill = new Button { Text = label, CustomMinimumSize = new Vector2(0, 24), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                pill.AddThemeFontSizeOverride("font_size", 11);
                if (active)
                {
                    pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Cyan.R, Cyan.G, Cyan.B, 0.22f), Cyan, 1, 4, 8, 4));
                    pill.AddThemeColorOverride("font_color", Colors.White);
                }
                else
                {
                    pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(0.08f, 0.14f, 0.24f, 0.92f), UiTheme.BorderSubtle, 1, 4, 8, 4));
                    pill.AddThemeColorOverride("font_color", Muted);
                }
                DamageType? captured = type;
                pill.Pressed += () => { _codexDamageFilter = captured; Rebuild(); };
                searchRow.AddChild(pill);
            }
        }
        switch (_codexSection)
        {
            case 1: BuildCodexWeapons(); break;
            case 2: BuildCodexHullMods(); break;
            default: BuildCodexHulls(); break;
        }
    }

    static readonly string[] HullCatalogIds = { "interceptor", "patrol_frigate", "kestrel_freighter", "raider_corvette", "destroyer_lancer", "cruiser_heavy", "carrier_bastion" };

    /// <summary>Phase 88: case-insensitive substring match of <see cref="_codexQuery"/>
    /// against any supplied searchable field (name, role/archetype, system, description).</summary>
    bool CodexMatches(params string[] fields)
    {
        if (string.IsNullOrEmpty(_codexQuery)) return true;
        foreach (var field in fields)
            if (field.Contains(_codexQuery, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    void BuildCodexHulls()
    {
        AddSection("SHIP HULLS", Cyan);
        int shown = 0;
        foreach (var id in HullCatalogIds)
        {
            HullDef hull;
            try { hull = HullCatalog.Get(id); } catch { continue; }
            if (!CodexMatches(hull.DisplayName, hull.Role, hull.Id, ShipSystemPill(hull.ShipSystem),
                string.Join(" ", hull.Hardpoints.Select(hp => hp.Name + " " + ArchetypeBadge(hp.Archetype) + " " + DamageTypePill(hp.DamageType))))) continue;
            shown++;
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 10);
            SpriteBank.AddFramedPortrait(card, SpriteBank.HullSpriteName(hull.Id), 64);
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 3);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel(hull.DisplayName, Primary, 13));
            head.AddChild(MakePill(hull.Role.ToUpperInvariant(), Cyan));
            head.AddChild(MakePill($"SYS: {ShipSystemPill(hull.ShipSystem)}", Violet));
            info.AddChild(head);
            info.AddChild(MakeLabel($"MASS {hull.Mass:0}t · SHD {hull.MaxShield:0} · ARM {hull.MaxArmor:0} · HULL {hull.MaxHull:0} · FLUX {hull.MaxFlux:0}/{hull.FluxDissipation:0} · SPD {hull.MaxSpeed:0} · TURN {hull.TurnRate:0.0} · DPS {HullDps(hull):0}", Muted, 12));
            info.AddChild(MakeLabel(HullCatalog.RoleDoctrine(hull), Cyan, 11, autowrap: true));
            string factory = "Factory: " + string.Join(" · ", hull.Hardpoints.Select(hp => $"{hp.Name} ({ArchetypeBadge(hp.Archetype)})") );
            info.AddChild(MakeLabel(factory, Muted, 12, autowrap: true));
            card.AddChild(info);
            AddCard(card);
        }
        if (shown == 0) AddNote("No codex entries match your search.");
    }

    void BuildCodexWeapons()
    {
        AddSection("WEAPONS", Cyan);
        int shown = 0;
        foreach (var w in WeaponCatalog.All)
        {
            if (_codexDamageFilter is DamageType dt && w.DamageType != dt) continue;
            if (!CodexMatches(w.Name, w.Id, w.WeaponKind, ArchetypeBadge(w.Archetype), DamageTypePill(w.DamageType), w.Summary)) continue;
            shown++;
            double dps = w.Damage * w.BurstCount * (30.0 / Math.Max(1, w.CooldownTicks));
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakePill(ArchetypeBadge(w.Archetype), Cyan));
            head.AddChild(MakeLabel(w.Name, Primary, 13));
            head.AddChild(MakePill(DamageTypePill(w.DamageType), Amber));
            var cost = MakeLabel($":{w.CreditCost:N0} cr", Gold, 12);
            cost.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            cost.HorizontalAlignment = HorizontalAlignment.Right;
            head.AddChild(cost);
            card.AddChild(head);
            string stats = $"DMG {w.Damage:0} × {w.BurstCount} · DPS {dps:0} · RNG {w.Range:0} · SPD {w.ProjectileSpeed:0} · CD {w.CooldownTicks / 30.0:0.0}s · FLUX {w.HeatCost:0}";
            if (w.SplashRadius > 0) stats += $" · SPLASH {w.SplashRadius:0}u";
            if (w.BeamDurationTicks > 0) stats += " · BEAM";
            card.AddChild(MakeLabel(stats, Muted, 12));
            card.AddChild(MakeLabel(w.Summary, Muted, 12, autowrap: true));
            AddCard(card);
        }
        if (shown == 0) AddNote("No codex entries match your search.");
    }

    void BuildCodexHullMods()
    {
        AddSection("HULL MODS", Cyan);
        int shown = 0;
        foreach (var mod in HullModCatalog.All)
        {
            if (!CodexMatches(mod.Name, mod.Id, mod.Summary)) continue;
            shown++;
            var card = new HBoxContainer();
            card.AddThemeConstantOverride("separation", 10);
            var icon = MakeLabel("◆", Cyan, 20);
            icon.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            card.AddChild(icon);
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 3);
            info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            info.AddChild(MakeLabel(mod.Name, Primary, 13));
            info.AddChild(MakeLabel(mod.Summary, Muted, 12, autowrap: true));
            string cost = $"Cost: {mod.MetalCost} Metal · {mod.HullPartsCost} Hull Parts · {mod.ElectronicsCost} Electronics · {mod.CreditCost:N0} cr";
            info.AddChild(MakeLabel(cost, Gold, 12));
            card.AddChild(info);
            AddCard(card);
        }
        if (shown == 0) AddNote("No codex entries match your search.");
    }

    static string PiracyLabel(double rate) => rate <= 0 ? "OFF" : $"{rate * 100:F0}%";

    void OnEventsToggle()
    {
        if (_world == null) return;
        _world.EnableGalaxyEvents = !_world.EnableGalaxyEvents;
        Refresh(_world);
    }

    void OnPiracyCycle()
    {
        if (_world == null) return;
        _world.PiracyRate = _world.PiracyRate <= 0 ? 0.05 : _world.PiracyRate < 0.075 ? 0.10 : 0.0;
        Refresh(_world);
    }
}

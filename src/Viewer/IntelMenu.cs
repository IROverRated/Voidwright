using Godot;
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
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");

    static readonly string[] TabNames = { "Factions", "Market", "Corporations", "Events & Security" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Button[] _tabButtons = new Button[4];

    EconomyWorld? _world;
    int _activeTab;

    /// <summary>Invoked with a system id when a <c>[Map]</c> button is pressed.</summary>
    public Action<int>? OnFocusSystem { get; set; }

    public IntelMenu()
    {
        Visible = false;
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
        var close = new Button { Text = "[×] Close", CustomMinimumSize = new(0, 26) };
        close.Pressed += () => Visible = false;
        header.AddChild(close);

        _tabRow.AddThemeConstantOverride("separation", 6);
        _root.AddChild(_tabRow);
        for (int i = 0; i < TabNames.Length; i++)
        {
            int tab = i;
            var btn = new Button { Text = TabNames[i], SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 28) };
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
        float w = Math.Min(880f, Math.Max(320f, viewportSize.X - 40f));
        float h = Math.Min(580f, Math.Max(240f, viewportSize.Y - 90f));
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
            case 2: BuildCorporations(_world); break;
            default: BuildEvents(_world); break;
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

        AddSection("DIPLOMACY", Violet);
        if (world.FactionRelations.Count == 0) AddNote("No faction relations recorded.");
        foreach (var r in world.FactionRelations.OrderBy(r => r.FactionAId).ThenBy(r => r.FactionBId))
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel($"{FactionCode(world, r.FactionAId)} ↔ {FactionCode(world, r.FactionBId)}", Primary, 12));
            if (r.Embargo)
            {
                var pill = MakeLabel("EMBARGO", Colors.White, 11);
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Coral.R, Coral.G, Coral.B, 0.35f), Coral, 1, 8, 8, 2));
                head.AddChild(pill);
            }
            card.AddChild(head);
            Color standingColor = r.Standing >= 25 ? Emerald : r.Standing <= -25 ? Coral : Muted;
            card.AddChild(MakeLabel($"Standing: {r.Standing:+#;-#;0}   ·   Tariff: {r.TariffBps / 100.0:F1}%   ·   Cross-faction deliveries: {r.DeliveriesCompleted}", standingColor, 12));
            AddCard(card);
        }
    }

    // ---- Tab 2: Market & Trade ----

    void BuildMarket(EconomyWorld world)
    {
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

    // ---- Tab 3: Corporations ----

    void BuildCorporations(EconomyWorld world)
    {
        AddSection("CORPORATE NET-WORTH LEADERBOARD", Amber);
        var board = EconomyReporting.ComputeFirmLeaderboard(world);
        if (board.Count == 0) AddNote("No firms in this galaxy.");
        int rank = 0;
        foreach (var v in board)
        {
            rank++;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 2);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(MakeLabel($"#{rank}  {v.Name}  [{v.Kind}]", Primary, 12));
            if (v.Bankrupt)
            {
                var pill = MakeLabel("BANKRUPT", Colors.White, 11);
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Coral.R, Coral.G, Coral.B, 0.35f), Coral, 1, 8, 8, 2));
                head.AddChild(pill);
            }
            card.AddChild(head);
            card.AddChild(MakeLabel($"Stations: {v.StationCount}   ·   Credits: {v.Credits:N0} cr   ·   Net worth: {v.NetWorth:N0} cr", v.Bankrupt ? Coral : Muted, 12));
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

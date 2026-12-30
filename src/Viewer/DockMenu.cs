using Godot;
using Voidwright.Combat;
using Voidwright.Economy;

/// <summary>
/// Tabbed Station Services overlay: Market, Refit, Shipyard, Modules, Faction Desk.
/// Styled with <see cref="UiTheme"/> like <see cref="IntelMenu"/>. All dynamic
/// controls are created fresh inside <see cref="Rebuild"/> and freed on the
/// next rebuild; only persistent chrome is held as fields.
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

    static readonly string[] TabNames = { "Market", "Refit", "Shipyard", "Modules", "Faction Desk", "Station Info" };
    static readonly string[] EscortHulls = { "interceptor", "patrol_frigate", "raider_corvette", "cruiser_heavy", "destroyer_lancer", "carrier_bastion" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Label _title = new();
    readonly Label _status = new();
    readonly Button[] _tabButtons = new Button[6];

    EconomyWorld? _world;
    int _activeTab;

    public DockMenu()
    {
        Visible = false;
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

        _status.Text = "";
        _status.AddThemeFontSizeOverride("font_size", 12);
        _status.AddThemeColorOverride("font_color", Muted);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _root.AddChild(_status);

        SelectTab(0);
    }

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
            case 0: BuildMarket(_world, station); break;
            case 1: BuildRefit(_world, station); break;
            case 2: BuildShipyard(_world, station); break;
            case 3: BuildModules(_world, station); break;
            case 4: BuildFactionDesk(_world, station); break;
            default: BuildStationInfo(_world, station); break;
        }
    }

    // ---- shared helpers (mirror IntelMenu) ----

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

    static void AddFactionEmblem(Control parent, int factionId, int size = 28)
    {
        string? name = SpriteBank.FactionEmblemName(factionId);
        if (name == null) return;
        var tex = SpriteBank.Get(name);
        if (tex == null) return;
        parent.AddChild(new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        });
    }

    void AddCard(Control content)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, UiTheme.BorderSubtle, 1, 5, 10, 8));
        card.AddChild(content);
        _body.AddChild(card);
    }

    void AddSpritePreview(Control parent, string spriteName)
    {
        var tex = SpriteBank.Get(spriteName);
        if (tex != null)
        {
            parent.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(64, 64),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        }
        else parent.AddChild(MakeLabel($"[{spriteName}]", Muted, 11));
    }

    static string HullDisplayName(string hullId)
    {
        try { return HullCatalog.Get(hullId).DisplayName; }
        catch { return hullId; }
    }

    static string CostText(int metal, int hullParts, int electronics, long credits) =>
        $"{metal} Metal · {hullParts} HullParts · {electronics} Electronics · {credits:N0} cr";

    static string SystemName(EconomyWorld world, int systemId) =>
        systemId >= 0 && systemId < world.Map.Systems.Length
            ? (string.IsNullOrEmpty(world.Map.Systems[systemId].Name) ? $"VW-{systemId:D5}" : world.Map.Systems[systemId].Name)
            : $"System {systemId}";

    /// <summary>Unified dark-glass port header shown at the top of every tab.</summary>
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
        {
            row.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(44, 44),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        }
        else row.AddChild(MakeLabel("[station]", Muted, 11));
        AddFactionEmblem(row, owner.FactionId, 24);
        var center = new VBoxContainer();
        center.AddThemeConstantOverride("separation", 2);
        center.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(center);
        center.AddChild(MakeLabel(station.Name, Colors.White, 15));
        center.AddChild(MakeLabel($"{station.Role} · {owner.Name} · {SystemName(world, station.SystemId)}", Muted, 11));
        if (station.Population > 0)
            center.AddChild(MakeLabel($"Population: {station.Population:N0}", Muted, 11));
        if (station.RationingActive)
        {
            var badge = MakeLabel("RATIONING", Colors.White, 11);
            badge.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.35f), Amber, 1, 8, 8, 2));
            center.AddChild(badge);
        }
        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 2);
        row.AddChild(right);
        right.AddChild(MakeLabel($"{world.GetFirm(p.FirmId).Credits:N0} cr", new Color("ffd75e"), 13));
        right.AddChild(MakeLabel($"Fuel {p.Fuel}/{p.FuelCapacity}", Muted, 12));
        right.AddChild(MakeLabel($"Cargo {p.CargoUsed}/{p.CargoCapacity}", Muted, 12));
        var undock = new Button { Text = "[Undock]", CustomMinimumSize = new(0, 26) };
        undock.Pressed += () =>
        {
            PlayerActions.Undock(world);
            Visible = false;
        };
        right.AddChild(undock);
    }

    // ---- Tab 0: Market & Refuel ----

    static string StationSpriteName(string role)
    {
        string r = role.ToLowerInvariant();
        return r.Contains("mine") || r.Contains("extract") ? "station_mine"
            : r.Contains("fuel") ? "station_fuel_depot"
            : r.Contains("shipyard") || r.Contains("refin") ? "station_shipyard"
            : "station_hub";
    }

    void BuildMarket(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var refuelRow = new HBoxContainer();
        refuelRow.AddThemeConstantOverride("separation", 8);
        _body.AddChild(refuelRow);
        var refuel = new Button { Text = "[Refuel +10]", CustomMinimumSize = new(0, 26) };
        refuel.Pressed += () =>
        {
            var (ok, msg) = PlayerActions.Refuel(world, 10);
            SetStatus(msg, ok);
            Refresh(world);
        };
        refuelRow.AddChild(refuel);

        AddSection("MARKET", Cyan);
        bool any = false;
        foreach (var c in CommodityCatalog.All)
        {
            if (station.GetCapacity(c) <= 0 && !station.Quotes.Any(q => q.Commodity == c)) continue;
            any = true;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            _body.AddChild(row);
            SpriteBank.AddCommodityIcon(row, c, 20);
            row.AddChild(MakeLabel(c.ToString(), Primary, 12));
            row.AddChild(MakeLabel($"Stock {station.GetStock(c)}/{station.GetCapacity(c)}", Muted, 12));
            row.AddChild(MakeLabel($"Buy {PlayerActions.GetStationSellPrice(station, c)} cr", Emerald, 12));
            row.AddChild(MakeLabel($"Sell {PlayerActions.GetStationBuyPrice(station, c)} cr", Amber, 12));
            row.AddChild(MakeLabel($"Held {p.GetCargo(c)}", Muted, 12));
            var rowSpacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(rowSpacer);
            foreach (int qty in new[] { 1, 5 })
            {
                var buy = new Button { Text = $"[Buy {qty}]", CustomMinimumSize = new(0, 26) };
                Commodity cc = c; int q = qty;
                buy.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.BuyCommodity(world, cc, q);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                row.AddChild(buy);
            }
            foreach (int qty in new[] { 1, 5 })
            {
                var sell = new Button { Text = $"[Sell {qty}]", CustomMinimumSize = new(0, 26) };
                Commodity cc = c; int q = qty;
                sell.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.SellCommodity(world, cc, q);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                row.AddChild(sell);
            }
        }
        if (!any) AddNote("No commodities are traded at this station.");
    }

    // ---- Tab 1: Refit ----

    void BuildRefit(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        AddSection("HULL MODS", Cyan);
        foreach (var mod in HullModCatalog.All)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddIcon(head, SpriteBank.HullModIconName(mod.Id), 24);
            head.AddChild(MakeLabel(mod.Name, Primary, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            head.AddChild(spacer);
            if (p.InstalledHullMods.Contains(mod.Id))
            {
                var pill = MakeLabel("INSTALLED", Colors.White, 11);
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Emerald.R, Emerald.G, Emerald.B, 0.35f), Emerald, 1, 8, 8, 2));
                head.AddChild(pill);
            }
            else
            {
                var install = new Button { Text = "[Install]", CustomMinimumSize = new(0, 26) };
                string modId = mod.Id;
                install.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.InstallHullMod(world, modId);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                head.AddChild(install);
            }
            card.AddChild(head);
            card.AddChild(MakeLabel(mod.Summary, Muted, 12, autowrap: true));
            card.AddChild(MakeLabel(CostText(mod.MetalCost, mod.HullPartsCost, mod.ElectronicsCost, mod.CreditCost), Muted, 12));
            AddCard(card);
        }
        AddNote($"Hull mod slots: {p.InstalledHullMods.Count}/3. Costs are drawn from {station.Name} stock.");
    }

    // ---- Tab 2: Shipyard ----

    void BuildShipyard(EconomyWorld world, Station station)
    {
        AddSection("ESCORT HULLS", Cyan);
        foreach (var hullId in EscortHulls)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 8);
            AddSpritePreview(head, SpriteBank.HullSpriteName(hullId));
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 2);
            info.AddChild(MakeLabel(HullDisplayName(hullId), Primary, 12));
            info.AddChild(MakeLabel(CostText(4, 3, 2, 600), Muted, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            head.AddChild(spacer);
            var buy = new Button { Text = "[Buy Escort]", CustomMinimumSize = new(0, 26) };
            string id = hullId;
            buy.Pressed += () =>
            {
                var (ok, msg) = PlayerActions.BuyEscortShip(world, id);
                SetStatus(msg, ok);
                Refresh(world);
            };
            head.AddChild(buy);
            head.AddChild(info);
            card.AddChild(head);
            AddCard(card);
        }
        AddNote($"Escort cost is fixed: 600 cr plus 4 Metal, 3 HullParts and 2 Electronics from {station.Name}.");
    }

    // ---- Tab 3: Modules ----

    void BuildModules(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        bool owns = p.FirmId == station.OwnerFirmId;
        AddSection("STATION MODULES", Cyan);
        foreach (var mod in StationModules.All)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            SpriteBank.AddIcon(head, SpriteBank.StationModuleIconName(mod.Id), 24);
            head.AddChild(MakeLabel(ModuleDisplayName(mod.Id), Primary, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            head.AddChild(spacer);
            if (station.InstalledModules.Contains(mod.Id))
            {
                var pill = MakeLabel("INSTALLED", Colors.White, 11);
                pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Emerald.R, Emerald.G, Emerald.B, 0.35f), Emerald, 1, 8, 8, 2));
                head.AddChild(pill);
            }
            else
            {
                var build = new Button { Text = "[Build]", CustomMinimumSize = new(0, 26), Disabled = !owns };
                string modId = mod.Id;
                build.Pressed += () =>
                {
                    bool ok = Simulator.TryInstallStationModule(world, station, modId);
                    SetStatus(ok ? $"Built {ModuleDisplayName(modId)} at {station.Name}." : $"Cannot build {ModuleDisplayName(modId)}: insufficient owner funds or materials.", ok);
                    Refresh(world);
                };
                head.AddChild(build);
            }
            card.AddChild(head);
            card.AddChild(MakeLabel(CostText(mod.MetalCost, mod.HullPartsCost, mod.ElectronicsCost, mod.CreditCost), Muted, 12));
            AddCard(card);
        }
        if (!owns) AddNote("You do not own this station, so module construction is disabled.");
    }

    static string ModuleDisplayName(string id) => id switch
    {
        "storage_bay" => "Storage Bay",
        "production_wing" => "Production Wing",
        "solar_array" => "Solar Array",
        "defense_turret" => "Defense Turret",
        _ => id
    };

    // ---- Tab 4: Faction Desk ----

    void BuildFactionDesk(EconomyWorld world, Station station)
    {
        var p = world.Player!;
        var owner = world.GetFirm(station.OwnerFirmId);
        int factionId = owner.FactionId;
        var faction = world.Factions.FirstOrDefault(f => f.Id == factionId);
        AddSection("OWNING FACTION", Cyan);
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        AddFactionEmblem(head, factionId);
        SpriteBank.AddFramedPortrait(head, SpriteBank.FactionPortraitName(factionId), 72);
        head.AddChild(MakeLabel(faction != null ? $"{faction.Name}  [{faction.Code}]" : $"Independent / Firm {owner.Id} ({owner.Name})", Primary, 12));
        card.AddChild(head);
        if (faction != null)
        {
            int standing = p.GetStanding(factionId);
            card.AddChild(MakeLabel($"Your standing: {standing:+#;-#;0}", standing >= 0 ? Emerald : Coral, 12));
            card.AddChild(MakeLabel($"Commission requires standing +25. Total stipends received: {p.TotalStipendsReceived:N0} cr.", Muted, 12));
            int intelTier = p.GetMarketIntelTier(factionId);
            card.AddChild(MakeLabel($"Market Intel: {PlayerShip.MarketIntelTierLabel(intelTier)}", Cyan, 12));
            if (intelTier < 4)
            {
                var (reqStanding, cost) = PlayerActions.MarketIntelRequirement(intelTier + 1);
                var upgrade = new Button { Text = $"[Upgrade Market Intel → {PlayerShip.MarketIntelTierLabel(intelTier + 1)} ({cost:N0}cr)]", CustomMinimumSize = new(0, 26) };
                int fid = factionId;
                upgrade.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.UpgradeMarketIntel(world, fid);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                card.AddChild(upgrade);
                card.AddChild(MakeLabel($"Requires standing >= {reqStanding} (have {standing}).", Muted, 11));
            }
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            if (p.CommissionFactionId == factionId)
            {
                var resign = new Button { Text = "[Resign Commission]", CustomMinimumSize = new(0, 26) };
                resign.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.ResignCommission(world);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                row.AddChild(resign);
            }
            else
            {
                var accept = new Button { Text = "[Accept Commission]", CustomMinimumSize = new(0, 26) };
                int fid = factionId;
                accept.Pressed += () =>
                {
                    var (ok, msg) = PlayerActions.AcceptCommission(world, fid);
                    SetStatus(msg, ok);
                    Refresh(world);
                };
                row.AddChild(accept);
            }
            card.AddChild(row);
        }
        else AddNote("This station has no faction owner; no commission is available here.");
        AddCard(card);
    }

    void BuildStationInfo(EconomyWorld world, Station station)
    {
        var owner = world.GetFirm(station.OwnerFirmId);
        AddSection("STATION INFO", Cyan);
        AddNote($"{station.Name} · {station.Role} · Owner: {owner.Name} · System {SystemName(world, station.SystemId)}" + (station.Population > 0 ? $" · Pop: {station.Population:N0}" : "") + (station.RationingActive ? " · RATIONING" : ""));
        AddSection("STOCK", Cyan);
        bool anyStock = false;
        foreach (var c in CommodityCatalog.All)
        {
            int cap = station.GetCapacity(c);
            if (cap <= 0) continue;
            anyStock = true;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            _body.AddChild(row);
            SpriteBank.AddCommodityIcon(row, c, 18);
            var nameLbl = MakeLabel(c.ToString(), Primary, 12);
            nameLbl.CustomMinimumSize = new Vector2(90, 0);
            row.AddChild(nameLbl);
            var bar = new ProgressBar { MinValue = 0, MaxValue = cap, Value = station.GetStock(c), ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            bar.AddThemeStyleboxOverride("background", UiTheme.MakeBox(new Color(0.03f, 0.05f, 0.09f, 0.9f), UiTheme.BorderSubtle, 1, 3, 0, 0));
            bar.AddThemeStyleboxOverride("fill", UiTheme.MakeBox(new Color("5de397"), new Color("5de397"), 0, 3, 0, 0));
            row.AddChild(bar);
            row.AddChild(MakeLabel($"{station.GetStock(c)}/{cap}", Muted, 12));
        }
        if (!anyStock) AddNote("No stock capacities configured.");
        AddSection("PRODUCTION", Cyan);
        if (station.Production.Count == 0) AddNote("No production rules.");
        foreach (var r in station.Production)
        {
            string inputs = string.Join(", ", r.Inputs.Select(i => $"{i.Quantity} {i.Commodity}"));
            string outputs = string.Join(", ", r.Outputs.Select(o => $"{o.Quantity} {o.Commodity}"));
            AddNote($"{r.Name}: {inputs} -> {outputs} · {r.TicksPerCycle} ticks/cycle · {r.CyclesCompleted} cycles · {r.Status}");
        }
        AddSection("DEMANDS", Cyan);
        if (station.Demands.Count == 0) AddNote("No demands.");
        foreach (var d in station.Demands)
            AddNote($"{d.Commodity}: target {d.TargetStock} · consume {d.ConsumePerCycle}/{d.TicksPerCycle} ticks · {d.Status}");
        AddSection("INSTALLED MODULES", Cyan);
        if (station.InstalledModules.Count == 0) AddNote("No modules installed.");
        foreach (var modId in station.InstalledModules)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            _body.AddChild(row);
            SpriteBank.AddIcon(row, SpriteBank.StationModuleIconName(modId), 18);
            row.AddChild(MakeLabel(ModuleDisplayName(modId), Primary, 12));
        }
    }
}

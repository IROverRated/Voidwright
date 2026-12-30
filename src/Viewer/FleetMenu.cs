using Godot;
using Voidwright.Combat;
using Voidwright.Economy;

/// <summary>
/// Tabbed Fleet &amp; Captain overlay: Ships &amp; Loadout, Captain &amp; Skills,
/// Faction Standing. Styled with <see cref="UiTheme"/> like <see cref="IntelMenu"/>.
/// All dynamic controls are created fresh inside <see cref="Rebuild"/> and
/// freed on the next rebuild; only the persistent chrome (header, tabs,
/// scroll, status line) is held as fields. <see cref="Refresh"/> is a no-op
/// while hidden.
/// </summary>
public sealed partial class FleetMenu : PanelContainer
{
    static readonly Color Emerald = new("5de397");
    static readonly Color Coral = new("ff7a7a");
    static readonly Color Amber = new("ffb347");
    static readonly Color Violet = new("b88cff");
    static readonly Color Cyan = new("5cc8ff");
    static readonly Color Muted = new("94aac6");
    static readonly Color Primary = new("e5efff");

    static readonly string[] TabNames = { "Ships & Loadout", "Captain & Skills", "Faction Standing", "Empire" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Label _status = new();
    readonly Button[] _tabButtons = new Button[4];

    EconomyWorld? _world;
    int _activeTab;

    public FleetMenu()
    {
        Visible = false;
        MouseFilter = Control.MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.MakeModalStyle());
        _root.AddThemeConstantOverride("separation", 8);
        AddChild(_root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 8);
        _root.AddChild(header);
        var title = new Label { Text = "FLEET & CAPTAIN" };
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

    void Rebuild()
    {
        foreach (var child in _body.GetChildren()) { _body.RemoveChild(child); child.QueueFree(); }
        if (_world == null || _world.Player == null)
        {
            AddNote("No active player ship.");
            return;
        }
        switch (_activeTab)
        {
            case 0: BuildShips(_world); break;
            case 1: BuildCaptain(_world); break;
            case 2: BuildStanding(_world); break;
            default: BuildEmpire(_world); break;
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
            var rect = new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(64, 64),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            };
            parent.AddChild(rect);
        }
        else
        {
            parent.AddChild(MakeLabel($"[{spriteName}]", Muted, 11));
        }
    }

    static string HullDisplayName(string hullId)
    {
        try { return HullCatalog.Get(hullId).DisplayName; }
        catch { return hullId; }
    }

    static string Pips(int level) => new string('●', Math.Clamp(level, 0, 3)) + new string('○', Math.Max(0, 3 - Math.Clamp(level, 0, 3)));

    // ---- Tab 1: Ships & Loadout ----

    void BuildShips(EconomyWorld world)
    {
        var p = world.Player!;
        AddSection("FLAGSHIP", Cyan);
        var flag = new VBoxContainer();
        flag.AddThemeConstantOverride("separation", 3);
        var flagHead = new HBoxContainer();
        flagHead.AddThemeConstantOverride("separation", 8);
        AddSpritePreview(flagHead, "kestrel_freighter");
        var flagInfo = new VBoxContainer();
        flagInfo.AddThemeConstantOverride("separation", 2);
        flagInfo.AddChild(MakeLabel($"{p.ShipName} — {p.HullName}", Primary, 13));
        flagInfo.AddChild(MakeLabel($"Cargo {p.CargoUsed}/{p.CargoCapacity}   ·   Fuel {p.Fuel}/{p.FuelCapacity}   ·   CR {(int)Math.Round(p.CombatReadiness * 100)}%", Muted, 12));
        flagInfo.AddChild(MakeLabel($"Installed Hull Mods: {p.InstalledHullMods.Count}/3", p.InstalledHullMods.Count >= 3 ? Amber : Muted, 12));
        if (p.InstalledHullMods.Count > 0)
        {
            var modRow = new HBoxContainer();
            modRow.AddThemeConstantOverride("separation", 6);
            flagInfo.AddChild(modRow);
            foreach (var modId in p.InstalledHullMods)
            {
                SpriteBank.AddIcon(modRow, SpriteBank.HullModIconName(modId), 18);
                modRow.AddChild(MakeLabel(HullModCatalog.TryGet(modId)?.Name ?? modId, Muted, 11));
            }
        }
        flagHead.AddChild(flagInfo);
        flag.AddChild(flagHead);
        AddCard(flag);

        AddSection("ESCORTS", Emerald);
        if (p.Escorts.Count == 0) AddNote("No escorts. Buy one at a station shipyard ([D] Station -> Shipyard).");
        foreach (var escort in p.Escorts)
        {
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 8);
            AddSpritePreview(head, SpriteBank.HullSpriteName(escort.HullId));
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 2);
            info.AddChild(MakeLabel($"{escort.Name} — {HullDisplayName(escort.HullId)}", Primary, 12));
            info.AddChild(MakeLabel($"Hull {(int)Math.Round(escort.HullFraction * 100)}%   ·   CR {(int)Math.Round(escort.CombatReadiness * 100)}%", escort.HullFraction < 0.5 ? Coral : Muted, 12));
            head.AddChild(info);
            card.AddChild(head);
            AddCard(card);
        }
    }

    // ---- Tab 2: Captain & Skills ----

    void BuildCaptain(EconomyWorld world)
    {
        var p = world.Player!;
        AddSection("CAPTAIN", Cyan);
        var cap = new VBoxContainer();
        cap.AddThemeConstantOverride("separation", 3);
        var capHead = new HBoxContainer();
        capHead.AddThemeConstantOverride("separation", 8);
        SpriteBank.AddFramedPortrait(capHead, "portrait_captain", 76);
        var capInfo = new VBoxContainer();
        capInfo.AddThemeConstantOverride("separation", 2);
        capInfo.AddChild(MakeLabel("Captain", Cyan, 13));
        capInfo.AddChild(MakeLabel($"Combat XP: {p.CombatXp}   ·   Unspent skill points: {p.UnspentSkillPoints}   ·   Total earned: {p.TotalSkillPointsEarned}", Primary, 12));
        capHead.AddChild(capInfo);
        cap.AddChild(capHead);
        AddCard(cap);

        AddSection("SKILLS", Violet);
        AddSkillRow(world, "Gunnery", p.GunnerySkill);
        AddSkillRow(world, "Shields", p.ShieldsSkill);
        AddSkillRow(world, "Helm", p.HelmSkill);
    }

    void AddSkillRow(EconomyWorld world, string skillName, int level)
    {
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 3);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        SpriteBank.AddIcon(row, SpriteBank.SkillIconName(skillName), 24);
        row.AddChild(MakeLabel(skillName, Primary, 12));
        row.AddChild(MakeLabel(Pips(level), level >= 3 ? Amber : Cyan, 12));
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(spacer);
        var train = new Button { Text = "[Train +1]", CustomMinimumSize = new(0, 26) };
        train.Pressed += () =>
        {
            var (ok, msg) = PlayerActions.TrainSkill(world, skillName);
            SetStatus(msg, ok);
            Refresh(world);
        };
        row.AddChild(train);
        card.AddChild(row);
        AddCard(card);
    }

    // ---- Tab 3: Faction Standing ----

    void BuildStanding(EconomyWorld world)
    {
        var p = world.Player!;
        AddSection("FACTION STANDING", Cyan);
        if (world.Factions.Count == 0) AddNote("No factions in this galaxy.");
        foreach (var f in world.Factions.OrderBy(f => f.Id))
        {
            int standing = p.GetStanding(f.Id);
            string badge = standing >= 50 ? "ALLY" : standing >= 25 ? "FRIENDLY" : standing >= 0 ? "NEUTRAL" : standing >= -50 ? "HOSTILE" : "ENEMY";
            Color badgeColor = standing >= 25 ? Emerald : standing < 0 ? Coral : Muted;
            var card = new VBoxContainer();
            card.AddThemeConstantOverride("separation", 3);
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            AddFactionEmblem(head, f.Id);
            head.AddChild(MakeLabel($"{f.Name}  [{f.Code}]", Primary, 12));
            var pill = MakeLabel(badge, Colors.White, 11);
            pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(badgeColor.R, badgeColor.G, badgeColor.B, 0.35f), badgeColor, 1, 8, 8, 2));
            head.AddChild(pill);
            if (p.CommissionFactionId == f.Id) head.AddChild(MakeLabel("COMMISSIONED", Amber, 11));
            card.AddChild(head);
            var bar = new ProgressBar { MinValue = -100, MaxValue = 100, Value = standing, CustomMinimumSize = new Vector2(0, 12), ShowPercentage = false };
            card.AddChild(bar);
            card.AddChild(MakeLabel($"Standing: {standing:+#;-#;0}  (-100..+100)", standing >= 0 ? Emerald : Coral, 12));
            AddCard(card);
        }

        AddSection("COMMISSION", Amber);
        var comm = new VBoxContainer();
        comm.AddThemeConstantOverride("separation", 3);
        if (p.CommissionFactionId is int cid)
        {
            var f = world.Factions.FirstOrDefault(x => x.Id == cid);
            comm.AddChild(MakeLabel($"Active Commission: {f?.Name ?? $"Faction {cid}"} [{f?.Code ?? ""}]", Primary, 12));
        }
        else comm.AddChild(MakeLabel("No active commission. Accept one at a station Faction Desk.", Muted, 12));
        comm.AddChild(MakeLabel($"Total stipends received: {p.TotalStipendsReceived:N0} cr", Muted, 12));
        AddCard(comm);
    }

    // ---- Tab 4: Empire ----

    static string SystemName(EconomyWorld world, int systemId)
    {
        if (world.Map == null || systemId < 0 || systemId >= world.Map.Systems.Length) return $"VW-{systemId:D5}";
        var sys = world.Map.Systems[systemId];
        return string.IsNullOrEmpty(sys.Name) ? $"VW-{systemId:D5}" : sys.Name;
    }

    static string StationSpriteName(string role)
    {
        string r = role.ToLowerInvariant();
        return r.Contains("mine") || r.Contains("extract") ? "station_mine"
            : r.Contains("fuel") ? "station_fuel_depot"
            : r.Contains("shipyard") || r.Contains("refin") ? "station_shipyard"
            : "station_hub";
    }

    void AddThumbnail(Control parent, string spriteName)
    {
        var tex = SpriteBank.Get(spriteName);
        if (tex != null)
        {
            parent.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(28, 28),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        }
        else parent.AddChild(MakeLabel($"[{spriteName}]", Muted, 11));
    }

    void BuildEmpire(EconomyWorld world)
    {
        var p = world.Player!;
        AddSection("AUTONOMOUS FREIGHTERS", Cyan);
        var freighters = world.Haulers.Where(h => h.OwnerFirmId == p.FirmId).ToArray();
        if (freighters.Length == 0) AddNote("No autonomous freighters commissioned yet.");
        foreach (var h in freighters) AddHaulerCard(world, h);

        AddSection("OWNED STATIONS", Emerald);
        var stations = world.Stations.Where(s => s.OwnerFirmId == p.FirmId).ToArray();
        if (stations.Length == 0) AddNote("No owned stations yet.");
        foreach (var st in stations) AddStationCard(world, st);
    }

    void AddHaulerCard(EconomyWorld world, Hauler h)
    {
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        card.AddChild(head);
        AddThumbnail(head, "hauler_heavy");
        var info = new VBoxContainer();
        info.AddThemeConstantOverride("separation", 2);
        head.AddChild(info);
        info.AddChild(MakeLabel(h.Name, Primary, 12));
        info.AddChild(MakeLabel($"{SystemName(world, h.CurrentSystemId)}  ·  {h.State}", Muted, 12));
        info.AddChild(MakeLabel($"Deliveries: {h.DeliveriesCompleted}   ·   Net Profit: +{h.NetProfitEarned:N0} cr", Amber, 12));
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 6);
        card.AddChild(buttons);
        var rangeBtn = new Button { Text = $"Range: {(h.MaxJumpRange <= 0 ? "Any" : h.MaxJumpRange + "j")}", CustomMinimumSize = new(0, 26) };
        rangeBtn.Pressed += () =>
        {
            h.MaxJumpRange = (h.MaxJumpRange + 1) % 4;
            if (h.MaxJumpRange > 0) h.HomeSystemId = h.CurrentSystemId;
            else h.HomeSystemId = null;
            SetStatus($"{h.Name}: jump range {(h.MaxJumpRange <= 0 ? "Any" : h.MaxJumpRange + "j")}{(h.MaxJumpRange > 0 ? $" from {SystemName(world, h.CurrentSystemId)}" : "")}.", true);
            Refresh(world);
        };
        buttons.AddChild(rangeBtn);
        var cargoBtn = new Button { Text = $"Cargo: {(h.AllowedCommodities.Count == 0 ? "All" : string.Join(", ", h.AllowedCommodities))}", CustomMinimumSize = new(0, 26) };
        cargoBtn.Pressed += () =>
        {
            Commodity? next = h.AllowedCommodities.Count == 1 ? h.AllowedCommodities[0] switch
            {
                Commodity.Ore => Commodity.Metal,
                Commodity.Metal => Commodity.Fuel,
                Commodity.Fuel => Commodity.Supplies,
                Commodity.Supplies => null,
                _ => null
            } : h.AllowedCommodities.Count == 0 ? Commodity.Ore : null;
            h.AllowedCommodities.Clear();
            if (next.HasValue) h.AllowedCommodities.Add(next.Value);
            SetStatus($"{h.Name}: cargo {(h.AllowedCommodities.Count == 0 ? "All" : string.Join(", ", h.AllowedCommodities))}.", true);
            Refresh(world);
        };
        buttons.AddChild(cargoBtn);
        AddCard(card);
    }

    void AddStationCard(EconomyWorld world, Station st)
    {
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        card.AddChild(head);
        AddThumbnail(head, StationSpriteName(st.Role));
        var info = new VBoxContainer();
        info.AddThemeConstantOverride("separation", 2);
        head.AddChild(info);
        info.AddChild(MakeLabel(st.Name, Primary, 12));
        info.AddChild(MakeLabel($"{st.Role}  ·  {SystemName(world, st.SystemId)}", Muted, 12));
        if (st.InstalledModules.Count > 0)
        {
            var badges = new HBoxContainer();
            badges.AddThemeConstantOverride("separation", 4);
            card.AddChild(badges);
            foreach (var module in st.InstalledModules)
            {
                SpriteBank.AddIcon(badges, SpriteBank.StationModuleIconName(module), 16);
                var badge = MakeLabel(module.ToUpperInvariant().Replace('_', ' '), Colors.White, 11);
                badge.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(Amber.R, Amber.G, Amber.B, 0.35f), Amber, 1, 8, 8, 2));
                badges.AddChild(badge);
            }
        }
        else card.AddChild(MakeLabel("No modules installed", Muted, 11));
        AddCard(card);
    }
}

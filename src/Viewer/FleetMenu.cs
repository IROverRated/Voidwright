using Godot;
using Voidwright.Combat;
using Voidwright.Economy;

/// <summary>
/// Tabbed Fleet &amp; Captain overlay: Fleet Composition, Ship Fittings,
/// Cargo &amp; Manifest, Captain &amp; Skills, Faction Standing, Empire.
/// Styled with <see cref="UiTheme"/> like <see cref="IntelMenu"/>.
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
    static readonly Color Gold = new("ffd166");
    static readonly Color Mint = new("63e6be");

    static readonly string[] TabNames = { "Fleet Composition", "Ship Fittings", "Cargo & Manifest", "Captain & Skills", "Faction Standing", "Empire" };

    readonly VBoxContainer _root = new();
    readonly HBoxContainer _tabRow = new();
    readonly ScrollContainer _scroll = new();
    readonly VBoxContainer _body = new();
    readonly Label _status = new();
    readonly Button[] _tabButtons = new Button[6];

    EconomyWorld? _world;
    int _activeTab;
    int _selectedShipIndex = 0;
    private string? _compareHullId = null;

    /// <summary>Invoked with a system id when a <c>[Map]</c> button is pressed.</summary>
    public Action<int>? OnFocusSystem { get; set; }

    /// <summary>Invoked with a system id when an <c>[Autopilot]</c> button is pressed.</summary>
    public Action<int>? OnAutopilotSystem { get; set; }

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

    public int GetActiveTab() => _activeTab;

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

    /// <summary>Jump straight to Ship Fittings (Tab 1) with the given ship
    /// selected (0 = flagship, 1..N = escorts).</summary>
    public void OpenFittingsForShip(int shipIndex)
    {
        _selectedShipIndex = Math.Max(0, shipIndex);
        SelectTab(1);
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
            case 0: BuildComposition(_world); break;
            case 1: BuildFittings(_world); break;
            case 2: BuildCargo(_world); break;
            case 3: BuildCaptain(_world); break;
            case 4: BuildStanding(_world); break;
            default: BuildEmpire(_world); break;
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

    void AddVeteranBadge(HBoxContainer head, PlayerEscortShip escort)
    {
        if (escort.VeteranRank <= 0) return;
        head.AddChild(MakePill(escort.VeteranRank >= 2 ? "★★ ACE" : "★ VETERAN", escort.VeteranRank >= 2 ? Gold : Amber));
    }

    Label MakePill(string text, Color color, int size = 11)
    {
        var pill = MakeLabel(text, Colors.White, size);
        pill.AddThemeStyleboxOverride("normal", UiTheme.MakeBox(new Color(color.R, color.G, color.B, 0.35f), color, 1, 8, 8, 2));
        return pill;
    }

    ProgressBar MakeBar(double value, double max, Color color, int height = 10)
    {
        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = Math.Max(1.0, max),
            Value = Math.Clamp(value, 0, Math.Max(1.0, max)),
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, height)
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

    void AddNote(string text) => _body.AddChild(MakeLabel(text, Muted, 12, autowrap: true));

    static PanelContainer MakeCard(Control content, Color? border = null)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(UiTheme.CardBg, border ?? UiTheme.BorderSubtle, 1, 5, 10, 8));
        card.AddChild(content);
        return card;
    }

    void AddCard(Control content, Color? border = null) => _body.AddChild(MakeCard(content, border));

    void AddCardTo(Control parent, Control content, Color? border = null) => parent.AddChild(MakeCard(content, border));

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

    void AddSpritePreview(Control parent, string spriteName, int size = 64)
    {
        var tex = SpriteBank.Get(spriteName);
        if (tex != null)
        {
            parent.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new Vector2(size, size),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        }
        else
        {
            parent.AddChild(MakeLabel($"[{spriteName}]", Muted, 11));
        }
    }

    static HullDef FlagshipHull(PlayerShip p)
    {
        try { return HullCatalog.Get(string.IsNullOrWhiteSpace(p.HullId) ? "kestrel_freighter" : p.HullId); }
        catch { return HullCatalog.KestrelFreighter; }
    }

    static HullDef HullForEscort(PlayerEscortShip escort)
    {
        try { return HullCatalog.Get(escort.HullId); }
        catch { return HullCatalog.PatrolFrigate; }
    }

    static double HullFirepower(HullDef hull) =>
        hull.Hardpoints.Sum(hp => hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks)));

    static HardpointDef ResolveHardpoint(PlayerShip p, HullDef hull, int index)
    {
        if (p.FittedWeapons.TryGetValue(index, out var id) && WeaponCatalog.TryGet(id) is WeaponDef w)
            return hull.Hardpoints[index].WithWeapon(w);
        return hull.Hardpoints[index];
    }

    static HardpointDef ResolveEscortHardpoint(PlayerEscortShip escort, HullDef hull, int index)
    {
        if (escort.FittedWeapons.TryGetValue(index, out var id) && WeaponCatalog.TryGet(id) is WeaponDef w)
            return hull.Hardpoints[index].WithWeapon(w);
        return hull.Hardpoints[index];
    }

    static double EscortFirepower(PlayerEscortShip escort)
    {
        var hull = HullForEscort(escort);
        return Enumerable.Range(0, hull.Hardpoints.Length).Sum(i =>
        {
            var hp = ResolveEscortHardpoint(escort, hull, i);
            return hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks));
        });
    }

    static double FlagshipFirepower(PlayerShip p)
    {
        var hull = FlagshipHull(p);
        return Enumerable.Range(0, hull.Hardpoints.Length).Sum(i =>
        {
            var hp = ResolveHardpoint(p, hull, i);
            return hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks));
        });
    }

    /// <summary>Phase 57: human-readable fleet strength class from total
    /// fleet DPS, shield and hull (flagship + escorts).</summary>
    public static string ComputeFleetCombatRating(PlayerShip p)
    {
        double dps = FlagshipFirepower(p) + p.Escorts.Sum(e => EscortFirepower(e));
        double shield = FlagshipHull(p).MaxShield + p.Escorts.Sum(e => HullForEscort(e).MaxShield);
        double hull = FlagshipHull(p).MaxHull + p.Escorts.Sum(e => HullForEscort(e).MaxHull);
        double score = dps * 2.0 + shield + hull * 0.5;
        return score switch
        {
            < 200 => "LIGHT",
            < 450 => "PATROL",
            < 900 => "STRIKE",
            < 1800 => "TASK FORCE",
            _ => "ARMADA"
        };
    }

    /// <summary>Phase 57: exact count of systems reachable from the
    /// player's current system on the current fuel, via Dijkstra over
    /// <c>world.Map.Lanes</c> using the real per-lane jump fuel cost
    /// (<see cref="PlayerActions.JumpFuelCost"/>), skipping disrupted
    /// lanes. Includes the current system itself.</summary>
    public static int CountReachableSystems(EconomyWorld world)
    {
        var p = world.Player;
        if (p == null || world.Map == null) return 0;
        int n = world.Map.Systems.Length;
        int start = p.CurrentSystemId;
        if (start < 0 || start >= n) return 0;
        var best = new int[n];
        Array.Fill(best, int.MaxValue);
        best[start] = 0;
        var pq = new PriorityQueue<int, int>();
        pq.Enqueue(start, 0);
        while (pq.TryDequeue(out int u, out int cost))
        {
            if (cost > best[u] || cost > p.Fuel) continue;
            foreach (var lane in world.Map.Lanes)
            {
                int v = lane.A == u ? lane.B : lane.B == u ? lane.A : -1;
                if (v < 0 || v >= n || Pathfinding.IsLaneDisrupted(world, u, v)) continue;
                int next = cost + PlayerActions.JumpFuelCost(world, u, v);
                if (next <= p.Fuel && next < best[v]) { best[v] = next; pq.Enqueue(v, next); }
            }
        }
        int count = 0;
        foreach (int c in best) if (c <= p.Fuel) count++;
        return count;
    }

    static string RoleBadge(string role) => role.ToUpperInvariant();

    static string SystemDescription(ShipSystemKind kind) => kind switch
    {
        ShipSystemKind.BurnDrive => "Surge thrust for a burst of speed and escape.",
        ShipSystemKind.FortressShield => "Hardens shields and halves incoming flux.",
        ShipSystemKind.PhaseCloak => "Phase out of targeting for a short window.",
        ShipSystemKind.FlareLauncher => "Launch flares to decoy missiles and torpedoes.",
        _ => "No ship system fitted."
    };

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
        WeaponArchetype.IonDisruptor => "ION",
        _ => "AUTO"
    };

    static (string, Color) DamageBadge(DamageType type) => type switch
    {
        DamageType.Kinetic => ("KIN", Gold),
        DamageType.HighExplosive => ("HE", Coral),
        DamageType.Energy => ("NRG", Cyan),
        DamageType.Fragmentation => ("FRAG", Amber),
        _ => ("NRG", Cyan)
    };

    static string Pips(int level) => new string('●', Math.Clamp(level, 0, 3)) + new string('○', Math.Max(0, 3 - Math.Clamp(level, 0, 3)));

    // ---- Tab 0: Fleet Composition ----

    void BuildComposition(EconomyWorld world)
    {
        var p = world.Player!;
        int shipCount = 1 + p.Escorts.Count;
        double firepower = FlagshipFirepower(p) + p.Escorts.Sum(e => EscortFirepower(e));
        double totalShield = FlagshipHull(p).MaxShield + p.Escorts.Sum(e => HullForEscort(e).MaxShield);
        double totalHullMax = FlagshipHull(p).MaxHull + p.Escorts.Sum(e => HullForEscort(e).MaxHull);
        double totalHullCur = FlagshipHull(p).MaxHull * p.CombatReadiness + p.Escorts.Sum(e => HullForEscort(e).MaxHull * e.HullFraction);
        double avgCr = (p.CombatReadiness + p.Escorts.Sum(e => e.CombatReadiness)) / shipCount;
        Color crColor = avgCr >= 0.70 ? Emerald : avgCr >= 0.40 ? Amber : Coral;

        AddSection("FLEET SUMMARY", Cyan);
        var banner = new HBoxContainer();
        banner.AddThemeConstantOverride("separation", 6);
        banner.AddChild(MiniStat("SHIPS", $"{shipCount}", Cyan));
        banner.AddChild(MiniStat("TOTAL FIREPOWER", $"{firepower:0.0} DPS · {ComputeFleetCombatRating(p)}", Gold));
        banner.AddChild(MiniStat("FLEET SHIELD / HULL", $"{totalShield:0} shield · {totalHullCur:0}/{totalHullMax:0} hull", Emerald));
        banner.AddChild(MiniStat("CARGO & FUEL", $"{p.CargoUsed}/{p.CargoCapacity} cargo · {p.Fuel}/{p.FuelCapacity} fuel", Amber));
        banner.AddChild(MiniStat("AVG READINESS", $"{(int)Math.Round(avgCr * 100)}%", crColor));
        AddCard(banner);

        // Phase 82: fleet-wide tactical readiness & combined firepower.
        var flagshipHull82 = FlagshipHull(p);
        double shieldMult = p.InstalledHullMods.Contains("shield_capacitor") ? 1.25 : 1.0;
        double armorMult = p.InstalledHullMods.Contains("heavy_armor") ? 1.35 : 1.0;
        double combinedShield = flagshipHull82.MaxShield * shieldMult + p.Escorts.Sum(e => HullForEscort(e).MaxShield);
        double combinedHull = flagshipHull82.MaxHull + p.Escorts.Sum(e => HullForEscort(e).MaxHull);
        double combinedArmor = flagshipHull82.MaxArmor * armorMult + p.Escorts.Sum(e => HullForEscort(e).MaxArmor);
        Color readinessColor = avgCr >= 0.85 ? Emerald : avgCr >= 0.60 ? Amber : Coral;
        var readinessStrip = new HBoxContainer();
        readinessStrip.AddThemeConstantOverride("separation", 6);
        readinessStrip.AddChild(MiniStat("TOTAL FIREPOWER", $"{firepower:0} DPS", Cyan));
        readinessStrip.AddChild(MiniStat("COMBINED SHIELDS", $"{combinedShield:N0}", Cyan));
        readinessStrip.AddChild(MiniStat("COMBINED HULL / ARM", $"{combinedHull:N0} / {combinedArmor:N0}", Emerald));
        readinessStrip.AddChild(MiniStat("AVG READINESS", $"{avgCr * 100:0}% CR", readinessColor));
        AddCard(readinessStrip);
        int lowCrCount = (p.CombatReadiness < 0.85 ? 1 : 0) + p.Escorts.Count(e => e.CombatReadiness < 0.85);
        if (lowCrCount > 0)
        {
            bool anyCritical = p.CombatReadiness < 0.60 || p.Escorts.Any(e => e.CombatReadiness < 0.60);
            _body.AddChild(MakePill($"⚠ {lowCrCount} ship(s) below 85% readiness — dock at any station for Full Service", anyCritical ? Coral : Amber, 12));
        }

        AddSection("HULL CLASS BREAKDOWN", Violet);
        var breakdown = new HBoxContainer();
        breakdown.AddThemeConstantOverride("separation", 6);
        string[] roles = { "freighter", "fighter", "frigate", "corvette", "destroyer", "cruiser", "carrier" };
        var counts = new Dictionary<string, int>();
        foreach (var r in roles) counts[r] = 0;
        counts[FlagshipHull(p).Role.ToLowerInvariant()] = counts.GetValueOrDefault(FlagshipHull(p).Role.ToLowerInvariant()) + 1;
        foreach (var e in p.Escorts)
        {
            string r = HullForEscort(e).Role.ToLowerInvariant();
            counts[r] = counts.GetValueOrDefault(r) + 1;
        }
        foreach (var r in roles)
        {
            int n = counts.GetValueOrDefault(r);
            breakdown.AddChild(MakePill($"{r[..1].ToUpperInvariant() + r[1..]}: {n}", n > 0 ? Cyan : Muted));
        }
        AddCard(breakdown);

        AddSection("FLEET DAMAGE PROFILE", Gold);
        var profile = new VBoxContainer();
        profile.AddThemeConstantOverride("separation", 4);
        var dpsByType = new Dictionary<DamageType, double>
        {
            [DamageType.Kinetic] = 0, [DamageType.Energy] = 0,
            [DamageType.HighExplosive] = 0, [DamageType.Fragmentation] = 0
        };
        void Accumulate(HardpointDef hp) => dpsByType[hp.DamageType] += hp.Damage * hp.BurstCount * (30.0 / Math.Max(1, hp.CooldownTicks));
        var flagshipHull = FlagshipHull(p);
        for (int i = 0; i < flagshipHull.Hardpoints.Length; i++) Accumulate(ResolveHardpoint(p, flagshipHull, i));
        foreach (var escort in p.Escorts)
        {
            var escortHull = HullForEscort(escort);
            for (int i = 0; i < escortHull.Hardpoints.Length; i++) Accumulate(ResolveEscortHardpoint(escort, escortHull, i));
        }
        var segments = new (DamageType Type, string Abbrev, Color Color)[]
        {
            (DamageType.Kinetic, "KIN", new Color("ffd94d")),
            (DamageType.Energy, "NRG", new Color("5cc8ff")),
            (DamageType.HighExplosive, "HE", new Color("ff6b4a")),
            (DamageType.Fragmentation, "PD", new Color("ffb347")),
        };
        double totalDps = dpsByType.Values.Sum();
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 0);
        foreach (var (type, _, color) in segments)
            bar.AddChild(new ColorRect
            {
                Color = color, CustomMinimumSize = new Vector2(0, 10),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = (float)dpsByType[type]
            });
        profile.AddChild(bar);
        string legend = string.Join("  ·  ", segments.Select(s =>
        {
            double dps = dpsByType[s.Type];
            double pct = totalDps > 0 ? dps / totalDps * 100.0 : 0;
            return $"{s.Abbrev} {pct:0}% ({dps:0} DPS)";
        }));
        profile.AddChild(MakeLabel(legend, Muted, 11));
        AddCard(profile);

        if (p.Escorts.Count > 0)
        {
            var doctrineStrip = new HBoxContainer();
            doctrineStrip.AddThemeConstantOverride("separation", 6);
            doctrineStrip.AddChild(MakeLabel("Set All Escorts:", Cyan, 12));
            foreach (var order in new[] { "Escort", "Attack", "Flank", "Intercept" })
            {
                var btn = new Button { Text = order, CustomMinimumSize = new Vector2(84, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                string capturedOrder = order;
                btn.Pressed += () =>
                {
                    foreach (var e in p.Escorts) e.DefaultOrder = capturedOrder;
                    SetStatus($"Set all {p.Escorts.Count} escorts to {capturedOrder}.", true);
                    Rebuild();
                };
                doctrineStrip.AddChild(btn);
            }
            AddCard(doctrineStrip);
        }
        {
            var formationStrip = new HBoxContainer();
            formationStrip.AddThemeConstantOverride("separation", 6);
            formationStrip.AddChild(MakeLabel("Formation:", Cyan, 12));
            foreach (var formation in new[] { "Wedge", "Line", "Screen" })
            {
                var btn = new Button { Text = formation, CustomMinimumSize = new Vector2(84, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                if (string.Equals(p.FleetFormation, formation, StringComparison.OrdinalIgnoreCase)) UiTheme.StyleAccentButton(btn, Cyan);
                string captured = formation;
                btn.Pressed += () =>
                {
                    p.FleetFormation = captured;
                    SetStatus($"Fleet formation set to {captured}.", true);
                    Rebuild();
                };
                formationStrip.AddChild(btn);
            }
            var autoRetreatBtn = new Button { Text = p.AutoRetreatCrippled ? "[Auto-Retreat <20%: ON]" : "[Auto-Retreat <20%: OFF]", CustomMinimumSize = new Vector2(190, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            if (p.AutoRetreatCrippled) UiTheme.StyleAccentButton(autoRetreatBtn, Emerald);
            autoRetreatBtn.Pressed += () =>
            {
                p.AutoRetreatCrippled = !p.AutoRetreatCrippled;
                SetStatus(p.AutoRetreatCrippled ? "Auto-retreat enabled: escorts below 20% hull will disengage." : "Auto-retreat disabled: escorts will fight to the death.", true);
                Rebuild();
            };
            formationStrip.AddChild(autoRetreatBtn);
            AddCard(formationStrip);
        }
        AddSection("FLEET ROSTER", Emerald);
        BuildRosterCard(world, 0, true, FlagshipHull(p), p.ShipName, p.CombatReadiness, p.CombatReadiness, null);
        foreach (var escort in p.Escorts)
        {
            int idx = p.Escorts.IndexOf(escort) + 1;
            BuildRosterCard(world, idx, false, HullForEscort(escort), escort.Name, escort.CombatReadiness, escort.HullFraction, escort);
        }
        if (p.Escorts.Count == 0)
        {
            var info = new VBoxContainer();
            info.AddThemeConstantOverride("separation", 3);
            info.AddChild(MakeLabel("No escorts yet.", Amber, 12));
            info.AddChild(MakeLabel("Commission escorts at a station shipyard: [D] Station -> Shipyard.", Muted, 12, autowrap: true));
            AddCard(info);
        }
    }

    PanelContainer MiniStat(string label, string value, Color color)
    {
        var inner = new VBoxContainer();
        inner.AddThemeConstantOverride("separation", 2);
        inner.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        inner.AddChild(MakeLabel(label, Muted, 10));
        inner.AddChild(MakeLabel(value, color, 12));
        return MakeCard(inner);
    }

    void BuildRosterCard(EconomyWorld world, int shipIndex, bool isFlagship, HullDef hull, string name, double cr, double hullFrac, PlayerEscortShip? escort)
    {
        var p = world.Player!;
        var card = new HBoxContainer();
        card.AddThemeConstantOverride("separation", 10);
        AddSpritePreview(card, SpriteBank.HullSpriteName(hull.Id), 64);
        var info = new VBoxContainer();
        info.AddThemeConstantOverride("separation", 3);
        info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        head.AddChild(MakeLabel(name, Primary, 13));
        head.AddChild(MakePill(RoleBadge(hull.Role), Cyan));
        if (isFlagship) head.AddChild(MakePill("FLAGSHIP", Cyan));
        if (escort != null) AddVeteranBadge(head, escort);
        info.AddChild(head);
        info.AddChild(MakeLabel(hull.DisplayName, Muted, 12));
        var sysPill = MakePill($"SYS: {hull.ShipSystem}", Violet);
        sysPill.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        info.AddChild(sysPill);
        info.AddChild(MakeLabel($"Hull {hullFrac * 100:0}%", hullFrac < 0.5 ? Coral : Muted, 11));
        info.AddChild(MakeBar(hullFrac, 1.0, hullFrac < 0.5 ? Coral : Emerald, 8));
        info.AddChild(MakeLabel($"CR {cr * 100:0}%", cr >= 0.7 ? Emerald : cr >= 0.4 ? Amber : Coral, 11));
        info.AddChild(MakeBar(cr, 1.0, cr >= 0.7 ? Emerald : cr >= 0.4 ? Amber : Coral, 8));
        if (escort != null && escort.VeteranRank > 0)
            info.AddChild(MakeLabel($"{escort.Kills} kills · {escort.BattlesSurvived} battles", Gold, 11));
        info.AddChild(MakeLabel($"{hull.Hardpoints.Length} Hardpoints · {p.InstalledHullMods.Count}/3 Hull Mods", Muted, 11));
        card.AddChild(info);
        var inspect = new Button { Text = "[Inspect Fittings]", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(130, 32) };
        UiTheme.StyleAccentButton(inspect, Cyan);
        int captured = shipIndex;
        inspect.Pressed += () => OpenFittingsForShip(captured);
        card.AddChild(inspect);
        if (escort != null)
        {
            var flagshipBtn = new Button { Text = "[Flagship]", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(96, 32) };
            UiTheme.StyleAccentButton(flagshipBtn, Cyan);
            var capturedFlagshipEscort = escort;
            flagshipBtn.Pressed += () =>
            {
                var (ok, msg) = PlayerActions.PromoteEscortToFlagship(world, capturedFlagshipEscort.Id, HullForEscort(capturedFlagshipEscort).DisplayName);
                SetStatus(msg, ok);
                if (ok) Refresh(world);
            };
            card.AddChild(flagshipBtn);
            var doctrine = new OptionButton { CustomMinimumSize = new Vector2(120, 32), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            foreach (var order in new[] { "Escort", "Attack", "Flank", "Intercept", "Hold" })
            {
                doctrine.AddItem(order, (int)doctrine.ItemCount);
                if (string.Equals(order, escort.DefaultOrder, StringComparison.OrdinalIgnoreCase)) doctrine.Selected = (int)doctrine.ItemCount - 1;
            }
            var capturedEscort = escort;
            doctrine.ItemSelected += idx =>
            {
                capturedEscort.DefaultOrder = doctrine.GetItemText((int)idx);
                SetStatus($"{capturedEscort.Name} default doctrine set to {capturedEscort.DefaultOrder}.", true);
            };
            card.AddChild(doctrine);
        }
        AddCard(card, isFlagship ? Cyan : null);
    }

    // ---- Tab 1: Ship Fittings ----

    void BuildFittings(EconomyWorld world)
    {
        var p = world.Player!;
        int shipCount = 1 + p.Escorts.Count;
        _selectedShipIndex = Math.Clamp(_selectedShipIndex, 0, shipCount - 1);

        AddSection("SHIP SELECTOR", Cyan);
        var selector = new HBoxContainer();
        selector.AddThemeConstantOverride("separation", 6);
        for (int i = 0; i < shipCount; i++)
        {
            int idx = i;
            string label = i == 0 ? $"{p.ShipName} [FLAG]" : $"{p.Escorts[i - 1].Name} [{RoleBadge(HullForEscort(p.Escorts[i - 1]).Role)}]";
            var btn = new Button { Text = label, CustomMinimumSize = new(0, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (i == _selectedShipIndex) UiTheme.StyleAccentButton(btn, Cyan);
            btn.Pressed += () => { _selectedShipIndex = idx; Rebuild(); };
            selector.AddChild(btn);
        }
        AddCard(selector);

        bool isFlagship = _selectedShipIndex == 0;
        HullDef hull = isFlagship ? FlagshipHull(p) : HullForEscort(p.Escorts[_selectedShipIndex - 1]);
        string shipName = isFlagship ? p.ShipName : p.Escorts[_selectedShipIndex - 1].Name;

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 12);
        _body.AddChild(columns);

        var left = new VBoxContainer();
        left.AddThemeConstantOverride("separation", 6);
        left.CustomMinimumSize = new Vector2(300, 0);
        columns.AddChild(left);

        var right = new VBoxContainer();
        right.AddThemeConstantOverride("separation", 6);
        right.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        columns.AddChild(right);

        // Left: blueprint card.
        var blueprint = new VBoxContainer();
        blueprint.AddThemeConstantOverride("separation", 4);
        var spriteBox = new PanelContainer();
        spriteBox.AddThemeStyleboxOverride("panel", UiTheme.MakeBox(new Color(0.04f, 0.07f, 0.12f, 0.95f), UiTheme.BorderAccent, 1, 6, 10, 10));
        var center = new CenterContainer();
        spriteBox.AddChild(center);
        AddSpritePreview(center, SpriteBank.HullSpriteName(hull.Id), 120);
        blueprint.AddChild(spriteBox);
        var bpHead = new HBoxContainer();
        bpHead.AddThemeConstantOverride("separation", 6);
        bpHead.AddChild(MakeLabel(shipName, Primary, 13));
        bpHead.AddChild(MakePill(RoleBadge(hull.Role), Cyan));
        if (!isFlagship) AddVeteranBadge(bpHead, p.Escorts[_selectedShipIndex - 1]);
        if (!isFlagship && p.Escorts[_selectedShipIndex - 1].VeteranRank > 0)
            blueprint.AddChild(MakeLabel($"{p.Escorts[_selectedShipIndex - 1].Kills} kills · {p.Escorts[_selectedShipIndex - 1].BattlesSurvived} battles", Gold, 11));
        blueprint.AddChild(bpHead);
        blueprint.AddChild(MakeLabel(hull.DisplayName, Muted, 12));
        var renameRow = new HBoxContainer();
        renameRow.AddThemeConstantOverride("separation", 6);
        var renameEdit = new LineEdit { Text = shipName, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 26) };
        renameRow.AddChild(renameEdit);
        var renameBtn = new Button { Text = "[Rename]", CustomMinimumSize = new Vector2(84, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        UiTheme.StyleAccentButton(renameBtn, Cyan);
        bool renameIsFlagship = isFlagship;
        renameBtn.Pressed += () =>
        {
            string newName = renameEdit.Text.Trim();
            if (newName.Length == 0) { SetStatus("Ship name must not be empty.", false); return; }
            if (renameIsFlagship) p.ShipName = newName;
            else p.Escorts[_selectedShipIndex - 1].Name = newName;
            SetStatus($"Renamed ship to {newName}.", true);
            Rebuild();
        };
        renameRow.AddChild(renameBtn);
        blueprint.AddChild(renameRow);
        AddCardTo(left, blueprint, Cyan);

        // Left: ship system card.
        var sysCard = new VBoxContainer();
        sysCard.AddThemeConstantOverride("separation", 3);
        sysCard.AddChild(MakeLabel("SHIP SYSTEM", Violet, 12));
        sysCard.AddChild(MakeLabel(hull.ShipSystem.ToString(), Primary, 13));
        sysCard.AddChild(MakeLabel($"Duration {hull.SystemDurationTicks / 30.0:0.0}s · Cooldown {hull.SystemCooldownTicks / 30.0:0.0}s · Flux cost {hull.SystemFluxCost:0}", Muted, 12));
        sysCard.AddChild(MakeLabel(SystemDescription(hull.ShipSystem), Muted, 12, autowrap: true));
        AddCardTo(left, sysCard);

        // Left: hull mods.
        var modsCard = new VBoxContainer();
        modsCard.AddThemeConstantOverride("separation", 4);
        modsCard.AddChild(MakeLabel("INSTALLED HULL MODS", Amber, 12));
        if (isFlagship)
        {
            for (int slot = 0; slot < 3; slot++)
            {
                var slotRow = new HBoxContainer();
                slotRow.AddThemeConstantOverride("separation", 6);
                slotRow.AddChild(MakeLabel($"Slot {slot + 1}", Muted, 11));
                if (slot < p.InstalledHullMods.Count)
                {
                    string modId = p.InstalledHullMods[slot];
                    SpriteBank.AddIcon(slotRow, SpriteBank.HullModIconName(modId), 18);
                    var spec = HullModCatalog.TryGet(modId);
                    slotRow.AddChild(MakeLabel(spec?.Name ?? modId, Primary, 12));
                    slotRow.AddChild(MakeLabel(spec?.Summary ?? "", Muted, 11));
                }
                else
                {
                    slotRow.AddChild(MakeLabel("Empty Slot — Install at Station Refit", Muted, 11));
                }
                modsCard.AddChild(slotRow);
            }
        }
        else
        {
            modsCard.AddChild(MakeLabel("Standard Factory Fit", Muted, 12));
            modsCard.AddChild(MakeLabel("Escorts use a standard factory fit with no hull mods.", Muted, 12, autowrap: true));
        }
        AddCardTo(left, modsCard);

        // Right: performance specs.
        var specs = new VBoxContainer();
        specs.AddThemeConstantOverride("separation", 4);
        var specsHead = new HBoxContainer();
        specsHead.AddThemeConstantOverride("separation", 6);
        specsHead.AddChild(MakeLabel("HULL & PERFORMANCE SPECS", Cyan, 12));
        specsHead.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        specsHead.AddChild(MakeLabel("Compare:", Muted, 11));
        var compareHulls = new[]
        {
            HullCatalog.Interceptor, HullCatalog.PatrolFrigate, HullCatalog.RaiderCorvette,
            HullCatalog.LancerDestroyer, HullCatalog.HeavyCruiser, HullCatalog.BastionCarrier,
            HullCatalog.KestrelFreighter
        };
        var compare = new OptionButton { CustomMinimumSize = new Vector2(170, 26), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        compare.AddItem("None", 0);
        foreach (var h in compareHulls) compare.AddItem(h.DisplayName, (int)compare.ItemCount);
        int compareSelected = 0;
        for (int i = 0; i < compareHulls.Length; i++)
            if (string.Equals(compareHulls[i].Id, _compareHullId, StringComparison.Ordinal)) compareSelected = i + 1;
        compare.Selected = compareSelected;
        compare.ItemSelected += idx =>
        {
            _compareHullId = idx == 0 ? null : compareHulls[(int)idx - 1].Id;
            Rebuild();
        };
        specsHead.AddChild(compare);
        specs.AddChild(specsHead);
        HullDef? compareHull = null;
        if (_compareHullId != null)
        {
            try { compareHull = HullCatalog.Get(_compareHullId); } catch { compareHull = null; }
        }
        string compareShort = compareHull == null ? "" : compareHull.DisplayName.Split(' ')[0];
        AddSpecRow(specs, "SHIELD", $"{hull.MaxShield:0}", hull.MaxShield / 400.0, Cyan, null, compareHull, hull.MaxShield, compareShort);
        bool hasHeavyArmor = isFlagship && p.InstalledHullMods.Contains("heavy_armor");
        double armor = hasHeavyArmor ? hull.MaxArmor * 1.35 : hull.MaxArmor;
        AddSpecRow(specs, "ARMOR", $"{armor:0}" + (hasHeavyArmor ? " (+35%)" : ""), armor / 350.0, Amber, hasHeavyArmor ? Emerald : null, compareHull, armor, compareShort);
        AddSpecRow(specs, "HULL HP", $"{hull.MaxHull:0}", hull.MaxHull / 600.0, Emerald, null, compareHull, hull.MaxHull, compareShort);
        bool hasFluxDist = isFlagship && p.InstalledHullMods.Contains("flux_distributor");
        double diss = hasFluxDist ? hull.FluxDissipation * 1.2 : hull.FluxDissipation;
        AddSpecRow(specs, "FLUX CAP / DISS", $"{hull.MaxFlux:0} cap · {diss:0}/s diss" + (hasFluxDist ? " (+20%)" : ""), hull.MaxFlux / 600.0, Cyan, hasFluxDist ? Emerald : null, compareHull, hull.MaxFlux, compareShort);
        bool hasThrusters = isFlagship && p.InstalledHullMods.Contains("auxiliary_thrusters");
        double speed = hasThrusters ? hull.MaxSpeed * 1.2 : hull.MaxSpeed;
        double turn = hasThrusters ? hull.TurnRate * 1.2 : hull.TurnRate;
        AddSpecRow(specs, "TOP SPEED / TURN", $"{speed:0} u/s · {turn:0.0} rad/s" + (hasThrusters ? " (+20%)" : ""), speed / 300.0, Mint, hasThrusters ? Emerald : null, compareHull, speed, compareShort);
        double fittedDps = isFlagship ? FlagshipFirepower(p) : EscortFirepower(p.Escorts[_selectedShipIndex - 1]);
        AddSpecRow(specs, "DPS", $"{fittedDps:0.0} DPS", fittedDps / 300.0, Gold, null, compareHull, fittedDps, compareShort, compareHull == null ? null : HullFirepower(compareHull));
        AddCardTo(right, specs);

        // Right: weapon hardpoints.
        var weapons = new VBoxContainer();
        weapons.AddThemeConstantOverride("separation", 4);
        weapons.AddChild(MakeLabel("WEAPON HARDPOINTS", Gold, 12));
        for (int hpIndex = 0; hpIndex < hull.Hardpoints.Length; hpIndex++)
        {
            var factoryHp = hull.Hardpoints[hpIndex];
            bool custom = isFlagship
                ? p.FittedWeapons.TryGetValue(hpIndex, out var fittedId) && WeaponCatalog.TryGet(fittedId) != null
                : p.Escorts[_selectedShipIndex - 1].FittedWeapons.TryGetValue(hpIndex, out var escortFittedId) && WeaponCatalog.TryGet(escortFittedId) != null;
            var hp = custom ? (isFlagship ? ResolveHardpoint(p, hull, hpIndex) : ResolveEscortHardpoint(p.Escorts[_selectedShipIndex - 1], hull, hpIndex)) : factoryHp;
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 2);
            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 6);
            top.AddChild(MakePill(ArchetypeBadge(hp.Archetype), Cyan));
            top.AddChild(MakeLabel(hp.Name, Primary, 12));
            if (custom) top.AddChild(MakePill("CUSTOM", Emerald));
            var (dmgLabel, dmgColor) = DamageBadge(hp.DamageType);
            top.AddChild(MakePill(dmgLabel, dmgColor));
            row.AddChild(top);
            bool hasTargetingCore = isFlagship && p.InstalledHullMods.Contains("targeting_core") && hp.WeaponKind != "pd";
            bool hasMissileRacks = isFlagship && p.InstalledHullMods.Contains("missile_racks") && hp.WeaponKind == "missile";
            double displayRange = hasTargetingCore ? hp.Range * 1.15 : hp.Range;
            int displayBurst = hasMissileRacks ? hp.BurstCount + 1 : hp.BurstCount;
            string stats = $"DMG {hp.Damage:0}×{displayBurst}" + (hasMissileRacks ? " (+1)" : "") + $" · RNG {displayRange:0}u" + (hasTargetingCore ? " (+15%)" : "") + $" · CD {hp.CooldownTicks / 30.0:0.0}s · FLUX {hp.Damage * 0.55:0}";
            if (hp.SplashRadius > 0) stats += $" · SPLASH {hp.SplashRadius:0}u";
            if (hp.BeamDurationTicks > 0) stats += " · BEAM";
            row.AddChild(MakeLabel(stats, hasTargetingCore || hasMissileRacks ? Emerald : Muted, 11));
            weapons.AddChild(row);
        }
        AddCardTo(right, weapons);
    }

    void AddSpecRow(VBoxContainer parent, string label, string value, double fraction, Color color, Color? bonusColor = null, HullDef? compareHull = null, double currentValue = 0, string compareShort = "", double? compareValue = null)
    {
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        head.AddChild(MakeLabel(label, Muted, 11));
        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        head.AddChild(spacer);
        if (compareHull != null)
        {
            double reference = compareValue ?? (label switch
            {
                "SHIELD" => compareHull.MaxShield,
                "ARMOR" => compareHull.MaxArmor,
                "HULL HP" => compareHull.MaxHull,
                "FLUX CAP / DISS" => compareHull.MaxFlux,
                "TOP SPEED / TURN" => compareHull.MaxSpeed,
                _ => currentValue
            });
            double diff = currentValue - reference;
            if (Math.Abs(diff) < 0.5)
                head.AddChild(MakeLabel($"(= vs {compareShort})", Muted, 11));
            else if (diff > 0)
                head.AddChild(MakeLabel($"(+{Math.Round(diff):0} vs {compareShort})", Emerald, 11));
            else
                head.AddChild(MakeLabel($"({Math.Round(diff):+0;-0} vs {compareShort})", Coral, 11));
        }
        var valueLabel = MakeLabel(value, bonusColor ?? Primary, 12);
        head.AddChild(valueLabel);
        parent.AddChild(head);
        parent.AddChild(MakeBar(fraction, 1.0, color, 8));
    }

    // ---- Tab 2: Cargo & Manifest ----

    void BuildCargo(EconomyWorld world)
    {
        var p = world.Player!;
        long cargoValue = CommodityCatalog.All.Sum(c => (long)p.GetCargo(c) * CommodityCatalog.BasePrice(c));
        long credits = 0;
        try { credits = PlayerActions.GetPlayerFirm(world).Credits; } catch { credits = 0; }

        AddSection("HOLD & FUEL", Cyan);
        var hold = new VBoxContainer();
        hold.AddThemeConstantOverride("separation", 4);
        hold.AddChild(MakeLabel($"Cargo Hold: {p.CargoUsed}/{p.CargoCapacity}", Primary, 12));
        hold.AddChild(MakeBar(p.CargoUsed, Math.Max(1, p.CargoCapacity), Cyan));
        hold.AddChild(MakeLabel($"Fuel Tank: {p.Fuel}/{p.FuelCapacity}", Primary, 12));
        hold.AddChild(MakeBar(p.Fuel, Math.Max(1, p.FuelCapacity), Amber));
        if (world.Map != null)
            hold.AddChild(MakeLabel($"Operational Range: {p.Fuel} fuel · {CountReachableSystems(world)}/{world.Map.Systems.Length} systems in single-tank range", Cyan, 12));
        hold.AddChild(MakeLabel($"Total Estimated Cargo Value: {cargoValue:N0} cr", Gold, 12));
        hold.AddChild(MakeLabel($"Credits on hand: {credits:N0} cr", Muted, 12));
        AddCard(hold);

        AddSection("COMMODITY MANIFEST", Emerald);
        var held = CommodityCatalog.All.Where(c => p.GetCargo(c) > 0).ToArray();
        if (held.Length == 0)
        {
            var empty = new VBoxContainer();
            empty.AddThemeConstantOverride("separation", 3);
            empty.AddChild(MakeLabel("Hold empty.", Amber, 12));
            empty.AddChild(MakeLabel("Hold empty. Dock at a station ([D] Station -> Market) to trade commodities or salvage wrecks after combat.", Muted, 12, autowrap: true));
            AddCard(empty);
        }
        foreach (var c in held)
        {
            int qty = p.GetCargo(c);
            int unit = CommodityCatalog.BasePrice(c);
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            SpriteBank.AddCommodityIcon(row, c, 24);
            row.AddChild(MakeLabel(c.ToString(), Primary, 12));
            var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(spacer);
            row.AddChild(MakeLabel($"Qty {qty}", Muted, 12));
            row.AddChild(MakeLabel($"Unit {unit} cr", Muted, 12));
            row.AddChild(MakeLabel($"Total {(long)qty * unit:N0} cr", Gold, 12));
            AddCard(row);
        }

        AddSection("SALVAGE & TRADE SUMMARY", Violet);
        var summary = new VBoxContainer();
        summary.AddThemeConstantOverride("separation", 3);
        summary.AddChild(MakeLabel($"Salvage units recovered: {world.TotalSalvageUnitsRecovered}", Primary, 12));
        summary.AddChild(MakeLabel($"Total deliveries: {world.TotalDeliveries}", Primary, 12));
        if (p.ActiveJob is PlayerJob job)
        {
            summary.AddChild(MakeLabel($"Active contract: {job.Delivered}/{job.Quantity} {job.Commodity} -> {job.DestStationName} (+{job.BonusCredits} cr)", Amber, 12, autowrap: true));
        }
        else
        {
            summary.AddChild(MakeLabel("No active contract.", Muted, 12));
        }
        AddCard(summary);
    }

    // ---- Tab 3: Captain & Skills ----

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
        var capTitle = new HBoxContainer();
        capTitle.AddThemeConstantOverride("separation", 6);
        capTitle.AddChild(MakeLabel("Captain", Cyan, 13));
        capTitle.AddChild(MakePill(p.CareerRank, Gold));
        capInfo.AddChild(capTitle);
        capInfo.AddChild(MakeLabel($"Combat XP: {p.CombatXp}   ·   Unspent skill points: {p.UnspentSkillPoints}   ·   Total earned: {p.TotalSkillPointsEarned}", Primary, 12));
        capHead.AddChild(capInfo);
        cap.AddChild(capHead);
        cap.AddChild(MakeLabel($"XP to next skill point: {p.CombatXp % 100}/100 XP", Muted, 12));
        cap.AddChild(MakeBar(p.CombatXp % 100, 100, Violet));
        AddCard(cap);

        AddSection("SKILLS", Violet);
        AddSkillRow(world, "Gunnery", p.GunnerySkill, "-1 cooldown tick and -8% weapon flux per level");
        AddSkillRow(world, "Shields", p.ShieldsSkill, "+10% flux dissipation per level");
        AddSkillRow(world, "Helm", p.HelmSkill, "+10% thrust acceleration and turn rate per level");

        AddSection("CAREER & COMBAT RECORD", Gold);
        var record = new HBoxContainer();
        record.AddThemeConstantOverride("separation", 6);
        record.AddChild(MiniStat("BATTLES WON", $"{p.BattlesWon}", Emerald));
        record.AddChild(MiniStat("HOSTILES DESTROYED", $"{p.EnemiesDestroyed}", Coral));
        record.AddChild(MiniStat("BOUNTIES CLEARED", $"{p.BountiesCompleted}", Amber));
        record.AddChild(MiniStat("SALVAGE / STIPENDS", $"{world.TotalSalvageUnitsRecovered} u · {p.TotalStipendsReceived:N0} cr", Cyan));
        AddCard(record);
    }

    void AddSkillRow(EconomyWorld world, string skillName, int level, string description)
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
        card.AddChild(MakeLabel(description, Muted, 11, autowrap: true));
        AddCard(card);
    }

    // ---- Tab 4: Faction Standing ----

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
            head.AddChild(MakePill(badge, badgeColor));
            int intelTier = p.GetMarketIntelTier(f.Id);
            head.AddChild(MakePill($"INTEL T{intelTier} · {PlayerShip.MarketIntelTierLabel(intelTier)}", intelTier > 0 ? Violet : Muted));
            if (p.CommissionFactionId == f.Id) head.AddChild(MakeLabel("COMMISSIONED", Amber, 11));
            card.AddChild(head);
            card.AddChild(MakeBar(standing + 100, 200, standing >= 0 ? Emerald : Coral, 12));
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

    // ---- Tab 5: Empire ----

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
        // ---- Financial ledger & net worth ----
        long credits = 0;
        try { credits = PlayerActions.GetPlayerFirm(world).Credits; } catch { credits = 0; }
        long cargoVal = CommodityCatalog.All.Sum(c => (long)p.GetCargo(c) * CommodityCatalog.BasePrice(c));
        var ownedStations = world.Stations.Where(s => s.OwnerFirmId == p.FirmId).ToArray();
        var ownedFreighters = world.Haulers.Where(h => h.OwnerFirmId == p.FirmId).ToArray();
        var ownedPatrols = world.Patrols.Where(pt => pt.OwnerFirmId == p.FirmId).ToArray();
        int shipCount = 1 + p.Escorts.Count;
        long fleetAssets = (long)shipCount * 600;
        long netWorth = credits + cargoVal + fleetAssets;
        AddSection("FINANCIAL LEDGER & NET WORTH", Gold);
        var ledger = new HBoxContainer();
        ledger.AddThemeConstantOverride("separation", 6);
        ledger.AddChild(MiniStat("LIQUID CREDITS", $"{credits:N0} cr", Gold));
        ledger.AddChild(MiniStat("CARGO VALUE", $"{cargoVal:N0} cr", Cyan));
        ledger.AddChild(MiniStat("FLEET ASSETS", $"{shipCount} {(shipCount == 1 ? "ship" : "ships")} (~{fleetAssets:N0} cr)", Emerald));
        ledger.AddChild(MiniStat("EST. NET WORTH", $"{netWorth:N0} cr", Colors.White));
        AddCard(ledger);
        var telemetry = new VBoxContainer();
        telemetry.AddThemeConstantOverride("separation", 3);
        telemetry.AddChild(MakeLabel($"Stipends Received: {p.TotalStipendsReceived:N0} cr · Owned Stations: {ownedStations.Length} · Autonomous Freighters: {ownedFreighters.Length} · Active Patrols: {ownedPatrols.Length}", Muted, 12, autowrap: true));
        telemetry.AddChild(MakeLabel($"Trade Revenue: {p.TotalTradeRevenue:N0} cr · Bounty & Contract Earnings: {p.TotalBountyEarnings:N0} cr · Trades: {p.TradesCompleted} · Bounties: {p.BountiesCompleted}", Cyan, 12, autowrap: true));
        AddCard(telemetry);
        AddSection("RECENT FINANCIAL & FLEET EVENTS", Cyan);
        var recent = world.Events
            .Where(e => e.Kind.StartsWith("player", StringComparison.OrdinalIgnoreCase) || e.Kind.Contains("Player", StringComparison.Ordinal) || e.Kind.Contains("commission", StringComparison.OrdinalIgnoreCase) || e.Kind.Contains("stipend", StringComparison.OrdinalIgnoreCase))
            .TakeLast(6).Reverse().ToArray();
        if (recent.Length == 0) AddNote("No player financial or fleet events yet.");
        foreach (var ev in recent)
        {
            var row = new VBoxContainer();
            row.AddThemeConstantOverride("separation", 2);
            row.AddChild(MakeLabel($"[t={ev.Tick}] {ev.Kind}", Cyan, 11));
            row.AddChild(MakeLabel(ev.Detail, Primary, 12, autowrap: true));
            AddCard(row);
        }
        AddSection("AUTONOMOUS FREIGHTERS", Cyan);
        var freighters = world.Haulers.Where(h => h.OwnerFirmId == p.FirmId).ToArray();
        if (freighters.Length == 0) AddNote("No autonomous freighters commissioned yet.");
        foreach (var h in freighters) AddHaulerCard(world, h);

        AddSection("OWNED STATIONS", Emerald);
        var stations = world.Stations.Where(s => s.OwnerFirmId == p.FirmId).ToArray();
        if (stations.Length == 0) AddNote("No owned stations yet.");
        foreach (var st in stations) AddStationCard(world, st);

        AddSection("ACTIVE PATROLS", Violet);
        if (ownedPatrols.Length == 0) AddNote("No active patrols yet.");
        foreach (var pt in ownedPatrols) AddPatrolCard(world, pt);
    }

    /// <summary>Compact right-aligned <c>[Map]</c> (cyan) and <c>[Autopilot]</c>
    /// (mint) jump buttons for an asset's current system.</summary>
    void AddJumpButtons(Control parent, int systemId)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        var mapBtn = new Button { Text = "[Map]", CustomMinimumSize = new Vector2(52, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        UiTheme.StyleAccentButton(mapBtn, Cyan);
        mapBtn.Pressed += () => OnFocusSystem?.Invoke(systemId);
        row.AddChild(mapBtn);
        var autoBtn = new Button { Text = "[Autopilot]", CustomMinimumSize = new Vector2(86, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        UiTheme.StyleAccentButton(autoBtn, Mint);
        autoBtn.Pressed += () => { Visible = false; OnAutopilotSystem?.Invoke(systemId); };
        row.AddChild(autoBtn);
        parent.AddChild(row);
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
        AddJumpButtons(card, h.CurrentSystemId);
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
        AddJumpButtons(card, st.SystemId);
        AddCard(card);
    }

    void AddPatrolCard(EconomyWorld world, PatrolShip pt)
    {
        var card = new VBoxContainer();
        card.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        card.AddChild(head);
        AddThumbnail(head, "patrol_frigate");
        var info = new VBoxContainer();
        info.AddThemeConstantOverride("separation", 2);
        head.AddChild(info);
        info.AddChild(MakeLabel(pt.Name, Primary, 12));
        info.AddChild(MakeLabel($"{SystemName(world, pt.CurrentSystemId)}  ·  {pt.Status}", Muted, 12));
        info.AddChild(MakeLabel($"Patrols: {pt.PatrolsCompleted}   ·   Raids prevented: {pt.RaidsPrevented}   ·   Blockades cleared: {pt.BlockadesCleared}", Amber, 12));
        AddJumpButtons(card, pt.CurrentSystemId);
        AddCard(card);
    }
}

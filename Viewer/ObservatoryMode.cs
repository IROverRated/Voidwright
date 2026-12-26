using Godot;
using Voidwright;
using Voidwright.Economy;
using System.Text;

public partial class Atlas
{
    EconomyWorld? obsWorld;
    bool obsRunning = true;
    double obsTickAccum;
    double obsTicksPerSec = 1.5;
    int obsSelectedHauler = -1;
    int obsSelectedStation = -1;

    readonly OptionButton obsScenario = new(), obsSpeed = new();
    Button? obsPlayBtn;
    readonly Label obsLedgerLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label obsFirmsLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label obsDetailLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label obsEventsLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    void BuildObservatoryLeftUi(VBoxContainer ui)
    {
        AddTitle(ui, "ECONOMY OBSERVATORY", 12, mint);
        obsScenario.AddItem("Frontier (15 sys)");
        obsScenario.AddItem("Minimal (3 sys)");
        obsScenario.ItemSelected += idx => StartObservatory(idx == 0 ? "frontier" : "minimal");
        AddField(ui, "Scenario", obsScenario);

        obsSpeed.AddItem("0.5 tick/s");
        obsSpeed.AddItem("1.5 ticks/s");
        obsSpeed.AddItem("4 ticks/s");
        obsSpeed.AddItem("12 ticks/s");
        obsSpeed.Selected = 1;
        obsSpeed.ItemSelected += idx => obsTicksPerSec = idx switch { 0 => 0.5, 1 => 1.5, 2 => 4.0, _ => 12.0 };
        AddField(ui, "Speed", obsSpeed);

        var playRow = new HBoxContainer();
        ui.AddChild(playRow);
        obsPlayBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        obsPlayBtn.Pressed += () =>
        {
            obsRunning = !obsRunning;
            obsPlayBtn.Text = obsRunning ? "Pause" : "Play";
        };
        var stepBtn = new Button { Text = "Step +1", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        stepBtn.Pressed += () => { StepObservatory(1); };
        playRow.AddChild(obsPlayBtn);
        playRow.AddChild(stepBtn);

        AddBtn(ui, "Reset Scenario", () => StartObservatory(obsScenario.Selected == 0 ? "frontier" : "minimal"));
        AddBtn(ui, "Fit Map", Fit);

        AddTitle(ui, "SHOCK & DISRUPTION", 11, amber);
        AddBtn(ui, "Blockade Supply Lane", () =>
        {
            if (obsWorld == null) return;
            var refinery = obsWorld.Stations.FirstOrDefault(st => st.Role == "refinery") ?? obsWorld.Stations[0];
            var lane = obsWorld.Map.Lanes.FirstOrDefault(l =>
                (l.A == refinery.SystemId || l.B == refinery.SystemId) && !Pathfinding.IsLaneDisrupted(obsWorld, l.A, l.B))
                ?? obsWorld.Map.Lanes.FirstOrDefault(l => !Pathfinding.IsLaneDisrupted(obsWorld, l.A, l.B));
            if (lane != null)
                Simulator.AddDisruption(obsWorld, lane.A, lane.B, obsWorld.Tick, null, "Observatory blockade");
            RefreshObservatoryUi();
            QueueRedraw();
        });
        AddBtn(ui, "Restore All Routes", () =>
        {
            if (obsWorld == null) return;
            Simulator.RestoreAllDisruptions(obsWorld);
            RefreshObservatoryUi();
            QueueRedraw();
        });
        AddBtn(ui, "Intercept Loaded Hauler", () =>
        {
            if (obsWorld == null) return;
            var loaded = obsWorld.Haulers.FirstOrDefault(h => h.CargoQty > 0);
            if (loaded != null)
            {
                Simulator.InterceptHauler(obsWorld, loaded.Id, "Observatory raider ambush");
                EconomyChecks.Reconcile(obsWorld);
            }
            RefreshObservatoryUi();
            QueueRedraw();
        });

        AddTitle(ui, "CONSERVATION AUDIT", 11, emerald);
        ui.AddChild(obsLedgerLabel);
    }

    void BuildObservatoryRightUi(VBoxContainer rui)
    {
        AddTitle(rui, "LIVE FIRMS & PRICES", 12, mint);
        rui.AddChild(obsFirmsLabel);
        AddTitle(rui, "SELECTED ENTITY", 11, amber);
        rui.AddChild(obsDetailLabel);
        AddTitle(rui, "RECENT EVENTS", 11, dim);
        rui.AddChild(obsEventsLabel);
    }

    void StartObservatory(string scenarioName)
    {
        int sSeed = int.TryParse(seed.Text, out int parsed) ? parsed : 42;
        obsWorld = Scenarios.Create(scenarioName, sSeed, systems: 15);
        obsTickAccum = 0;
        obsSelectedHauler = 0;
        obsSelectedStation = -1;
        obsRunning = true;
        if (obsPlayBtn != null) obsPlayBtn.Text = "Pause";
        RefreshObservatoryUi();
        Fit();
    }

    void StepObservatory(int countSteps)
    {
        if (obsWorld == null) return;
        for (int i = 0; i < countSteps; i++)
        {
            Simulator.Step(obsWorld);
            EconomyChecks.Reconcile(obsWorld);
        }
        RefreshObservatoryUi();
        QueueRedraw();
    }

    void ProcessObservatory(double delta)
    {
        if (obsWorld == null) return;
        if (obsRunning)
        {
            obsTickAccum += delta * obsTicksPerSec;
            int steps = (int)obsTickAccum;
            if (steps > 0)
            {
                obsTickAccum -= steps;
                StepObservatory(Math.Min(steps, 4));
            }
        }
        QueueRedraw();
    }

    void RefreshObservatoryUi()
    {
        if (obsWorld == null) return;
        var w = obsWorld;
        long totalCredits = w.LaborPoolCredits + w.Firms.Sum(f => f.Credits);
        int activeDis = w.Disruptions.Count(d => d.IsActiveAt(w.Tick));
        int starved = w.Stations.Count(st =>
            st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal)) ||
            st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal)));

        obsLedgerLabel.AddThemeColorOverride("font_color", totalCredits == w.InitialTotalCredits ? emerald : coral);
        obsLedgerLabel.Text =
            $"Tick {w.Tick} · LEDGER {(totalCredits == w.InitialTotalCredits ? "OK" : "ERR")}\n" +
            $"Money: {totalCredits:N0} / {w.InitialTotalCredits:N0} cr\n" +
            $"Labor pool: {w.LaborPoolCredits:N0} cr\n" +
            $"Deliveries: {w.TotalDeliveries} · Raids: {w.InterceptedShipments}\n" +
            $"Blockades: {activeDis} · Shortages: {starved}";

        var sb = new StringBuilder();
        foreach (var f in w.Firms)
            sb.AppendLine($"{f.Name}: {f.Credits:N0} cr");
        sb.AppendLine();
        foreach (var c in CommodityCatalog.All)
        {
            var bq = w.Stations.SelectMany(st => st.Quotes).Where(q => !q.IsSell && q.Commodity == c).ToArray();
            if (bq.Length == 0) continue;
            int maxP = bq.Max(q => q.UnitPrice);
            int baseP = CommodityCatalog.BasePrice(c);
            string spike = maxP >= baseP * 1.7 ? " [SPIKE]" : "";
            sb.AppendLine($"{c}: buy {maxP} cr (base {baseP}){spike}");
        }
        obsFirmsLabel.Text = sb.ToString().TrimEnd();

        var det = new StringBuilder();
        if (obsSelectedHauler >= 0 && obsSelectedHauler < w.Haulers.Count)
        {
            var h = w.Haulers[obsSelectedHauler];
            det.AppendLine($"HAULER: {h.Name} [{h.State}]");
            det.AppendLine($"Sys #{h.CurrentSystemId} · Fuel {h.Fuel}/{h.FuelCapacity}");
            det.AppendLine($"Cargo: {(h.CargoQty > 0 ? $"{h.CargoQty} {h.CargoKind}" : "Empty")} (cap {h.CargoCapacity})");
            det.AppendLine($"Deliveries: {h.DeliveriesCompleted} ({h.UnitsDelivered} u)");
            det.AppendLine($"Status: {h.StatusReason}");
            foreach (var dec in h.DecisionHistory.TakeLast(3)) det.AppendLine(dec);
        }
        else if (obsSelectedStation >= 0 && obsSelectedStation < w.Stations.Count)
        {
            var st = w.Stations[obsSelectedStation];
            det.AppendLine($"STATION: {st.Name} ({st.Role})");
            det.AppendLine($"Owner: {w.GetFirm(st.OwnerFirmId).Name}");
            foreach (var kv in st.Stock.Where(x => x.Value > 0))
                det.AppendLine($"  {kv.Key}: {kv.Value}/{st.GetCapacity(kv.Key)}");
            foreach (var p in st.Production)
                det.AppendLine($"  {p.Name}: {p.Status} (starved {p.StarvedTicks}t)");
            foreach (var d in st.Demands)
                det.AppendLine($"  Demand {d.Commodity}: {d.Status}");
        }
        else
        {
            det.AppendLine("Click any hauler or station on the map to inspect its live state and decisions.");
        }
        obsDetailLabel.Text = det.ToString().TrimEnd();

        var ev = new StringBuilder();
        foreach (var e in w.Events.TakeLast(5).Reverse())
            ev.AppendLine($"[t={e.Tick}] {e.Detail}");
        obsEventsLabel.Text = ev.Length > 0 ? ev.ToString().TrimEnd() : "No disruption events yet.";
    }

    Vector2 HaulerWorldPos(EconomyWorld w, Hauler h, double subTick = 0.0)
    {
        var curSys = w.Map.Systems[h.CurrentSystemId];
        var c = h.ActiveContract;
        if (c != null && c.Route.Length > 1 && c.RouteStep < c.Route.Length - 1)
        {
            var a = w.Map.Systems[c.Route[c.RouteStep]];
            var b = w.Map.Systems[c.Route[c.RouteStep + 1]];
            double len = Math.Max(1.0, Pathfinding.Distance(w.Map, a.Id, b.Id));
            double t = Math.Clamp((c.LegProgress + h.Speed * subTick) / len, 0.0, 1.0);
            return new Vector2((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t));
        }
        return new Vector2((float)curSys.X + (h.Id % 3 - 1) * 14f, (float)curSys.Y - 14f);
    }

    void HandleObservatoryInput(InputEvent e)
    {
        if (obsWorld == null) return;
        if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right)) pan += m.Relative;
        else if (e is InputEventMouseButton b && b.Pressed)
        {
            if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            if (b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                var old = zoom;
                zoom = Math.Clamp(zoom * (b.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1 / 1.2f), .25f, 40f);
                var d = b.Position - Center;
                pan = d - (d - pan) * zoom / old;
            }
            else if (b.ButtonIndex == MouseButton.Left)
            {
                // Pick nearest hauler first, then station
                foreach (var h in obsWorld.Haulers)
                {
                    var hp = HaulerWorldPos(obsWorld, h);
                    if (Pos(hp.X, hp.Y).DistanceTo(b.Position) <= 14f)
                    {
                        obsSelectedHauler = h.Id;
                        obsSelectedStation = -1;
                        RefreshObservatoryUi();
                        QueueRedraw();
                        return;
                    }
                }
                foreach (var st in obsWorld.Stations)
                {
                    var sys = obsWorld.Map.Systems[st.SystemId];
                    if (Pos(sys).DistanceTo(b.Position) <= 16f)
                    {
                        obsSelectedStation = st.Id;
                        obsSelectedHauler = -1;
                        RefreshObservatoryUi();
                        QueueRedraw();
                        return;
                    }
                }
            }
        }
        else if (e is InputEventKey k && k.Pressed && k.Keycode == Key.Space)
        {
            obsRunning = !obsRunning;
            if (obsPlayBtn != null) obsPlayBtn.Text = obsRunning ? "Pause" : "Play";
        }
        else return;
        QueueRedraw();
    }

    void DrawEconomyMap(EconomyWorld w, bool highlightPlayer)
    {
        var m = w.Map;
        // Draw lanes (blockaded lanes in vivid coral)
        foreach (var l in m.Lanes)
        {
            bool disrupted = Pathfinding.IsLaneDisrupted(w, l.A, l.B);
            var pa = Pos(m.Systems[l.A]);
            var pb = Pos(m.Systems[l.B]);
            DrawLine(pa, pb, disrupted ? coral : new Color("2f4b6e"), disrupted ? 2.5f : 1.4f, true);
            if (disrupted)
            {
                var mid = (pa + pb) * 0.5f;
                DrawString(ThemeDB.FallbackFont, mid + new Vector2(-24, -6), "BLOCKADE", fontSize: 10, modulate: coral);
            }
        }

        // Draw systems
        foreach (var s in m.Systems)
        {
            Vector2 p = Pos(s);
            Color sc = StarColor(s.Stars[0].Type);
            DrawCircle(p, 4.2f, sc);
            string label = string.IsNullOrEmpty(s.Name) ? $"VW-{s.Id:D5}" : s.Name;
            DrawString(ThemeDB.FallbackFont, p + new Vector2(9, 14), label, fontSize: 10, modulate: dim);
        }

        // Draw stations with role badges and shortage alerts
        foreach (var st in w.Stations)
        {
            var p = Pos(m.Systems[st.SystemId]);
            bool shortage = st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal))
                || st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal));
            Color col = st.Role switch
            {
                "mine" => amber,
                "fuel_depot" => cyan,
                "refinery" => violet,
                "factory" => new Color("f082ff"),
                _ => emerald
            };
            DrawArc(p, 9.5f, 0, MathF.Tau, 6, col, 2.0f, true);
            if (shortage)
            {
                float pulse = 13f + 3f * MathF.Sin((float)Time.GetTicksMsec() * 0.008f);
                DrawArc(p, pulse, 0, MathF.Tau, 24, coral, 1.8f, true);
                DrawString(ThemeDB.FallbackFont, p + new Vector2(10, -10), "SHORTAGE", fontSize: 10, modulate: coral);
            }
            if (mode == AppMode.Observatory && obsSelectedStation == st.Id)
                DrawArc(p, 15f, 0, MathF.Tau, 24, mint, 2f, true);
        }

        // Draw live NPC haulers moving smoothly along lanes
        double subTick = mode == AppMode.Observatory ? (obsRunning ? Math.Clamp(obsTickAccum, 0, 1) : 0)
            : mode == AppMode.World ? (autoRunning ? Math.Clamp(autoAccum, 0, 1) : 0)
            : mode == AppMode.Campaign ? (campRunning ? Math.Clamp(campTickAccum, 0, 1) : 0)
            : (voyageRunning ? Math.Clamp(voyageTickAccum, 0, 1) : 0);
        foreach (var h in w.Haulers)
        {
            var wp = HaulerWorldPos(w, h, subTick);
            var hp = Pos(wp.X, wp.Y);
            Color hc = h.State switch
            {
                HaulerState.HeadingToDropoff => emerald,
                HaulerState.HeadingToPickup => cyan,
                HaulerState.Refueling => amber,
                HaulerState.Stranded => coral,
                _ => dim
            };
            DrawCircle(hp, 5.0f, hc);
            DrawArc(hp, 7.5f, 0, MathF.Tau, 16, new Color(hc, 0.5f), 1.2f, true);
            if (mode == AppMode.Observatory && obsSelectedHauler == h.Id)
                DrawArc(hp, 11f, 0, MathF.Tau, 24, pale, 2f, true);
        }

        // Player beacon on galactic map
        if (highlightPlayer && w.Player != null)
        {
            var pp = Pos(m.Systems[w.Player.CurrentSystemId]);
            float pulse = 15f + 3f * MathF.Sin((float)Time.GetTicksMsec() * 0.006f);
            DrawArc(pp, pulse, 0, MathF.Tau, 32, mint, 2.5f, true);
            DrawString(ThemeDB.FallbackFont, pp + new Vector2(-24, -18), "YOU", fontSize: 11, modulate: mint);
        }
    }

    void DrawObservatory()
    {
        if (obsWorld == null) return;
        DrawEconomyMap(obsWorld, highlightPlayer: false);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"OBSERVATORY  /  {obsWorld.ScenarioName.ToUpperInvariant()}  /  TICK {obsWorld.Tick}  /  {obsWorld.TotalDeliveries} DELIVERIES",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "Space Play/Pause  ·  Click hauler or station to inspect  ·  Right-drag pan  ·  Wheel zoom",
            fontSize: 12, modulate: dim);
    }
}

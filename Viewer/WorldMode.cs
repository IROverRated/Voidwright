using Godot;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Text;

public partial class Atlas
{
    AutonomyWorld? autoWorld;
    bool autoRunning = true;
    double autoAccum;
    double autoTicksPerSec = 1.5;
    string autoSaveStatus = "No save written yet.";
    static string QuickSavePath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "voidwright-p5-quicksave.json");

    readonly OptionButton autoSpeedOpt = new();
    Button? autoPlayBtn;
    readonly Label autoAuditLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label autoLeadersLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label autoArchiveLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label autoHistoryLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    void BuildWorldLeftUi(VBoxContainer ui)
    {
        AddTitle(ui, "PERSISTENCE & AUTONOMY (P5)", 11, mint);
        autoSpeedOpt.AddItem("0.5 tick/s");
        autoSpeedOpt.AddItem("1.5 ticks/s");
        autoSpeedOpt.AddItem("4 ticks/s");
        autoSpeedOpt.AddItem("12 ticks/s");
        autoSpeedOpt.Selected = 1;
        autoSpeedOpt.ItemSelected += idx => autoTicksPerSec = idx switch { 0 => 0.5, 1 => 1.5, 2 => 4.0, _ => 12.0 };
        AddField(ui, "Speed", autoSpeedOpt);

        var row = new HBoxContainer();
        ui.AddChild(row);
        autoPlayBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        autoPlayBtn.Pressed += () => { autoRunning = !autoRunning; autoPlayBtn.Text = autoRunning ? "Pause" : "Play"; };
        var stepBtn = new Button { Text = "Step +1", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        stepBtn.Pressed += () => StepAutonomy(1);
        row.AddChild(autoPlayBtn);
        row.AddChild(stepBtn);

        AddBtn(ui, "Reset Autonomous World", StartAutonomyWorld);

        AddTitle(ui, "CRISIS & SAVE TESTS", 11, amber);
        AddBtn(ui, "Remove CEO (Succession Test)", () =>
        {
            if (autoWorld == null || autoWorld.FirmCeoByFirmId.Count == 0) return;
            int victimId = autoWorld.FirmCeoByFirmId.Values.First();
            var arch = AutonomyEngine.RemoveLeader(autoWorld, victimId, "Triggered succession crisis");
            PersistenceChecks.Validate(autoWorld);
            autoSaveStatus = $"Removed {arch.Name}; archived & vacancy delayed.";
            RefreshWorldUi();
            QueueRedraw();
        });
        AddBtn(ui, "Blockade Lane (Test Patrol)", () =>
        {
            if (autoWorld == null) return;
            var lane = autoWorld.Economy.Map.Lanes.FirstOrDefault(l => !Pathfinding.IsLaneDisrupted(autoWorld.Economy, l.A, l.B));
            if (lane != null)
            {
                Simulator.AddDisruption(autoWorld.Economy, lane.A, lane.B, autoWorld.Economy.Tick, null, "Autonomy blockade test");
                autoSaveStatus = $"Blockaded lane {lane.A}-{lane.B}; delegated patrol responding.";
            }
            RefreshWorldUi();
            QueueRedraw();
        });
        AddBtn(ui, "Save World Mid-Crisis", () =>
        {
            if (autoWorld == null) return;
            WorldSave.Save(autoWorld, QuickSavePath);
            autoSaveStatus = $"Saved tick {autoWorld.Tick} to quicksave JSON.";
            RefreshWorldUi();
        });
        AddBtn(ui, "Reload Saved World", () =>
        {
            if (!System.IO.File.Exists(QuickSavePath)) { autoSaveStatus = "Save first before reloading."; RefreshWorldUi(); return; }
            autoWorld = WorldSave.Load(QuickSavePath);
            autoSaveStatus = $"Reloaded tick {autoWorld.Tick} (v{WorldSave.CurrentSaveVersion}, validated OK).";
            RefreshWorldUi();
            Fit();
        });

        AddTitle(ui, "CAP & LEDGER AUDIT", 11, emerald);
        ui.AddChild(autoAuditLabel);
    }

    void BuildWorldRightUi(VBoxContainer rui)
    {
        AddTitle(rui, "CEOs, SHARES & FLEETS", 12, mint);
        rui.AddChild(autoLeadersLabel);
        AddTitle(rui, "ARCHIVED HISTORICAL DEAD", 11, amber);
        rui.AddChild(autoArchiveLabel);
        AddTitle(rui, "GALACTIC CHRONICLE", 11, dim);
        rui.AddChild(autoHistoryLabel);
    }

    void StartAutonomyWorld()
    {
        int sSeed = int.TryParse(seed.Text, out int parsed) ? parsed : 42;
        autoWorld = AutonomyEngine.Create(sSeed, hardCap: 18, systems: 15);
        autoRunning = true;
        autoAccum = 0;
        autoSaveStatus = "Running autonomously without player.";
        if (autoPlayBtn != null) autoPlayBtn.Text = "Pause";
        RefreshWorldUi();
        Fit();
    }

    void StepAutonomy(int countSteps)
    {
        if (autoWorld == null) return;
        for (int i = 0; i < countSteps; i++)
        {
            AutonomyEngine.Step(autoWorld);
            PersistenceChecks.Validate(autoWorld);
        }
        RefreshWorldUi();
        QueueRedraw();
    }

    void ProcessWorld(double delta)
    {
        if (autoWorld == null) return;
        if (autoRunning)
        {
            autoAccum += delta * autoTicksPerSec;
            int steps = (int)autoAccum;
            if (steps > 0)
            {
                autoAccum -= steps;
                StepAutonomy(Math.Min(steps, 4));
            }
        }
        QueueRedraw();
    }

    void HandleWorldInput(InputEvent e)
    {
        if (autoWorld == null) return;
        if (e is InputEventKey k && k.Pressed && !k.Echo && k.Keycode == Key.Space)
        {
            autoRunning = !autoRunning;
            if (autoPlayBtn != null) autoPlayBtn.Text = autoRunning ? "Pause" : "Play";
        }
        else if (e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right)) pan += m.Relative;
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
        }
        QueueRedraw();
    }

    void RefreshWorldUi()
    {
        if (autoWorld == null) return;
        var w = autoWorld;
        long statPop = w.StatisticalPop.Sum(b => b.Total);
        autoAuditLabel.AddThemeColorOverride("font_color", emerald);
        autoAuditLabel.Text =
            $"Year {w.CurrentYear} · Tick {w.Tick}\n" +
            $"Active Cap: {w.ActiveCharacters.Count} / {w.HardCap}\n" +
            $"Archived Dead: {w.ArchivedCharacters.Count}\n" +
            $"Pending Vacancies: {w.PendingVacancies.Count}\n" +
            $"Statistical Pop: {statPop:N0}\n" +
            $"Expansions: {w.CorporateExpansions} · Deliveries: {w.Economy.TotalDeliveries}\n" +
            autoSaveStatus;

        var sb = new StringBuilder();
        foreach (var (fid, cid) in w.FirmCeoByFirmId.Take(6))
        {
            var ceo = w.ActiveCharacters.FirstOrDefault(c => c.Id == cid);
            var firm = w.Economy.GetFirm(fid);
            int shares = ceo?.SharesByFirm.GetValueOrDefault(fid) ?? 0;
            sb.AppendLine($"{firm.Name}: CEO {ceo?.Name ?? "?"} ({shares}% sh)");
        }
        sb.AppendLine();
        foreach (var fl in w.DelegatedFleets)
            sb.AppendLine($"⚓ {fl.Name}: {fl.Policy} (cleared {fl.BlockadesCleared})");
        autoLeadersLabel.Text = sb.ToString().TrimEnd();

        var ab = new StringBuilder();
        if (w.ArchivedCharacters.Count == 0)
            ab.AppendLine("No archived deaths yet. Click 'Remove CEO' to test succession.");
        else
            foreach (var arch in w.ArchivedCharacters.TakeLast(4).Reverse())
                ab.AppendLine($"† {arch.Name} ({arch.FinalRole}, age {arch.AgeAtDeath}) — {arch.EstateCreditsTransferred}cr estate");
        autoArchiveLabel.Text = ab.ToString().TrimEnd();

        autoHistoryLabel.Text = string.Join("\n", w.History.TakeLast(6).Reverse().Select(h => $"[{h.Year} t{h.Tick}] {h.Summary}"));
    }

    void DrawWorld()
    {
        if (autoWorld == null) return;
        DrawEconomyMap(autoWorld.Economy, highlightPlayer: false);

        // Overlay delegated patrol fleets
        foreach (var fl in autoWorld.DelegatedFleets)
        {
            var p = Pos(autoWorld.Economy.Map.Systems[fl.CurrentSystemId]) + new Vector2(-14, -18);
            Color fc = fl.Policy == "Responding" ? amber : cyan;
            DrawArc(p, 6f, 0, MathF.Tau, 12, fc, 1.8f, true);
            DrawString(ThemeDB.FallbackFont, p + new Vector2(8, 4), fl.Policy == "Responding" ? "QRF!" : "PATROL", fontSize: 10, modulate: fc);
        }

        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
            $"AUTONOMOUS WORLD (P5)  /  YEAR {autoWorld.CurrentYear}  /  ACTIVE {autoWorld.ActiveCharacters.Count}/{autoWorld.HardCap}  /  ARCHIVED {autoWorld.ArchivedCharacters.Count}",
            fontSize: 13, modulate: mint);
        DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18),
            "Space Play/Pause  ·  Right-drag pan  ·  Wheel zoom  ·  Test CEO removal, patrols & mid-crisis Save/Reload",
            fontSize: 12, modulate: dim);
    }
}

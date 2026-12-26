using Godot;
using Voidwright.Combat;
using Voidwright.Economy;
using Voidwright.Persistence;
using System.Text;

public partial class Atlas
{
    CampaignState? campaign;
    bool campRunning = true;
    bool campGalacticMap = false;
    double campTickAccum;
    double campCombatAccum;
    Vector2 campShipPos = new(130, 0);
    Vector2 campShipVel = Vector2.Zero;
    float campShipAngle = -MathF.PI / 2f;
    bool campThrusting;
    static string CampSavePath => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "voidwright-p6-campaign.json");

    Button? campMapBtn, campPlayBtn, campDockBtn, campFightBtn;
    readonly Label campDossierLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label campStatusLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label campStationLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label campChronicleLabel = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    VBoxContainer? campMarketBox, campJobsBox, campRefitBox;

    void BuildCampaignLeftUi(VBoxContainer ui)
    {
        AddTitle(ui, "UNIFIED CAMPAIGN (P6)", 12, mint);
        var r0 = new HBoxContainer();
        ui.AddChild(r0);
        var rollBtn = new Button { Text = "Hand of Fate", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        rollBtn.Pressed += () => StartCampaign(Random.Shared.Next(1, 99999));
        campPlayBtn = new Button { Text = "Pause", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        campPlayBtn.Pressed += () => { campRunning = !campRunning; campPlayBtn.Text = campRunning ? "Pause" : "Play"; };
        r0.AddChild(rollBtn);
        r0.AddChild(campPlayBtn);

        var r1 = new HBoxContainer();
        ui.AddChild(r1);
        campMapBtn = new Button { Text = "Galaxy Map (M)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        campMapBtn.Pressed += ToggleCampMap;
        campDockBtn = new Button { Text = "Undock (E)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 24) };
        campDockBtn.Pressed += ToggleCampDock;
        r1.AddChild(campMapBtn);
        r1.AddChild(campDockBtn);

        AddTitle(ui, "LIVE ENCOUNTERS & DYNASTY", 11, amber);
        campFightBtn = AddBtn(ui, "Engage Raiders (P4 Live)", () =>
        {
            if (campaign == null) return;
            if (campaign.ActiveEncounter != null)
            {
                var (_, msg) = CampaignEngine.ResolveEncounter(campaign);
                campaign.LastStatus = msg;
                RefreshCampaignUi();
                QueueRedraw();
                return;
            }
            CampaignEngine.StartEncounter(campaign, "Sector raider distress call", raiderCount: 3);
            campGalacticMap = false;
            combatZoom = 0.85f;
            combatFollowPlayer = true;
            RefreshCampaignUi();
            QueueRedraw();
        });
        AddBtn(ui, "Test Succession (Heir)", () =>
        {
            if (campaign == null || campaign.ActiveEncounter != null) return;
            CampaignEngine.TriggerSuccession(campaign, "Captain retired / dynasty test");
            PlaceCampShip();
            RefreshCampaignUi();
            QueueRedraw();
        });

        var rSave = new HBoxContainer();
        ui.AddChild(rSave);
        var bSave = new Button { Text = "Save", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bSave.Pressed += () =>
        {
            if (campaign == null || campaign.ActiveEncounter != null) return;
            CampaignEngine.Save(campaign, CampSavePath);
            campaign.LastStatus = $"Saved campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
            RefreshCampaignUi();
        };
        var bLoad = new Button { Text = "Reload", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bLoad.Pressed += () =>
        {
            if (!System.IO.File.Exists(CampSavePath)) return;
            campaign = CampaignEngine.Load(CampSavePath);
            campaign.LastStatus = $"Reloaded campaign (Year {campaign.World.CurrentYear}, tick {campaign.World.Tick}).";
            PlaceCampShip();
            RefreshCampaignUi();
            QueueRedraw();
        };
        rSave.AddChild(bSave);
        rSave.AddChild(bLoad);

        AddTitle(ui, "CAPTAIN DOSSIER", 11, cyan);
        ui.AddChild(campDossierLabel);
        AddTitle(ui, "STATUS & INTEL", 11, dim);
        ui.AddChild(campStatusLabel);
    }

    void BuildCampaignRightUi(VBoxContainer rui)
    {
        AddTitle(rui, "DOCKED SERVICES & INTEL", 12, mint);
        rui.AddChild(campStationLabel);

        AddTitle(rui, "MARKET", 11, emerald);
        campMarketBox = new VBoxContainer();
        campMarketBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(campMarketBox);

        AddTitle(rui, "SHORTAGE CONTRACTS", 11, amber);
        campJobsBox = new VBoxContainer();
        campJobsBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(campJobsBox);

        AddTitle(rui, "REFIT BAY", 11, cyan);
        campRefitBox = new VBoxContainer();
        campRefitBox.AddThemeConstantOverride("separation", 3);
        rui.AddChild(campRefitBox);

        AddTitle(rui, "ENTERPRISE (P7)", 11, mint);
        var entRow1 = new HBoxContainer();
        rui.AddChild(entRow1);
        var bFr = new Button { Text = "Freighter (2400)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bFr.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionFreighter(campaign); RefreshCampaignUi(); } };
        var bPat = new Button { Text = "Patrol (2800)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bPat.Pressed += () => { if (campaign != null) { EnterpriseActions.CommissionPatrol(campaign); RefreshCampaignUi(); } };
        entRow1.AddChild(bFr);
        entRow1.AddChild(bPat);

        var entRow2 = new HBoxContainer();
        rui.AddChild(entRow2);
        var bMine = new Button { Text = "Build Mine (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bMine.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "mine"); RefreshCampaignUi(); } };
        var bRef = new Button { Text = "Refinery (3200)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
        bRef.Pressed += () => { if (campaign != null) { EnterpriseActions.BuildStation(campaign, "refinery"); RefreshCampaignUi(); } };
        entRow2.AddChild(bMine);
        entRow2.AddChild(bRef);

        AddTitle(rui, "GALACTIC CHRONICLE", 11, dim);
        rui.AddChild(campChronicleLabel);
    }

    void StartCampaign(int cSeed)
    {
        campaign = CampaignEngine.StartNew(cSeed, systems: 15, hardCap: 18);
        campRunning = true;
        campGalacticMap = false;
        campTickAccum = 0;
        campCombatAccum = 0;
        if (campPlayBtn != null) campPlayBtn.Text = "Pause";
        if (campMapBtn != null) campMapBtn.Text = "Galaxy Map (M)";
        PlaceCampShip();
        RefreshCampaignUi();
        QueueRedraw();
    }

    void PlaceCampShip()
    {
        campShipVel = Vector2.Zero;
        campShipAngle = -MathF.PI / 2f;
        if (campaign?.World.Economy.Player?.DockedStationId is int sid)
            campShipPos = LocalStationPos(campaign.World.Economy, campaign.World.Economy.GetStation(sid));
        else
            campShipPos = new Vector2(0, 110);
    }

    void ToggleCampMap()
    {
        if (campaign?.ActiveEncounter != null) return;
        campGalacticMap = !campGalacticMap;
        if (campMapBtn != null) campMapBtn.Text = campGalacticMap ? "Local Flight (M)" : "Galaxy Map (M)";
        if (campGalacticMap) Fit();
        QueueRedraw();
    }

    void ToggleCampDock()
    {
        if (campaign?.World.Economy.Player == null || campaign.ActiveEncounter != null) return;
        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (p.DockedStationId.HasValue)
        {
            PlayerActions.Undock(econ);
            campShipPos += new Vector2(46, 0);
            campShipVel = new Vector2(28, 0);
            campaign.LastStatus = "Undocked. Fly with WASD, press E at stations, M for Galaxy Map.";
            RefreshCampaignUi();
            QueueRedraw();
            return;
        }
        var near = econ.Stations.Where(st => st.SystemId == p.CurrentSystemId)
            .FirstOrDefault(st => LocalStationPos(econ, st).DistanceTo(campShipPos) <= 58f);
        if (near == null)
        {
            campaign.LastStatus = "Fly inside a station's docking ring to dock (E).";
            QueueRedraw();
            return;
        }
        var (_, msg) = PlayerActions.Dock(econ, near.Id);
        campShipVel = Vector2.Zero;
        campShipPos = LocalStationPos(econ, near);
        campaign.LastStatus = msg;
        CampaignEngine.RefreshLocalIntel(campaign);
        RefreshCampaignUi();
        QueueRedraw();
    }

    void TryCampJump(int targetSys)
    {
        if (campaign?.World.Economy.Player == null || campaign.ActiveEncounter != null) return;
        var (ok, msg) = PlayerActions.JumpToSystem(campaign.World.Economy, targetSys);
        PersistenceChecks.Validate(campaign.World);
        campaign.LastStatus = msg;
        if (ok)
        {
            campGalacticMap = false;
            if (campMapBtn != null) campMapBtn.Text = "Galaxy Map (M)";
            campShipPos = new Vector2(0, 155);
            campShipVel = Vector2.Zero;
            CampaignEngine.RefreshLocalIntel(campaign);
        }
        RefreshCampaignUi();
        QueueRedraw();
    }

    void ProcessCampaign(double delta)
    {
        if (campaign?.World.Economy.Player == null) return;

        // Live P4 Tactical Encounter mode inside Campaign!
        if (campaign.ActiveEncounter != null)
        {
            var battle = campaign.ActiveEncounter;
            if (campRunning)
            {
                var inp = new PlayerFlightInput(
                    Thrust: Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up),
                    Brake: Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down),
                    TurnLeft: Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left),
                    TurnRight: Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right),
                    Fire: Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Shift));

                campCombatAccum += delta;
                int steps = 0;
                while (campCombatAccum >= CombatWorld.Dt && steps < 3)
                {
                    campCombatAccum -= CombatWorld.Dt;
                    CombatEngine.Step(battle, inp);
                    steps++;
                }

                if (CombatEngine.IsBattleOver(battle))
                {
                    CampaignEngine.ResolveEncounter(campaign);
                    PlaceCampShip();
                    RefreshCampaignUi();
                }
            }
            var pl = battle.Ships.FirstOrDefault(s => s.IsPlayerControlled && s.Alive);
            if (pl != null && combatFollowPlayer) combatCamPos = new Vector2((float)pl.X, (float)pl.Y);
            QueueRedraw();
            return;
        }

        // Strategic & Local Flight mode
        var p = campaign.World.Economy.Player;
        if (campRunning)
        {
            campTickAccum += delta * 1.5;
            if (campTickAccum >= 1.0)
            {
                campTickAccum -= 1.0;
                CampaignEngine.Step(campaign);
                PersistenceChecks.Validate(campaign.World);
                RefreshCampaignUi();
            }
        }

        campThrusting = false;
        if (!campGalacticMap && !p.DockedStationId.HasValue)
        {
            float dt = (float)delta;
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) campShipAngle -= (float)p.TurnSpeed * dt;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) campShipAngle += (float)p.TurnSpeed * dt;
            var fwd = new Vector2(MathF.Cos(campShipAngle), MathF.Sin(campShipAngle));
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            {
                campShipVel += fwd * (float)p.ThrustAccel * dt;
                campThrusting = true;
            }
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
                campShipVel = campShipVel.MoveToward(Vector2.Zero, (float)p.ThrustAccel * 1.15f * dt);

            float maxSpd = (float)(p.CruiseSpeed * 3.2);
            if (campShipVel.Length() > maxSpd) campShipVel = campShipVel.Normalized() * maxSpd;
            campShipVel *= MathF.Pow(0.92f, dt);
            campShipPos += campShipVel * dt;
            if (campShipPos.Length() > 290f) { campShipPos = campShipPos.Normalized() * 290f; campShipVel *= 0.4f; }
        }
        QueueRedraw();
    }

    void HandleCampaignInput(InputEvent e)
    {
        if (campaign?.World.Economy.Player == null) return;

        if (campaign.ActiveEncounter != null)
        {
            if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                combatZoom = Math.Clamp(combatZoom * (mb.ButtonIndex == MouseButton.WheelUp ? 1.18f : 1 / 1.18f), 0.14f, 2.5f);
            else if (e is InputEventKey ck && ck.Pressed && !ck.Echo && ck.Keycode == Key.Space)
            {
                campRunning = !campRunning;
                if (campPlayBtn != null) campPlayBtn.Text = campRunning ? "Pause" : "Play";
            }
            QueueRedraw();
            return;
        }

        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.Keycode == Key.M) { ToggleCampMap(); return; }
            if (k.Keycode == Key.E) { ToggleCampDock(); return; }
            if (k.Keycode == Key.Space)
            {
                campRunning = !campRunning;
                if (campPlayBtn != null) campPlayBtn.Text = campRunning ? "Pause" : "Play";
                return;
            }
            if (k.Keycode == Key.J && !campGalacticMap && !p.DockedStationId.HasValue)
            {
                var nbs = econ.Map.Lanes.Where(l => l.A == p.CurrentSystemId || l.B == p.CurrentSystemId)
                    .Select(l => l.A == p.CurrentSystemId ? l.B : l.A);
                foreach (int nb in nbs)
                {
                    if (LocalBeaconPos(econ, p.CurrentSystemId, nb).DistanceTo(campShipPos) <= 44f)
                    {
                        TryCampJump(nb);
                        return;
                    }
                }
            }
        }
        else if (campGalacticMap && e is InputEventMouseButton b && b.Pressed && b.ButtonIndex == MouseButton.Left)
        {
            if (b.Position.X < LeftWidth || b.Position.X > Size.X - ActiveRightWidth) return;
            var target = econ.Map.Systems.MinBy(t => Pos(t).DistanceSquaredTo(b.Position))!;
            if (Pos(target).DistanceTo(b.Position) <= 18f && target.Id != p.CurrentSystemId)
                TryCampJump(target.Id);
        }
    }

    void RefreshCampaignUi()
    {
        if (campaign?.World.Economy.Player == null) return;
        var w = campaign.World;
        var econ = w.Economy;
        var p = econ.Player;
        var firm = PlayerActions.GetPlayerFirm(econ);

        if (campFightBtn != null)
            campFightBtn.Text = campaign.ActiveEncounter != null ? "Disengage / Resolve Fight" : "Engage Raiders (P4 Live)";
        if (campDockBtn != null)
            campDockBtn.Text = p.DockedStationId.HasValue ? "Undock (E)" : "Dock (E)";

        var ent = EnterpriseActions.GetSummary(campaign);
        campDossierLabel.Text =
            $"{campaign.Dossier.CaptainName} ({campaign.Dossier.Archetype})\n" +
            $"Year {w.CurrentYear} · Tick {w.Tick} · Credits: {firm.Credits:N0} cr\n" +
            $"Fuel {p.Fuel}/{p.FuelCapacity} · Cargo {p.CargoUsed}/{p.CargoCapacity}\n" +
            $"Wins: {campaign.EncountersWon} · Bounties: {campaign.BountiesEarned}cr · Successions: {campaign.SuccessionsSurvived}\n" +
            $"Enterprise: {ent.OwnedFreighters} frt ({ent.FreighterDeliveries} del) · {ent.OwnedStations} stn · {ent.OwnedPatrols} pat\n" +
            $"Intel Known: {campaign.KnownIntel.Count}/{econ.Map.Systems.Length} systems";

        campStatusLabel.Text = campaign.LastStatus;

        ClearChildren(campMarketBox);
        ClearChildren(campJobsBox);
        ClearChildren(campRefitBox);

        campChronicleLabel.Text = string.Join("\n", w.History.TakeLast(5).Reverse().Select(h => $"[{h.Year}] {h.Summary}"));

        if (campaign.ActiveEncounter != null)
        {
            campStationLabel.Text = "IN COMBAT — WASD fly, E/Shift fire, Wheel zoom (Pilot↔Tactical↔Fleet).";
            return;
        }

        if (!p.DockedStationId.HasValue)
        {
            campStationLabel.Text = "In flight. Fly into a station ring and press E to dock.";
            return;
        }

        var st = econ.GetStation(p.DockedStationId.Value);
        campStationLabel.Text = $"{st.Name} ({st.Role}) — Owner: {econ.GetFirm(st.OwnerFirmId).Name}";

        if (campMarketBox != null)
        {
            var refBtn = new Button { Text = $"Refuel ({p.Fuel}/{p.FuelCapacity})", CustomMinimumSize = new(0, 22) };
            refBtn.Pressed += () =>
            {
                var (_, msg) = PlayerActions.Refuel(econ, 0);
                PersistenceChecks.Validate(w);
                campaign.LastStatus = msg;
                RefreshCampaignUi();
            };
            campMarketBox.AddChild(refBtn);

            foreach (var c in CommodityCatalog.All)
            {
                int stock = st.GetStock(c), cap = st.GetCapacity(c), onBoard = p.GetCargo(c);
                if (cap == 0 && onBoard == 0) continue;
                var row = new HBoxContainer();
                campMarketBox.AddChild(row);
                row.AddChild(new Label { Text = $"{c} ({stock}/{cap})", CustomMinimumSize = new(96, 0) });
                if (st.AvailableToSell(c) > 0)
                {
                    var cc = c;
                    var bBtn = new Button { Text = $"B5 ({PlayerActions.GetStationSellPrice(st, c)})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
                    bBtn.Pressed += () =>
                    {
                        var (_, msg) = PlayerActions.BuyCommodity(econ, cc, 5);
                        PersistenceChecks.Validate(w);
                        campaign.LastStatus = msg;
                        RefreshCampaignUi();
                    };
                    row.AddChild(bBtn);
                }
                if (onBoard > 0 && st.AvailableSpace(c) > 0)
                {
                    var cc = c;
                    var sBtn = new Button { Text = $"Sell {onBoard} ({PlayerActions.GetStationBuyPrice(st, c)})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new(0, 22) };
                    sBtn.Pressed += () =>
                    {
                        var (_, msg) = PlayerActions.SellCommodity(econ, cc, onBoard);
                        PersistenceChecks.Validate(w);
                        campaign.LastStatus = msg;
                        RefreshCampaignUi();
                    };
                    row.AddChild(sBtn);
                }
            }
        }

        if (campJobsBox != null)
        {
            foreach (var j in PlayerActions.GetAvailableJobs(econ).Take(3))
            {
                var jc = j;
                var jb = new Button
                {
                    Text = $"{(j.IsUrgentShortage ? "! " : "")}{j.Quantity} {j.Commodity} -> {j.DestStationName} (+{j.BonusCredits}cr)",
                    Disabled = p.ActiveJob != null,
                    CustomMinimumSize = new(0, 22)
                };
                jb.Pressed += () =>
                {
                    var (_, msg) = PlayerActions.AcceptJob(econ, jc);
                    campaign.LastStatus = msg;
                    RefreshCampaignUi();
                };
                campJobsBox.AddChild(jb);
            }
        }

        if (campRefitBox != null)
        {
            foreach (string slot in new[] { "cargo", "engine", "fuel" })
            {
                var upg = PlayerActions.GetNextRefit(p, slot);
                string sc = slot;
                var rb = new Button { Text = upg != null ? $"{upg.Name} ({upg.Cost}cr)" : $"{slot.ToUpperInvariant()}: MAX", Disabled = upg == null, CustomMinimumSize = new(0, 22) };
                rb.Pressed += () =>
                {
                    var (_, msg) = PlayerActions.BuyRefit(econ, sc);
                    PersistenceChecks.Validate(w);
                    campaign.LastStatus = msg;
                    RefreshCampaignUi();
                };
                campRefitBox.AddChild(rb);
            }
        }
    }

    void DrawCampaign()
    {
        if (campaign?.World.Economy.Player == null) return;
        if (campaign.ActiveEncounter != null)
        {
            var prev = combatWorld;
            combatWorld = campaign.ActiveEncounter;
            DrawCombat();
            combatWorld = prev;
            return;
        }

        var econ = campaign.World.Economy;
        var p = econ.Player;
        if (campGalacticMap)
        {
            DrawEconomyMap(econ, highlightPlayer: true);
            // Overlay Fog-of-War intel age badges on systems
            foreach (var sys in econ.Map.Systems)
            {
                int age = CampaignEngine.IntelAge(campaign, sys.Id);
                string tag = age < 0 ? "UNEXPLORED" : age == 0 ? "LIVE" : $"STALE {age}t";
                Color tc = age < 0 ? dim : age == 0 ? emerald : amber;
                DrawString(ThemeDB.FallbackFont, Pos(sys) + new Vector2(9, -4), tag, fontSize: 9, modulate: tc);
            }
            DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, 28),
                $"CAMPAIGN GALACTIC MAP  /  YEAR {campaign.World.CurrentYear}  /  CLICK ADJACENT SYSTEM TO JUMP",
                fontSize: 13, modulate: mint);
            DrawString(ThemeDB.FallbackFont, new(LeftWidth + 18, Size.Y - 18), campaign.LastStatus, fontSize: 12, modulate: amber);
            return;
        }

        // Reuse clean local flight view using campaign's ship state
        var prevWorld = voyageWorld;
        var prevPos = shipPos; var prevVel = shipVel; var prevAng = shipAngle; var prevThr = shipThrusting; var prevToast = voyageToast;
        voyageWorld = econ;
        shipPos = campShipPos; shipVel = campShipVel; shipAngle = campShipAngle; shipThrusting = campThrusting; voyageToast = campaign.LastStatus;
        bool prevMap = voyageGalacticMap;
        voyageGalacticMap = false;
        DrawVoyage();
        voyageWorld = prevWorld; shipPos = prevPos; shipVel = prevVel; shipAngle = prevAng; shipThrusting = prevThr; voyageToast = prevToast; voyageGalacticMap = prevMap;
    }
}

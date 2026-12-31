using System.Text.Json;
using System.Text.Json.Serialization;
using Voidwright.Combat;
using Voidwright.Economy;

namespace Voidwright.Persistence;

public sealed record HandOfFateDossier(
    string Archetype,
    string CaptainName,
    double AgeYears,
    long StartingCredits,
    int StartSystemId,
    string StartStationName,
    string OpeningSituation);

public sealed record SystemIntel(
    int SystemId,
    int ObservedTick,
    bool HasShortage,
    Dictionary<string, int> BuyPrices,
    Dictionary<string, int> SellPrices);

public sealed class CampaignState
{
    public const int CurrentCampaignSaveVersion = 1;

    public int Seed { get; init; }
    public AutonomyWorld World { get; set; } = null!;
    public int PlayerCharacterId { get; set; }
    public HandOfFateDossier Dossier { get; set; } = null!;
    public Dictionary<int, SystemIntel> KnownIntel { get; set; } = new();
    public int EncountersWon { get; set; }
    public int EncountersFled { get; set; }
    public int SuccessionsSurvived { get; set; }
    public long BountiesEarned { get; set; }
    public string LastStatus { get; set; } = "Ready.";

    [JsonIgnore] public CombatWorld? ActiveEncounter { get; set; }
    [JsonIgnore] public int? EncounterSystemId { get; set; }
}

public sealed record CampaignSaveEnvelope(
    int SaveVersion,
    Map Map,
    CampaignState Campaign);

public static class CampaignEngine
{
    static readonly (string Archetype, long Credits, string Summary)[] Archetypes =
    [
        ("Trader", 3800, "Independent freight captain with working capital and a clean hull."),
        ("Prospector", 3200, "Frontier mineral runner familiar with refinery demand and ore pricing."),
        ("Courier", 3500, "Fast-turnaround contractor chasing urgent shortage bonuses."),
        ("Escort", 3400, "Former patrol pilot running armed freight across contested lanes."),
        ("Corporate Heir", 4400, "Displaced scion with seed capital and a modest stake in a sector firm.")
    ];

    public static CampaignState StartNew(int seed = 42, int systems = 15, int hardCap = 18, string shape = "spiral", Settings? galaxySettings = null)
    {
        var world = AutonomyEngine.Create(seed, hardCap, systems, "frontier", shape, galaxySettings);
        var arch = Archetypes[(int)((uint)seed % (uint)Archetypes.Length)];

        // Ensure a slot inside HardCap for the player's living Character (never exceed HardCap)
        if (world.ActiveCharacters.Count >= world.HardCap)
        {
            var replaceable = world.ActiveCharacters
                .LastOrDefault(c => c.Role is "captain" or "specialist" && !world.FirmCeoByFirmId.ContainsValue(c.Id));
            if (replaceable != null)
            {
                world.ActiveCharacters.Remove(replaceable);
                var bucket = world.StatisticalPop.FirstOrDefault(b => b.SystemId == replaceable.SystemId) ?? world.StatisticalPop[0];
                bucket.General++;
            }
        }

        var ship = PlayerActions.EnablePlayer(world.Economy, $"Capt. {arch.Archetype}", arch.Credits);
        var startStation = world.Economy.GetStation(ship.DockedStationId ?? 0);
        var playerChar = AutonomyEngine.PromoteFromStatistical(world, "captain", ship.FirmId, ship.CurrentSystemId, $"Hand of Fate ({arch.Archetype})")
            ?? throw new InvalidOperationException("Unable to allocate active character slot for player.");
        playerChar.PersonalCredits = 500;
        world.InitialPersonalCredits += 500;

        // Assign an heir if a slot or living family member exists
        var heirCandidate = world.ActiveCharacters.FirstOrDefault(c => c.Id != playerChar.Id && c.Role is "heir" or "captain");
        if (heirCandidate != null) playerChar.HeirCharacterId = heirCandidate.Id;

        if (arch.Archetype == "Corporate Heir" && world.Economy.Firms.Count > 0)
            playerChar.SharesByFirm[world.Economy.Firms[0].Id] = 15;

        // Warm the economy a few ticks so markets & haulers are live
        AutonomyEngine.Run(world, 6, verifyEveryTick: true);

        var dossier = new HandOfFateDossier(
            Archetype: arch.Archetype,
            CaptainName: playerChar.Name,
            AgeYears: playerChar.AgeYears,
            StartingCredits: arch.Credits,
            StartSystemId: ship.CurrentSystemId,
            StartStationName: startStation.Name,
            OpeningSituation: $"{arch.Summary} Docked at {startStation.Name} (Year {world.CurrentYear}).");

        var state = new CampaignState
        {
            Seed = seed,
            World = world,
            PlayerCharacterId = playerChar.Id,
            Dossier = dossier,
            LastStatus = dossier.OpeningSituation
        };

        RefreshLocalIntel(state);
        PersistenceChecks.Validate(state.World);
        return state;
    }

    public static void Step(CampaignState state)
    {
        if (state.ActiveEncounter != null) return; // paused on strategic layer during live tactical combat
        AutonomyEngine.Step(state.World);
        RefreshLocalIntel(state);
    }

    public static void RefreshLocalIntel(CampaignState state)
    {
        var p = state.World.Economy.Player;
        if (p == null) return;
        int sysId = p.CurrentSystemId;
        var stations = state.World.Economy.Stations.Where(st => st.SystemId == sysId).ToArray();
        var buys = new Dictionary<string, int>();
        var sells = new Dictionary<string, int>();
        bool shortage = false;

        foreach (var st in stations)
        {
            if (st.Production.Any(r => r.Status.StartsWith("Missing", StringComparison.Ordinal)) ||
                st.Demands.Any(d => d.Status.StartsWith("Shortage", StringComparison.Ordinal)))
                shortage = true;

            foreach (var q in st.Quotes)
            {
                string key = q.Commodity.ToString();
                if (q.IsSell)
                {
                    if (!sells.TryGetValue(key, out int cur) || q.UnitPrice < cur) sells[key] = q.UnitPrice;
                }
                else
                {
                    if (!buys.TryGetValue(key, out int cur) || q.UnitPrice > cur) buys[key] = q.UnitPrice;
                }
            }
        }

        state.KnownIntel[sysId] = new SystemIntel(sysId, state.World.Tick, shortage, buys, sells);
    }

    public static int IntelAge(CampaignState state, int systemId) =>
        state.KnownIntel.TryGetValue(systemId, out var intel)
            ? Math.Max(0, state.World.Tick - intel.ObservedTick)
            : -1;

    // Launch a live P4 Option C tactical encounter tied directly to the player's actual ship & cargo!
    public static CombatWorld StartEncounter(CampaignState state, string reason = "Raider ambush", int raiderCount = 3)
    {
        var econ = state.World.Economy;
        var p = econ.Player ?? throw new InvalidOperationException("No player ship.");
        if (p.DockedStationId.HasValue) PlayerActions.Undock(econ);

        var battle = new CombatWorld
        {
            ScenarioName = $"campaign-sys{p.CurrentSystemId}",
            Mode = CombatMode.Continuous,
            Seed = state.Seed ^ (state.World.Tick * 31) ^ p.CurrentSystemId,
            BoundaryRadius = 1800,
            RngState = (ulong)(uint)(state.Seed + state.World.Tick + p.CurrentSystemId * 17) ^ 0xCA49A16UL,
            Team0AutoRetreatCrippled = p.AutoRetreatCrippled
        };

        // Player ship (carrying real cargo)
        var primaryCargo = p.Cargo.OrderByDescending(kv => kv.Value).FirstOrDefault();
        // Use the flagship's real hull when it was transferred from an escort;
        // the default kestrel_freighter keeps the armed patrol_frigate profile
        // existing campaign combat tests rely on.
        string flagshipHullId = "patrol_frigate";
        if (!string.IsNullOrWhiteSpace(p.HullId) && p.HullId != "kestrel_freighter")
        {
            try { _ = HullCatalog.Get(p.HullId); flagshipHullId = p.HullId; }
            catch { flagshipHullId = "patrol_frigate"; }
        }
        var flagship = CombatEngine.SpawnShip(
            battle,
            name: $"{p.ShipName} (Player)",
            team: 0,
            hullId: flagshipHullId,
            x: -240, y: 0, angle: 0,
            order: FleetOrder.Attack,
            isPlayer: true,
            cargoKind: primaryCargo.Value > 0 ? primaryCargo.Key : null,
            cargoQty: primaryCargo.Value);
        flagship.Skills.Gunnery = Math.Clamp(p.GunnerySkill, 0, 3);
        flagship.Skills.Shields = Math.Clamp(p.ShieldsSkill, 0, 3);
        flagship.Skills.Helm = Math.Clamp(p.HelmSkill, 0, 3);
        battle.Team0Formation = Enum.TryParse<Combat.FleetFormation>(p.FleetFormation, ignoreCase: true, out var formation) ? formation : Combat.FleetFormation.Wedge;
        CombatEngine.ApplyHullModsToShip(flagship, p.InstalledHullMods);
        CombatEngine.ApplyFittedWeapons(flagship, p.FittedWeapons);
        if (p.Escorts.Count > 0) CombatEngine.SpawnPlayerEscorts(battle, econ, flagship);

        // Local friendly patrol escort if any delegated fleet is nearby
        var localPatrol = state.World.DelegatedFleets.FirstOrDefault(f => f.CurrentSystemId == p.CurrentSystemId);
        int escorts = localPatrol != null ? 2 : 1;
        for (int i = 0; i < escorts; i++)
            CombatEngine.SpawnShip(battle, $"Sector Escort-{i + 1}", 0, "interceptor", -310, (i == 0 ? -70 : 70), 0, FleetOrder.Attack);

        // Raiders
        raiderCount = Math.Clamp(raiderCount, 1, 8);
        for (int i = 0; i < raiderCount; i++)
        {
            string hull = i == 0 && raiderCount >= 3 ? "raider_corvette" : "interceptor";
            double yOff = (i - (raiderCount - 1) * 0.5) * 75;
            CombatEngine.SpawnShip(battle, $"Corsair-{i + 1}", 1, hull, 320, yOff, Math.PI, FleetOrder.Attack);
        }

        CombatScenarios.SpawnAsteroidField(battle, 4);

        state.ActiveEncounter = battle;
        state.EncounterSystemId = p.CurrentSystemId;
        state.LastStatus = $"Combat encounter started: {reason} ({raiderCount} raiders).";
        return battle;
    }

    // Resolve an active tactical encounter back into the unified Campaign / Economy / Autonomy world!
    public static (string Result, string Summary) ResolveEncounter(CampaignState state)
    {
        var battle = state.ActiveEncounter ?? throw new InvalidOperationException("No active encounter.");
        var econ = state.World.Economy;
        var p = econ.Player!;
        var playerShip = battle.Ships.First(s => s.IsPlayerControlled);
        bool raidersLeft = battle.Ships.Any(s => s.Team == 1 && s.Alive && !s.Retreated);

        state.ActiveEncounter = null;
        int sysId = state.EncounterSystemId ?? p.CurrentSystemId;
        state.EncounterSystemId = null;

        if (!playerShip.Alive)
        {
            // Destroy player's physical cargo cleanly in mass-balance ledger!
            int totalLost = 0;
            foreach (var (com, qty) in p.Cargo.ToArray())
            {
                econ.Inventory.DestroyedInTransit[com] += qty;
                totalLost += qty;
            }
            p.Cargo.Clear();
            TriggerSuccession(state, $"Killed in action in system #{sysId} (lost {totalLost}u cargo)");
            PersistenceChecks.Validate(state.World);
            return ("Defeat", $"Ship destroyed (lost {totalLost}u cargo). Succession triggered — heir assumes command.");
        }

        if (playerShip.Retreated || raidersLeft)
        {
            CombatEngine.ApplyOutcomeToEconomy(battle, econ);
            state.EncountersFled++;
            state.LastStatus = "Disengaged from raiders with cargo intact.";
            p.AddLog(state.World.Tick, state.LastStatus);
            PersistenceChecks.Validate(state.World);
            return ("Retreat", state.LastStatus);
        }

        // Victory! Apply XP/salvage/escort sync first, then award conserved bounty.
        CombatEngine.ApplyOutcomeToEconomy(battle, econ);
        state.EncountersWon++;
        bool team1Lost = battle.Ships.Any(s => s.Team == 1 && !s.Alive && !s.Retreated);
        if (playerShip.Alive && !raidersLeft && team1Lost && econ.Player?.ActiveBounty is { } activeBounty && econ.Player.CurrentSystemId == activeBounty.TargetSystemId)
            PlayerActions.CompleteActiveBounty(econ);
        long bounty = Math.Min(450, state.World.Economy.LaborPoolCredits);
        if (bounty > 0)
            Simulator.TryTransfer(econ, EconomyWorld.LaborPoolAccountId, p.FirmId, bounty, $"Combat bounty in system #{sysId}");
        state.BountiesEarned += bounty;

        int cleared = 0;
        for (int i = 0; i < econ.Disruptions.Count; i++)
        {
            var d = econ.Disruptions[i];
            if (d.IsActiveAt(econ.Tick) && (d.SystemA == sysId || d.SystemB == sysId))
            {
                econ.Disruptions[i] = d with { EndTick = econ.Tick };
                cleared++;
            }
        }

        string msg = $"Victory! Earned {bounty} cr bounty" + (cleared > 0 ? $" and cleared {cleared} blockade(s)." : ".");
        state.LastStatus = msg;
        p.AddLog(state.World.Tick, msg);
        state.World.History.Add(new HistoryRecord(state.World.Tick, state.World.CurrentYear, "CombatVictory",
            $"{state.Dossier.CaptainName} defeated raiders in system #{sysId} (+{bounty} cr).", [state.PlayerCharacterId]));
        PersistenceChecks.Validate(state.World);
        return ("Victory", msg);
    }

    // Playable Dynasty / Succession handoff when the player's captain dies!
    public static string TriggerSuccession(CampaignState state, string cause = "Captain perished")
    {
        var w = state.World;
        var p = w.Economy.Player!;
        var oldId = state.PlayerCharacterId;
        var archived = AutonomyEngine.RemoveLeader(w, oldId, cause);

        // Select heir (if alive) or promote/select next living captain in the same persistent galaxy
        Character? nextCaptain = archived.EstateRecipientId is int eid
            ? w.ActiveCharacters.FirstOrDefault(c => c.Id == eid && c.Alive)
            : null;
        nextCaptain ??= w.ActiveCharacters.FirstOrDefault(c => c.Alive);

        if (nextCaptain != null)
        {
            nextCaptain.FirmId = p.FirmId;
            state.PlayerCharacterId = nextCaptain.Id;
            state.Dossier = state.Dossier with
            {
                CaptainName = nextCaptain.Name,
                AgeYears = nextCaptain.AgeYears,
                OpeningSituation = $"Succeeded {archived.Name} ({cause}). Same persistent galaxy, Year {w.CurrentYear}."
            };
        }

        // Dock replacement/inherited ship safely at nearest station
        var safeStation = w.Economy.Stations.FirstOrDefault(st => st.SystemId == p.CurrentSystemId) ?? w.Economy.Stations[0];
        p.CurrentSystemId = safeStation.SystemId;
        p.DockedStationId = safeStation.Id;
        state.SuccessionsSurvived++;
        string note = $"Succession #{state.SuccessionsSurvived}: {state.Dossier.CaptainName} took command after {archived.Name} ({cause}).";
        state.LastStatus = note;
        p.AddLog(w.Tick, note);
        PersistenceChecks.Validate(w);
        return note;
    }

    public static void Save(CampaignState state, string path)
    {
        PersistenceChecks.Validate(state.World);
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate
        };
        var env = new CampaignSaveEnvelope(CampaignState.CurrentCampaignSaveVersion, state.World.Economy.Map, state);
        string target = Path.GetFullPath(path);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(fs, env, opts);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static CampaignState Load(string path)
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate
        };
        using var fs = File.OpenRead(path);
        var env = JsonSerializer.Deserialize<CampaignSaveEnvelope>(fs, opts)
            ?? throw new InvalidDataException("Empty campaign save file.");
        if (env.SaveVersion != CampaignState.CurrentCampaignSaveVersion)
            throw new InvalidDataException($"Unsupported campaign save version {env.SaveVersion}.");
        if (env.Map == null || env.Campaign?.World?.Economy == null)
            throw new InvalidDataException("Incomplete campaign save file.");

        Checks.Validate(env.Map);
        var oldEcon = env.Campaign.World.Economy;
        var econ = new EconomyWorld
        {
            ScenarioName = oldEcon.ScenarioName,
            Seed = oldEcon.Seed,
            Map = env.Map,
            Tick = oldEcon.Tick,
            InitialTotalCredits = oldEcon.InitialTotalCredits,
            LaborPoolCredits = oldEcon.LaborPoolCredits,
            Player = oldEcon.Player,
            TotalDeliveries = oldEcon.TotalDeliveries,
            CancelledContracts = oldEcon.CancelledContracts,
            InterceptedShipments = oldEcon.InterceptedShipments,
            CrossFactionDeliveries = oldEcon.CrossFactionDeliveries,
            SameFactionDeliveries = oldEcon.SameFactionDeliveries,
            TariffCreditsCollected = oldEcon.TariffCreditsCollected,
            EmbargoBlockedContracts = oldEcon.EmbargoBlockedContracts,
            DiplomaticEventsCount = oldEcon.DiplomaticEventsCount,
            FuelUnitsPerDistance = oldEcon.FuelUnitsPerDistance,
            QuoteMaxAgeTicks = oldEcon.QuoteMaxAgeTicks,
            TotalSalvageUnitsRecovered = oldEcon.TotalSalvageUnitsRecovered,
            PatrolsBuilt = oldEcon.PatrolsBuilt,
            PatrolsLost = oldEcon.PatrolsLost,
            CombatRepairCreditsSpent = oldEcon.CombatRepairCreditsSpent,
            RaidsPrevented = oldEcon.RaidsPrevented,
            BlockadesCleared = oldEcon.BlockadesCleared,
            PiracyIncidents = oldEcon.PiracyIncidents,
            PiracyRate = oldEcon.PiracyRate,
            StationModulesBuilt = oldEcon.StationModulesBuilt,
            SystemsClaimed = oldEcon.SystemsClaimed,
            EnableGalaxyEvents = oldEcon.EnableGalaxyEvents,
            GalaxyEventsTriggered = oldEcon.GalaxyEventsTriggered
        };
        if (oldEcon.Factions != null) econ.Factions.AddRange(oldEcon.Factions);
        if (oldEcon.FactionRelations != null) econ.FactionRelations.AddRange(oldEcon.FactionRelations);
        econ.Firms.AddRange(oldEcon.Firms);
        econ.Stations.AddRange(oldEcon.Stations);
        econ.Haulers.AddRange(oldEcon.Haulers);
        econ.Miners.AddRange(oldEcon.Miners);
        if (oldEcon.Patrols != null) econ.Patrols.AddRange(oldEcon.Patrols);
        if (oldEcon.ActiveGalaxyEvents != null) econ.ActiveGalaxyEvents.AddRange(oldEcon.ActiveGalaxyEvents);
        econ.Reserves.AddRange(oldEcon.Reserves);
        econ.Disruptions.AddRange(oldEcon.Disruptions);
        econ.MoneyLedger.AddRange(oldEcon.MoneyLedger);
        econ.Events.AddRange(oldEcon.Events);
        econ.Checkpoints.AddRange(oldEcon.Checkpoints);
        foreach (var c in CommodityCatalog.All)
        {
            econ.Inventory.Founding[c] = oldEcon.Inventory.Founding.GetValueOrDefault(c);
            econ.Inventory.Extracted[c] = oldEcon.Inventory.Extracted.GetValueOrDefault(c);
            econ.Inventory.Produced[c] = oldEcon.Inventory.Produced.GetValueOrDefault(c);
            econ.Inventory.ConsumedByRecipe[c] = oldEcon.Inventory.ConsumedByRecipe.GetValueOrDefault(c);
            econ.Inventory.ConsumedByDemand[c] = oldEcon.Inventory.ConsumedByDemand.GetValueOrDefault(c);
            econ.Inventory.DestroyedInTransit[c] = oldEcon.Inventory.DestroyedInTransit.GetValueOrDefault(c);
            econ.Inventory.Salvaged[c] = oldEcon.Inventory.Salvaged.GetValueOrDefault(c);
        }
        foreach (var kv in oldEcon.PriceStats) econ.PriceStats[kv.Key] = kv.Value;
        if (oldEcon.PriceHistory != null) econ.PriceHistory.AddRange(oldEcon.PriceHistory);

        env.Campaign.World.Economy = econ;
        PersistenceChecks.Validate(env.Campaign.World);
        return env.Campaign;
    }
}

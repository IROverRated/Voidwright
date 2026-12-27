using Voidwright.Economy;

namespace Voidwright.Persistence;

public static class AutonomyEngine
{
    static readonly string[] FirstNames =
    [
        "Marcus", "Elena", "Darius", "Sora", "Kael", "Nadia", "Viktor", "Talia",
        "Hector", "Lyra", "Cyrus", "Miriam", "Rowan", "Astrid", "Gideon", "Yuki",
        "Callum", "Freya", "Ronan", "Vera", "Idris", "Claire", "Bram", "Mina"
    ];

    static readonly string[] LastNames =
    [
        "Hale", "Vance", "Kowalski", "Okafor", "Lindqvist", "Mercer", "Sato", "Delgado",
        "Thorne", "Kerr", "Reyes", "Ashford", "Mori", "Solis", "Orlov", "Brenner"
    ];

    public static AutonomyWorld Create(int seed = 42, int hardCap = 18, int systems = 15, string scenario = "frontier", string shape = "spiral", Settings? galaxySettings = null)
    {
        if (hardCap < 4) throw new ArgumentException("HardCap must be at least 4.");
        var econ = galaxySettings != null
            ? Scenarios.FrontierEconomy(Generator.Create(galaxySettings))
            : Scenarios.Create(scenario, seed, systems, shape);
        var world = new AutonomyWorld
        {
            Seed = seed,
            HardCap = hardCap,
            RngState = (ulong)(uint)seed ^ 0x50455253495354UL,
            Economy = econ
        };

        // Seed statistical populations across all systems
        foreach (var sys in econ.Map.Systems)
        {
            bool hasStation = econ.Stations.Any(st => st.SystemId == sys.Id);
            long scale = hasStation ? 12000 : 1800;
            world.StatisticalPop.Add(new StatisticalBucket
            {
                SystemId = sys.Id,
                Admin = scale / 20,
                Military = scale / 12,
                Corporate = scale / 15,
                Captains = scale / 18,
                Specialists = scale / 14,
                General = scale
            });
        }

        // Promote a founder CEO for each firm (strictly respecting HardCap)
        foreach (var firm in econ.Firms)
        {
            if (world.ActiveCharacters.Count >= world.HardCap) break;
            int homeSys = econ.Stations.FirstOrDefault(st => st.OwnerFirmId == firm.Id)?.SystemId ?? 0;
            var ceo = PromoteFromStatistical(world, "ceo", firm.Id, homeSys, "Founding CEO");
            if (ceo != null)
            {
                ceo.SharesByFirm[firm.Id] = 60;
                ceo.PersonalCredits = 2500;
                world.FirmCeoByFirmId[firm.Id] = ceo.Id;
            }
        }

        // Promote heirs / executives and delegated fleet commanders up to HardCap
        foreach (var firm in econ.Firms)
        {
            if (world.ActiveCharacters.Count >= world.HardCap) break;
            if (!world.FirmCeoByFirmId.TryGetValue(firm.Id, out int ceoId)) continue;
            var ceo = world.ActiveCharacters.First(c => c.Id == ceoId);
            var heir = PromoteFromStatistical(world, "heir", firm.Id, ceo.SystemId, $"Heir to {ceo.Name}");
            if (heir != null)
            {
                heir.AgeYears = Math.Max(19, ceo.AgeYears - 22);
                heir.PersonalCredits = 800;
                ceo.HeirCharacterId = heir.Id;
            }
        }

        // Create delegated patrol fleets for civic & mining/logistics firms
        int fleetIdx = 1;
        foreach (var firm in econ.Firms.Where(f => f.Kind is "civic" or "logistics" or "mining").Take(3))
        {
            int homeSys = econ.Stations.FirstOrDefault(st => st.OwnerFirmId == firm.Id)?.SystemId ?? 0;
            Character? cmd = null;
            if (world.ActiveCharacters.Count < world.HardCap)
                cmd = PromoteFromStatistical(world, "admiral", firm.Id, homeSys, $"Fleet commander for {firm.Name}");
            world.DelegatedFleets.Add(new DelegatedFleet
            {
                Id = fleetIdx++,
                Name = $"{firm.Name.Split(' ')[0]} Patrol Group {fleetIdx - 1}",
                FirmId = firm.Id,
                CommanderId = cmd?.Id,
                HomeSystemId = homeSys,
                CurrentSystemId = homeSys,
                Ships = 4
            });
        }

        // Fill remaining capacity with independent captains / specialists up to HardCap
        int sysIdx = 0;
        while (world.ActiveCharacters.Count < world.HardCap)
        {
            string role = (sysIdx % 2 == 0) ? "captain" : "specialist";
            int fid = econ.Firms[sysIdx % econ.Firms.Count].Id;
            int sid = econ.Stations[sysIdx % econ.Stations.Count].SystemId;
            if (PromoteFromStatistical(world, role, fid, sid, "Initial active roster") == null) break;
            sysIdx++;
        }

        world.InitialPersonalCredits = world.ActiveCharacters.Sum(c => c.PersonalCredits);
        RecordHistory(world, "Founding", $"Autonomous sector initialized with {world.ActiveCharacters.Count}/{world.HardCap} active characters and {world.DelegatedFleets.Count} delegated fleets.");
        PersistenceChecks.Validate(world);
        return world;
    }

    public static Character? PromoteFromStatistical(AutonomyWorld world, string role, int? firmId, int systemId, string reason)
    {
        // HardCap is absolute: NO occupation or emergency bypasses the ceiling.
        if (world.ActiveCharacters.Count >= world.HardCap) return null;

        var bucket = world.StatisticalPop.FirstOrDefault(b => b.SystemId == systemId && b.Total > 0)
            ?? world.StatisticalPop.FirstOrDefault(b => b.Total > 0);
        if (bucket == null) return null;

        // Transfer 1 person out of the statistical population (never double-counted!)
        if (role is "ceo" or "heir" && bucket.Corporate > 0) bucket.Corporate--;
        else if (role == "admiral" && bucket.Military > 0) bucket.Military--;
        else if (role == "captain" && bucket.Captains > 0) bucket.Captains--;
        else if (role == "specialist" && bucket.Specialists > 0) bucket.Specialists--;
        else if (role == "governor" && bucket.Admin > 0) bucket.Admin--;
        else if (bucket.General > 0) bucket.General--;
        else if (bucket.Corporate > 0) bucket.Corporate--;
        else if (bucket.Military > 0) bucket.Military--;
        else if (bucket.Captains > 0) bucket.Captains--;
        else if (bucket.Specialists > 0) bucket.Specialists--;
        else bucket.Admin--;

        string name = $"{FirstNames[world.NextInt(0, FirstNames.Length)]} {LastNames[world.NextInt(0, LastNames.Length)]}";
        var ch = new Character
        {
            Id = world.NextCharacterId++,
            Name = name,
            AgeYears = Math.Round(24 + world.NextRand() * 34, 1),
            LifespanYears = Math.Round(72 + world.NextRand() * 24, 1),
            Role = role,
            FirmId = firmId,
            SystemId = systemId,
            PromotedTick = world.Tick,
            Skills = new CharacterSkills
            {
                Command = world.NextInt(20, 90),
                Commerce = world.NextInt(20, 90),
                Piloting = world.NextInt(20, 90),
                Engineering = world.NextInt(20, 90),
                Diplomacy = world.NextInt(20, 90),
                Intrigue = world.NextInt(20, 90)
            },
            Traits = new CharacterTraits
            {
                Ambition = world.NextInt(10, 95),
                Greed = world.NextInt(10, 95),
                Loyalty = world.NextInt(10, 95),
                Caution = world.NextInt(10, 95),
                Honour = world.NextInt(10, 95)
            }
        };
        world.ActiveCharacters.Add(ch);
        world.PromotionsTotal++;
        RecordHistory(world, "Promotion", $"Promoted {ch.Name} ({role}) in system #{systemId}: {reason}.", [ch.Id]);
        return ch;
    }

    // GDD P5 Crisis Test: Remove a leader at capacity, trace estate & share inheritance,
    // separate board CEO appointment from share inheritance, archive identity, schedule delayed promotion!
    public static ArchivedCharacter RemoveLeader(AutonomyWorld world, int characterId, string cause = "Died in office")
    {
        var ch = world.ActiveCharacters.FirstOrDefault(c => c.Id == characterId)
            ?? throw new ArgumentException($"Active character {characterId} not found.");

        world.ActiveCharacters.Remove(ch);
        ch.Alive = false;
        world.DeathsTotal++;

        // 1. Estate & share transfer to Heir (if alive), else to another living firm member
        Character? recipient = ch.HeirCharacterId is int hid
            ? world.ActiveCharacters.FirstOrDefault(c => c.Id == hid && c.Alive)
            : null;
        recipient ??= world.ActiveCharacters.FirstOrDefault(c => c.FirmId == ch.FirmId && c.Alive)
            ?? world.ActiveCharacters.FirstOrDefault(c => c.Alive);

        long estateCredits = ch.PersonalCredits;
        var sharesTransferred = new Dictionary<int, int>(ch.SharesByFirm);
        if (recipient != null)
        {
            recipient.PersonalCredits += estateCredits;
            foreach (var (fid, qty) in sharesTransferred)
                recipient.SharesByFirm[fid] = recipient.SharesByFirm.GetValueOrDefault(fid) + qty;
        }
        ch.PersonalCredits = 0;
        ch.SharesByFirm.Clear();

        // 2. Corporate Office Succession (board appoints highest-Commerce existing candidate — distinct from heir!)
        int? successorCeoId = null;
        var officesHeld = world.FirmCeoByFirmId.Where(kv => kv.Value == ch.Id).Select(kv => kv.Key).ToArray();
        foreach (int fid in officesHeld)
        {
            // Board picks best qualified existing active character (preferring non-heir officer to test share/office split)
            var boardPick = world.ActiveCharacters
                .Where(c => c.Alive && c.Id != recipient?.Id)
                .OrderByDescending(c => (c.FirmId == fid ? 25 : 0) + c.Skills.Commerce)
                .ThenBy(c => c.Id)
                .FirstOrDefault() ?? recipient;

            if (boardPick != null)
            {
                boardPick.Role = "ceo";
                boardPick.FirmId = fid;
                world.FirmCeoByFirmId[fid] = boardPick.Id;
                successorCeoId = boardPick.Id;
                RecordHistory(world, "Succession",
                    $"Board of {world.Economy.GetFirm(fid).Name} appointed {boardPick.Name} as CEO following {ch.Name}'s death (shares inherited by {recipient?.Name ?? "estate"}).",
                    [ch.Id, boardPick.Id, recipient?.Id ?? -1]);
            }
            else
            {
                world.FirmCeoByFirmId.Remove(fid);
            }
        }

        // Reassign any delegated fleet commanded by the deceased character
        foreach (var fl in world.DelegatedFleets.Where(f => f.CommanderId == ch.Id))
        {
            var nextCmd = world.ActiveCharacters
                .Where(c => c.Alive)
                .OrderByDescending(c => c.Skills.Command)
                .FirstOrDefault();
            fl.CommanderId = nextCmd?.Id;
        }

        // 3. Archive permanently (zero active cap cost!)
        var archived = new ArchivedCharacter(
            Id: ch.Id,
            Name: ch.Name,
            AgeAtDeath: Math.Round(ch.AgeYears, 1),
            FinalRole: ch.Role,
            FinalFirmId: ch.FirmId,
            DeathTick: world.Tick,
            CauseOfDeath: cause,
            EstateRecipientId: recipient?.Id,
            EstateCreditsTransferred: estateCredits,
            SharesTransferred: sharesTransferred,
            SuccessorCeoId: successorCeoId);
        world.ArchivedCharacters.Add(archived);

        // 4. Schedule delayed promotion (variable delay: 6..14 ticks — never instant!)
        int delay = world.NextInt(6, 15);
        world.PendingVacancies.Add(new PendingVacancy
        {
            Id = world.NextVacancyId++,
            Role = ch.Role == "ceo" ? "captain" : ch.Role,
            FirmId = ch.FirmId,
            SystemId = ch.SystemId,
            CreatedTick = world.Tick,
            RefillTick = world.Tick + delay,
            Reason = $"Vacancy after {ch.Name} ({cause})"
        });

        RecordHistory(world, "Death",
            $"{ch.Name} ({ch.Role}) died at age {ch.AgeYears:F1} ({cause}). Estate ({estateCredits} cr) -> {recipient?.Name ?? "none"}. Refill scheduled at t={world.Tick + delay}.",
            [ch.Id, recipient?.Id ?? -1]);

        return archived;
    }

    public static void Step(AutonomyWorld world)
    {
        world.Tick++;
        Simulator.Step(world.Economy);

        // 1. Age active characters & trigger natural mortality
        var dying = new List<int>();
        foreach (var ch in world.ActiveCharacters)
        {
            ch.AgeYears += 1.0 / AutonomyWorld.TicksPerYear;
            if (ch.AgeYears >= ch.LifespanYears)
                dying.Add(ch.Id);
        }
        foreach (int id in dying)
            RemoveLeader(world, id, "Natural causes");

        // 2. Process delayed promotion vacancies (respecting HardCap strictly!)
        for (int i = world.PendingVacancies.Count - 1; i >= 0; i--)
        {
            var v = world.PendingVacancies[i];
            if (world.Tick < v.RefillTick) continue;
            if (world.ActiveCharacters.Count >= world.HardCap) continue; // cap full -> wait
            PromoteFromStatistical(world, v.Role, v.FirmId, v.SystemId, v.Reason);
            world.PendingVacancies.RemoveAt(i);
        }

        // 3. Autonomous corporate decisions (every 25 ticks)
        if (world.Tick % 25 == 0)
            StepCorporateAutonomy(world);

        // 4. Delegated patrol fleets autonomously respond to active blockades
        StepDelegatedFleets(world);
    }

    public static void Run(AutonomyWorld world, int ticks, bool verifyEveryTick = true)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step(world);
            if (verifyEveryTick) PersistenceChecks.Validate(world);
        }
    }

    static void StepCorporateAutonomy(AutonomyWorld world)
    {
        var econ = world.Economy;
        foreach (var firm in econ.Firms)
        {
            if (firm.Kind == "civic" || firm.Kind == "player") continue;
            long avail = Simulator.AvailableCash(econ, firm.Id);
            // If firm has strong surplus (>22,000 cr) and owns haulers (or is logistics), invest in a new hauler!
            if (firm.Kind == "logistics" && avail >= 22000 && econ.Haulers.Count(h => h.OwnerFirmId == firm.Id) < 4)
            {
                var ceo = world.FirmCeoByFirmId.TryGetValue(firm.Id, out int cid)
                    ? world.ActiveCharacters.FirstOrDefault(c => c.Id == cid)
                    : null;
                // Cautious CEOs hold higher reserves before expanding
                if (ceo != null && ceo.Traits.Caution > 78 && avail < 28000) continue;

                const long hullCost = 4500;
                if (Simulator.TryTransfer(econ, firm.Id, EconomyWorld.LaborPoolAccountId, hullCost, $"{firm.Name} commissioned new freighter"))
                {
                    int spawnSys = econ.Stations[0].SystemId;
                    int fuel = 50;
                    var nh = new Hauler
                    {
                        Id = econ.Haulers.Count,
                        Name = $"{firm.Name.Split(' ')[0]}-{econ.Haulers.Count + 1}",
                        OwnerFirmId = firm.Id,
                        CurrentSystemId = spawnSys,
                        CargoCapacity = 18,
                        Fuel = fuel,
                        FuelCapacity = 90,
                        Speed = 56
                    };
                    econ.Inventory.Founding[Commodity.Fuel] += fuel;
                    econ.Haulers.Add(nh);
                    world.CorporateExpansions++;
                    RecordHistory(world, "CorporateExpansion",
                        $"{firm.Name} (CEO {ceo?.Name ?? "Board"}) commissioned freighter {nh.Name} for {hullCost} cr.",
                        [firm.Id, ceo?.Id ?? -1]);
                }
            }
        }
    }

    static void StepDelegatedFleets(AutonomyWorld world)
    {
        var econ = world.Economy;
        foreach (var fleet in world.DelegatedFleets)
        {
            if (fleet.RespondingDisruptionIndex is int dIdx)
            {
                if (dIdx >= econ.Disruptions.Count || !econ.Disruptions[dIdx].IsActiveAt(econ.Tick))
                {
                    fleet.RespondingDisruptionIndex = null;
                    fleet.Policy = "Patrol";
                    continue;
                }
                fleet.ResponseTicksRemaining--;
                if (fleet.ResponseTicksRemaining <= 0)
                {
                    var d = econ.Disruptions[dIdx];
                    econ.Disruptions[dIdx] = d with { EndTick = econ.Tick };
                    fleet.CurrentSystemId = d.SystemA;
                    fleet.RespondingDisruptionIndex = null;
                    fleet.Policy = "Patrol";
                    fleet.BlockadesCleared++;
                    RecordHistory(world, "FleetDelegation",
                        $"{fleet.Name} cleared blockade on lane {d.SystemA}-{d.SystemB} and reopened trade.",
                        [fleet.Id, fleet.CommanderId ?? -1]);
                    econ.Events.Add(new SimEvent(econ.Tick, "PatrolClearedBlockade", $"{fleet.Name} reopened lane {d.SystemA}-{d.SystemB}."));
                }
                continue;
            }

            // Look for any active disruption not already assigned to another fleet
            for (int i = 0; i < econ.Disruptions.Count; i++)
            {
                if (!econ.Disruptions[i].IsActiveAt(econ.Tick)) continue;
                bool alreadyClaimed = world.DelegatedFleets.Any(f => f.RespondingDisruptionIndex == i);
                if (alreadyClaimed) continue;

                fleet.RespondingDisruptionIndex = i;
                fleet.Policy = "Responding";
                fleet.ResponseTicksRemaining = 18;
                RecordHistory(world, "FleetDelegation",
                    $"{fleet.Name} dispatched to clear blockade on lane {econ.Disruptions[i].SystemA}-{econ.Disruptions[i].SystemB}.",
                    [fleet.Id, fleet.CommanderId ?? -1]);
                break;
            }

            if (fleet.Policy == "Patrol" && world.Tick % 30 == 0)
                fleet.PatrolsCompleted++;
        }
    }

    static void RecordHistory(AutonomyWorld world, string kind, string summary, int[]? ids = null)
    {
        world.History.Add(new HistoryRecord(world.Tick, world.CurrentYear, kind, summary, ids ?? []));
        if (world.History.Count > 300) world.History.RemoveAt(0);
    }
}

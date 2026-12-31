using Voidwright.Economy;

namespace Voidwright.Combat;

public static class CombatScenarios
{
    public static readonly string[] Names = ["convoy", "skirmish"];

    /// <summary>Deterministically spawns <paramref name="count"/> asteroids
    /// inside 0.72 * BoundaryRadius, keeping >=110u from every ship and
    /// >=120u from other asteroids (bounded rejection sampling).</summary>
    public static void SpawnAsteroidField(CombatWorld world, int count)
    {
        double maxR = 0.72 * world.BoundaryRadius;
        for (int i = 0; i < count; i++)
        {
            bool placed = false;
            for (int attempt = 0; attempt < 200 && !placed; attempt++)
            {
                double radius = 28.0 + world.NextRand() * 30.0; // 28..58
                double angle = world.NextRand() * Math.Tau;
                double dist = maxR * Math.Sqrt(world.NextRand());
                double x = Math.Cos(angle) * dist;
                double y = Math.Sin(angle) * dist;
                bool ok = true;
                foreach (var s in world.Ships)
                {
                    double dx = x - s.X, dy = y - s.Y;
                    if (dx * dx + dy * dy < 110.0 * 110.0) { ok = false; break; }
                }
                if (ok) foreach (var o in world.Obstacles)
                {
                    double dx = x - o.X, dy = y - o.Y;
                    if (dx * dx + dy * dy < 120.0 * 120.0) { ok = false; break; }
                }
                if (!ok) continue;
                double hp = Math.Round(radius * 5.0);
                world.Obstacles.Add(new CombatObstacle
                {
                    Id = world.Obstacles.Count,
                    X = x, Y = y, Radius = radius,
                    Seed = unchecked((int)(world.NextRand() * int.MaxValue)),
                    Kind = "asteroid",
                    MaxHp = hp, Hp = hp
                });
                placed = true;
            }
        }
    }

    // Exact GDD Section 09 Convoy Ambush comparison scenario (identical ships & positions in Continuous vs Arena).
    public static CombatWorld ConvoyAmbush(int seed = 42, CombatMode mode = CombatMode.Continuous)
    {
        var world = new CombatWorld
        {
            ScenarioName = "convoy",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = mode == CombatMode.Arena ? 1100 : 2400,
            RngState = (ulong)(uint)seed ^ 0x434F4D4254UL
        };

        // Convoy freighters carrying real cargo
        var freight1 = CombatEngine.SpawnShip(world, "MV Kestrel-A", team: 0, "kestrel_freighter", -360, -45, 0,
            FleetOrder.Hold, cargoKind: Commodity.Ore, cargoQty: 16);
        var freight2 = CombatEngine.SpawnShip(world, "MV Kestrel-B", team: 0, "kestrel_freighter", -390, 55, 0,
            FleetOrder.Hold, cargoKind: Commodity.Metal, cargoQty: 12);

        // Player Patrol Frigate + 2 Escort Interceptors
        CombatEngine.SpawnShip(world, "VNS Aegis (Player)", team: 0, "patrol_frigate", -240, 0, 0,
            FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "Escort Dart-1", team: 0, "interceptor", -290, -105, 0,
            FleetOrder.Escort, escortTargetId: freight1.Id);
        CombatEngine.SpawnShip(world, "Escort Dart-2", team: 0, "interceptor", -290, 105, 0,
            FleetOrder.Escort, escortTargetId: freight2.Id);

        // Raider attacking force (1 Corvette + 4 Interceptors)
        CombatEngine.SpawnShip(world, "Corsair Fang", team: 1, "raider_corvette", 360, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-1", team: 1, "interceptor", 410, -140, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-2", team: 1, "interceptor", 410, -55, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-3", team: 1, "interceptor", 410, 55, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-4", team: 1, "interceptor", 410, 140, Math.PI, FleetOrder.Attack);

        // Scheduled friendly QRF reinforcement wave
        world.Reinforcements.Add(new ReinforcementWave(
            ArrivalTick: 180, Team: 0, HullId: "interceptor", Count: 2,
            SpawnX: -620, SpawnY: 0, Order: FleetOrder.Attack, Prefix: "Patrol-QRF"));
        SpawnAsteroidField(world, 4);

        return world;
    }

    // Phase 7: combined-arms capital fleet battle for visual/functional
    // verification of carriers, Beam Lances, Railguns, missile salvos,
    // PD beams and flak airbursts in one engagement.
    public static CombatWorld CapitalFleetBattle(int seed = 42, CombatMode mode = CombatMode.Continuous)
    {
        var world = new CombatWorld
        {
            ScenarioName = "capital-fleet",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = mode == CombatMode.Arena ? 1100 : 1800,
            RngState = (ulong)(uint)seed ^ 0x4341504954UL
        };
        // Friendly task force (flagship carrier is player-controlled).
        // Phase W3 battle-line: carrier backline, then cruiser/destroyer,
        // frigate and interceptor screen forward.
        CombatEngine.SpawnShip(world, "VNS Bastion (Player)", team: 0, "carrier_bastion", -560, 0, 0, FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "VNS Vanguard", team: 0, "cruiser_heavy", -460, -130, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Lancer", team: 0, "destroyer_lancer", -360, 130, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Aegis", team: 0, "patrol_frigate", -300, -230, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-1", team: 0, "interceptor", -240, 230, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-2", team: 0, "interceptor", -240, 320, 0, FleetOrder.Attack);
        // Raider armada, mirrored battle-line.
        CombatEngine.SpawnShip(world, "Corsair Vanguard", team: 1, "cruiser_heavy", 560, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Lancer", team: 1, "destroyer_lancer", 460, -130, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang", team: 1, "raider_corvette", 360, 130, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang-2", team: 1, "raider_corvette", 300, 230, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-1", team: 1, "interceptor", 240, -230, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-2", team: 1, "interceptor", 240, -320, Math.PI, FleetOrder.Attack);
        SpawnAsteroidField(world, 6);
        return world;
    }

    public static CombatWorld DestroyerWolfpack(int seed = 42, CombatMode mode = CombatMode.Continuous)
    {
        var world = new CombatWorld
        {
            ScenarioName = "destroyer-wolfpack",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = mode == CombatMode.Arena ? 1100 : 2000,
            RngState = (ulong)(uint)seed ^ 0x574F4C4650UL
        };
        // Friendly strike group: Lancer flagship + frigates + interceptors.
        CombatEngine.SpawnShip(world, "VNS Lancer (Player)", team: 0, "destroyer_lancer", -360, 0, 0, FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "VNS Aegis-1", team: 0, "patrol_frigate", -320, -120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Aegis-2", team: 0, "patrol_frigate", -320, 120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-1", team: 0, "interceptor", -280, -220, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-2", team: 0, "interceptor", -280, 220, 0, FleetOrder.Attack);
        // Hostile wolfpack: two Lancers, two raiders, two interceptors.
        CombatEngine.SpawnShip(world, "Corsair Lancer-1", team: 1, "destroyer_lancer", 360, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Lancer-2", team: 1, "destroyer_lancer", 360, -130, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang-1", team: 1, "raider_corvette", 320, 120, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang-2", team: 1, "raider_corvette", 320, -220, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-1", team: 1, "interceptor", 280, 220, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-2", team: 1, "interceptor", 280, -220, Math.PI, FleetOrder.Attack);
        SpawnAsteroidField(world, 5);
        return world;
    }

    public static CombatWorld FrigateDuel(int seed = 42, CombatMode mode = CombatMode.Arena)
    {
        var world = new CombatWorld
        {
            ScenarioName = "frigate-duel",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = 1100,
            RngState = (ulong)(uint)seed ^ 0x4652494745UL
        };
        CombatEngine.SpawnShip(world, "VNS Aegis (Player)", team: 0, "patrol_frigate", -300, 0, 0, FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "Dart-1", team: 0, "interceptor", -260, -110, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang", team: 1, "raider_corvette", 300, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Raider-1", team: 1, "interceptor", 260, 110, Math.PI, FleetOrder.Attack);
        SpawnAsteroidField(world, 4);
        return world;
    }

    public static CombatWorld BastionSiege(int seed = 42, CombatMode mode = CombatMode.Continuous)
    {
        var world = new CombatWorld
        {
            ScenarioName = "bastion-siege",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = mode == CombatMode.Arena ? 1100 : 2000,
            RngState = (ulong)(uint)seed ^ 0x4241535449UL
        };
        // Friendly strike force: Lancer flagship + frigates + interceptors.
        CombatEngine.SpawnShip(world, "VNS Lancer (Player)", team: 0, "destroyer_lancer", -360, 0, 0, FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "VNS Aegis-1", team: 0, "patrol_frigate", -320, -120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Aegis-2", team: 0, "patrol_frigate", -320, 120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-1", team: 0, "interceptor", -280, -220, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Dart-2", team: 0, "interceptor", -280, 220, 0, FleetOrder.Attack);
        // Fortified Raider Carrier group (carrier launches interceptor wings).
        CombatEngine.SpawnShip(world, "Corsair Dreadnought", team: 1, "carrier_bastion", 560, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Vanguard", team: 1, "cruiser_heavy", 450, -130, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang-1", team: 1, "raider_corvette", 340, 120, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Fang-2", team: 1, "raider_corvette", 340, -220, Math.PI, FleetOrder.Attack);
        SpawnAsteroidField(world, 8);
        return world;
    }

    // Phase 77: 4v4 close-quarters skirmish through a dense 12-asteroid
    // belt. Hull IDs are the real HullCatalog entries (the brief's
    // destroyer_aegis/corvette_viper/frigate_kestrel do not exist):
    // destroyer_lancer = destroyer, raider_corvette = corvette,
    // patrol_frigate = frigate.
    public static CombatWorld AsteroidAmbush(int seed = 42, CombatMode mode = CombatMode.Continuous)
    {
        var world = new CombatWorld
        {
            ScenarioName = "asteroid-ambush",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = mode == CombatMode.Arena ? 1100 : 2000,
            RngState = (ulong)(uint)seed ^ 0x41414D4255UL
        };
        // Team 0 (player side), west of the belt.
        CombatEngine.SpawnShip(world, "VNS Lancer (Player)", team: 0, "destroyer_lancer", -420, 0, 0, FleetOrder.Attack, isPlayer: true);
        CombatEngine.SpawnShip(world, "VNS Viper", team: 0, "raider_corvette", -400, -120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Kestrel-1", team: 0, "patrol_frigate", -400, 120, 0, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "VNS Kestrel-2", team: 0, "patrol_frigate", -380, 220, 0, FleetOrder.Flank);
        // Team 1 (raider ambushers), flanking the far side of the belt.
        CombatEngine.SpawnShip(world, "Corsair Lancer", team: 1, "destroyer_lancer", 420, 0, Math.PI, FleetOrder.Attack);
        CombatEngine.SpawnShip(world, "Corsair Viper", team: 1, "raider_corvette", 400, -120, Math.PI, FleetOrder.Flank);
        CombatEngine.SpawnShip(world, "Corsair Kestrel-1", team: 1, "patrol_frigate", 400, 120, Math.PI, FleetOrder.Flank);
        CombatEngine.SpawnShip(world, "Corsair Kestrel-2", team: 1, "patrol_frigate", 380, -220, Math.PI, FleetOrder.Attack);
        // Dense belt: 4x3 staggered grid, radii 24..46, lanes between
        // rocks. Ships spawn at |x|>=380, beyond max asteroid reach
        // (280+46=326), so no ship overlaps an asteroid at tick 0.
        double[] xs = [-240, -80, 80, 240];
        double[] ys = [-170, -20, 130];
        double[] radii = [32, 40, 28, 46, 36, 24, 44, 30, 38, 26, 42, 34];
        int idx = 0;
        foreach (double y in ys) foreach (double x in xs)
        {
            double radius = radii[idx];
            double hp = Math.Round(radius * 5.0);
            world.Obstacles.Add(new CombatObstacle
            {
                Id = world.Obstacles.Count,
                X = x, Y = y, Radius = radius,
                Seed = unchecked((int)((seed * 7919 + idx * 104729) & 0x7fffffff)),
                Kind = "asteroid",
                MaxHp = hp, Hp = hp
            });
            idx++;
        }
        return world;
    }

    public static CombatWorld CreateById(string scenarioId, int seed, CombatMode mode, string? playerHullOverride = null)
    {
        CombatWorld world = scenarioId switch
        {
            "convoy_ambush" => ConvoyAmbush(seed, mode),
            "capital_fleet" => CapitalFleetBattle(seed, mode),
            "destroyer_wolfpack" => DestroyerWolfpack(seed, mode),
            "frigate_duel" => FrigateDuel(seed, mode),
            "bastion_siege" => BastionSiege(seed, mode),
            "asteroid_ambush" => AsteroidAmbush(seed, mode),
            _ => throw new ArgumentException($"Unknown skirmish scenario '{scenarioId}'.")
        };
        if (!string.IsNullOrEmpty(playerHullOverride))
        {
            HullDef hull;
            try { hull = HullCatalog.Get(playerHullOverride); }
            catch (ArgumentException) { return world; }
            var player = world.Ships.FirstOrDefault(s => s.IsPlayerControlled);
            if (player != null)
            {
                player.Hull = hull;
                player.FrontShield = hull.MaxShield * 0.5;
                player.RearShield = hull.MaxShield * 0.5;
                player.Armor = hull.MaxArmor;
                player.HullHp = hull.MaxHull;
                player.Turrets = hull.Hardpoints.Select(hp => new TurretState { Def = hp, AimAngle = player.Angle + hp.NeutralAngle }).ToArray();
            }
        }
        return world;
    }

    // Scalable fleet engagement supporting GDD Section 10's 45, 120, and 350-ship load tests.
    public static CombatWorld FleetSkirmish(int seed = 42, int totalShips = 45, CombatMode mode = CombatMode.Continuous)
    {
        totalShips = Math.Clamp(totalShips, 4, 500);
        int team0Count = totalShips / 2;
        int team1Count = totalShips - team0Count;

        var world = new CombatWorld
        {
            ScenarioName = $"skirmish-{totalShips}",
            Mode = mode,
            Seed = seed,
            BoundaryRadius = Math.Max(1400, 900 + totalShips * 6),
            RngState = (ulong)(uint)seed ^ ((ulong)totalShips << 32) ^ 0x534B4952UL
        };

        void SpawnSide(int team, int count)
        {
            double baseX = team == 0 ? -420 : 420;
            double heading = team == 0 ? 0.0 : Math.PI;
            int rows = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count * 1.5)));
            for (int i = 0; i < count; i++)
            {
                int row = i % rows;
                int col = i / rows;
                double x = baseX + (team == 0 ? -col * 75 : col * 75) + (world.NextRand() - 0.5) * 20;
                double y = (row - (rows - 1) * 0.5) * 65 + (world.NextRand() - 0.5) * 18;
                string hull = (i % 5 == 0)
                    ? (team == 0 ? "patrol_frigate" : "raider_corvette")
                    : "interceptor";
                CombatEngine.SpawnShip(world, $"T{team}-{(hull == "interceptor" ? "Ftr" : "Cap")}-{i + 1}",
                    team, hull, x, y, heading, FleetOrder.Attack, isPlayer: team == 0 && i == 0);
            }
        }

        SpawnSide(0, team0Count);
        SpawnSide(1, team1Count);
        return world;
    }
}

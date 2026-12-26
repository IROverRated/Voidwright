# Voidwright · Prototypes P1–P7 (Galaxy Lab · Economy · Voyage · Combat · Autonomy · Campaign · Enterprise)

Double-click **Galaxy Lab.cmd** on Windows. The launcher builds the C# projects and opens Godot with six live modes in the top-left switcher:
- **Lab (P1)**: Galaxy generator (0.1–0.4) — wheel zoom, right-drag pan, left-click opens the right-hand **System Viewer** with an orbital diagram, habitable zone band, and body deposits. Configure shapes, presets, clusters, voids, travel routing (`prim`, `delaunay`, `hybrid`, `free`), max lane caps, resource abundance, overlays, or load/save JSON snapshots.
- **Obs (P2)**: Live headless-economy developer observatory — Play/Pause (`Space`), Step `+1`, `1×/4×/12×` speed, inject lane blockades, restore routes, or intercept loaded haulers while watching live NPC haulers, shortage alerts, scarcity prices, hauler decision histories, and real-time double-entry conservation checks.
- **Voyage (P3)**: First playable voyage — fly the *Kestrel Light Freighter* (`WASD` inertial thrust/turn, `E` dock, `J` jump at beacons, `M` Local Flight ↔ Galactic Map) inside the live competing NPC economy. Accept urgent shortage contracts, buy/sell physical cargo, refuel, refit cargo/thrusters/fuel tanks, and watch starved refineries resume production.
- **Combat (P4)**: Combat comparison sandbox — compare **Continuous Space + Strategic Zoom (Option C)** against **Instanced Arena (Option A)** on the Convoy Ambush or 45/120-ship fleet skirmishes. Wheel smoothly scales **Pilot View** ↔ **Tactical View** ↔ **Fleet View** (issue Attack/Escort/Retreat orders, call QRF reinforcements, switch ships, press `F` to snap back).
- **World (P5)**: Persistence & Autonomy observatory — watch the universe run autonomously without the player with a hard-capped active character roster, statistical populations, corporate CEOs & shareholdings, delegated patrol fleets clearing blockades, archived dead, delayed vacancy promotion, and live mid-crisis Save/Reload.
- **Campaign (P6 + P7)**: Unified Vertical Slice & Enterprise — stitches P1–P5 into one playable campaign with **Hand of Fate** opening dossiers, **Fog-of-War** market intel aging (`LIVE` / `STALE` / `UNEXPLORED`), seamless **Local Flight ↔ Galactic Map ↔ Live P4 Raider Encounters**, playable **Dynasty Succession**, full Campaign Save/Reload, and **P7 Enterprise** ownership (commission autonomous player freighters, construct modular mines/refineries/fuel depots with storage & production modules, and deploy delegated player patrol fleets)!

[Game design document](docs/GDD.md) · [Formatted copy](docs/GDD.html)

## From this folder in PowerShell

    .\voidwright.cmd test
    .\voidwright.cmd smoke
    .\voidwright.cmd viewer
    .\voidwright.cmd generate --preset frontier --systems 1000 --seed 12345 --out my-map.json
    .\voidwright.cmd topology --preset archipelago --systems 500
    .\voidwright.cmd inspect --input Reports/example.json
    .\voidwright.cmd simulate --scenario minimal --ticks 260 --disrupt-tick 80 --restore-tick 160 --trace true
    .\voidwright.cmd simulate --scenario frontier --ticks 300 --seed 42 --raid-tick 90
    .\voidwright.cmd combat --scenario convoy --mode continuous --seed 42
    .\voidwright.cmd autonomy --ticks 300 --cap 18 --crisis-tick 120
    .\voidwright.cmd campaign --seed 42 --ticks 120
    .\voidwright.cmd enterprise --seed 42 --ticks 180
    .\voidwright.cmd validate --shape spiral --routing delaunay --systems 100 --seeds 1000
    .\voidwright.cmd benchmark --module galaxy --systems 1000 --routing delaunay --runs 25 --out my-run.json
    .\voidwright.cmd benchmark --module economy --scenario frontier --ticks 300 --runs 25
    .\voidwright.cmd benchmark --module combat --ships 120 --ticks 600 --runs 5

The CLI and tests only require .NET 10. The viewer uses Godot 4.8 .NET. The local Windows setup uses ../../../Tools/dotnet-10.0.405 and ../../../Tools/Godot_v4.8-stable_mono_win64 with an offline NuGet feed in ../../../Tools/Voidwright-cache/profile/NuGet (and falls back to ../../Tools). If relocating the source separately, install the SDK and put Godot .NET on PATH as godot with its SDK packages available to NuGet. The launcher resolves relative output paths from this folder and overwrites the named output. Omit --out for JSON on standard output. Failures return nonzero.

## P2 · Headless Economy (`src/Economy/`)

Engine-independent C# economic simulation built directly on `Galaxy` maps:
- **Closed-loop double-entry conservation**: Integer credits conserve `InitialTotalCredits` across all firms and the `LaborPool` on every tick; physical mass balance reconciles every unit of `Ore`, `Metal`, `Fuel`, `RareOre`, `Electronics`, `HullParts`, and `Supplies` across stations, cargo holds, fuel tanks, extraction, recipes, consumption, and transit losses (`EconomyChecks.Reconcile`).
- **Reservations & dynamic pricing**: Stations publish timestamped buy/sell quotes that respond to stock fill and starvation/shortages. Haulers evaluate net margin after fuel, wages, upkeep, and deadhead legs, atomically locking pickup stock, destination capacity, and buyer cash escrow.
- **Disruptions, piracy & explainable automation**: Scheduled lane blockades force rerouting or explainable holding (`StatusReason` and `DecisionHistory`); raider interceptions destroy real cargo in transit and release destination escrow; low fuel triggers refueling trips or explicit `Stranded` diagnostics.
- **Scenarios**: `minimal` (exact P2 ore → refinery → metal → buyer cycle) and `frontier` (competing firms, multi-tier supply chains, and multiple haulers seeded on any generated Voidwright galaxy).

## Galaxy v3

- **Layouts & Regions**: Seed defaults to 42 (signed 32-bit), 500 systems (1–10000), spacing 12 (1–500), radius 1000 (100–100000), and 4 arms (1–12). Six shapes (`spiral`, `ellipse`, `barred`, `ring`, `irregular`, `clustered`) and eight presets (`classic`, `islands`, `rift`, `bar`, `halo`, `cloud`, `frontier`, `archipelago`). Independent seeded cluster and void regions overlay any shape.
- **Travel & Topology (0.3)**: Four routing modes — `prim` (legacy MST + 2nd-nearest), `delaunay` (sweep-line 2D Delaunay triangulation + MST + selective extra chords), `hybrid` (gate backbone + fast local intra-cluster links), and `free` (ranged jump network). Optional `MaxLaneLength` cap and `AllowDisconnected` flag. `Topology.Analyze` computes connected components, Tarjan bridges and chokepoints, dead ends, isolated systems, lane length stats, viable starts, and Brandes betweenness centrality.
- **Systems & Resources (0.4)**: Independent per-system streams generate deterministic names, single/binary/trinary stars across O/B/A/F/G/K/M/WD/NS/BH classes, non-overlapping orbital bodies (`molten`, `rocky`, `temperate`, `gas`, `ice`, `belt`, `rogue`) with temperature, atmosphere, water, habitability and moons. Seeded regional density fields combine with local geology and `ResourceAbundance` to produce complementary regional profiles of metals, hydrogen, rare minerals and organics without relocating stars.
- **Snapshots**: JSON is a v3 snapshot export with automatic v1 and v2 import support. No orbital motion, economic or civilisation simulation yet.

## Regression workflow

Tests is a dependency-free executable (128 tests). Run `test` after changes, then `validate` shapes/presets and `smoke` for Godot integration. Validate starts at `--seed`, reports the first failing seed and checks pairwise separation, bounds, IDs, orbital ordering, deposits, lane uniqueness, distance caps, reachability and same-runtime JSON replay. Repeat that seed with `generate`. The renderer uses the same `Galaxy` project as `Cli`.

`Reports` contains initial v1 runs for seeds 42–1041 per shape, a 100-star snapshot (`Reports/example.json`, verified for v1 migration) and Release timings. Benchmark uses five warmups and repeats one seed, comparing median, nearest-rank p95, current-thread managed allocations and raw samples on the same machine (excluding startup, validation, JSON and drawing).

## GitHub Actions

[Voidwright CI](https://github.com/IROverRated/Voidwright/actions/workflows/ci.yml) runs on pushes to `main` and pull requests. Use **Run workflow** to repeat a measurement manually. Two Windows runners isolate the headless Godot smoke test from the Release CLI and regression suite.

Each successful galaxy job runs the regression executable, checks 1,000 seeds per shape across all six shapes plus 500 seeds each for `delaunay`, `frontier` and `archipelago`, and measures spiral generation at 100, 1,000 and 10,000 systems with seed 42. Open the run summary for timings and allocations. Download **galaxy-results** within 30 days for validation reports and raw benchmark files.

# Performance: scaling the simulation to thousands of ships

Status: findings only. No restructure implemented yet.
Date: 2026-12-27. Base: `64e5e68` (production-cycle baseline merge).
All work described below is **uncommitted** on `main` (7 files modified).

## Question

Can the economy simulation scale to thousands of ships, or is there a
massive performance bottleneck?

## Answer

Yes, there is a massive bottleneck — but it is in **hauler dispatch**,
not in ship movement, production, mining, or pathfinding per se.
Every idle hauler independently re-scans the entire market every tick
(`sells × buys` pairs, with a path lookup per pair). Cost therefore
scales roughly as `haulers × stations²`, which is why doubling the
galaxy costs ~9–50× the time. Thousands of individual ships on the
current design would take minutes per 300 ticks.

## Measurements

`.\voidwright.cmd benchmark --module economy --seed 42` (300 ticks,
median of runs). "Before" = pre-population code (~24 stations at
100 systems, 1-per-6 satellite density). "After" = current uncommitted
state (~190 stations at 100 systems, every connected system populated).

| Systems | Before | After | Allocations (after) |
|---|---|---|---|
| 100 | 78 ms (3,849 ticks/s) | 220 ms (1,361 ticks/s) | 386 MB |
| 200 | 15.9 s (18.9 ticks/s) | 2.0 s (148 ticks/s) | 2.5 GB |
| 500 | >600 s (timed out) | 17 s (17.8 ticks/s) | ~50 GB* |

\* Allocation figure at 500 was measured before the last two dispatch
fixes; re-measure after any further work. The 100-system regression is
expected: the population pass put ~8× more stations in the galaxy.

Phase timers (temporary instrumentation, since removed) at 500 systems:
`StepHaulers` ≈ 99% of total time; production, demand, quotes and
miners each <1%. Within dispatch: ~131M pair evaluations per 300 ticks
before the last fixes, ~16M after.

## Root causes found (in order of impact)

1. **Per-hauler full-market rescan** — `Simulator.TryDispatchContract`
   iterates every sell quote × top buys per commodity, per idle hauler,
   per tick. Most dispatches find no profitable route, so the
   upper-bound prune never fires and the scan is pure cost.
2. **`AvailableCash()` inside the pair loop** — it rescans every
   station for every (sell, buy) pair.
3. **Quote index rebuilt per hauler** — `GroupBy`/`ToDictionary` over
   all quotes, once per idle hauler per tick.
4. **Pathfinding** — one Dijkstra per (sell, buy) system pair on the
   first dispatch of a tick; adjacency graph rebuilt per source.
5. **`GetReserve` linear scan** — `FirstOrDefault` over all reserves
   (systems × commodities), called per miner per commodity per tick.

## Fixes already applied (uncommitted)

- `Simulator.cs`: firm cash snapshotted once per dispatch; quote index
  built once per tick in `StepHaulers`; one quote per
  (commodity, system) (cheapest sell / dearest buy); straight-line
  distance lower-bound prune before Dijkstra; buy scan capped at top-4
  by price; max-buy prefilter per sell; dispatch batch capped at
  16/tick.
- `Pathfinding.cs` / `Models.cs`: per-tick `PathCache` (one Dijkstra
  per (from, to) pair per tick) and per-tick `AdjacencyCache`.
- `Reserves.cs` / `Models.cs`: `ReserveIndex` dictionary for O(1)
  reserve lookup. `WorldSave.cs`: index rebuilt on load (this caught
  a save/reload determinism regression in testing).
- `Simulator.cs`: per-tick `refiningBySystem` set for miner dispatch
  instead of rescanning all stations per miner per commodity.

All 145 tests pass after these changes.

## Potential fixes (not implemented)

### 1. Candidate contracts once per tick (recommended next slice)

Compute the market-matching pass **once per tick** into a ranked list
of candidate contracts (sell, buy, leg2 route, qty, margin), then
assign idle haulers to candidates, computing only the hauler-specific
leg1 (pickup route from the hauler's current system, already cached).
This changes dispatch from `O(haulers × pairs)` to `O(pairs)` per tick.
Preserves per-hauler fuel/cash checks at assignment time; reservations
still lock atomically. Risk: subtle behaviour change in which hauler
gets which contract — cover with the existing determinism/replay
tests plus a new test asserting deliveries still occur on
multi-seed frontier sweeps.

### 2. Fleet aggregates for large counts — IMPLEMENTED (bounded)

`HaulerPool` aggregates idle, uncontracted haulers of one firm by
(owner, home system, ship template): count + aggregate fuel, one
aggregate wage transfer and one dispatch attempt per pool per tick.
A ship materializes into an individual `Hauler` only when it takes a
contract. Triggered by `FrontierEconomy(map, individualHaulerCap)`:
default cap 80 keeps all haulers individual (benchmarks unchanged);
below-cap excess is pooled. Pool fuel is counted in
`EconomyChecks.Reconcile`; pools serialize with the world and are
restored in `WorldSave.Load` (additive field, no version bump).
Pooled ships are not rendered by the viewer. 153 tests pass.

### 3. Staggered / event-driven dispatch — IMPLEMENTED (rotation)

The 16/tick dispatch budget now rotates: the hauler iteration start
advances by the batch size each tick (`Tick * 16 % haulerCount`), so
every hauler gets first crack at candidates in turn instead of the
lowest Ids monopolizing the cap. Deterministic (pure function of
Tick and hauler count). Dispatch still only runs when candidates
exist. Benchmarks within noise of baseline; rotation test pins
>16 distinct dispatched haulers over 20 ticks at 40 haulers.

### 4. Spatial / commodity indexing — IMPLEMENTED

`Pricing.RefreshQuotes` now builds `EconomyWorld.QuoteIndex`
(`QuoteIndexData`: cheapest sell / dearest buy per (commodity,
system), buys price-sorted per commodity) once per refresh;
`StepHaulers` reads it directly. `[JsonIgnore]` runtime cache,
rebuilt before every dispatch read. Test pins index equality
against brute-force recomputation. Benchmarks within noise — the
rebuild was not dominant at current sizes.

### 5. Path cache persistence across ticks

`PathCache` is cleared every `Step`. Routes only change when
disruptions change; keying the cache by a disruption version counter
would let unchanged routes survive ticks. Minor win once dispatch
is O(pairs) — do not do this first.

## Non-issues (checked)

- **Production / miners / quotes**: linear in stations; <1% of time.
- **Viewer**: hauler visuals only update for the viewed system
  (`Atlas.UpdateHaulerVisuals` filters by `CurrentSystemId`).
- **AutonomyEngine `HardCap`**: caps active *characters*, not ships.
- **Ledger growth**: `MoneyLedger` is capped at 1000 entries;
  `DecisionHistory` capped at 24 per ship.

## Constraints for any fix

- Conservation must hold: `EconomyChecks.Reconcile` runs every tick
  in tests; no fix may create stock or money without a source.
- Determinism: same seed → same world. Any batching/capping must be
  order-stable (Id order, not hash order).
- No `src/Galaxy/` placement-stream changes; population work lives
  in `src/Economy/Scenarios.cs` only.
- Save format: `ReserveIndex`/`PathCache`/`AdjacencyCache` are
  `[JsonIgnore]` runtime caches; any new cache must be rebuilt on
  `WorldSave.Load` (see the `ReserveIndex` fix above).
- Player-only dev cheats must never leak into NPC/sim paths.

## Verification commands

```powershell
.\voidwright.cmd test
.\voidwright.cmd benchmark --module economy --systems 100 --seed 42 --runs 5
.\voidwright.cmd benchmark --module economy --systems 200 --seed 42 --runs 3
.\voidwright.cmd benchmark --module economy --systems 500 --seed 42 --runs 3
.\voidwright.cmd validate --shape spiral --systems 100 --seeds 1000
.\voidwright.cmd validate --shape ellipse --systems 100 --seeds 1000
.\voidwright.cmd smoke
```

Report median, p95, ticks/sec and allocations before/after on the
same host, without concurrent benchmarks or heavy builds.

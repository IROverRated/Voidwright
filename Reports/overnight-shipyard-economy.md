# Overnight Shipyard Economy — Summary

Branch: `task/shipyard-economy-loop` (from `main` @ 16d3220).
Phases committed in order: Phase 1 (f94ec39), Phase 2 (1e1366e),
Phase 3 (4470935), Phase 4 (this commit).

## Phase 1 — >80-ship delivery collapse

Root cause (reproduced: 200/200 → 8 deliveries, 500/400 → 6):
unconditional idle refuel-to-full bankrupted logistics firms on
tick 1 (200 haulers × ~400cr >> 18,000cr capital), and dispatch
affordability ignored cash already committed to unpicked contracts,
so firms over-committed and cancelled. Idle haulers also burned
wages while earning nothing.

Fix: refuel only on low-fuel/fuel-blocked paths (nearest-first depot
scan), wages only while busy, incremental `PendingPickupCash` so
`AvailableCash` is O(1) and dispatch cannot over-commit, per-tick
`ReservedCashByFirm` cache. No hauler-by-pair scan reintroduced.

| Benchmark (300 ticks, runs 3) | Before | After |
|---|---|---|
| 200 systems / 200 haulers | 8 deliveries, 613ms median | **140 deliveries, 666ms** |
| 500 systems / 400 haulers | 6 deliveries, 2369ms median | **22 deliveries, 2258ms** |

## Phase 2 — Closed shipyard loop

Shipyard stations build haulers from physical HullParts (2),
Electronics (1), Metal (2), Fuel (40) plus 400cr to the LaborPool;
consumed parts are booked to `ConsumedByRecipe`, fuel is transferred
stock→ship, so `EconomyChecks.Reconcile` stays exact. Deterministic
hash-based raider attrition (opt-in `--attrition-rate`) destroys
haulers, moves cargo/fuel to `DestroyedInTransit`, releases
reservations, and raises replacement demand. `WorldSave` round-trips
shipyard counters/demand.

## Phase 3 — Telemetry

`EconomyReporting.BuildReport` now emits a `Shipyard` block
(ShipsBuilt, ShipsDestroyed, ActiveHaulers, ActiveMiners,
ShipyardCycles, demand, attrition rate) and `Totals`
(OreExtracted, MetalSmelted, HullPartsProduced, ElectronicsProduced,
TotalDeliveries). Verified on a 2,000-tick frontier run.

## Phase 4 — Headless playtest & tuning (2 iterations)

100 systems, 2,000 ticks, `--trace true`, `--attrition-rate 0.0002`.
Iteration 1 (attrition on haulers + miners): destroyed 33–35, built
4–6, demand backlog 27–31 — miner losses created demand the
hauler-only shipyard could never fulfil. Iteration 2 (attrition
haulers only, shipyard buy demands added): backlog 2–5.

| Seed | Built | Destroyed | Active haulers | Deliveries | Ore | Metal | HullParts | Electronics | Money/Inv conserved |
|---|---|---|---|---|---|---|---|---|---|
| 42 | 2 | 4 | 10 | 162 | 20,553 | 5,740 | 504 | 1,064 | true / true |
| 101 | 6 | 6 | 12 | 212 | 16,057 | 4,926 | 1,478 | 566 | true / true |
| 777 | 11 | 11 | 12 | 274 | 15,780 | 4,660 | 958 | 1,232 | true / true |

Final numbers use dispatch batch cap 24 (raised from 16 after review:
500/400 deliveries 22 → 42 at +12% median time vs baseline;
200/200 deliveries 140 → 150). Captured runs are in
`Reports/evidence/` (benchmarks, 3-seed JSON, determinism check,
test/smoke output, git log/branch/diff).

Failure-mode checks: no bankrupt firms on any seed; LaborPool
13–88cr (no runaway pooling); deliveries 162–274 (no collapse);
shipyard demand backlog small and draining. Full chain live on all
seeds: Ore → Metal → HullParts/Electronics → ships built → ships
lost → replacements.

## Verification

- `.\voidwright.cmd test` — 165 tests passed, 0 warnings/errors.
- `.\voidwright.cmd smoke` — `Atlas OK` (one pre-existing Viewer
  CS8602 warning in untouched `src/Viewer`).
- Scope: only `src/Economy/`, `src/Cli/`, `src/Persistence/`,
  `tests/Tests/` modified.

## Remaining open issues

1. Shipyard builds are occasionally input-starved (demand backlog
   2–5 at end of run); a second shipyard or larger buy targets may
   help, but was out of the 3-iteration tuning budget.
2. Attrition is hauler-only by design; miner attrition would need
   miner construction at shipyards.
3. Shipyard demand consumption (1 unit / 20 ticks) slightly eats
   construction inputs; acceptable but worth revisiting if build
   rates are raised.

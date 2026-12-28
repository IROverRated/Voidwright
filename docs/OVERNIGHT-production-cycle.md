# Overnight Goal: Production Cycle Baseline

Worktree: `../Voidwright-production-cycle` (branch `task/production-cycle`)
Base: `65bb7cc` (density scaling). Owner-approved design, 2026-12-27.
This is a **sim-only** baseline. No viewer changes. Builders are
explicitly postponed (see Deferred).

## Governing principle (owner-approved, 2026-12-27)

> **Nothing spawns from nothing — every ware sold was produced from
> real inputs, and every purchase is consumed.**

Nothing is spawned randomly. Everything in the economy must be
**mined, manufactured, or built**:

- Mined: ore/gases drawn from finite, regenerating belt/field
  reserves — never conjured by an input-less rule.
- Manufactured: every production rule consumes real inputs and
  produces real outputs; missing inputs pause production cleanly.
- Built: ships, stations, and modules are assembled from components
  (builders themselves are deferred, but the input accounting is not).
- Traded: haulers move real stock between real stations; every
  purchase debits the buyer and credits the seller, and the goods
  physically leave one inventory and enter another.

Any code path that creates stock without a corresponding source
(mining, manufacturing, or a transfer) is a bug, not a shortcut.

## Adaptation, not emulation (owner-approved, 2026-12-27)

`docs/RESEARCH-x4-economy.md` is a study of *how X4 does it* —
borrow the mechanisms, do not make X4 2.0. X4-specific content is
out of scope unless it earns its place in Voidwright's own terms:

- **Borrow:** finite regenerating reserves, input-consuming recipes
  with cycle times, storage sized by hours of flow, stock-driven
  prices inside a min/max band, station-assigned miners, data-driven
  wares/recipes (add a row, not code), visible "why is this paused?"
  states.
- **Do not import:** X4's ware list, factions/races, race-specific
  food chains, habitation/workforce simulation, ship classes,
  blueprints, or balance numbers. Voidwright keeps its own wares
  (Ore, Fuel, Metal, HullParts, Electronics, ...), its own factions,
  and its own dials.
- **Adapt:** where Voidwright already has a mechanism (hauler
  contracts, `ProductionRule`, `AutonomyEngine`), extend it — do not
  replace it with an X4-shaped parallel system.

## Design (owner-approved)

- **Asteroid fields are finite but slowly regenerate.** Ore lives in
  belt bodies (`OrbitalBody.Kind == "belt"`). Extraction draws down a
  per-belt reserve; reserves regrow slowly so the galaxy never runs
  dry. Yield scales with remaining reserve.
- **Main base stations** do everything: refining, commerce, trade,
  docking. **Sub-stations** are built in the same system:
  - Refineries: raw Ore -> Metal.
  - Factories: Metal -> HullParts / Electronics.
- **Haulers** transport goods between stations (existing contract
  system; extend, don't replace).
- **Miners** mine ore from asteroid belts and deliver it to
  refineries/stations with refining modules. Miners are a new
  hauler-like entity type, not a station rule.
- **Builders: POSTPONED.** No NPC construction this round. Player
  `EnterpriseActions.BuildStation` stays as-is.

## Current state (measured, do not re-derive)

- `Simulator.StepProduction` runs `ProductionRule`s per station.
  Input-less rules are `isExtraction` and conjure output from nothing
  (tracked in `world.Inventory.Extracted`). No finite pool, no miners.
- `Hauler` + `TradeContract` (Route/RouteStep/LegProgress) already
  move goods between stations with escrow/reservations.
- `Scenarios.FrontierEconomy` seeds 7 core stations + satellites
  (~1/6 systems) and haulers (~1/10 systems).
- `AutonomyEngine` invests logistics firms in new haulers (cap 8/firm).

## Revised implementation plan (owner-reviewed, 2026-12-27)

Ground truth from the code: `ProductionRule` (inputs/outputs/cycle/
wage), stock-driven `Pricing`, hauler contracts with reservations,
and `EconomyChecks.Reconcile` (mass-balance every tick) already
exist. `Scenarios` already seeds mine/refinery/factory/fuel_depot/
buyer roles. The real gaps are: (a) input-less extraction conjures,
(b) no reserve state, (c) no Miner entity, (d) recipes are inline
anonymous objects, not data. Build in this order; each phase is
independently testable and shippable.

### Phase A — Reserves + extraction draws (the mantra, enforced)

- **Reserves live in `EconomyWorld`, not in `Galaxy`.** Do NOT touch
  `Generator`/`Catalog`/`Checks` or placement streams. At scenario
  build, derive a mutable `ReserveState` per (system, commodity)
  deterministically from existing data: belt `BodyDeposits.Metals`
  -> Ore, gas `BodyDeposits.Hydrogen` -> Fuel, rare deposits ->
  RareOre, organics -> Supplies; fall back to `SystemResources` /
  `StarSystem.Ore` when a system has no bodies (MinimalCycle).
- `ProductionRule` gains an optional extraction descriptor
  (`SourceCommodity`, reserve key, yield scaling). `StepProduction`
  draws from the reserve, scales output by reserve fraction, and
  pauses cleanly (`Status = "Paused: Reserve depleted"`) at zero.
  `Extracted` ledger counts only actually-drawn output, so
  `Reconcile` still passes. Regeneration: slow fixed rate per tick,
  capped at max reserve.
- Tests: reserve depletes under extraction, regrows, never exceeds
  max, never negative; exhausted belt pauses; rich belt out-produces
  poor; deterministic replay (same seed -> same reserve trace).

### Phase B — Data-driven recipe registry (X4 lesson, adapted)

- Add a static `Recipes` table (name, inputs, outputs, ticks, wage,
  kind: Extraction/Manufacturing). `Scenarios` reference recipes by
  name instead of inline `ProductionRule` literals. Adding a ware or
  recipe later = adding a row, not code. Keep `ProductionRule` as
  the runtime instance; the registry is the definition.
- `CommodityCatalog` gains explicit Min/Average/Max price band
  fields (data, not switch-case magic numbers). `Pricing` reads the
  band; behaviour unchanged. Test: price moves monotonically with
  fill inside the band.
- Workforce/habitation: **skip entirely** — X4-specific, no
  Voidwright equivalent. `OperatingWage` -> LaborPool already covers
  the labour flow.

### Phase C — Miner entity (local-system loop first)

- New `Miner` class (Hauler is sealed; do not fork it). First slice
  is **intra-system only**: station -> belt -> station, no lane
  travel. States: Idle / ToBelt / Loading / ToStation / Unloading.
  Extract the leg/fuel advance from `Simulator.AdvanceAlongRoute`
  into a shared `ShipTravel` helper used by both Hauler and Miner
  (bounded refactor; existing hauler tests are the safety net).
- A miner loads only from a belt reserve in its own system and
  delivers only to a station in that system with a refining rule
  consuming the commodity. Loading draws the reserve (same path as
  Phase A); unloading adds to station stock via the normal
  reservation-free local path, counted in the ledger.
- Tests: miner loads only from belts, delivers only to refining
  stations, reserve draw reconciles, deterministic.

### Phase D — Sub-stations + hauler routing (mostly verification)

- Refineries/factories already exist as `Role` strings with real
  rules. Make them first-class via the Phase B registry and
  co-locate the chain in scenarios: refinery in the mine's system,
  factory in the refinery's system, so the local loop is visible
  before haulers even move. Player commissioning only; NPC
  builders deferred.
- Hauler routing to sub-stations: existing `TryDispatchContract`
  already matches sell/buy quotes station-to-station, and buy
  quotes are generated from recipe inputs. Verify with tests
  (Ore mine->refinery, Metal refinery->factory); add code only if
  a gap is found.
- Tests: refinery converts Ore+Fuel -> Metal; factory converts
  Metal -> HullParts/Electronics; missing input pauses cleanly;
  hauler delivers between sub-stations.

### Stop conditions (unchanged)

Stop and report (do not improvise) if a conservation check fails
that cannot be traced to this change, `validate` fails on a seed
that passed on base, or a work item needs a viewer change.

## Hard constraints

- No changes to `src/Viewer/`, `src/Galaxy/Generator.cs` placement
  streams, `Settings`/`Star`/`Lane` contracts, or save format
  (`Map.CurrentVersion` stays 3; `Gate[]` stays optional).
- No new external dependencies. Pure C# on .NET 10.
- Every change must keep `.\voidwright.cmd test` green and
  `.\voidwright.cmd validate --shape spiral --systems 100 --seeds 1000`
  + `--shape ellipse` passing. Report failing seed/settings if any.
- Do not commit to `main`. Commit on `task/production-cycle` only.
  Do not push without owner approval.

## Deferred (do not build)

- **Station/ship population density** — separate follow-up task,
  not part of this production-cycle baseline. Current dials
  (stations ~1/6 systems, haulers ~1/10 systems cap 60) landed in
  `65bb7cc`; any re-tuning, shortage/scarcity mechanics, or
  AutonomyEngine investment changes get their own branch, tests,
  and review so conservation failures can be attributed cleanly.
- Builders / NPC construction decisions (needs AI decision-making first).
- Pirate faction (superseded).
- Viewer rendering of miners/sub-stations.
- Gate blockades (gates now have IDs; blockades are a follow-up).

## Stop conditions

Stop and report (do not improvise) if: a conservation check fails
that cannot be traced to this change, `validate` fails on a seed that
passed on base, or a work item needs a viewer change. Otherwise run
to completion and return: branch, commits, files touched, test
evidence, and what remains.

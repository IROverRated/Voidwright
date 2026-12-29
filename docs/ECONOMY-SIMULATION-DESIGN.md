# Economy Simulation — Completed Slices 2–29

Status: completed through Slice 29 (grand X4 × Starsector end-to-end
integration test and docs finalization). Branch:
`task/full-economy-sim`.
Scope: `src/Economy/`, `src/Combat/`, `src/Cli/`, `src/Viewer/`,
`src/Persistence/`, `tests/Tests/`.
Guardrails (non-negotiable): exact conservation via
`EconomyChecks.Reconcile` every tick; determinism (identical seed +
settings → identical replays); `.\voidwright.cmd test` after every
change; commit only with all tests passing, 0 warnings/errors.

## Where we are (Slice 1, shipped `f01aae2`)

- Endogenous `Station.Population`: grows when Supplies+Fuel stocked,
  shrinks only when both are empty; colonies only (stations with demands).
- Civic spending from the LaborPool is weighted by station population.
- Insolvency: 50 consecutive ticks at 0 credits → production pauses,
  quotes withdrawn, haulers lay up; cash clears insolvency.

## Completed slices

### Slice 2 — Firm expansion and recovery (`b7dc145`)

Firms with surplus cash build new stations (deterministic site selection,
physical inputs plus a cash payment to the LaborPool — no free stations).
Bankrupt firms with no cash for 200 ticks are auctioned to the
highest-cash firm of the same kind, or bailed out by the LaborPool when
no buyer exists. Counters: `Expansions`, `Auctions`, `Bailouts`.

### Slice 3 — Government procurement (`c74a088`)

A civic budget posts periodic buy orders for Fuel/Supplies/Metal at a
premium over market through the same contract/reservation machinery as
normal trades (no special-case payment path), creating demand shocks
haulers compete for. Telemetry: `ProcurementOrdersIssued`,
`ProcurementDeliveries`, `ProcurementUnitsDelivered`,
`ProcurementCreditsSpent`.

### Slice 4 — Factions and diplomacy (`a97baf7`)

Firms belong to factions; factions set tariffs and embargoes that modify
quote prices between faction-owned stations. Embargoes measurably reduce
cross-faction deliveries; lifting them restores them. Save round-trip
preserves factions and relations.

### Slice 5 — Dynamic diplomacy and trade wars (`80dab93`)

Relations evolve over time (standing, tariffs, embargoes) and can drive
trade wars, rather than being static configuration.

### Slice 6 — Patrols and piracy (`0a70c5f`)

Faction patrols, shipyard warships and piracy pressure: haulers can be
intercepted at a rate set by `EconomyWorld.PiracyRate`, and patrols
prevent raids. Telemetry: `PatrolsBuilt`, `PatrolsLost`,
`RaidsPrevented`, `PiracyIncidents`.

### Slice 7 — Flux, shields and venting (`dd63642`)

Soft/hard flux, shield toggle, active venting and overload for combat
ships, feeding the economy-combat loop.

### Slice 8 — Patrol replacement and repair loop (`cb039b8`)

Lost patrols raise replacement demand fulfilled by shipyards; damaged
ships are repaired through conserved economy inputs.

### Slice 9 — Viewer telemetry (`324653b`)

Flux HUD, faction overlays, patrol markers and observatory telemetry in
the Godot viewer.

### Slice 10 — Combat readiness, supplies recovery, salvage (`babf70b`)

Combat readiness, supplies-based recovery, and conserved post-battle
salvage (`TotalSalvageUnitsRecovered`, `Inventory.Salvaged`).

### Slice 11 — Player standing, tariffs and commissions (`189c02d`)

Player faction standing, tariff handling and commissions.

### Slice 12 — Modular station upgrades (`67e08cd`)

X4-style modular station upgrades (e.g. storage/production modules)
built through conserved inputs. Counter: `StationModulesBuilt`.

### Slice 13 — Dynamic galaxy events and crisis chains (`dc38952`)

`EnableGalaxyEvents` gates dynamic galaxy events and crisis chains
(`GalaxyEventsTriggered`, `ActiveGalaxyEvents`), surfaced in reporting
under `GalaxyEvents`.

### Slice 14 — Damage types and armor reduction (`385c6d6`)

Starsector-style damage types with armor reduction.

### Slice 15 — Ship systems (`aea836d`)

Starsector ship systems: BurnDrive, FortressShield, PhaseCloak and
FlareLauncher.

### Slice 16 — Player escort fleet (`40ca5b7`)

Player escort fleet and shipyard purchase.

### Slice 17 — Price history and trade advisor (`8205e8e`)

Rolling galaxy-wide price history (`PriceHistory`, sampled every 20
ticks) and a deterministic trade-route profit advisor
(`TopTradeOpportunities` in reports).

### Slice 18 — Faction sovereignty (`bb87a5a`)

Faction territory sovereignty and border expansion: expansions can claim
unclaimed systems (`SystemsClaimed`), and territory counts are reported
per faction.

### Slice 19 — Officer skills and captain combat XP (`4fd9a42`)

Officer skills and captain combat XP.

## Slice 20 — CLI flags, docs & full verification

`simulate` accepts `--piracy <0..1>` (sets `world.PiracyRate`) and
`--events <true|false>` (sets `world.EnableGalaxyEvents`), validated
with nonzero exit and a stderr diagnostic on invalid values. This
document summarizes Slices 2–19 as completed. Verification: full test
suite, smoke (`Atlas OK`), and a combined 2,000-tick
`--piracy 0.05 --events true` frontier run exercising expansions,
recoveries, procurement, diplomacy, patrols/piracy and galaxy events
together under exact conservation.

### Slice 21 — Smart patrol hotspot routing (`a8ae576`)

Patrols pick targets by priority: active disruption adjacent to the
current system, then a recent (≤120-tick) piracy hotspot via a safe
path, then the busiest adjacent lane by `LaneTransitLog` traffic in
the last 100 ticks, with a deterministic hash fallback. Combined
stress test exercises patrols, piracy and trade together.

### Slice 22 — Starsector hull mods (`4ba3089`)

`HullModCatalog` (hardened shields, heavy armor, flux distributor,
auxiliary thrusters, expanded cargo holds) installed dockside for
conserved commodity + credit costs, max 3 per ship, with combat
stat effects and campaign save round-trip.

### Slice 23 — X4 auto-trader standing orders (`b6737d9`)

Haulers accept standing orders: `HomeSystemId` + `MaxJumpRange`
restrict dispatch radius and `AllowedCommodities` whitelists loads.
`NetProfitEarned` accumulates exactly on dropoff; `ConfigureFreighterOrder`
validates ownership, clamps range, deduplicates and logs a
`freighter_order` event. All fields survive save round-trip.

### Slice 24 — Tactical fleet orders & weapon-role AI (`c3a258f`)

`FleetOrder.Flank` orbits a target tangentially at ~70% weapon range;
`FleetOrder.Intercept` prioritises the lightest hull. Weapon-role AI
assigns turrets by role (e.g. missile/PD vs capital) when selecting
targets.

### Slice 25 — Viewer campaign HUD & galaxy event badges (`b23ccee`)

Campaign HUD shows combat readiness, escorts, hull-mod count, combat
XP/skills and commission faction; active galaxy events render as
pulsing map badges (BOOM/PIRATES/FAIR/STRIKE) with an events line in
the telemetry panel.

### Slice 26 — Warning cleanup, docs refresh & verification (`86775fb`)

Fixed the CS8629 nullable warning in the test suite, refreshed this
document for Slices 21–25, and re-verified with the full test suite,
smoke (`Atlas OK`), 2,000-seed validation and benchmarks.

### Slice 27 — Corporate leaderboard & colony rationing (`e39ba73`)

`ComputeFirmLeaderboard` values each firm as cash + stock at base
price + 800 per owned station, ranked by NetWorth then FirmId, and
exposed as the top-5 `CorporateLeaderboard` in reports. Colony
stations (those with demands) set `RationingActive` every tick when
Supplies or Fuel stock is zero, clearing on resupply; the flag
round-trips through `WorldSave` and is counted as `RationingStations`.

### Slice 28 — Fragmentation PD missile interception (`7663020`)

Fragmentation point-defence turrets auto-intercept incoming missiles
(`MissilesIntercepted` counter); ships without PD take the full hit.

### Slice 29 — Grand X4 × Starsector end-to-end integration test

One deterministic test (`TestGrandX4StarsectorIntegration` in
`tests/Tests/Program.cs`) exercises the full stack together: a
`frontier` world (seed 42, `PiracyRate = 0.05`,
`EnableGalaxyEvents = true`, player enabled) stepped 200 ticks with
`EconomyChecks.Reconcile` every tick; docking at a stocked faction
station, building standing to >= 25, accepting a commission
(`AcceptCommission`), installing a hull mod (`InstallHullMod`) and
buying an escort (`BuyEscortShip`) with `Reconcile` after each action;
100 further ticks paying a commission stipend
(`TotalStipendsReceived > 0`); a combat encounter with the flagship
applying `InstalledHullMods` and captain `Skills`, `SpawnPlayerEscorts`
and 2 enemy raiders, stepped to completion (or 300 ticks) and applied
via `ApplyOutcomeToEconomy` — verifying CR decay, XP award, salvage
conservation and `RecoverPlayerReadiness` with Supplies; then a
`WorldSave` save/reload with 50 further ticks on both worlds asserting
identical deterministic continuation and `Reconcile`. Verification:
254 tests passed, smoke `Atlas OK`, 0 warnings/errors.

## Explicitly deferred

- Loans, tax, insurance, asset auctions beyond Slice 2's simple version.
- Player-facing economy UI beyond the Slice 9 viewer telemetry.
- Price discovery beyond the current band/starved model.

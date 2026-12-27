# System-Scale Implementation Plan

Design source: `docs/SYSTEM-SCALE-SCOPE.md` (decisions 2026-12-27: 14,000-unit
systems, timed jump with a vulnerable window).

## Current state (measured from code, 2026-12-27)

`src/Viewer/Atlas.cs` local flight uses screen pixels, not world units:

- `LocalStationPos`: stations at `128 + idx*54` px from centre.
- `LocalBeaconPos`: jump beacons at `238` px from centre.
- Ship clamped to `290` px; dock radius `60` px; jump radius `46` px.
- Max speed `CruiseSpeed * 3.2` (~176 u/s). Gate-to-station ≈ 110 px ≈ <1 s.

So a system fits on one screen with no interior — the "diagram" feel.

## Phase 1 — feel slice (this change, viewer only)

Goal: make gate-to-station flight perceivable (≥20 s at cruise) without
touching the generator, `Settings`/`Star`/`Lane`, or economy rules.

1. **Local world units in `Atlas.cs` only.** New dials at the top of the file:
   `SystemRadius = 7000`, gate ring at 7000, station ring 3800–5200,
   dock radius 200, jump radius 160, cruise base 120 u/s.
   `LocalStationPos` / `LocalBeaconPos` return world-unit positions.
   Rendering converts with `SysScale` (fit 15,000-unit diameter to the
   viewport, scaled by `zoom / SystemZoomThreshold`).
2. **Timed vulnerable jump.** `J` / clicking a gate starts a 3.0 s jump
   (`JumpDurationSeconds` dial): flight and docking are locked, the ship
   is drawn with a vulnerable indicator, and `PlayerActions.JumpToSystem`
   (fuel/lane/blockade validation) runs only on completion. Fuel is
   deducted at completion, not initiation.
3. **Galaxy layer = flows only.** Individual hauler/fleet dots are no
   longer drawn at galaxy/sector zoom. Lanes remain the strategic view.
4. **Remote system is intel-only.** The docked station-services panel is
   hidden when viewing a system the player is not in.

Out of scope for Phase 1 (deferred, in order): NPC ships inside the
active system (freighters/patrols/pirates on gate loops), lane traffic
aggregation for flow-ribbon thickness/colour, planet/belt rendering in
world units, jump-duration tuning against play, generator changes.

Status (owner decisions): jump-duration tuning DONE — keep
`JumpDurationSeconds = 3.0f` / `JumpTransitSeconds = 4.0f` as-is.
Pirates SUPERSEDED pending a dedicated Pirate faction effort.
Lane traffic aggregation DONE (hauler route counts per lane).
Generator changes: next, under review.

## Phase 2 — real ships, in-system only (implemented, viewer only)

The economy already simulates real haulers; the viewer just rendered
them as galaxy dots interpolating between stars, ignoring gates.
Phase 2 renders the *existing* entities in the system layer only:

- **Haulers** (`EconomyWorld.Haulers`): real `TradeContract` (source /
dest station, commodity, quantity, escrow, reservations), owner firm,
  fuel, wages, `LegProgress`/`RouteStep`. Rendered only when
  `CurrentSystemId == viewSysId`, positioned gate <-> station by leg
  phase. Player-owned freighters (Enterprise) render identically,
  mint-coloured. Presentation only — no sim change.
- **Delegated fleets** (`AutonomyWorld.DelegatedFleets`): real patrol /
  escort / responding fleets with `CurrentSystemId`, `HomeSystemId`,
  `Policy`. Rendered as a patrol group orbiting station <-> gate in
  their current system.
- **Pirates: SUPERSEDED (owner decision).** No pirate model exists yet;
  inventing one purely for visuals would be decorative. Pirates arrive
  only with a proper Pirate faction effort, not before.
- Galaxy/sector zoom stays flows-only (Phase 1). No new sim state,
  no generator change, no save-format change.

## Verification

- `.\voidwright.cmd test` (regression suite)
- `.\voidwright.cmd smoke` (must print `Atlas OK`)
- Manual: undock, fly station → gate (expect ~25–40 s at cruise),
  jump (expect 3 s vulnerable window), dock in the new system.

# Economy Simulation — Design for the Next 3 Slices

Status: draft, 2026-12-28. Branch: `task/full-economy-sim`.
Scope: `src/Economy/`, `src/Cli/`, `src/Persistence/`, `tests/Tests/` only.
Guardrails (non-negotiable): exact conservation via `EconomyChecks.Reconcile`
every tick; determinism (identical seed + settings → identical replays);
`.\voidwright.cmd test` after every change; commit only with all tests
passing, 0 warnings/errors.

## Where we are (slice 1, shipped `f01aae2`)

- Endogenous `Station.Population`: grows when Supplies+Fuel stocked,
  shrinks only when both are empty; colonies only (stations with demands).
- Civic spending from the LaborPool is weighted by station population.
- Insolvency: 50 consecutive ticks at 0 credits → production pauses,
  quotes withdrawn, haulers lay up; cash clears insolvency.

## Playtest findings that shape these slices

1. **Insolvency is real but one-way.** Mining firms go bankrupt in normal
   2,000-tick runs (they earn little vs wage bills) and never recover:
   civic spending only reaches firms owning demand stations. Slice 2 must
   give bankrupt firms a recovery path (asset auction / LaborPool bailout).
2. **Population is alive but modest** (max 10–73 across seeds). It is a
   signal, not yet a driver: demand consumption does not scale with it.
3. **Mining is unprofitable at current prices.** Ore sell prices vs miner
   wages do not cover costs. This is a tuning question, not a bug — do not
   "fix" it by weakening insolvency.

## Slice 2 — Firm expansion and recovery

Minimal playable slice: firms with surplus cash build new stations; firms
that go bankrupt can be bought out / bailed out.

- **Expansion trigger:** firm cash > 3× its starting capital and it owns
  fewer stations than a kind-specific cap. Deterministic site selection
  (hash of firm id + tick) among unpopulated systems in the largest
  connected component.
- **Cost:** construction consumes physical inputs (Metal, HullParts) from
  the firm's stations plus a cash payment to the LaborPool — conservation
  exact, no free stations.
- **Recovery:** a bankrupt firm with no cash for 200 ticks is auctioned:
  its stations transfer to the highest-cash firm of the same kind, which
  pays a fraction of the station's stock value. If no buyer exists, the
  LaborPool bails it out with a small grant (visible in the log).
- **Acceptance:** a 2,000-tick run shows at least one expansion and one
  recovery (or auction) across seeds 42/101/777; conservation exact;
  `WorldSave` round-trip clean.

## Slice 3 — Government procurement

- A civic firm budget (LaborPool share) posts periodic buy orders for
  Fuel/Supplies/Metal at a premium over market, creating demand shocks
  that haulers compete for.
- Procurement orders use the same contract/reservation machinery as
  normal trades (no special-case payment path).
- **Acceptance:** procurement deliveries appear in telemetry; a
  disruption scenario shows procurement outbidding normal demand;
  conservation exact.

## Slice 4 — Factions and diplomacy (deferred until firms have lifecycle)

- Only after slices 2–3: firms belong to factions; factions set trade
  tariffs / embargoes that modify quote prices between faction-owned
  stations. No `Faction` type exists today; do not build diplomacy on
  firms that cannot expand, die, or recover.
- **Acceptance:** an embargo measurably reduces cross-faction deliveries
  in a headless run; lifting it restores them.

## Explicitly deferred

- Loans, tax, insurance, asset auctions beyond slice 2's simple version.
- Player-facing economy UI (Viewer) — headless telemetry first.
- Price discovery beyond the current band/starved model.

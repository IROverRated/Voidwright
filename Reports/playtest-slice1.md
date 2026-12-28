# Playtest — Slice 1 (population + insolvency)

Date: 2026-12-28. Branch: `task/full-economy-sim`.
Method: headless `simulate --scenario frontier --systems 100 --ticks 2000
--trace true --attrition-rate 0.0002`, seeds 42/101/777, plus a stress run
(`--attrition-rate 0.01 --disrupt-tick 500 --restore-tick 1500`).

## Results

| Run | Deliveries | Built | Destroyed | Pop max | Bankrupt | Conservation |
|-----|-----------|-------|-----------|---------|----------|--------------|
| seed 42 | 422 | 4 | 4 | 41 | 2 | exact |
| seed 101 | 511 | 8 | 8 | 10 | 2 | exact |
| seed 777 | 458 | 11 | 11 | 73 | 2 | exact |
| stress (attrition 0.01 + disruption) | 42 | 5 | 17 | 43 | 2 | exact |

## Findings

1. **Population is alive.** Max population varies by seed (10–73); colonies
   grow when fed and shrink when both Supplies and Fuel are empty.
   (Initial playtest found population draining to 0 everywhere — fixed by
   restricting dynamics to colony stations and requiring both commodities
   empty to shrink.)
2. **Insolvency triggers, but one-way.** The two mining firms go bankrupt
   in every run (ore revenue does not cover wage bills at current prices)
   and never recover — civic spending only reaches firms owning demand
   stations. Needs a recovery path (slice 2).
3. **Insolvency definition matters.** The original "0 credits and no
   stock" rule never fired in practice; the 50-tick cash-starvation rule
   does. Deliveries actually rose after shutdowns (wage drain stops).
4. **Shipyard loop is stable:** built == destroyed on all normal seeds.

## Verdict

Slice 1 changes feel in the right direction (firms can die, colonies
breathe) but needs slice 2's expansion/recovery before it is a complete
lifecycle. No conservation or determinism regressions.

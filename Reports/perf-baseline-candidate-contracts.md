# Baseline: candidate-contract dispatch (before refactor)

Recorded on the same host, no concurrent benchmarks, starting from the
uncommitted fixes described in `docs/PERF-ship-scaling.md` (145 tests pass).

Commands:
```
.\voidwright.cmd test
.\voidwright.cmd benchmark --module economy --systems 100 --seed 42 --runs 5
.\voidwright.cmd benchmark --module economy --systems 200 --seed 42 --runs 3
.\voidwright.cmd benchmark --module economy --systems 500 --seed 42 --runs 3
```
All benchmarks: 300 ticks, seed 42, scenario frontier.

| Systems | Runs | MedianMs | P95Ms | MedianTicksPerSecond | MeanAllocatedBytes |
|---|---|---|---|---|---|
| 100 | 5 | 181.156 | 190.402 | 1656 | 385956620 |
| 200 | 3 | 1804.396 | 1815.906 | 166.3 | 2535463901 |
| 500 | 3 | 15141.486 | 15166.656 | 19.8 | 19368848202 |

Test suite: 145 tests passed.

## After: candidate contracts once per tick

Same commands, same host, after `BuildCandidates`/`TryAssignCandidate`
(128-candidate cap, straight-line pre-rank, per-hauler firm-cash
snapshot, Id-ordered assignment). Test suite: 150 tests passed.

| Systems | Runs | MedianMs | P95Ms | MedianTicksPerSecond | MeanAllocatedBytes |
|---|---|---|---|---|---|
| 100 | 5 | 159.398 | 166.494 | 1882.1 | 324013467 |
| 200 | 3 | 544.963 | 555.341 | 550.5 | 844320304 |
| 500 | 3 | 2407.514 | 2437.609 | 124.6 | 2739357696 |

500 systems: 15.14s -> 2.41s median (6.3x), 19.8 -> 124.6 ticks/s,
19.37GB -> 2.74GB allocated. 100 and 200 systems also improved.
Deferred: fleet aggregates (fix 2), cross-tick PathCache persistence
(fix 5) — PathCache is still cleared every Step.

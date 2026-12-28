# Fix 2 (hauler pools) — before/after benchmarks

Same host, sequential runs, no concurrent load. 300 ticks, seed 42,
frontier scenario. "Before" = all-individual haulers
(`--hauler-cap` >= `--target-haulers`); "after" = excess fleet pooled
(`--hauler-cap` 4 or 0). New dials: `--hauler-cap`, `--target-haulers`
(0 = historical density formula, ~1 per 8 systems capped at 80).

## Default fleet (density formula)

| Systems | Cap | MedianMs | P95Ms | Ticks/s | Allocated B | Deliveries |
|---|---|---|---|---|---|---|
| 100 | 80 (before) | 161.196 | 166.405 | 1861.1 | 322,000,475 | 55 |
| 100 | 4 (pooled) | 166.758 | 168.797 | 1799 | 320,316,787 | 52 |
| 200 | 80 (before) | 547.308 | 552.711 | 548.1 | 844,346,704 | 92 |
| 200 | 4 (pooled) | 553.913 | 566.142 | 541.6 | 878,905,789 | 76 |
| 500 | 80 (before) | 2375.089 | 2391.673 | 126.3 | 2,739,381,386 | 37 |
| 500 | 4 (pooled) | 2421.924 | 2425.920 | 123.9 | 2,598,932,154 | 83 |
| 500 | 0 (pooled) | 2287.391 | 2291.402 | 131.2 | 2,582,691,466 | 40 |

## Stress fleet (exact target)

| Systems | Target | Cap | MedianMs | P95Ms | Ticks/s | Allocated B | Deliveries |
|---|---|---|---|---|---|---|---|
| 500 | 400 | 400 (before) | 2695.352 | 2709.898 | 111.3 | 3,144,591,508 | 0 |
| 500 | 400 | 4 (pooled) | 2919.447 | 2970.705 | 102.8 | 3,375,297,307 | 19 |
| 500 | 400 | 0 (pooled) | 2461.264 | 2506.160 | 121.9 | 2,920,532,069 | 13 |
| 200 | 200 | 200 (before) | 731.844 | 740.171 | 409.9 | 1,274,523,906 | 6 |
| 200 | 200 | 4 (pooled) | 816.663 | 823.204 | 367.3 | 1,335,202,378 | 62 |

## Findings (honest)

1. **Pools do not pay off at these scales.** Per-hauler work after
   candidate contracts is already cheap: going 62 -> 400 individual
   haulers at 500 systems costs only ~13% (2375 -> 2695 ms). The
   remaining wall is candidate generation / station work, not the
   hauler loop. Pooled cap 4 is 8-13% *slower* than all-individual
   at 400 ships (temp-hauler assignment per pool + materialization).
2. **Pooling changes economy behaviour, not just perf.** Deliveries
   differ substantially (500/400: 0 individual vs 19 pooled vs 13
   cap 0; 200/200: 6 vs 62). Pooled ships get one dispatch attempt
   per pool per tick and no refuel trips, so they are not a drop-in
   equivalent.
3. **Separate bug surfaced: fleets above ~80 ships stop delivering**
   (500/400 all-individual: 0 deliveries in 300 ticks; 200/200: 6).
   Likely the 16/tick dispatch cap plus 128-candidate cap interacting
   with reservation exhaustion — worth its own investigation, not a
   perf issue.
4. Default path (no pools) is unchanged: 153 tests pass, benchmarks
   within noise of the candidate-contract baseline.

## Recommendation

Keep Fix 2 as an opt-in mechanism (correct, tested, conservation-safe)
but do not enable it by default. The next real wall is candidate
generation at large station counts, not hauler count. Investigate
the >80-ship delivery collapse before raising fleet sizes.

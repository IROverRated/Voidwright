# Overnight Handover — `overnight/combat`

**Status:** Complete. Local commits only — nothing pushed, nothing merged, `main` untouched.

| Item | Value |
|---|---|
| Branch | `overnight/combat` |
| Base commit | `dc2a968` (Add AI doctrines, echelon depth and explosion shader to combat/viewer) |
| Current HEAD (pre-handover) | `4512067` — Slice 18: gritty battlefield atmosphere — drifting void dust and heavier capital smoke |
| Commits on branch | 19 (Slices 1–18; Slice 4 split into 4A/4B) |
| Diff vs base | 11 files, +2033 / −453 (`src/Combat/Engine.cs`, `Hulls.cs`, `Models.cs`, `Scenarios.cs`; `src/Viewer/Atlas.cs`, `CombatHud.cs`, `CombatMode.cs`, `HudOverlay.cs`, `shaders/explosion.gdshader`, `shaders/star.gdshader`; `tests/Tests/Program.cs`) |
| `main` | Untouched by this work. Local `main` remains at `16d3220`; `origin/main` at `dc2a968` (the base). `overnight/combat` has no upstream tracking branch. |
| Push / merge | None. No push, no merge, no PR opened. All work is local on `overnight/combat` in `Voidwright-overnight-combat`. |

---

## What was delivered — 18 slices, by theme

### 1. Quick Wins (Slice 1)

- Local-view pilot chrome, `star.gdshader` sun shader, and jump-gate presentation.
- Commit: `4f52348` Slice 1 quick wins: local-view chrome, sun shader, jump gate.

### 2. Ship AI (Slices 2, 10–11)

- Broadside standoff bands with hysteresis, target stickiness (retain current target; switch only for a critical closer threat), and echelon spacing so carriers/cruisers stay behind the forward screen (`c8cc511`).
- 4-quadrant armor rotation: a cruiser with depleted Port armor presents its starboard broadside (`8240faa`).
- Stern-seeking flankers: flankers maneuver behind a cruiser's stern over 150 ticks (`8240faa`).
- Sub-system awareness: AI with all non-PD turrets disabled switches to Retreat; crippled/cautious ships break off (`ae22c64`, `59f4526`).

### 3. Pacing & Feel (Slices 3, 14, 17)

- Inertia/drag: mass-scaled drag and angular inertia — carriers/cruisers turn slower than interceptors; heavy hits apply mass-scaled finite impulse (`d5ceb1b`).
- Heavier capital kinematics and wider spawns: 1080–1400u separation, all six scenarios active and finite over 300 ticks (`d5ceb1b`).
- Kinetic hit impulse and kinetic ramming: mass-scaled ram damage (frigate far worse than cruiser), friendly collisions deal zero ramming damage, `ram_impact` VFX + Tactical Log entry (`ed2c7b6`).
- 1500-tick pacing/balance audit for all 6 skirmish scenarios, seed 42 (`8ba5feb`):

| Scenario | Ticks | Over | First dmg | First kill | Shots | Damage | Destroyed | Subs disabled / repaired |
|---|---|---|---|---|---|---|---|---|
| ConvoyAmbush | 597 | Yes | 71 | 190 | 341 | 1784.0 | 6 | 1 / 0 |
| CapitalFleetBattle | 722 | Yes | 45 | 95 | 595 | 5431.6 | 9 | 9 / 1 |
| DestroyerWolfpack | 652 | Yes | 60 | 95 | 362 | 4051.4 | 6 | 1 / 1 |
| FrigateDuel | 877 | Yes | 64 | 453 | 201 | 1010.0 | 2 | 0 / 0 |
| BastionSiege | 720 | Yes | 64 | 90 | 494 | 4141.5 | 7 | 1 / 0 |
| AsteroidAmbush | 570 | Yes | 111 | 159 | 243 | 2445.9 | 4 | 2 / 0 |

### 4. Gritty 40k VFX & Atmosphere (Slices 4A, 4B, 7–8, 12, 18)

- Tight lance beams, muted/smoky thrusters, directional muzzle flashes, brittle shields, ricochet sparks (`a93ad7d`).
- Gritty explosions, hull damage/fire states, mass-weighted camera shake (`089dff6`).
- Drifting charred wrecks and diegetic Tactical Log (`6840d24`).
- Broadside salvo ripples, gritty PD flak clouds, capital cook-offs (`c69f310`).
- Shield-collapse arcs, subsystem callouts, asteroid debris (`994b903`).
- Drifting void dust and heavier capital smoke trails (`4512067`).
- Ragged missile trails and soot/crimson-fissure explosion styling are part of the same explosion/thruster pass (`a93ad7d`, `089dff6`).

### 5. Ship Sub-Systems & 4-Quadrant Armor (Slices 5, 6, 9–10, 13, 15–16)

- Engines and Turrets: stern hits damage engines (speed/turn degrade); turret-arc hits disable a turret, stop it firing, and log `subsystem_disabled` (`0263594`).
- Reactor and Shield-Gen: damage degrades flux dissipation and shield recharge (`ae22c64`).
- Emergency Damage Control: restores disabled subsystems after quiet ticks; 2× venting HUD cue (`ae22c64`, `8f5f61f`).
- 4-quadrant armor: Fore / Port / Starboard / Aft — stern hits deplete Aft armor and penetrate to hull while Fore armor is intact; broadside port hits deplete Port armor only (`0a17e4d`).
- Tactical Log: dedup, de-conflicted world-space callouts, `DMG CTRL 2x` cue (`932e166`, `8f5f61f`).
- AAR telemetry: `SubsystemsDisabledCount` / `SubsystemsRepairedCount`, `combat_late` capture mode (`59f4526`).
- Roster alerts & Radar markers: roster subsystem alert tags and radar wreck/crippled markers (`ba314f3`).

---

## Verification (run on `overnight/combat` at HEAD `4512067`)

| Check | Command | Result |
|---|---|---|
| Tests | `.\voidwright.cmd test` | **373 tests passed, 0 warnings, 0 errors** (exit 0). Includes Slice 17 1500-tick audit above. |
| Smoke | `.\voidwright.cmd smoke` | **`Atlas OK 150 stars / 246 lanes`**, 0 warnings, 0 errors (exit 0). |
| Diff hygiene | `git diff --check` / `git diff --cached --check` | Clean (exit 0). |
| Visual capture | `.\voidwright.cmd capture <scratch>.png combat` | `Capture OK` (exit 0). Rendered PNG inspected: combat scene, top status bar, bottom-left roster/ship panel, top-right target panel and bottom-right radar all legible, no obvious overlaps. |

No generation/validation (`validate`) or benchmark runs were in scope for this handover slice; the combat slices were verified through the test suite's deterministic scenario audits (300/600/1500-tick, multi-seed) instead.

---

## Unresolved items / next-session ideas

- **Player manual subsystem targeting UI** — AI already reacts to disabled subsystems; the player has no manual subsystem-targeting control yet.
- **Audio / SFX pass** — no combat audio work was done overnight; lance/ram/explosion feedback is visual only.
- **Balance follow-up** — FrigateDuel first kill at tick 453 vs 90–190 for other scenarios suggests it may run long; worth a dedicated tuning pass if duel pacing feels slow.
- **Merge decision** — `overnight/combat` is local-only and unreviewed against `main`'s newer work (local `main` is 198 commits ahead of `origin/main`). Rebase/merge strategy is an owner decision; do not merge blindly.
- **Visual polish** — capture was a single `combat` frame; `title` / `campaign` / `intel` / `fleet` / `dock` captures were not re-verified this session.

---

*Handover written by the overnight engineer on `overnight/combat`. Local commit only.*

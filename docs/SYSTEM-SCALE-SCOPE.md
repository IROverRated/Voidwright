Here's the scope — design only, no code touched. Numbers are proposals to verify against the current constants when we start, not gospel.

## The core idea

A lane is **not** a straight line between two stars. A lane is a pair of gates, one on the rim of each system. Travel is always:

**Station → Gate → Jump → Gate → Station**

The galaxy view shows the *flow* between gates. The system view shows the *journey* between them. That's the whole fix.

## Proposed system dimensions

Current system fits on one screen at 4.3x zoom — no interior. Proposed:

| Zone | Radius (world units) | What lives there |
|---|---|---|
| Star exclusion | 0 – 500 | Star, hazard, nothing dockable |
| Inner planets | 600 – 1,800 | 1–4 planets, science / habitable |
| Asteroid belt | 2,000 – 3,500 | Mineable rock, pirate cover, Era 3 mining |
| Station ring | 3,800 – 5,200 | 1–3 stations: refinery, shipyard, trade hub |
| Outer patrol zone | 5,200 – 6,500 | Patrol routes, ambush space |
| Gate ring | 6,500 – 7,500 | One gate per lane, on the rim |

**System diameter: ~14,000–15,000 units.** At a cruise speed of ~120 u/s, gate-to-station is 25–40 seconds of perceivable flight. That's the minimum for it to feel like a place instead of a diagram — and it's the travel time Era 1 couriers and Era 2 patrols actually play in.

## Gate layout

- **One gate per lane**, positioned on the rim at the angle toward the neighbouring system (derived deterministically from the existing lane graph — no generator change needed for v1).
- Gates are **paired**: Gate A in System 1 ↔ Gate B in System 2. Jump is **timed with a vulnerable window** (decided 2026-12-27) — you are exposed while jumping, all the real travel still happens inside systems.
- A system with 4 lanes has 4 gates. Degree stays whatever the generator already produces — gates just make it physical.
- Gates are **visible, flyable objects**, not teleport buttons. You fly to one, you jump. Pirates sit *near* gates, not on lanes between stars.

## What lives where (per system)

- **Star + planets** — flavour, science contracts, future habitability. Inner, safe-ish.
- **Stations** — the only dockable things. Market, refit, contracts all happen here, as now.
- **Asteroid belt** — mining (Era 3), cover for pirates, future build sites.
- **Gate ring** — arrival/departure, patrol checkpoints, ambush points.
- **NPC traffic** — freighters run gate→station loops, patrols run station→gate loops, pirates hang around belts and gates. All *inside* the active system only.

## How lane travel connects, gate-to-gate

1. Undock, fly station → gate (player-controlled, NPCs visible, combat possible).
2. Jump: paired gate in destination system. Timed jump with a vulnerable window — exposed while jumping, momentum preserved.
3. Fly gate → station in the new system.

Galaxy view never shows a ship mid-jump or crossing between stars. It shows **flow ribbons** between gate positions: thickness/speed = traffic volume, colour = friendly/hostile pressure. 10,000+ ships in the galaxy = a ledger of flows, not 10,000 dots. Individual ships only exist in the system you're in (cap ~40–80 visible NPCs), the rest are aggregated counts per lane/system.

## Zoom / LOD rules

- **Galaxy zoom:** flows only. No ships, no stations as dots — systems are gate clusters.
- **System zoom:** individual ships, stations, belts. This is where the game lives.
- **Remote system view:** wireframe intel only, clearly non-interactive, visually distinct from being there. No shop panel pretending you're docked.

## What this deliberately does NOT change (v1)

- Lane graph, generator, `Settings`/`Star`/`Lane` contracts — gates are *derived* from existing lanes, so this is geometry-independent. If it works, we revisit the generator later.
- Docking, market, refit, contracts — same systems, just reached by flying instead of clicking a dot.
- Progression ladder — Era 1 gate→station courier, Era 2 ordered freighters on gate loops, Era 3 belt/station building.

## Acceptance checks before calling it done

- Gate-to-station flight is ≥20s at cruise, perceivable on screen.
- No individual ship is ever rendered on the galaxy layer.
- Remote view cannot dock, buy, or take contracts.
- Every lane in the graph has exactly one gate pair, deterministically placed.
- `validate` (spiral + ellipse, 1000 seeds) still passes — generator untouched.

---

## Decisions (2026-12-27)

1. **System size: 14,000 units** — start here; scale up to 25,000+ only if 14k still feels small on screen.
2. **Jump: timed with a vulnerable window** — not instant. Jump duration and exposure rules are a tuning dial to set when implementing.
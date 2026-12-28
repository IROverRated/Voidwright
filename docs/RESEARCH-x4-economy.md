# Research: X4: Foundations Economy & Production Loops

Depth: exhaustive. Rounds: 6. Sources: 21 (deduplicated). Avg confidence: 96%.
Date: 2026-12-27. Companion to `docs/OVERNIGHT-production-cycle.md`.

## Answer (up front)

X4's economy is a **tiered, fully simulated production web**: raw
resources are mined from asteroids/nebulae, refined at stations into
intermediate wares, then combined into components, then assembled
into ships and station modules. Nothing is spawned from nothing —
every ware sold was produced from real inputs, and prices float
inside a per-ware min/max band driven by station stock levels.
For Voidwright, the transferable core is: **data-driven wares +
recipes (cycle time, inputs, outputs), storage pools split by hours
of flow, stock-driven pricing, and a workforce multiplier** — all
extensible by adding rows, not code.

## 1. Resource tiers and flow

- **Tier 0 (raw):** Energy Cells (solar), Ore, Silicon, Ice (asteroids),
  gases — Helium, Hydrogen, Methane (nebulae). [Torus, EGOSOFT snippets]
- **Refined tier:** Refined Metals (Ore), Silicon Wafers (Silicon),
  Graphene (Methane), Superfluid Coolant (Helium), Antimatter Cells
  (Hydrogen). [x4-game-notes ship chain]
- **Tier 1 components:** Engine Parts, Microchips, Scanning Array,
  Advanced Composites, Hull Parts, Quantum Tubes, Plasma Conductors,
  Smart Chips — each from 1–2 refined wares. [x4-game-notes]
- **Tier 2 components:** Antimatter Converters, Advanced Electronics,
  Missile/Weapon/Shield/Turret/Drone Components, Claytronics,
  Field Coils — from two or more Tier 1 wares. [x4-game-notes]
- **End products:** ships (wharfs S/M, shipyards L/XL) and station
  modules, assembled from components. [Fandom Wharf/Shipyard]
- Energy Cells are the universal co-input: 1,128 recipes consume them
  (Torus). The Energy Cell Production module is the only input-free
  producer (solar array). [Torus]

## 2. Station production

- **Production modules** run a recipe: fixed cycle time, fixed input
  amounts, fixed output amount. Throughput = amount × 3600 / cycle
  seconds. [Veanturverse]
- **Storage** is split by *hours of flow*, not units: each ware's
  share is sized so all wares run out at the same moment; workforce
  food/medical reserves 4 hours first. [Torus, measured-save analysis]
- **Workforce:** habitation modules house race-specific workers;
  station-level `workforce.bonus` multiplies production (max ~25%,
  slow ramp, needs food + medical supplies). Modules work at 100%
  without workforce — it is a bonus, not a gate. [Modding Wiki,
  community corroboration]
- **Limits:** input availability, storage fullness, workforce fill,
  and station funds (managers pay wages / buy inputs).

## 3. Mining

- Two ship classes: **mineral miners** (mining lasers shatter
  asteroids; L/XL use mining drones) and **gas miners** (passive
  collection or gas-collector drones; no laser needed). [Xuniverse]
- Cargo classes matter: solids (Ore, Silicon, Ice) vs liquids
  (gases) vs containers — ships/stations need matching storage.
- **Station-assigned miners** ("Mine for Commander"): the station
  manager orders miners to gather only what the station needs and
  covers delivery costs. Automine (1-star pilot, local) vs Advanced
  Automine (3-star, multi-resource, 3-sector sales). [Xuniverse]
- Mined resources sell only to stations with matching storage and an
  active buy order (e.g. Ore → Refine Metals stations). [Xuniverse]

## 4. Trade

- **Nothing spawns from nothing:** every ware sold was produced from
  real inputs; every purchase is consumed. [Torus]
- **Prices float in a band:** each ware has min/average/max prices
  (in `wares.xml`); a station's price follows its own stock fill —
  empty → near max, half → near average, full → near min (smooth
  curve, fastest around half). Buy price = sell price − 1 Cr when a
  station both buys and sells. [Torus, measured-save analysis]
- **Credit limit:** a selling station counts stock as "full" at
  5,000,000 Cr of a ware at average price, even with storage spare.
- **Automated trading:** subordinate ships buy inputs / sell surplus
  for a station manager; AutoTrade ships hunt deals, range and
  market-reading scale with pilot skill (stars), not software.
- Trade is gated by faction standing / licenses; contraband risks
  police scans. [Torus]

## 5. Shipyards & equipment docks

- **Wharf:** S/M ship construction, repair, equipping.
- **Shipyard:** L/XL ships, external construction berths.
- **Equipment Dock:** repair/equipping all sizes, internal hangar.
- Ships consume components (Hull Parts, Engine Parts, Shield/Weapon/
  Turret/Drone Components, Claytronics, etc.) plus Energy Cells;
  station modules are built from Hull Parts + components. [Fandom,
  x4-game-notes]

## 6. Extensibility (modding data model)

- Wares are data: `libraries/wares.xml` entries with id, group,
  transport type, volume, price band (min/avg/max), and an optional
  `<production time amount>` recipe with `<primary>` inputs and
  `<effects>` (e.g. `work` product bonus). [x4cat]
- Adding a ware = diff patch to `wares.xml` + translation file.
  Adding a recipe = `<production>` element inside the ware.
  Faction ownership via `<owner>` elements. [x4cat]
- Lesson for Voidwright: **wares + recipes as data tables** (not
  hardcoded switch statements) makes new materials/recipes a
  content change, not a code change. Voidwright's `ProductionRule`
  already has inputs/outputs/cycle/wage — it needs a data-driven
  recipe registry, not a rewrite.

## 7. Design lessons / pitfalls

- **Bottlenecks are the game:** Hull Parts, Field Coils, Shield
  Components, Advanced Electronics are chronically short; a shortage
  upstream chokes everything downstream. Diagnose from the end
  product (shipyard) backwards. [Reddit, community]
- **Workforce is a trap if over-tuned:** X4's own workforce ramp is
  slow and buggy-feeling; keep it a modest bonus (≤25%), never a
  hard gate, or stations feel broken. [EGOSOFT forum, Reddit]
- **Auto-pricing needs care:** naive stock-based pricing can buy at
  max and sell at min in the same cycle; X4's measured curve is
  smooth and fastest at half-full. [Torus, Reddit]
- **Feedback is everything:** Logical Overview shows per-module
  bonus, missing inputs, and storage shares. Without visible
  "why is this paused?" states, players can't fix their own economy.
- **Performance:** simulating every worker individually hurts; X4
  aggregates workforce at station level. [Reddit]

## Contradictions & resolutions

- Workforce max bonus: sources say "up to 25%" (Steam) vs
  `workforce.bonus` 0..1+ (modding wiki). Resolved: 25% is the
  practical vanilla cap; the data type allows more for mods.
- Buy/sell spread: Torus measured 573/584 pairs exactly 1 Cr apart;
  11 exceptions at trading stations/pirate bases. Left as-is.

## Uncertainties & Gaps

- Exact workforce bonus curve (0..1+) not quantified in fetched
  sources — only max ~25% and slow ramp corroborated.
- EGOSOFT manual pages 404 on direct fetch; pricing mechanics come
  from Torus's measured-save analysis (2026) instead of the manual.
- Terran economy (closed-loop, unibeamium) not researched in depth.

## Source list (deduplicated, tiered)

Tier 1 (official/primary):
- EGOSOFT X Community Wiki — Modding Support
- EGOSOFT manual snippets (via search results; pages 404 on fetch)

Tier 2 (independent technical analysis):
- x4cat — Add a New Trade Ware tutorial
- X4 Modding Wiki (mlog4) — Habitation module
- Torus X4 Wiki — Station Prices & Storage (measured-save analysis)

Tier 3 (community/practical):
- Xuniverse Wiki — Mining
- Torus X4 Wiki — Trading & the Economy, Production Chain Explorer
- x4-game-notes (GitHub) — Ship Production Chain
- Fandom — Shipyard, Equipment Dock, Wharf, Workforce
- Veanturverse — Production Chains & Calculator
- Reddit / Steam / EGOSOFT forum threads (workforce, bottlenecks,
  pricing, habitat capacities)

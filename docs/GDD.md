# Voidwright — Game Design Document
Human space civilisation sandbox · v0.3 · Pre-production · 26 December 2026

A captain approaches a familiar refinery. Tankers are queuing outside the docks, a patrol is turning traffic away and the price of fuel has tripled. The captain can sell their reserve, escort a delivery, investigate the blockade or simply leave. Whatever they choose, the refinery still needs fuel tomorrow.

## 01 / Vision and scope
Voidwright is a personal hobby project with a public source repository. There are no plans for a commercial release. Development can follow curiosity and available time.

Build a, top-down 2D space sandbox in which a person can fly one ship for a lifetime, build a company or influence a civilisation. The galaxy has its own history and keeps changing without the player’s involvement. There is no mandatory rise to power or prescribed ending.

### Design references
- Starsector informs the close tactical view, ship fitting, combat decisions and exploration.
- X4: Foundations informs physical supply chains, modular stations, fleet delegation and empire management.
- Crusader Kings 3 informs personal loyalties, succession and dynastic consequences. Most storytelling happens through observable changes in the world.
- Dwarf Fortress, Mount & Blade and RimWorld provide secondary references for recorded history, social mobility and personality-driven behaviour.

### How to read this document
- Agreed means a direction chosen for the game. It does not imply a feature is built or required in the first prototype.
- Working design means the current approach should survive a playtest before becoming a commitment.
- Proposal means a concrete example or implementation candidate. Numbers, names, example careers and test scenarios are illustrative.
- Deferred means a decision or feature has a stated point for reconsideration in section 12.

### Scope at a glance
- Agreed — procedural galaxies, humans first, authored visual assets, physical industry, persistent characters, selectable or random shipboard starts and concise storytelling.
- Working design — continuous space with strategic zoom, an independent simulation and a separate combat test environment.
- First playable target proposed here — fly a cargo run in a small economy and see the consequences of delivery or disruption.

## 02 / The player’s first hour
Agreed — every initial scenario starts aboard a controllable spacecraft. A ship can belong to an employer. The player always has an action available immediately, even if they own nothing.

### From pilot to decision-maker
- Moment to moment — read sensors, set a course, manage weapons and ship systems, evade threats, dock or communicate.
- Across a voyage — compare contracts, fit equipment, buy cargo, choose a route, respond to new information and settle the trip’s costs.
- Across a career — acquire vessels, hire captains, automate routes, build stations and decide which political or personal commitments to honour.
- Across generations — follow changes in ownership, relationships and reputation through the same persistent galaxy. The exact succession rules remain open.

### Starting scenarios under consideration
- Trader, prospector or salvager — begin with a specialised vessel and a buyer, resource deposit or wreck within reach.
- Bounty hunter, mercenary or naval officer — take an interception, escort or patrol assignment. An employer may supply the ship, repairs and fuel in exchange for duties.
- Explorer or courier — survey a frontier route or deliver a time-sensitive consignment.
- Smuggler, pirate or debtor — weigh inspection risk, hostile ports or loan repayments against a lucrative job.
- Corporate heir, disgraced noble or sole survivor — inherit assets and obligations, political enemies or a damaged shuttle.

### Random start • Hand of Fate
Generate a person from the current galaxy. Draw employment, skills, relationships, debts, location, cargo and ship access from compatible circumstances. A former engineer might have a financed freighter, a sibling in the local patrol and a shipment bound for a blockaded colony.

Proposal — offer a dossier preview or a blind start. Validate that the ship is controllable and at least one meaningful action is possible. Reject contradictory starts such as a live contract issued by a dissolved employer.

## 03 / Galaxy creation
Agreed — generate a fresh galaxy for each game. Expose era, travel networks, settlement density and technology as creation choices. Begin with humans alone. The first generator can support a small subset of settings while the screen grows with the simulation.

### Configuration groups
- Geography — seed, name, system count, stellar density, spiral, barred spiral, ring, elliptical, irregular or clustered layout, hazards and resource abundance.
- History — frontier settlement, established civilisation or post-collapse conditions. Choose inhabited share, initial major and minor factions, historical duration and political stability.
- Travel — gates and wormholes create chokepoints. Free hyperspace or ranged jump drives allow bypasses. Hybrid rules must explain which ships can evade a blockade and at what cost.
- Technology — starting industrial capability, disparity between regions and access to automation or advanced equipment. Every enabled economy needs a viable transport method.
- Economy — prosperity, industrial concentration, corporate influence and piracy. Treat these as initial conditions that can change during play.

Proposal — offer previews, randomisation and presets such as Frontier, Golden Age, Age of Empires, Corporate Dominion, Long Night, Total War and Wild Space. A constrained random preset should flag incompatible combinations before creation.

### Generation sequence
1. Place stars and clusters. Generate single and multiple systems, stellar remnants, planets, moons, belts, nebulae and hazards.
2. Assign mineral and gas deposits, water, atmosphere, temperature, gravity and habitability where these affect gameplay.
3. Build travel connections and calculate reachability under the selected technology. Distinguish deliberate isolation from accidental dead ends.
4. Place civilisation origins, populations, governments, firms, initial stations, ships, capital and inventories. Record what existed at founding.
5. Run optional history, recording wars, migrations, closures and ownership changes. Validate surviving economies and available starts before inserting the player.

### Reproducibility
Proposal — derive separate random streams from a master seed and stable entity identifiers. Save generator version and settings. A resource tuning change should leave star positions intact. Reproducing history also requires the same simulation rules and event ordering.

## 04 / Industry, trade and ownership
Agreed — conventional goods have locations. A shipyard needs delivered components before it can finish a hull. A destroyed shipment removes real inventory. Founding stock, extraction, production, consumption, salvage and losses must all be accounted for.

### A supply chain the player can interrupt
Ore becomes metal and hull parts. Gas becomes fuel and polymers. Rare metals feed electronics production. Factories combine intermediate goods into engines, reactors and weapons. A shipyard reserves the necessary components, consumes them during construction and delivers a vessel to its owner.

A raider intercepts the only electronics delivery. The yard can still work through existing reserves. Once it runs short, a replacement order creates a trading opportunity. The patrol waiting for a new ship remains understrength. A sustained blockade can change control of the region.

### Proposed market rules
- Stations publish buy and sell orders using local stocks, expected consumption, available cash and outstanding reservations. Quote age matters.
- A hauler evaluates margin after fuel, wages, maintenance, risk and empty return travel. Reserve cargo and capacity to prevent duplicate promises.
- At loading, transfer goods into the vessel. At delivery, settle payment according to the contract. Define liability for piracy, late arrival and cancellation before introducing credit.
- Colonies consume essentials. Firms pay crews and suppliers. Governments fund procurement from budgets. Loans, tax, insurance, insolvency and asset auctions are expansion candidates.
- Track money separately from physical inventory. A wage transfers money between accounts. It does not remove money from the galaxy.

### Failure and recovery
Local shortages and bankruptcies can be interesting outcomes. A galaxy that cannot build freighters because its last freighter was lost exposes a design problem. Test recovery through redirected capacity, salvage, reserve stock and smaller substitute craft. Any exceptional intervention should be visible in the development log.

## 05 / Stations, fleets and enterprise
Agreed — the player can build an organisation and delegate daily operations. A single-ship career remains viable. Use the same operational rules for player and AI firms wherever possible.

### Modular construction
Choose a site, lay out authored docking, storage, power, habitation, refining, manufacturing, defence, research or shipyard modules and review material demand. Check connector compatibility, clearance and docking access. Deliver construction supplies before bringing each module online.

A disabled dock restricts throughput even if the factory is intact. Damage to a refinery can redirect mineral traffic. Show blocked production, missing inputs and repair demand on the station itself.

### Delegation example
An owner assigns miners and haulers to a refinery, appoints a manager and designates a patrol. The manager reserves inputs, fulfils internal orders first and sells surplus. Captains select routes within the owner’s risk policy.

- Procurement — keep a target reserve, prefer local suppliers and cap purchase prices.
- Logistics — avoid hostile routes, escort valuable cargo and reroute stalled shipments.
- Finance — maintain cash reserves, reinvest a share of profit and replace lost vessels within budget.
- Command — assign fleet leaders, patrol areas, resupply points, retreat conditions and engagement permissions.

### Explain automation
Proposal — selecting an idle freighter should reveal its last order, why it stopped and what would let it proceed. For example, “No safe route to the refinery. Waiting for escort.” Provide a direct way to assign an escort, change the policy or cancel the order.

## 06 / People and succession
Agreed — most people exist statistically. A hidden ceiling bounds the number of fully simulated characters. At capacity, active people continue their lives. Death eventually permits another promotion. No one disappears to free a slot.

### Character lifecycle
1. Track each population by location, occupation, education, wealth and demographic group. A lightweight named background tier is optional.
2. Recognise opportunities such as a vacant command, a new business or a graduating pilot. Existing characters can fill roles without consuming another slot.
3. When capacity permits, select a plausible candidate and transfer them out of the statistical count. Give them a background consistent with real local history. Distinguish reconstructed biography from witnessed events.
4. Track skills, personality, money, property, relatives, loyalties, knowledge and ambitions. Successful people may change careers, fail, relocate or retire.
5. On death, archive the record, resolve duties and estate claims, then release capacity. Refill after a variable delay. Link descendants, companies and ships to the historical identity.

### When the cap is full
Proposal — keep routine jobs functional through statistical staff. Prioritise vacant leadership and underserved regions when slots open. A reserve within the hard cap could support critical roles. Test mass casualties, recruitment, births and inheritance without exceeding the ceiling or counting anyone twice. The actual limit awaits profiling.

### Succession and player death
A founder’s child may inherit shares while a board appoints someone else as CEO. A fleet commander may retain military authority without inheriting the company. Track ownership, office and personal loyalty separately.

Proposed play modes include reload, heir, organisational successor, a fresh character in the same galaxy, observer and permanent death. Decide later how much the successor knows, inherits and controls. Preserve consequences across lives without granting automatic access to a predecessor’s secrets.

## 07 / Power, information and storytelling
Agreed — characters influence institutions. The player should be able to recognise most significant developments through ordinary play. Longer explanations belong in optional views.

### Political behaviour
Governments tax, regulate, procure ships and negotiate. Corporations invest and compete. Colonies consume, grow, migrate or revolt. Military commands allocate finite ships. Captains weigh orders against survival, ambition and personal loyalty.

A regional admiral rebels. One captain follows a friend, another follows the government and a third withdraws. Their choices split a real fleet. The rebels inherit only the ships, ammunition and supply access they can retain.

Proposal — elections, inheritance, shareholder votes, military appointments, religious councils and merit selection could produce different succession outcomes. Keep citizenship, culture, religion, heritage and membership distinct from biology. Humans alone can support rival societies.

### Knowledge and intrigue
Characters act on what they know. Store source, age and confidence for market reports, fleet sightings and political intelligence. Sensors, employees, informants and subscriptions can extend coverage. A stale report must be distinguishable from a live contact.

Candidate schemes include industrial espionage, bribery, poaching, blackmail, sabotage, contested inheritance, coups and hostile takeovers. A stolen prototype changes hands. A sabotaged factory loses output. Test whether players can discover causes and respond before expanding the scheme catalogue.

### Communication hierarchy
1. Show the consequence through queues, wrecks, patrols, changing colours, market prices and available contracts.
2. Surface brief, filterable alerts for relevant changes. Group routine deliveries and suppress duplicates.
3. Use short transmissions for immediate choices such as inspection, negotiation or evasion.
4. Offer optional news, corporate histories, family records, ship provenance and intelligence reports.
5. Interrupt only when a consequential decision needs the player. Put supporting detail behind the choice.

### Docked experience
Working design — illustrated station scenes with market, outfitting, shipyard, warehouse, administration, contracts and personnel services. A concourse presents contacts physically present. When a captain departs, their portrait leaves the local roster. No walkable interior is needed for the baseline.

## 08 / Ships, equipment and art
Agreed — handcraft assets. Generate the conditions in which players find and use them. Keep physical equipment choices meaningful while protecting the consistency of moving parts.

### Hull definition
- Art — original top-down sprite, orientation, pivot, damage states, engine exhaust anchors and turret layers.
- Geometry — collision outline, shield envelope, armour regions, subsystem positions and valid attachment points.
- Hardpoints — coordinates, permitted weapon types and sizes, neutral angle, traverse limits and muzzle clearance.
- Performance — mass, internal space, power, heat dissipation, cargo, crew and propulsion limits. Final constraints require combat tests.

### Fitting decisions
A patrol frigate may trade cargo space for sensors and point defence. The same hull in a smuggler’s hands might carry concealed storage and signature reduction. A heavy gun demands a compatible mount, power and cooling. An expensive fit may be impossible locally because a supplier has stopped shipping parts.

Proposed equipment includes reactors, capacitors, cooling, engines, manoeuvring thrusters, armour, directional shields, ballistic and energy weapons, missiles, electronic warfare, drones, hangars, communications and targeting software.

### Content boundaries
- Author hulls, weapons, turrets, engines, station modules, portraits, planet and asteroid art, animations and effect assets. Use defined commodity recipes and technology catalogues initially.
- Vary placements, ownership, equipment, compatible module layouts, names and histories. Choose portraits from authored pools.
- Proposed manufacturer identities include rugged frontier craft, military vessels, budget transports and luxury ships. The manufacturer can fail while its products remain in service.

### Authoring support
A later hull editor could overlay collision shapes, pivots, hardpoints, firing arcs and exhaust anchors on a sprite. For the first hull, a definition file and a test scene are sufficient. Rotate every turret through its permitted arc and check effects under movement before approving the asset.

## 09 / Spaceflight and tactical combat
Working design — Option C. Fly in continuous 2D space, detach the camera and zoom out to command fleets. Preserve the ability to compare separate battles before committing to a final implementation.

### The alternatives
- A — strategic travel enters a separate tactical arena. Easier to bound battle size. Requires explicit rules for arrivals, retreat, elapsed time and returning to the campaign.
- B — all local movement and fighting share a continuous space. The player can pass through a battle, intervene or flee. Close framing makes distant action hard to discover.
- C — extend B with scalable presentation, remote observation and strategic orders. This adds camera, sensor, interface and simulation-transition work.

### What the player sees
1. Pilot view — hull detail, turret tracking, engine exhaust, incoming fire, shield impacts and nearby debris.
2. Tactical view — retain legible sprites and add range arcs, interception paths, warnings and formation orders.
3. Fleet view — replace small sprites with distinct tactical symbols. Group formations and show significant fire or losses.
4. System view — show industrial activity, travel lanes, sensor coverage, stations and reported engagements.
5. Galactic view — show regional connections, markets, territorial claims, military intelligence and delegated routes.

### Seeing a distant battle
At close zoom, a sensor contact and a directional marker communicate bearing, estimated range and report age. A player can zoom out, inspect the engagement and return to their ship. Keep the current flight order visible while observing remotely. A live view requires a valid source. Picture-in-picture is an optional experiment.

### Combat candidates
Test inertia, thrust and turning, directional protection, subsystem hits, projectile interception, missile defence, fighter deployment, heat and ammunition. Include clear retreat paths, reinforcement arrival, wrecks and salvage in later tests. Boarding remains a proposal.

### Comparison test
Run the same convoy attack in an arena and continuous space. Ask players to spot the threat, identify sides, join, order an escort to retreat and resume the route. Compare missed cues, time to intervene, control errors, frame times and state consistency. Keep the option that best supports both flying and understanding the battle.

## 10 / Simulation and engineering
Working design — run the universe independently of graphics. Let a client issue commands and read snapshots. The combat sandbox should load the same hull and equipment definitions as the campaign.

### State and simulation detail
- Local combat — resolve movement, collisions, projectiles and subsystem damage in detail.
- Other active engagements — evaluate simplified manoeuvres and weapon exchanges where appropriate.
- Distant logistics — schedule departures, arrivals, consumption and encounters. Invalidate an arrival when a ship is intercepted or rerouted.
- Remote regions — use lower-frequency economic and political decisions. Generate undiscovered detail on demand only when it cannot contradict existing history.

Preserve identity, location, ownership, intent, cargo, damage, ammunition and elapsed time across transitions. Never let an abstract arrival and a detailed simulation deliver the same shipment twice. Compare observed and unobserved battles for systematic outcome bias. The camera alone should confer no advantage.

### Time and scale
Agreed — reject a fixed one-to-one real-time lifespan. Defer calibration until playable. Separate world time, update frequency and visual zoom. A faster update schedule need not make a character older.

Prototype controls may vary system extent, resource density, travel and combat speeds, acceleration, production, construction and ageing. Measure journey duration, industrial throughput, reserve depletion, reinforcement windows and years per play session together. Test pauses, acceleration and downtime before choosing a clock model.

### Engine and language
Agreed — use Godot 4 .NET with C# for the client and start the independent generator and simulation in C#. Use X and Y for galaxy generation, travel, combat and rendering. Distances and routes have no hidden depth component.

Proposal — consider Rust for isolated batch calculations only if profiling shows a bottleneck and end-to-end tests justify the maintenance cost.

### Open engineering choices
 Consider data-oriented storage, fixed simulation steps with scheduled events, utility-based decisions, hierarchical planning, JSON definitions, versioned saves and optional Lua scripting. Save format and mod API remain open.

### Developer observatory
Inspect an entity’s inventory, accounts, relationships, orders, knowledge and decision history. Pause, step, accelerate, reproduce a seed, inject a shortage and trace recovery. Keep omniscient developer views separate from player intelligence.

## 11 / Prototype plan and evidence
Proposal — establish a small working loop before locking the universe size or expanding the content catalogue. These are evidence targets, with no delivery dates attached.

### P1 · Galaxy explorer
Generate, pan, zoom, select a system, inspect bodies, overlay resources and routes, save and reload. Repeat a seed and compare positions. Exercise disconnected networks and check that viable starts can be identified.

### P2 · Headless economy
Begin with ore, a mine, a hauler, a refinery and a buyer. Trace inventory and money through one complete cycle. Interrupt the route, inspect the shortage and restore service. Expand to competing firms and financing only after the ledger reconciles.

### P3 · First playable voyage
Pilot one authored ship. Accept a job, load, navigate, dock, sell and refit. An NPC should compete for or supply the same goods. Confirm the player can identify a shortage, act on it and see production resume without a long event window.

### P4 · Combat comparison
Build an independent arena, a continuous encounter, strategic zoom and an instanced comparison. Use the same ships and starting conditions. Verify that losses, damage and cargo return to the world correctly. This work can proceed alongside the economy experiments.

### P5 · Persistence and autonomy
Add capped characters, corporate decisions, succession, delegated fleets and historical records incrementally. Run without the player. Remove a leader at capacity, trace the estate, verify the archived identity and observe delayed promotion. Save and reload mid-crisis.

### Stress tests
Disrupt fuel supplies, bankrupt a dominant firm, isolate a settlement and trigger simultaneous wars. Check for duplicate orders, runaway wealth, permanent deadlocks and implausible recovery. Record processing time, memory, queue length and save size as the world grows.

### Scale hypotheses only
An earlier small test suggested 10 systems, 3 factions, 10 firms, 20 goods, 50 stations and 300 ships. Larger ideas included 500–2,000 systems, 50,000–250,000 persistent ships, 10,000–50,000 active people and 200–500 local combatants. None is a performance promise. Increase one dimension at a time and report the hardware and workload.

## 12 / Decision and deferral register
Version 0.3 adopts Godot .NET, C# and fully 2D space. Version 0.2 established the name and personal scope. Keep this register with the design. When a decision changes, record the date, evidence, affected systems and replacement decision.

### Revisit during prototyping
- D01 · Space and combat — retain Option C provisionally. Decide after the convoy comparison in section 09.
- D02 · Physical scale — choose system distances, travel drives, zoom thresholds and interception rules after flying a representative route.
- D03 · Time — choose compression, ageing, construction duration and generation pacing after timing a voyage, battle and economic cycle.
- D04 · Population — set the hidden ceiling, vacancy delay and allocation policy after testing leadership loss and profiling active agents.
- D05 · Galaxy setup — settle travel combinations, historical simulation depth and viable preset ranges after connectivity and economic tests.
- D06 · Engineering — select the persistence model and simulation detail thresholds using replay, performance and save tests.

### Outside the first playable baseline
- D07 · Aliens — humans first. Revisit biological needs, species art, ships, architecture and population rules after a playable human economy exists.
- D08 · Station careers — begin in a spaceship. Revisit engineers, dockworkers and administrators when there is a compelling minute-to-minute activity beyond waiting for wages.
- D09 · Walkable interiors and first-person play — excluded from the baseline. Try diagrams, repair drones and interactive station services before expanding scope.
- D10 · Procedural art and hull geometry — explicitly parked. Equipment selection and authored module assembly remain allowed. Reopen only if a demonstrated content need justifies animation, clearance and validation work.
- D11 · Advanced features — detailed schemes, multiple succession modes, boarding, remote video feeds, a visual hull editor, observer mode and mod scripting await their underlying systems.
- D12 · Multiplayer — no current commitment. Earlier discussion favoured deferring it indefinitely.

### Next review
Use the first generated map to review connectivity and the first cargo run to review pacing. Leave the combat decision open until both approaches can be played.




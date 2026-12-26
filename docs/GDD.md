# Voidwright — Game Design Document
Human space civilisation sandbox · v0.5 · Prototype baseline (P1–P5) · 26 December 2026

A captain approaches a familiar refinery. Tankers are queuing outside the docks, a patrol is turning traffic away and the price of fuel has tripled. The captain can sell their reserve, escort a delivery, investigate the blockade or simply leave. Whatever they choose, the refinery still needs fuel tomorrow.

## 01 / Vision and scope
Voidwright is a personal hobby project with a public source repository. There are no plans for a commercial release or distribution of game builds. Development can follow curiosity and available time.

Build a top-down 2D space sandbox in which a person can fly one ship for a lifetime, build a company or influence a civilisation. The galaxy has its own history and keeps changing without the player’s involvement. There is no mandatory rise to power or prescribed ending.

### Design principles
- Give players and NPCs the same underlying constraints on movement, knowledge, production, ownership and loss. A trader can grow into a sovereign power, whether controlled by a person or by the simulation.
- Let the galaxy run without a player. Give decisions lasting consequences and keep history accessible after the participants die. Avoid forcing every career into combat or empire management.
- Generate circumstances, handcraft visual components and let events emerge from the interaction of people and institutions. Keep the immediate activity enjoyable even when the player ignores the wider simulation.

### Current scope
All five initial prototype harnesses (P1–P5) are implemented across engine-independent C# libraries (`Galaxy/`, `Economy/`, `Combat/`, `Persistence/`), the headless CLI (`Cli/`), 120 regression tests (`Tests/`), and a five-mode Godot workbench (`Lab`, `Obs`, `Voyage`, `Combat`, `World`). Final handcrafted art assets, full campaign integration, and Section 12 decision lock-ins remain ahead. Section 13 records the current implementation baseline and its limits.

### Design references
- Starsector informs the close tactical view, ship fitting, combat decisions and exploration.
- X4: Foundations informs physical supply chains, modular stations, fleet delegation and empire management.
- Crusader Kings 3 informs personal loyalties, succession and dynastic consequences. Most storytelling happens through observable changes in the world.
- Dwarf Fortress, Mount & Blade and RimWorld provide secondary references for recorded history, social mobility and personality-driven behaviour.

### How to read this document
- Agreed means a direction chosen for the game. It does not imply a feature is built or required in the first prototype.
- Working design means the current approach should survive a playtest before becoming a commitment.
- Proposal means a concrete example or implementation candidate. Treat unlabelled gameplay examples and tuning values as proposals. Sections 13 and 14 separately identify measured results and current defaults.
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

### A possible opening hand
Marcus Hale, 43, is a former military engineer with two children. His 17-year-old freighter carries 36 tonnes of industrial components. He has 8,450 credits, owes 64,000 and is approaching civil unrest. His brother patrols the area and his homeworld needs fuel. Offer a choice between finishing the delivery, checking with the patrol or seeking a diversion. Generate the situation from available facts. Keep the dossier optional.

### Employment and difficulty proposals
Paid pilots can fly an employer’s ship, receive salary and performance bonuses, develop skills and contacts, request a transfer or promotion, resign, buy a ship, defect or steal the assigned vessel and face pursuit. Test flight, private security and survey assignments use the same cockpit controls. Make ownership, pay, expenses and consequences of losing the ship clear when accepting a role.

Initial difficulty examples place trader, prospector and heir at the easier end. Salvage, survey, bounty hunting, mercenary work and naval duty offer moderate starts. Smuggling, piracy and political exile bring additional risks. Debt and a barely functional survivor shuttle are challenge starts. Hand of Fate can draw any viable hand.

Station-only jobs stay deferred. An engineer would need active choices about power distribution, fault diagnosis, repairs, drones, production lines, retrofits or emergencies. A timetable that merely awards credits for waiting does not meet the player activity goal.

## 03 / Galaxy creation
Agreed — generate a fresh galaxy for each game. Expose era, travel networks, settlement density and technology as creation choices. Begin with humans alone. The first generator can support a small subset of settings while the screen grows with the simulation.

### New universe flow
Choose a preset or custom settings, enter a universe name and seed, preview the geography, inspect resources and connectivity, then accept or reroll. Initialise the chosen society and its history before offering eligible player starts. Randomising the galaxy and randomising the character are independent choices.

Expose species selection when additional species exist. Humans are the only starting population in the first playable baseline. An illustrative setup might have 1,000 systems, 40% inhabited, 12 major and 35 minor factions, 150 years of history and restricted artificial intelligence. These values illustrate the screen, not the generator defaults.

Allow emerging, mature and fragmented human societies. Technology presets can vary access to fusion, conventional weapons, shields, advanced drives, artificial gravity, teleportation and autonomous intelligence. Test whether logistics and pursuit still work under each combination before offering it.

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

### From physical geography to settlement
- Stellar catalogue proposal — O, B, A, F, G, K and M stars, white dwarfs, neutron stars and black holes. Mass, radius, temperature, luminosity, age, metallicity and radiation inform planetary conditions and habitable zones. Weighted frequencies can favour interesting play. Stellar evolution is unnecessary for the prototype.
- Planets — reserve non-overlapping orbital bands for rocky, molten, temperate, gas and ice worlds, moons and belts. Include rogue bodies where useful. Composition, magnetic field, geology, biological activity and water can influence hazards, farming, mining and research. Decide on orbital movement separately from initial placement.
- Resources — combine seeded regional density fields with local geology. Overlapping concentrations of metals, hydrogen, rare minerals and agricultural capacity give regions complementary needs. Avoid uniformly self-sufficient systems.
- Settlement — central connections can attract trade hubs, a narrow passage may become a fortress and remote systems may harbour pirates. Let actual traffic, supply, war and migration determine which possibilities survive.
- History — accelerated pre-play simulation may leave ruins, monopolies, frontier settlements, family rivalries, lost technology, wreck fields and forgotten routes. Record their causes. A wreck can identify its builder, owners and last battle.

Proposed generation order in detail — layout, stellar properties, planetary bodies, resources, connections, habitability, origins, factions, infrastructure, population, opening accounts and inventories, simulated history, validation and finally player insertion. The physical generator can be tested independently of civilisation.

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

### Economic warfare and recovery scenarios
Food processing turns biomass into supplies for workers. Mining vessels themselves require fuel, maintenance and replacements. Interrupting either flow may close a factory even while ore is plentiful. Treat repairs, ammunition, supplies and crew pay as ongoing operational costs where applicable.

A player could corner fuel supplies, capture a shipyard, interdict food, raid lightly escorted traffic, fund a rival, break a monopoly or trigger a change in policy. Lost military capacity returns only as fast as budgets, skilled crews, components, transport and shipyards allow. A player can profit as a supplier without firing a shot.

Example simulation test — a rich discovery attracts miners, refining and migration. Pirates follow valuable cargo. Insurance and escort costs rise. A government expands patrols, its neighbour mobilises and the original firm relocates. Check that each step has a plausible cause and that the chain can stop when conditions change.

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

### From one vessel to a faction
Proposed organisation view — group ships, facilities and people into mining, manufacturing, trade and security divisions under managers. Allow standing orders such as a 30-day input reserve, priority for internal naval contracts, a fixed reinvestment share or an escort threshold. Display who can override a rule and what it costs.

The player may establish colonies, attract population, acquire competitors, hire mercenaries, control territory and eventually govern. Keep planetary development, migration, unrest, public finances and industrial policy linked to actual regional conditions. A player can also remain an employee, salvager or haulier indefinitely.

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

### Promotion and capacity experiments
Track statistical residents, optional lightweight background identities, active individuals and deceased historical records separately. Only active individuals consume the hidden active-character budget. Background records could store occupation, experience and location cheaply. Test whether that extra tier earns its cost before implementing it.

An illustrative 25,000-slot budget assigns soft targets of 2,000 to administration, 5,000 to military, 3,000 to corporate management, 6,000 to independent captains, 2,000 to criminal groups, 1,500 to specialists, 4,500 to general opportunities and 1,000 to a reserve. No preferred occupation bypasses the cap. Compare this against regional demand to prevent mature regions monopolising opportunities.

A boom might promote a business owner, unemployment a smuggler, a discovery a researcher, recruitment a local specialist and a succession crisis a relative. A freighter purchase creates a captain vacancy. An experienced first officer can advance without consuming another slot. Retired or bankrupt characters remain active until death.

### Skills, personality and relationships
Proposed attributes include command, piloting, engineering, commerce, administration, diplomacy, intrigue, science, charisma and intelligence. Let experience and training change capabilities. Keep capability distinct from intent.

Ambition, greed, honour, paranoia, vindictiveness, compassion, loyalty, cowardice, recklessness, patience, industry, corruption, idealism, prejudice and opportunism can influence choices. A greedy manager might divert funds, a cautious admiral hold reserves and a compassionate governor divert supplies to civilians. Show observable consequences without revealing hidden motives automatically.

### Succession and player death
A founder’s child may inherit shares while a board appoints someone else as CEO. A fleet commander may retain military authority without inheriting the company. Track ownership, office and personal loyalty separately.

Proposed play modes include reload, heir, organisational successor, a fresh character in the same galaxy, observer and permanent death. Decide later how much the successor knows, inherits and controls. Preserve consequences across lives without granting automatic access to a predecessor’s secrets.

### A succession worth playing
A founder's spouse inherits shipyard shares. The founder supplies both sides of a war, is exposed by a former partner and dies. The next playable character could be a naval officer who dislikes the company but inherits stock. Their sibling might run it. Another heir might try to buy control through intermediaries. Test the separation of shares, access, legal claims, command, personal loyalties, debt and political exposure.

Proposed death modes are Classic (reload), Dynasty (heir), Succession (organisation member), Reincarnation (a new promotion), Observer and Ironman (final death). In a fresh life the former company may be a customer, competitor or employer. Its ships and relationships persist. Family trees, service histories, CEOs, discoveries, conflicts and obituaries remain searchable without simulating the dead.

## 07 / Power, information and storytelling
Agreed — characters influence institutions. The player should be able to recognise most significant developments through ordinary play. Longer explanations belong in optional views.

### Political behaviour
Governments tax, regulate, procure ships and negotiate. Corporations invest and compete. Colonies consume, grow, migrate or revolt. Military commands allocate finite ships. Captains weigh orders against survival, ambition and personal loyalty.

A regional admiral rebels. One captain follows a friend, another follows the government and a third withdraws. Their choices split a real fleet. The rebels inherit only the ships, ammunition and supply access they can retain.

Proposal — elections, inheritance, shareholder votes, military appointments, religious councils and merit selection could produce different succession outcomes. Keep citizenship, culture, religion, heritage and membership distinct from biology. Humans alone can support rival societies.

### Knowledge and intrigue
Characters act on what they know. Store source, age and confidence for market reports, fleet sightings and political intelligence. Sensors, employees, informants and subscriptions can extend coverage. A stale report must be distinguishable from a live contact.

Candidate schemes include industrial espionage, bribery, poaching, blackmail, sabotage, contested inheritance, coups and hostile takeovers. A stolen prototype changes hands. A sabotaged factory loses output. Test whether players can discover causes and respond before expanding the scheme catalogue.

### Institutions and schemes under consideration
Potential governments include democracies, hereditary or feudal dynasties, corporate republics, military juntas, technocracies, oligarchies, theocracies, pirate confederations and decentralised collectives. Their leadership rules determine who can appoint, replace or challenge an office holder. Conflict can produce secession, authoritarian rule or a company that claims sovereignty.

Separate wealth, political authority, military command, industrial capacity, technical knowledge, personal networks and intelligence. A fuel producer can influence a navy without owning a warship. A captain's loyalty to an admiral can conflict with their oath to a government.

Further possibilities include election interference, separatist funding, fabricated incidents, shell companies, insider trading, arranged marriages, seduction, kidnapping, assassination and revenge. Physical access matters. Reaching a protected officer or removing a prototype requires a plausible opportunity. These ideas depend on information, relationships, access and consequences being playable first.

### Communication hierarchy
1. Show the consequence through queues, wrecks, patrols, changing colours, market prices and available contracts.
2. Surface brief, filterable alerts for relevant changes. Group routine deliveries and suppress duplicates.
3. Use short transmissions for immediate choices such as inspection, negotiation or evasion.
4. Offer optional news, corporate histories, family records, ship provenance and intelligence reports.
5. Interrupt only when a consequential decision needs the player. Put supporting detail behind the choice.

### Docked experience
Working design — illustrated station scenes with market, outfitting, shipyard, warehouse, administration, contracts and personnel services. A concourse presents contacts physically present. When a captain departs, their portrait leaves the local roster. No walkable interior is needed for the baseline.

### Communication examples
A blockade appears as warships, backed-up haulers and emergency contracts. An embargo changes customs inspections and smuggling opportunities. A bankrupt company lists ships for auction. An inheritance changes the ownership panel. Pair these signals with short alerts, optional portrait calls and a searchable GalNet for market reports, wanted notices, rumours, scientific news and political changes.

An inspection transmission can offer compliance, clearance, negotiation or evasion. Reserve interruptions for decisions such as a mutiny or time-limited buyout. At a station, use the concourse for hiring, passengers, personal meetings, private deals, intelligence or illicit contacts. Dockside activity, available services and illustrated scenes distinguish mining outposts from major habitats.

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

### Hull variants and manufacturer identity
A single frigate sprite might serve as a hauler, patrol craft, interceptor, missile boat, electronic warfare platform, escort, smuggler, pirate conversion or survey ship. Let cost, stock and mission drive the fit. Balance engine thrust and efficiency, lateral acceleration, shield arc and recharge, armour thickness, weapon traverse, sensors, command range, crew experience, software and specialised holds.

Keep manufacturer visual identities and catalogues authored. Heavy industry, cheap utilitarian craft, military armour, luxury transport, frontier repairability and experimental hardware are candidate families. Corporate ownership, mergers, closures and support for obsolete hulls can change during play. A ship can outlive its builder. Do not generate hull geometry, turret anchors or animations at runtime.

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

### Scale experiments
Early framing ideas put roughly 2–5 km across the pilot view, 10–30 km across tactical view and 50–500 km across fleet view. System and galactic views can use symbols, grouping and overlays for population, exploration, market imbalances, territories and historical borders. Test legibility and response time before adopting any distances. Zoom must not alter physical relationships.

Compare compressed systems, separate cruise and combat speeds, traversable regions joined by transit, in-system jumps, realistic distances with fast drives and time acceleration. A freighter at an illustrative 5 km/s covers 1,000 km in 200 seconds but takes over 55 hours to cover a million. Test detection, fuel, interception, pursuit and blockade bypass for every travel model.

At the wheel, distant combat may appear first as a radar signature, a range and bearing cue, or a drone report. Give an observer a quick return to their ship. When zooming out, preserve a live fight through readable icons and major impacts. Test whether the player can fly through an unrelated battle without a forced encounter transition.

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

### Tuning and continuity test
Expose time, ageing, production, construction, size, route distance, resource density, travel speed, combat speed, acceleration, promotion rate and active cap as independent development controls where feasible. Hold a seed fixed and compare one change at a time. No tuning value fixes the final scale.

Replay a nearby 45-ship encounter, a distant 120-ship engagement and a 350-ship battle elsewhere. Compare losses, supply use, arrivals and retreats with and without observation. Test switching control between fighter and fleet, ordering reinforcements while zoomed out and returning to the fighter. The battle sizes are proposed test loads.

### Engine and language
Agreed — use Godot 4 .NET with C# for the client and start the independent generator and simulation in C#. Use X and Y for galaxy generation, travel, combat and rendering. Distances and routes have no hidden depth component.

Proposal — consider Rust for isolated batch calculations only if profiling shows a bottleneck and end-to-end tests justify the maintenance cost.

### Open engineering choices
Consider data-oriented storage, fixed simulation steps with scheduled events, utility-based decisions, hierarchical planning, JSON definitions, versioned saves and optional Lua scripting. Save format and mod API remain open.

### Engineering alternatives
Keep core identifiers, generation settings and random streams usable from the CLI and tests. Future simulation, combat and persistence libraries should depend on shared C# data contracts. Coordinate orders and snapshots through the simulation. Maintain an independent combat arena for fitting, AI battles, reinforcements and performance tests.

Double-precision world coordinates and camera-relative drawing reduce precision loss at large distances. Ship translation, velocity, acceleration, traversal, collision and projectile paths remain in X/Y with one rotation angle. Art may use lighting, shadows, parallax, glow and dust for apparent depth. Consider separate cached map layers, culling, instancing and zoom-dependent labels as measurements justify them.

Use ordinary domain objects for rich state. Explore contiguous arrays for hot movement data, spatial indexing and batched path queries. Profile before committing to ECS, multithreading, vectorisation or a Rust library. First improve algorithms and C# data access. If native code still helps, batch many requests through a C-compatible interface using .NET interop. Define ownership, error handling and deployment, retain a reference implementation and compare end-to-end costs and deterministic outcomes.

No Rust dependency is required. The initial toolchain uses executable tests and a custom benchmark harness. xUnit and BenchmarkDotNet were candidates. JSON snapshots are available, while a versioned binary save format, event history and Lua mod scripting remain open.

### Developer observatory
Inspect an entity’s inventory, accounts, relationships, orders, knowledge and decision history. Pause, step, accelerate, reproduce a seed, inject a shortage and trace recovery. Keep omniscient developer views separate from player intelligence.

### Long-run simulation experiments
Headless CLI commands (`simulate`, `combat`, `autonomy`) advance worlds and export JSON economic, combat and persistence reports. Run alternate policies against the same initial world, ranging from short commodity shocks and blockades to multi-year autonomous histories. Compare survival, freight availability, wealth concentration, domination by a single faction and recovery after disruption. Record simulation speed alongside conservation and economic outcomes.

Try different ratios of battle duration, trading journeys, production, construction, ageing and historical time. Compare a 100-hour playthrough spanning a few years, one lifetime or several generations. There is no selected ratio. Check that a firefight does not consume implausible portions of a career and that a change to route length does not silently collapse supply.

## 11 / Prototype plan and evidence
Proposal — establish a small working loop before locking the universe size or expanding the content catalogue. These are evidence targets, with no delivery dates attached.

### P1 · Galaxy explorer (implemented in Galaxy Lab 0.1–0.4)
Generate, pan, zoom, select a system, inspect bodies, overlay resources and routes, save and reload. Repeat a seed and compare positions. Exercise disconnected networks and check that viable starts can be identified.

### P2 · Headless economy (implemented in `Economy/` & CLI `simulate`)
Begin with ore, a mine, a hauler, a refinery and a buyer. Trace inventory and money through one complete cycle. Interrupt the route, inspect the shortage and restore service. Expand to competing firms and multi-tier supply chains with strict double-entry monetary and physical mass-balance reconciliation.

### P3 · First playable voyage (implemented in `Economy/Player.cs` & Viewer `Voyage` mode)
Pilot one authored ship (`Kestrel Light Freighter`) with 2D inertial flight, docking rings, and lane jumps. Accept shortage-driven jobs, load physical cargo, navigate, dock, sell at live scarcity prices, refuel and refit modules while competing NPC haulers operate on the same conserved ledger. Confirmed that relieving a starved refinery restores production immediately.

### P4 · Combat comparison (implemented in `Combat/` & Viewer `Combat` mode)
Independent 2D tactical combat engine (`Combat/`) with authored hulls (*Interceptor*, *Patrol Frigate*, *Kestrel Freighter*, *Raider Corvette*), directional front/rear shields, armor/hull, rotating turrets, heat, homing missiles, point defense, AI orders and reinforcements. Supports side-by-side Convoy Ambush comparison between Continuous Space + Strategic Zoom (Option C) and Instanced Arena (Option A), returns real destroyed cargo back to `EconomyWorld`, and scales to 45/120/350-ship engagements.

### P5 · Persistence and autonomy (implemented in `Persistence/` & Viewer `World` mode)
Strict hard-capped active character pool, statistical populations, archived historical dead, separated corporate shares/estates vs board CEO appointment, delayed vacancy promotion, autonomous corporate fleet expansion, delegated patrol fleets clearing blockades, and versioned mid-crisis Save/Reload (`WorldSave`) verified for exact deterministic continuation.

### P6 · Unified Campaign Vertical Slice (implemented in `Persistence/Campaign.cs` & Viewer `Campaign` mode)
Unifies P1–P5 into a single continuous playable campaign: deterministic **Hand of Fate** captain/archetype dossiers linked to an active character slot, **Fog-of-War** market intel aging (`LIVE` / `STALE` / `UNEXPLORED`), seamless transitions between Local Flight, Galactic Map and live **P4 Raider Encounters** (awarding conserved bounties and clearing blockades on victory, or triggering **Dynasty Succession** on defeat), and full Campaign Save/Reload (`CampaignEngine.Save`/`Load`).

### P7 · Enterprise, Fleet & Station Ownership (implemented in `Persistence/Enterprise.cs` & Viewer `Campaign` mode)
From one vessel to a faction: player firms can commission autonomous freighters that trade for profit on the shared conserved ledger, construct modular stations (`mine`, `refinery`, `fuel_depot`) with installable `storage` and `production` expansion modules, and deploy delegated player patrol fleets that clear lane blockades autonomously.

### Stress tests
Disrupt fuel supplies, bankrupt a dominant firm, isolate a settlement and trigger simultaneous wars. Check for duplicate orders, runaway wealth, permanent deadlocks and implausible recovery. Record processing time, memory, queue length and save size as the world grows.

### Development sequence
The original Galaxy Generator milestones ran from setup, seeded sampling and star placement to the viewer, additional shapes, stellar properties, links, planets, resources, system inspection, persistence and benchmarking. Benchmarking and automated tests moved forward to the outset. Treat full physical galaxy generation as a milestone separate from the first playable cargo run.

The broader sequence proposed an economy first, followed by faction expansion, budgets, abstract wars and political simulation, then player careers, tactical combat and deeper civilisation features. P3 brings one small player voyage forward so flight and logistics can be evaluated without waiting for complete politics. No commercial release date, staffing or production estimate is assumed.

### Scale hypotheses only
A proposed small test would use 10 systems, 3 factions, 10 firms, 20 goods, 50 stations and 300 ships. Larger ideas included 500–2,000 systems, 50,000–250,000 persistent ships, 10,000–50,000 active people and 200–500 local combatants. None is a performance promise. Increase one dimension at a time and report the hardware and workload.

Other early scale examples included 12–25 major factions, 50–200 minor factions, 5,000–20,000 stations, 500–2,000 colonies, 100–300 commodities, 15–25 ship classes and 100–200 hulls. The optional background tier might hold 100,000–1,000,000 lightweight identities. Statistical and archived populations have separate storage costs. These ranges are independent experiments and do not constitute one required workload.

## 12 / Decision and deferral register
Version 0.5 (26 December 2026) records completion of Galaxy Lab 0.2–0.4 and the P2–P5 prototype harnesses (economy, observatory, playable voyage, combat comparison and persistence/autonomy) plus the nested `Voidwright-main` repository layout. Version 0.4 (26 December 2026) restored design detail and recorded the initial Galaxy Lab 0.1 and CI baseline. Version 0.3 adopted Godot .NET, C# and fully 2D space. Version 0.2 established the name and personal scope. Keep this register with the design. When a decision changes, record the date, evidence, affected systems and replacement decision.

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

### Additional open decisions
- D13 · Celestial motion — static generation is sufficient to prototype geography. Evaluate moving planets only after navigation, docking and interception can be measured.
- D14 · Travel and connectivity — test gate graphs against hyperspace, jump range and hybrid routes before promising every combination. Preserve intentional isolation and validate starter access.
- D15 · Performance — defer ECS, worker scheduling and native acceleration until profiling identifies a specific limit. Compare with equivalent C# results before adoption.
- D16 · Population diversity — keep biology separate from citizenship and culture. Later species definitions might supply lifespan, maturity, respiration, environmental tolerances, consumption and authored art sets.
- D17 · Content scope — defer technology progression, elaborate government change and expanded espionage until their economic and character prerequisites work. Start with defined equipment and recipes.
- D18 · Persistence — test save and reload across generator versions, active journeys and changing ownership. Exported JSON alone does not meet this requirement.

### Next review
Playtest all five live modes (`Lab`, `Obs`, `Voyage`, `Combat`, `World`) to settle D01 (Option C Continuous + Strategic Zoom vs Option A Arena), D02/D03 (scale and time ratios), D04 (active character ceiling and vacancy delay), D05 (travel model defaults) and begin handcrafted art asset integration.

## 13 / Galaxy Lab & prototype implementation record
This snapshot describes the public IROverRated/Voidwright repository at v0.5 (Galaxy Lab 0.4 + P2–P5 prototypes) on 26 December 2026. The design document version, prototype release and map format are independent.

### What runs today
- Voidwright uses Godot 4.8 .NET and C# targeting .NET 10. Four engine-independent C# libraries — `Galaxy/` (0.1–0.4 generation, routing, topology, catalogue, regional resources, presets, v1/v2/v3 snapshots), `Economy/` (P2 headless economy + P3 player actions), `Combat/` (P4 tactical combat comparison) and `Persistence/` (P5 capped characters, succession, autonomy and versioned Save/Reload) — power both `Cli/` and `Viewer/`. `Tests/` is a standalone regression executable (120 tests). `Reports/` holds local v1 reference data.
- Launch `Galaxy Lab.cmd` on Windows and switch between five live modes in the top-left switcher: **Lab** (0.1–0.4 galaxy generator, overlays and System Viewer), **Obs** (live Economy Observatory), **Voyage** (P3 playable *Kestrel Light Freighter*), **Combat** (P4 Option C Strategic Zoom vs Option A Arena) and **World** (P5 autonomous sector, succession crisis test, delegated patrols and mid-crisis Save/Reload). The headless smoke test verifies startup and execution across all five modes.
- Map version 3 stores `StarSystem` positions, deterministic names, `Star[]` records (single/binary/trinary across O/B/A/F/G/K/M/WD/NS/BH with mass, radius, temperature, luminosity, age, metallicity and radiation), `OrbitalBody[]` in strictly non-overlapping AU bands (`molten`, `rocky`, `temperate`, `gas`, `ice`, `belt`, `rogue` with gravity, temperature, atmosphere, water, habitability, moons and local deposits), `SystemResources`, typed `Lanes` (`lane`, `gate`, `local`, `jump`), `Clusters` and `Voids`.
- Placement uses deterministic SplitMix64 streams with independent streams for placement, cluster/void anchors, system names, stars, orbital bodies, regional resource density fields and routing. Changing shape never relocates clusters/voids or alters stellar/body geometry; changing routing never changes systems/resources; changing `ResourceAbundance` scales deposits without relocating stars or altering lanes.
- Four routing modes are implemented: `prim` (legacy MST + 2nd-nearest), `delaunay` (X-sorted sweep-line 2D Bowyer–Watson triangulation + Kruskal MST + selective extra chords), `hybrid` (gate backbone + fast local intra-cluster links) and `free` (ranged jump network). Optional `MaxLaneLength` enforces a hard distance cap and rejects disconnected networks unless `AllowDisconnected` is explicitly enabled.
- `Topology.Analyze` and the CLI `topology` / `inspect` commands report connected components, largest component size, isolated systems, dead ends, Tarjan bridges and chokepoints (articulation points), lane length statistics, viable start counts and Brandes betweenness centrality hubs.
- Local Release measurements on seed 42 spiral (25 runs after 5 warmups, 1,000 systems): `prim` median 6.97 ms / p95 9.64 ms (1.70 MB allocated); `delaunay` median 6.81 ms / p95 14.26 ms (2.03 MB allocated). At 10,000 systems, `delaunay` runs in 85.05 ms median (over 3× faster than v1 dense Prim while generating full stellar/body/resource catalogues).
- **P2 Headless Economy & Observatory (`Economy/`, `Viewer/ObservatoryMode.cs`)**: Pure C# deterministic fixed-step economic simulator with closed-loop integer monetary conservation (`LaborPool` + firm accounts), exact per-commodity physical mass-balance auditing (`EconomyChecks.Reconcile`), dynamic scarcity buy/sell quotes with quote age, atomic stock/space/cash escrow reservations, safe Dijkstra rerouting around lane disruptions, raider cargo interception, physical fuel burn/refueling, explainable hauler `StatusReason` & `DecisionHistory`, built-in `minimal` and `frontier` scenarios, live Godot Observatory mode (Play/Pause/Step/Speed, live blockade & raid injection, hauler/station inspection), and CLI `simulate` / `benchmark --module economy` (~12,150 ticks/sec on `frontier`).
- **P3 First Playable Voyage (`Economy/Player.cs`, `Viewer/VoyageMode.cs`)**: Playable *Kestrel Light Freighter* sharing the live `EconomyWorld` and conservation ledger with competing NPC haulers. Supports 2D inertial local flight (`WASD`), station docking (`E`), jump beacons (`J`), seamless Local Flight ↔ Galactic Map view (`M`), live scarcity trading, urgent shortage contracts with completion bonuses, refueling, and Cargo/Engine/Fuel refits.
- **P4 Combat Comparison (`Combat/`, `Viewer/CombatMode.cs`, CLI `combat` / `benchmark --module combat`)**: Engine-independent fixed-step (`30 Hz`) 2D tactical combat simulation with authored ship hulls, directional shields, armor/hull, rotating turrets with traverse limits, weapon heat, homing missiles, point defense, AI fleet orders (`Attack`, `Escort`, `Retreat`, `Hold`), ship switching, reinforcements, and exact `ApplyOutcomeToEconomy` cargo-loss handoff. Godot Viewer provides seamless wheel zoom across Pilot → Tactical → Fleet views alongside Continuous (Option C) vs Arena (Option A) comparison. Local benchmarks: 45-ship battle in 20.2 ms, 120-ship in 72.6 ms, 350-ship (400 ticks) in 105.6 ms.
- **P5 Persistence & Autonomy (`Persistence/`, `Viewer/WorldMode.cs`, CLI `autonomy`)**: Autonomous universe running without the player with strict hard-capped active characters (`ActiveCharacters.Count <= HardCap`), zero double-counting against statistical populations and archived dead, share/estate inheritance separated from board CEO appointment, delayed vacancy refills, autonomous corporate fleet expansion, delegated patrol fleets clearing blockades, and full versioned mid-crisis JSON Save/Reload (`WorldSave`) preserving exact deterministic continuation.
- **P6 Unified Campaign Vertical Slice (`Persistence/Campaign.cs`, `Viewer/CampaignMode.cs`, CLI `campaign`)**: Stitches P1–P5 into one playable campaign with Hand of Fate starts, Fog-of-War market intel aging, live in-system P4 tactical combat encounters (bounties + blockade clearing + cargo loss conservation), playable Dynasty Succession on captain death, and full Campaign Save/Reload.
- **P7 Enterprise, Fleet & Station Ownership (`Persistence/Enterprise.cs`, `Viewer/CampaignMode.cs`, CLI `enterprise`)**: Player-owned autonomous freighters, modular stations (`mine`, `refinery`, `fuel_depot` + `storage`/`production` modules) and delegated patrol fleets all operating on the shared conserved economy and autonomy ledger.
- CI runs the 126-test regression suite, validates 1,000 seeds per shape across all six shapes plus 500 seeds each for `delaunay`, `frontier` and `archipelago`, verifies P2 economy conservation, P4 combat comparison, P5 autonomy conservation/caps, P6 unified campaign loop, P7 enterprise ownership, benchmarks generation and runs the 6-mode headless Godot smoke test.

### Physical generator & prototype backlog status
1. Done (P1 · 0.1–0.4) — Six galaxy layouts, independent clusters and voids, Delaunay/hybrid/free routing, Tarjan/Brandes topology diagnostics, multi-star catalogue, non-overlapping orbital bodies, regional resource fields, overlays, System Viewer and v1/v2/v3 snapshots.
2. Done (P2 & Observatory) — Headless economy simulator (`Economy/`) with double-entry conservation, route disruption/recovery, raider interception, competing multi-firm `frontier` scenario, and live Godot Economy Observatory mode.
3. Done (P3) — First playable voyage (`Economy/Player.cs` + `Viewer/VoyageMode.cs`) with 2D inertial flight, docking, lane jumps, live scarcity trading, urgent shortage contracts, refueling, and module refits.
4. Done (P4) — Combat comparison engine (`Combat/` + `Viewer/CombatMode.cs`) with Option C Continuous Space + Strategic Zoom vs Option A Arena, authored hulls, directional shields, point defense, economy cargo-loss handoff, and 45/120/350-ship benchmarks.
5. Done (P5) — Persistence & autonomy (`Persistence/` + `Viewer/WorldMode.cs`) with capped active characters, succession/estate separation, archived history, delayed promotion, delegated patrols, and mid-crisis Save/Reload. All five initial prototype evidence milestones (P1–P5) are complete and ready for playtesting, art asset integration, and decision review (Section 12).

## 14 / Verification and collaboration
Agreed — build the headless CLI alongside the generator and automate correctness tests and performance measurements from the beginning. Keep this document focused on design. README.md holds runnable commands, AGENTS.md governs parallel work and .github/workflows/ci.yml defines automation.

### Reproduce a result
From the repository root on Windows, use these examples. Change the output filename to preserve earlier exports.
- .\voidwright.cmd generate --preset frontier --systems 1000 --seed 12345 --out my-map.json
- .\voidwright.cmd topology --preset archipelago --systems 500
- .\voidwright.cmd inspect --input Reports/example.json
- .\voidwright.cmd simulate --scenario minimal --ticks 260 --disrupt-tick 80 --restore-tick 160 --trace true
- .\voidwright.cmd simulate --scenario frontier --ticks 300 --seed 42 --raid-tick 90
- .\voidwright.cmd combat --scenario convoy --mode continuous --seed 42
- .\voidwright.cmd autonomy --ticks 300 --cap 18 --crisis-tick 120
- .\voidwright.cmd validate --shape spiral --routing delaunay --systems 100 --seeds 1000
- .\voidwright.cmd benchmark --module galaxy --systems 1000 --routing delaunay --seed 42 --runs 25
- .\voidwright.cmd benchmark --module economy --scenario frontier --ticks 300 --runs 25
- .\voidwright.cmd benchmark --module combat --ships 120 --ticks 600 --runs 5
- .\voidwright.cmd test
- .\voidwright.cmd smoke
- .\voidwright.cmd viewer

A failed sweep reports the first failing seed. Repeat the same shape, count, arms and spacing with that seed and a single validation iteration. Compare coordinates and lanes before changing any fixture. JSON goes to stdout when no output file is supplied. Invalid CLI input returns a nonzero exit status.

### Continuous integration
Voidwright CI runs on pushes to main, pull requests and manual dispatch. One Windows runner executes the 120-test regression suite, validates 1,000 seeds per shape across all six shapes plus 500 seeds each for `delaunay`, `frontier` and `archipelago` (7,500 shape/seed combinations), verifies P2 economy conservation (`minimal` disruption/recovery and `frontier` raid), P4 combat comparison, P5 autonomy conservation/caps, and benchmarks galaxy generation. A separate runner verifies the Godot 4.8 .NET archive, builds the viewer and checks for `Atlas OK` across all five modes without engine errors. Public CI uses read-only repository permissions.

Historical v0.1 run 52009765010 established the original 25-test / 2,000-seed baseline.

### Generation & simulation measurements
Each Release galaxy benchmark repeats spiral seed 42 after five warmups (25 measured runs excluding startup, validation, file output and rendering):
- v0.1 baseline (dense Prim, illustrative attributes) — 100 systems: local 0.12 / 0.18 ms (hosted 0.1525 / 0.2156 ms, 50,368 B); 1,000 systems: local 3.69 / 5.05 ms (hosted 5.0467 / 5.6731 ms, 491,736 B); 10,000 systems: local 267.32 / 284.51 ms (hosted 280.3468 / 289.3888 ms, 4,838,160 B).
- v0.4 / v0.5 current (full multi-star, orbital body & regional resource catalogues) — 1,000 systems `prim`: local 6.97 / 9.64 ms (1.70 MB); 1,000 systems `delaunay`: local 6.81 / 14.26 ms (2.03 MB); 10,000 systems `delaunay`: local 85.05 / 96.54 ms (over 3× faster than v0.1 dense Prim).
- P2 Economy (`frontier`, 15 systems, 300 ticks, 25 runs) — local 24.69 ms median (~12,152 ticks/sec).
- P4 Combat (`skirmish`, continuous 30 Hz) — 45 ships (385 ticks): 20.2 ms; 120 ships (402 ticks): 72.6 ms; 350 ships (400 ticks): 105.6 ms.

The run summary reports timings and allocations. The galaxy-results artifact retains validation, simulation and benchmark JSON files for 30 days. Allocation is distinct from peak memory. Hosted timings are diagnostic. Compare changes on the same machine before claiming a regression.

### Repository practice
The primary checkout is `Projects/Voidwright/Voidwright-main` under Test Runner Playground, with any concurrent sibling worktrees created under `Projects/Voidwright/`. Shared development tools live outside Git and are resolved by `voidwright.cmd` at `../../../Tools` (with fallback to `../../Tools`). The Windows launcher uses dotnet-10.0.405, Godot_v4.8-stable_mono_win64 and Voidwright-cache when available. Keep credentials, build outputs and machine-specific profiles out of source control.

Use one integration owner and separate checkouts for concurrent writers. Agree on shared contracts and file ownership first. Record the base revision, changes, test evidence and remaining dependencies. Follow AGENTS.md for handoffs and the repository skills for architecture review, blocker recovery, explicitly requested unattended batches and authorised worktree retirement.

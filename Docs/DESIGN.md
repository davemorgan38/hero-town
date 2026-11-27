# Hero Town — Design Decisions

Living record of decisions made on top of the original concept notes
(`C:\Users\davem\Projects\hero town.txt`). Update as things change.

## Platform & tech
- PC / Steam. Unity 6.6 (6000.6.10f1), URP, 3D models with a fixed isometric camera.
- Art: KayKit low-poly family (Medieval Hexagon, Adventurers, Skeletons, Forest Nature, Resource Bits; maybe Fantasy Weapons Bits). Do not mix in other art styles.
- Tools owned: Odin Inspector, Easy Save 3, Feel, DOTween Pro. Dialogue: Yarn Spinner (free).
- Architecture: game simulation (production ticks, hero needs, combat rules, world gen) in plain C# with no UnityEngine dependency; Unity layer only displays it and sends player input. Data defined as ScriptableObjects (edited with Odin).

## Time & saving
- 1 real minute = 1 game hour, so a game day is 24 real minutes (may halve/quarter after playtesting).
- Time runs continuously unless the player pauses.
- No offline progress: the game stops completely when closed.

## Inventories
- Separate stores: personal inventory (card tray), town store (shown at top of screen like a city builder), and each building's own input/output storage.

## Paths
- Path length matters via carter capacity per trip: throughput = capacity / round-trip time.
- Long links are slower but fixable with more carters. Building UI should show link throughput vs. demand.

## Heroes
- Level cap 20.
- Regular heroes die permanently. Town Heroes (hero house) cannot die.
- Scouts are heroes whose town needs are already met.
- A hero who dies in battle rises as an extra undead in that enemy group (same stats as the group, not stronger). Ideas: show them by name ("Risen Sir Aldric"); defeating the group recovers some gear / reputation.

## Combat (first prototype — expect heavy iteration)
- All heroes act automatically; cards enhance them.
- Two rows: front (2–3 slots) and back. Enemies target front first; melee attacks only from front, ranged/casters only from back. Some undead break this (wraiths reach the back row, archers hit back).
- Each hero has an attack timer (e.g. every 3 ticks) set by class/gear.
- Enemies show their next action (intents).
- Energy per round (~3) with 0–2 cost cards. Test against the original "one card per round".
- Each hero adds 2–3 cards to the deck; a fallen hero's cards become useless.
- Safety valves: retreat (costs reputation/loot) and a "death's door" downed state.
- Weaknesses (blunt/pierce/slash, fire/poison/ice…) are discovered on first hit and stored in a bestiary; scouting fills it in early.

## Enemies & threat
- Visible enemy groups grow the longer they are left. Cap the growth and show it on the map.
- Town raids that strengthen the longer you don't attack; town defences as a mid-game mechanic.

## First milestone
- Vertical slice of the opening: wake in the abandoned town, harvest lemons/wood, build the lemonade stand, make lemonade, satisfy the level 1 hero, fight the lone skeleton, area clears.

## Build status (vertical slice, playable)
Open `Assets/_Project/Scenes/Main.unity` and press Play.

Code layout:
- `Assets/_Project/Scripts/Simulation`: pure C# game rules (`GameSession` is the root). No UnityEngine references (enforced by its asmdef).
- `Assets/_Project/Scripts/Game`: Unity side. `GameController` (scene entry), `MapView` (hex maps), `Placeholders` (primitive stand-in models; swap for KayKit prefabs here), `UI/` (UI Toolkit built in code, styles in `Resources/UI/HeroTown.uss`), `TutorialDirector` (the opening script).
- `Assets/_Project/Tests/EditMode`: NUnit tests, including a full play-through of the opening.
- Content (items, nodes, recipes, buildings, cards, heroes, enemies) is ScriptableObject assets in `Assets/_Project/Content`, edited with Odin. `ContentDatabase.asset` lists them all; the GameController points at it. New asset: right-click > Create > Hero Town, then press "Collect all content assets" on the database. "Validate" checks for mistakes, and the Edit Mode tests run the same checks. Optional `Prefab` fields swap placeholders for real models.
- `Ids.cs`/`OpeningScenario.cs` in the simulation hold the ids code relies on and the opening map layout.

Controls: click to harvest/build/interact, drag building cards onto tiles, Build (in the card tray) opens the Build menu, Leave Town / Enter Town (or Tab, or click the town) switch views, R (or Paths) toggles the path tool (drag to lay, right-click to remove), WASD pans, wheel zooms, P pauses, Space advances dialogue, Esc closes panels.

Not built yet (deliberately left out of the slice):
- Storage buildings, stables, cart routes between areas, worker levels, paths in town (hero speed).
- World map, scouting, multiple areas, enemy group growth over time, raids.
- Damage types and weaknesses, rows beyond Front/Back targeting, VIP heroes, hero houses.
- Saving (Easy Save is installed, not wired up), random hero generation, returning heroes.
- Real art, animation, audio, game feel (Feel/DOTween installed, not used yet).

Next steps to consider:
- ~~Move content to ScriptableObjects~~ (done).
- Import the KayKit packs and replace `Placeholders`.
- ~~Workers + paths + an automated chain~~ (done: automated lemonade). Next: heroes arriving regularly (random generation, returning heroes), which also gives workers gold to be paid with.
- A multi-step chain with processing (e.g. mining camp -> smelter) and plain storage buildings.

## Areas, workers and paths: how it works now
- Paths: painted tile by tile in areas outside town (1 wood each, refunded on removal). Carters only walk on paths; neighbouring tiles connect directly.
- Gatherers (Lemon Picker, Forager, Woodcutter) need a worker and a connection (adjacent or by path) to their node type. Farms need fertile land, which is a terrain type: some areas will have lots, others none.
- Each carter slot is a worker who carries up to 5 items per trip to one destination and walks back, so longer paths mean lower throughput; add carters or shorten paths to fix it.
- The town sits at the centre of its first area (click it, or Enter Town, to go back in; Leave Town to head out). Carters bring goods home to it, into the town's shared stock (shown under the top bar; click it to drop off or take items). Town buildings with "Uses Town Stock" (the Lemonade Stand) cook from it when staffed; workers eat from it; building and path costs come from your cards first, then the town.
- Worker Homes house 2 each; a new worker moves in every half game hour (sped up for testing) while there's a free bed. Every 12 game hours is payday: each worker eats 1 food (and gold, currently set to 0 until heroes arrive regularly). The first missed payday is a warning; the second, the unfed workers leave and their jobs are emptied.
- Problems (no worker, not connected, output full, no ingredients) show as a red marker over the building, a toast, and the building panel's status line.
- All tuning (path cost, carter capacity/speed, payday, food/gold per worker, arrival time) is in the Rules section of ContentDatabase.asset.
- Gathering by hand takes a moment (1 to 1.5 seconds, set per node as Harvest Seconds); a bar shows over the resource. Clicking another resource switches to it.

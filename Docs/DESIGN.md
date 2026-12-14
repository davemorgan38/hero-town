# Hero Town — Design Decisions

Living record of decisions made on top of the original concept notes
(`C:\Users\davem\Projects\hero town.txt`). Update as things change.

The plan for progression (town levels, equipment and the biome ladder) is in `Docs/PROGRESSION.md`.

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
- Carrying is done by free workers (no per-building carters): throughput depends on how many workers are left without a job and how far they walk.
- Long walks are slower but fixable with paths or more free workers.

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

Controls: right-click a resource to gather it, right-click a simple building (lemonade stand, fruit stall, apothecary, sugar cane farm) to make one batch by hand, left-click to manage/interact, drag building cards onto tiles, Build (in the card tray) opens the Build menu, Leave Town / Enter Town (or Tab, or click the town) switch views, M (or World Map) opens the world map, Q / E rotate the view (also on-screen on the world map), mouse wheel or the map +/- buttons zoom, R (or Paths) toggles the path tool (drag to lay, right-click to remove), WASD pans, wheel zooms, P pauses, Space advances dialogue, Esc closes panels.

Not built yet (deliberately left out of the slice):
- Storage buildings, stables, cart routes between areas, worker levels, paths in town (hero speed).
- Cart routes and stables between areas (goods in far areas must be carried home by hand for now), town raids, the mountain warm-cloak gate, the necromancer finale.
- Damage types and weaknesses, rows beyond Front/Back targeting, VIP heroes, hero houses.
- Saving (Easy Save is installed, not wired up). More enemies and areas to send ready heroes against (they currently wait, then wander off).
- Real art, animation, audio, game feel (Feel/DOTween installed, not used yet).

Next steps to consider:
- ~~Move content to ScriptableObjects~~ (done).
- Import the KayKit packs and replace `Placeholders`.
- ~~Workers + paths + an automated chain~~ (done). ~~Heroes arriving regularly~~ (done). Next: the world map and more areas/enemies, so ready heroes have somewhere to fight.
- A multi-step chain with processing (e.g. mining camp -> smelter) and plain storage buildings.

## Areas, workers and paths: how it works now
- Paths: painted tile by tile in areas outside town (1 wood each, refunded on removal). Carriers walk over any open land (not water, mist or undead) at 2 s a tile, but only 0.6 s a tile from path to path; paths still link extractors to their nodes.
- Gatherers (Lemon Picker, Forager, Woodcutter) need a worker and a connection (adjacent or by path) to their node type. Farms need fertile land, which is a terrain type: some areas will have lots, others none.
- Carriers: every worker without a production job carries goods. They wait wherever they last dropped something off. When a building in the town's area has output wanted somewhere (the town takes anything; producers take their ingredients), the nearest idle carrier walks over, takes up to 5 and delivers it. The biggest pile goes first, unless the player prioritises a resource ("Carry first", in the building panel or the top-bar stock panel) for 2 game hours. Carriers only work the town's own area for now.
- The town sits at the centre of its first area (click it, or Enter Town, to go back in; Leave Town to head out). Carriers bring goods home to it, into the town's shared stock. The top bar shows the four biggest piles of one category (Materials, Food & Drink, Potions & Gear, Loot); hover for everything, pick which category the bar shows, or prioritise a resource; click to open the town and drop off or take items. Town buildings with "Uses Town Stock" (the Lemonade Stand) cook from it when staffed; workers eat from it; building and path costs come from your cards first, then the town.
- Worker Homes (6 wood + 5 stone, so only after the mist clears) house 8 each; a new worker moves in every half game hour (sped up for testing) while there's a free bed. Every 12 game hours is payday: each worker eats 1 food and is paid 1 gold. The first missed payday is a warning; the second, the unfed workers leave and their jobs are emptied.
- Problems (no worker, not connected, output full, no ingredients) show as a red marker over the building, a toast, and the building panel's status line.
- All tuning (path cost, carrier capacity and walking times, priority length, payday, food/gold per worker, arrival time) is in the Rules section of ContentDatabase.asset.
- Gathering by hand takes a moment (1 to 1.5 seconds, set per node as Harvest Seconds); a bar shows over the resource. Right-clicking another resource switches to it.

## Heroes arriving: how it works now
- Hero levels now come from the town level, not the rating (see PROGRESSION.md, Town level).
- After the opening, heroes arrive on their own: about every 2 game hours at a 3-star rating, faster with better reviews (0.5x at 5 stars, 1.5x at 1 star). No new arrivals while 4 are in town.
- New heroes are rolled from Hero Class assets (Fighter, Wizard, Cleric, Rogue, Ranger, Bard: stats, growth per level, cards, patience, tunic colour) plus a species (Species assets: Human, Dwarf and Halfling at first, more unlocked by town rating or visiting new biomes; each twists the class's signature card, see COMBAT.md) and a name from the Content Database. Level cap comes from reputation: level 2 at 3.5+ stars with 2+ reviews, level 3 at 4.5+ with 5+. Higher levels bring more gold, want two things instead of one, and lose patience faster; patience is also randomised per hero.
- Needs are drawn only from food/drink that town buildings make (currently Lemonade and Berry Bowl), so every request can be met.
- Heroes who leave alive can return after a game day away (35% of arrivals when anyone is eligible), with fresh needs and gold. Fallen heroes never return.
- Reviews: when all needs are met the hero reviews the town (5/4/3 stars by patience left); giving up waiting or running out of gold is 1 star; winning a fight is 4-5 stars. The Reviews button shows the rating and every review.
- Worker wages are on (1 gold per worker per payday). Watch early gold: wages start before many heroes have visited.
- Town shops with a full counter show "fully stocked" rather than a problem.

## Town look and levels
- Town tiles are grey (darker grey road) so it's obvious you're in town, until real art arrives.
- The town square holds the Town Landmark (once the Ruined Statue). It rebuilds itself as the town levels up, from ruins to a castle (see PROGRESSION.md, Town level).
- When a hero arrives wanting something nobody is making, a TIP suggests serving them by hand: which building makes it, the ingredients, and whether the town's stock has them.

## Post-battle needs (built with the world map)
- A visit has phases: arrival needs (1-2 early, maybe 6-7+ late game), then the compulsory fight, then optional post-battle needs that come from what happened in the fight: injured -> healing potion or healer; looted -> sell loot to the town; and so on, shaped by class/personality traits (a rogue loves to loot and sell).
- A post-battle need that can't apply (nothing looted) is skipped. When none are left the hero leaves.
- The review moves to when the hero leaves and covers the whole visit. Heroes who die leave no review.

## World map: how it works now
- Scouting now comes from the Ranger's Lodge, not heroes, and heroes can only fight groups scouts have spotted: see PROGRESSION.md, Scouting. Anything below about heroes scouting is out of date.
- Seeded world (Rules > World Radius, 5 = 91 areas): the town's area in the middle, rings of areas around it. Same seed, same world.
- Each area has a biome (Meadows for the 2 rings round the town, then wedges of Coast, Dark Forest, Swamp and Mountains, with the Volcano on the outer edge of the Mountains: see PROGRESSION.md, Biomes), a size (small/medium/large hex map), resources and terrain by biome, Meadows templates (Quarry, Farmland, Lake, Mixed, Barren) and undead groups. Tougher biomes have tougher undead (Enemy > First Step) and higher levels (+2 per step, +35% stats per level). The Necromancer's Lair is the Volcano's farthest tile.
- World Map (M): your areas show their biome; areas next to yours show through thin mist with a red marker if undead remain; the rest is fog. Click an area for what you know about it, then Go there / Look closer, Send scouts, or Fight the next group.
- You can always see an area's next group (but not what's in it). Scouts are ready heroes sent away for 2 game hours per ring; each uncovers up to 3 hidden things (resources, group make-up) and comes back still ready to fight.
- Groups fight in waves of 3. Undead destroyed in a lost or abandoned fight stay destroyed. Groups at the edge of your land gain a member every 16 game hours (up to +3). Beat every group in an area to claim it: the mist lifts and it's yours to build in, which opens up the areas beyond.
- After a fight: heroes below 60% HP want a healing potion (Apothecary: 2 herbs per potion), and heroes who looted (Rogues most often) want to sell to a Trading Post, where the town pays gold and keeps the loot (scrap iron, silver). Needs the town can't serve are skipped with a tip. The review comes when the hero leaves, averaging the whole visit; heroes who die leave none.
- Balance note: a single level-1 hero usually loses to a two-skeleton patrol without good card play; send two.

## Unlocks, Build menu and card tray
- Materials are discovered when you've had some (cards or town stock), can see a node that gives them (out of the mist), or an unlocked building can make them from known materials (a farm only needs wood, so sugar cane counts). Buildings stay hidden until every material they involve (cost, ingredients, node) is discovered; the Build menu says how many more are waiting. Hero requests only use buildings you've unlocked.
- Build menu filter (on by default): only town buildings in town, only area buildings outside it. Untick to see everything.
- Card tray tabs (after Factory Planner): All Cards / Buildings / Heroes / Resources / Goods, with counts. The tray flicks to Buildings when you make a building card, Heroes when a hero is ready, Resources when you gather. The Build card stays at the front of every tab.
- Town Gate at the end of the road: heroes arrive and leave through it; click it (or Leave Town / Tab) to head out. Clicking the town out in its area zooms you back in. Moving between town, areas and the world map now cuts with a short zoom rather than sliding sideways.
- Placing a building: a ghost of it follows the cursor; right-click or Q / E turns it a hex side at a time, and it keeps that direction once placed.
- Making things by hand uses your cards first, then the town's stock (same as building costs).

## Tutorial, needs and pacing (current)
- Tutorial: opening (Brannoc and the lemonade) -> meet the needs of 2 heroes by hand -> clear part of The Shanty Fields (the only area shown on the world map for now) -> meet 3 more heroes' needs -> clear the last group -> click the mysterious camp (the ?) -> cutscene: the former townsfolk come home -> build a Worker Home -> automate lemons (a free worker carries them home), farm, stand, berries, then staff the Fruit Stall. Every step has a checklist with progress bars; serving steps list what each waiting hero wants and how to make it by hand.
- Workers are locked until the camp is visited (Worker Homes and worker-only buildings hidden). The whole world map opens up at the same time. There is no wild sugar cane: the Sugar Cane Farm is hand-workable, so it unlocks before workers and a right-click grows one sugar cane into your cards. Later buildings (lemon picker, mines...) need workers.
- Hero needs are general: Thirst, Hunger (on arrival), Healing and Sell Loot (after a fight); Weapon and Sleep exist for later. Any item meeting the need will do, but items have a quality (1 = basic) and heroes expect 1 + (level-1)/3; less costs a star per point short. The hero panel shows the visit as squares: arrival needs, FIGHT (highlighted when ready), then "?" for possible post-fight needs.
- Arrivals: the tutorial keeps the quick pace. Afterwards there is always a hero at least every 6 game hours; more reviews and better ratings shorten it (speed = 1 + 0.25 x sqrt(reviews) x (rating - 1)/2), down to 1 hour. Tunable in Content Database > Hero Generation.
- Camera: rotate with Q/E, right-click drag, or the VIEW panel (now shown in every view); zoom with the wheel or +/-.
- Tutorial refinements: "go into town" before building the stand (town buildings only list in town); no separate "wait for Brannoc" task; every build task starts with "Gather X" lines for its cost; gather ticks stay ticked once the step they feed (making the item, building the card) is done. Story fights are 2 skeletons, then 4 (two waves). The camp's "?" only appears once both are won.
- World map clicks go straight into the area under its mist. In an area that isn't yours the top bar has Area info and Scout; scouting stays hidden until the tutorial opens the world.
- Paths: when a new path joins a hut to the town or to its resource, the route glows and sparkles rise from both ends. Path mode closes itself when you run out of wood, or 1.5 seconds after a link is made once you stop laying path. A paving-stone cursor shows while path mode is on.
- Placing a building right next to what it needs (or onto existing paths) celebrates the links the same way: the route glows and sparkles rise from both ends.

## Combat (current)
- See COMBAT.md. Cards act straight away; Fight! plays out the round in speed order. Enemies show their next move. Damage types, resistances, weaknesses, statuses (Vulnerable, Weak, Stun, Bleed), crits and damage ranges. Heroes' own attacks are small, so cards decide fights.
- Energy and hand size grow with the party (3/5 for one hero, up to 5/7).
- Punch (your own card) is held back for the final battle. The party picker has four slots (click or drag).

## Hero roster (current)
- Heroes are no longer cards in the tray. A roster down the right of the screen lists every hero in town or away: their state (Arriving, Waiting, Off to a building, Ready to fight, Scouting, In battle, Leaving), their visit as small chips (needs, the fight, after-fight needs), and a patience bar coloured green to red.
- A need nobody in town is meeting, while the hero stands waiting, shows as a red "!" chip with a red outline; the header counts heroes ready and heroes stuck waiting.
- Scouts show the area and the time until they're back, with a progress bar.
- Click a hero for the full panel. When a hero becomes ready their row flashes. The roster can be hidden with its Hide button.
- The VIEW controls are now a slim strip above the tray (tooltips give the keys); toasts sit to the left of the roster.
- Later: a flag for permanent Town Heroes.

## Placement, gate and quarry (current)
- Placing a building: dragging its card shows a see-through blueprint (blue where it can go, red where it can't). Dropping it leaves a blueprint that follows the mouse: turn it (buttons, Q / E or right-click), then left-click (or Enter) builds it where it is; Cancel (or Esc) puts the card back.
- In town, moving the mouse near the gate shows a bouncy yellow arrow pointing out through it (clicking the gate leaves town).
- Heroes standing on the same tile spread out in a small circle instead of sharing one spot.
- No stone around the starting town any more. The Shanty Fields are an old quarry (rocky ground and three outcrops), so stone, and with it Worker Homes, the Apothecary and the Trading Post, come once that area is won back. Stone has to be carried by hand for now: carting between areas isn't built yet.

## Art: KayKit
- Packs in `Assets/KayKit`: Adventurers, Skeletons, Medieval Hexagon, Forest Nature, Resource Bits, Fantasy Weapons Bits, plus the free samples. Their materials were switched to URP Lit using KayKit's URP conversion packages. The packages themselves aren't committed (`.gitignore`).
- We never edit KayKit's own prefabs. Each building, node, hero class and enemy has a small wrapper prefab in `Assets/_Project/Art/Prefabs` that holds the KayKit model at our scale: hex-pack pieces at 0.866, because KayKit hexes are 2 units across and ours are 1.73. Characters are at 0.36 and hold their weapons in their hand slots. The content assets point at these wrappers through their Prefab field; anything without one still uses its placeholder.
- Random heroes use their class's model (a new Prefab field on hero classes). Brannoc has his own (the Barbarian). Fighter = Knight, Rogue = hooded Rogue, Ranger = Ranger, Wizard = Mage, Cleric = Druid, Bard = Rogue with a mug. Skeleton = Skeleton Warrior, zombie = Skeleton Minion, wraith = Skeleton Rogue, necromancer = Necromancer.
- Heroes and skeletons share two animator controllers (`Art/Animation`): idle, and walk while the bool Moving is set. The map view sets Moving for heroes as they walk around town.
- **Ground tiles** (`Art/Tiles/TileArt.asset`, set on the Content Database): KayKit's grass and water hexes. KayKit tiles take their whole colour from one cell of the palette texture, so each other kind of ground (dirt, stone, fertile, path, town paving, town road, mist) is the grass hex with a recoloured copy of the palette. Tiles sit flush; the grid only shows while placing a building or laying paths. The old prisms are still there, unseen, to click on. **Paths** are KayKit road pieces: 13 of them, turned, cover every way to join a hex's edges, and the road colour is another palette cell in each ground material. Roads join neighbouring paths, buildings beside them and resources they link to a hut; a lone path tile keeps the stepping stones. The town street uses the same pieces. **Biomes** recolour the ground (Biomes list on the same asset): Dark Forest dark green, Coast sand with blue sea, Swamp murky with green-brown water, Mountains snow and dark rock, Volcano black rock and ash. Anything a biome doesn't list uses the shared colours; fertile land is the same everywhere so farm spots stay easy to see.
- The town is KayKit's town hall: the castle was tall enough to hide the Lemon Tree behind it.
- **Props by biome**: nodes can have a different model per biome (BiomePrefabs on the node asset). Oak trees are dark pines in the Forest, autumn-orange trees in the Hills, teal cypresses in the Marsh, KayKit's winter (teal, frosted) pines in the Mountains and dead trees in the Necropolis; Grassland keeps the hex-pack groves. Stone outcrops and silver veins are about twice the size they were (they were hard to see), the herb patch is grass tufts with small pink flowers, and enemy groups stand in a spaced-out formation so they can be counted.
- Not done yet: coasts, rivers and slopes, carriers (still placeholders), building variety per level, and the battle screen (2D).

## Saving (current)

- **Pause menu** (Pause button, P or Esc): the clock stops while it is open. Save under a name (the same name replaces that save), or load or delete a save. **F5** quick saves to "Quick Save" and **F9** loads it. You cannot save during a battle or a conversation.
- Saves are JSON files in the player data folder (`%USERPROFILE%/AppData/LocalLow/DefaultCompany/hero-town/Saves` in the editor). A save holds the whole game, tile by tile, with content referred to by id, so nothing is generated again on load. Loading restarts the scene and picks the save up, along with the view and the tutorial step it was on.
- Things that are only in motion are settled rather than saved. Carriers start fresh. A hero walking to a shop goes back to waiting for it. Arriving and leaving heroes walk on from where they stood. A removed item or building is left out, with a warning.
- **Old saves are thrown away, not converted.** Bump `SaveData.CurrentVersion` whenever the save format changes. Older saves stay listed but cannot be loaded; make new ones.
- Code: `Simulation/Save` (`SaveData`, `GameSession.Capture` / `Restore`), `Game/SaveSystem.cs` (files) and `Game/UI/PauseMenu.cs`. `SaveTests` checks that a save loaded and saved again gives the same file.

# Game progression and size

How the game grows from a ruined town to the final battle: town levels, hero equipment, and a world of
biomes that open one after another. Decisions agreed in discussion are marked **Decided**; the lists of
resources and buildings are a draft to edit. Nothing here is built yet unless it says so.

## The shape of the game

- **A slow build-up with a clear next goal.** At every stage the player knows what unlocks the next gate:
  beat the biome's boss, mass-produce the item that gets you into the next biome, then push in.
- **Decided:** build Meadows, Dark Forest and Swamp fully first. Mountains and Volcano get rough versions
  (terrain, enemies, a boss) until the earlier biomes play well.

## Town level

**Decided:** the town level comes from a hidden **town score** earned from reviews, weighted by the
reviewing hero's level.

| Review | Town score |
|---|---|
| 5 stars | +2 × hero level |
| 4 stars | +1 × hero level |
| 3 stars | no change |
| 2 stars | −1 × hero level |
| 1 star | −2 × hero level |

- The town starts at level 1 and levels up automatically when the score reaches the next threshold.
- **Decided: rising thresholds.** Later reviews come from stronger heroes and are worth more, so each level
  needs more score: a first draft of 20, 50, 100, 175, 275, then roughly +100 more each level. Tune by play.
- **Decided: the town never loses a level.** Bad reviews eat into progress towards the next level but can't
  drop the score below the current level's threshold.
- **Decided: show progress, not numbers.** The score stays hidden; a banner or star that fills up shows how
  close the next level is.
- **Decided: town level caps hero level.** It replaces today's cap from the average rating (for example,
  heroes up to twice the town level, up to 20). The average rating still sets how often heroes arrive.
- **Decided: the Town Landmark (once the Ruined Statue) rebuilds itself as the town levels**, so progress shows in the town without
  being a second system to manage.
- Levelling up unlocks new buildings and other things (exact list to decide).
- **Built:** the town score and levels, with the thresholds in the Content Database's Town level box (20, 50, 100, 175, 275, then +100 a level, up to level 11). A town of level T attracts heroes of level 2T-4 to 2T-1 (at least 1, at most 20), lower levels more often: level 1 gets level 1 heroes, level 3 gets 2-5, level 10 gets 16-19. The top bar shows the level with a bar towards the next (no numbers); the reviews panel shows each reviewer's level. The average rating still sets how often heroes arrive and when species unlock. KayKit has no statue, so the Town Landmark in the square (renamed from the Ruined Statue) is rebuilt in stages instead: ruins at level 1, cleared at 2, scaffolding at 3, nearly built at 4, a watchtower at 5, a church at 7 and a castle at 9 (the Level Prefabs list on the building). Nothing is unlocked by level yet.

## Hero equipment

**Decided:** every hero has three slots: **Armour**, **Weapon** and **Consumable**.

- **Tiers by hero level:** I at levels 1–3, II at 4–7, III at 8–12, IV at 13–17, V at 18–20. Level 1 heroes
  always arrive with tier I basics (a wooden sword, rag armour and so on) for free.
- **Upgrade needs:** a hero may want better armour or a better weapon, at random, but only if their current
  gear is below the best tier their level allows. The need can turn up even when the town sells nothing
  suitable: it goes unmet and costs a review, which pushes the player towards the next tier. They buy it if
  they have the gold.
- **Weapon families**, so each tier needs a handful of recipes rather than one per class:
  - Blades: Fighter and Rogue.
  - Bows: Ranger.
  - Staffs: Wizard and Cleric.
  - Instruments: Bard.
- **Armour:** one line per tier, at least at first.
- **In battle:** armour adds block at the start of each round, and a weapon adds damage to that hero's cards
  (the card power bonus already in the battle rules). Exact numbers to tune.
- **Consumable:** a healing, stamina (recover cards) or energy potion, carried into battle. It shows as a
  button on that hero's panel and can be used once in the fight, on that hero only.
- **Decided:** upgrade wants don't stop a hero fighting. They become ready anyway, and a missing upgrade
  costs a 2-star mark in their review. (As a need it would block them from ever fighting until the town
  sold tier II gear.)
- **Decided:** until the Dark Forest exists there's no tier II gear, so upgrade wants go unmet.
- **Decided:** heroes buy a potion themselves once ready, if they have the gold and the town has one on
  sale (no need, no penalty). Healing potions only for now; stamina and energy come with Dark Forest herbs.

### Built so far
- **Built:** every hero has an armour and a weapon tier (1-5). Level 1s arrive with tier I; stronger heroes
  arrive with the best tier their level allows or one below. Each slot below the best has a 40% chance of an
  upgrade want (Gear Want Chance). Weapon families come from the class: blades (Fighter, Rogue), bows
  (Ranger), staffs (Wizard, Cleric), instruments (Bard); gear names follow the resources table (Wooden sword,
  Copper sword...).
- A town shop with a suitable upgrade in its output serves it before the fight: right slot and family, a
  better tier they can use. Items become gear with the Equipment box on the item asset (slot, tier, family).
- **In battle:** +2 block every round per armour tier above I, and +1 damage on the hero's cards and own
  attack per weapon tier above I. Tier I adds nothing, so today's balance is unchanged.
- **Potions:** ready heroes buy a Healing Potion from a town shop; in battle a Drink potion button heals 8
  (once, only when hurt). A drunk potion is gone after the fight; an undrunk one is kept.
- Shown in the hero panel, the party picker, the roster (ARMOUR? / WEAPON? chips) and the battle plates.
- **Not built yet:** gear items to sell (tier II needs Dark Forest materials), stamina and energy potions.

## Scouting

**Decided: scouting is essential, not optional.** Heroes can no longer always see the next enemy and fight
it: they can only attack what scouts have found. Neither scouts nor heroes can do anything in a biome they
aren't prepared for.

### The Ranger's Lodge
- A town building. Workers assigned to it become **scouts** (heroes no longer scout; they only fight).
- Like every building, it can be levelled up to do more. Level 1 holds 2 scouts; upgrades add scout slots,
  faster trips, and the reach to scout further rings.
- **Decided: one kind of scout for now.** From lodge level 2 you choose a **focus** for each trip:
  - Enemies: spots groups and reveals what's in them.
  - Resources: reveals nodes, including rare ones.
  - Everything: slower.
- Trip reports can still talk like a geologist, ranger or hunter. Specialist scout types (a geologist more
  likely to find metals, a hunter more likely to learn about the enemies) stay an option for a later lodge
  upgrade if focus feels too thin.

### What scouts learn
Each area's knowledge goes up a stage with each trip:

| Stage | What you see | What you can do |
|---|---|---|
| Unknown | Plain mist | Send scouts |
| Glimpsed | The biome (the mist recolours: black for the Dark Forest, green for the Swamp), roughly how many enemy groups, the main resource | Fight the groups that have been spotted |
| Surveyed | What's in each group, every resource through the mist, whether the boss is here | Plan which group to fight next |
| Mapped | Hidden extras: rare nodes, treasure, events | Bonuses for being thorough |

### Trips
- Each scout takes provisions (food); trips take longer the further the area is from the lodge.
- In a gated biome, each scout uses up the entry item (a lantern each for the Dark Forest). Without it they
  come back without getting in: too dark to see, poison they can't stay in, and so on.
- Hero parties fighting in a gated biome need the item too, one per hero.

### Tutorial
- Scouts are workers, and in the tutorial workers only arrive after The Shanty Fields are cleared. So the
  town's own area and The Shanty Fields can be seen from the town walls (scouted from the start). Scouting
  is first needed when the wider world opens up, and the tutorial step there introduces the Ranger's Lodge.

### Built so far
- **Built:** the Ranger's Lodge, a town building (8 wood and 2 stone, 2 scout slots, available once workers
  are). Each trip takes one scout and 1 food from the town (Scout Provisions in the Content Database) and
  lasts 2 game hours per ring of distance. When the scout gets back the area moves up a stage:
  - Glimpsed spots the next group.
  - Surveyed spots and reveals every group, and shows every resource through the mist.
  - Mapped is the top stage.
- Heroes can only fight spotted groups, and only spotted groups show on the map. Heroes no longer scout.
- The town's area and The Shanty Fields start mapped, and claiming an area maps it.
- The area panel shows the stage, scouts on the way and why a scout can't go; the lodge's panel shows each
  trip. A new last step in the tutorial builds the lodge and sends a first scout.
- **Not built yet:** lodge levels and trip focus, and hidden extras at Mapped (apart from bosses, which only show up
  at Mapped). Entry items for gated biomes are built: see Biomes, The Dark Forest gate.

## Resting heroes

### The Inn
- **Decided:** once the Inn is built, **rest** becomes a need heroes can arrive with. They pay gold to rest
  at the Inn, like any other service. It's for heroes on their way in.

### The barracks
- **Decided:** a place to keep **ready** heroes (all needs met) so their patience stops running. For now
  the first ready hero goes in; later, dragging a hero from the roster onto it.
- **Upkeep is gold each payday.** There's no food cost: instead, every so often a hero in the barracks gains
  new needs and goes round the town meeting them, like a hero who's just arrived.
  - While they have a need, their patience runs. Meet it in time and it stops again; fail to and they leave
    town as normal, reviewing the whole visit. So kept heroes still need looking after.
  - Higher-level heroes already mark the town down for basic items, so a strong hero in the barracks
    effectively needs better food and drink.
- Swapping a hero out puts them back in the main pool with their patience running again.
- **Capacity grows with the barracks' level** (tied to the town level), and so does the highest tier of
  hero it can hold: level 1 holds one tier I hero (levels 1 to 3).
- **A trade-off:** heroes in the barracks don't leave, so they don't leave reviews. Keeping heroes stalls
  the town score.
- **Open:** do kept heroes gain experience while they wait? (No, to begin with.)

## Biomes and the world map

- **Decided:** 5 rings around the town: 91 tiles. Biomes are grown outwards as joined-up regions from the
  edge of the one before, so each biome sits next to the previous one.
- **Decided: each biome has an entry requirement** made from what the previous biome gives. Without it,
  scouts are turned back, and the mist over those tiles changes to remind the player why (black over the
  Dark Forest, green over the Swamp).
- **Decided: entry items are used up**: one per scout on each trip, and one per hero in a party fighting there,
  so the gate stays an economic goal (mass production) rather than a one-off unlock.
- **Decided: one tile per biome holds the boss.** Beating it unlocks the recipe for the next entry item.
  Players don't have to clear every tile: finding and beating the boss is the goal.
- **Decided: enemy strength rises by biome**, not by distance from the town as it does now.
- **Decided: each biome has several area templates**, placed differently in every world, so its tiles
  differ (a quarry, a lake, rich in copper...).

| # | Biome | Tiles | To get in | Boss reward (the next entry item) |
|---|---|---|---|---|
| 1 | Meadows | 19 (the town and 2 rings) | Nothing | Lanterns |
| 2 | Dark Forest | 18 | Lanterns | Antidote (resist poison potion) |
| 3 | Swamp | 16 | Antidote | Warm Cloak |
| 4 | Mountains | 16 | Warm Cloak | Frost Salve (ice from the mountains protects against heat) |
| 5 | Volcano | 8 | Frost Salve | The Necromancer: the final battle |
| — | Coast (optional) | 14 | Nothing; it borders Meadows and Dark Forest | Fishing and trade |

### Built so far
- The world has 5 rings (Rules > World Radius = 5, 91 areas). The town and the 2 rings round it are Meadows.
  The land beyond is cut into wedges round the town, from a random angle in each world: Coast (14), Dark
  Forest (18), Swamp (16) and Mountains (24, minus the Volcano). So each region touches the Meadows and the
  one before it, and the Coast sits between the Mountains and the Dark Forest. The Volcano is a run of 8
  tiles along the outer ring in the middle of the Mountains, and the Necromancer's Lair is its farthest tile.
- Enemy strength follows the biome's step (Meadows and Coast 1, Dark Forest 2, Swamp 3, Mountains 4,
  Volcano 5). Undead types appear from a step (Enemy > First Step: skeletons 1, zombies 2, wraiths and the
  necromancer 3). Levels are +2 per step, plus 1 in the outer Meadows ring and 0–1 at random elsewhere.
- Meadows areas get a template: Mixed 35%, Farmland 20%, Quarry 15%, Lake 15%, Barren 15%. The Shanty
  Fields is always a Quarry. Lakes have a big clustered pool, Farmland lots of fertile land, Quarries stone,
  Barren little of anything.
- Resources and terrain differ by biome (oaks thick in the Dark Forest, water in the Swamp and on the
  Coast, stone and silver in the Mountains). The Minotaur species now unlocks in the Mountains.
- World map and ground colours for the new Coast (sand and sea) and Volcano (dark rock, a smoking cone).
- **The Meadows boss, The Barrow Boar,** sits alone in a random area of the outer Meadows ring (the Meadows
  are only 2 rings, so never next to the town). Scouts only find it once the area is fully Mapped (Surveyed
  finds everything else), and it's always the last group to fight there; until then the area panel hints that
  "something big still stirs here", and once found it gets a purple marker on the world map.
  - In battle: 170 HP, Speed 1, weak to Holy. **Thick Hide** (Enemy > Hide 3): every hit does 3 less, never
    below 1, so weak hits barely scratch it (bleed gets through untouched). **Charge**: it paws the ground
    one round (shown as its intent), then charges for 16 the next. **Calls for help** (Enemy > Calls At Half
    Health): the first time it drops to half health, 2 Rotting Piglets join (Summon Only, never in groups).
    The half-health call-in is general, so later bosses (the Necromancer) can use it.
  - Balance (auto-play, 200 fights each): 3 level-2 heroes win 25%, 4 level-2 75%, 3 level-3 53%,
    4 level-3 93%. A three-skeleton patrol from the same ring is 69% for 3 level-2 heroes.
  - Beating a boss is recorded (BeatenBosses), and buildings can wait on one (Building > Unlocked By Boss).
    The boar unlocks the **Chandler**.
- **Lanterns:** 1 flint + 1 resin + 1 wood, made at the Chandler (in town, from the town's stock; a worker
  or right-click by hand).
  - **Resin** is a by-product: each batch a Woodcutter's Lodge chops has a 20% chance of 1 resin too
    (Recipe > By-product). Not from gathering by hand. A steadier supply (a resin tapper, pines) is for later.
  - **Flint** lies on the shore: 2-3 Flint Beds in a Lake area, 1-2 on the Coast. Every world has at least
    one Lake in the Meadows. Gather by hand, or build a Flint Digger next to one. Flint knives and axes later.
- **The Dark Forest gate:** the Dark Forest needs lanterns (Biomes.EntryItem; later biomes get theirs as
  they're built). Every scout sent there uses one, and so does every hero in a party fighting there. They
  come from your cards first, then the town. Nothing is used up on a fight that doesn't start. Without
  enough, the area panel and party picker say why in orange: before the boar is beaten "beat The Barrow
  Boar to learn how to make them"; after, how many you have and "make more at the Chandler". Areas you hold
  need nothing. Unclaimed Dark Forest areas sit under black mist, on the world map and in the area itself.
  Looking into a gated area no longer counts as visiting the biome (for species unlocks): a scout coming
  back from it, or a party fighting there, does.
- **Not built yet:** a real boar model (it's primitive shapes for now), the deer park template, Coast fishing, and
  templates for the other biomes.

### Meadows (starting biome)
- The town tile and every tile around it, in every world.
- Area templates: **Quarry** (stone-heavy, like The Shanty Fields today), **Farmland** (lots of fertile
  land), **Lake** (flint on the shore, fishing later), **Deer park** (hunting lodges), **Mixed**, and **Barren** (little of use).
- **Decided:** the boss is The Barrow Boar (an undead boar: charge, thick hide, calls in piglets), in an area
  well away from the town, found only once that area is fully scouted. Beating it unlocks the Chandler and
  lanterns (flint + resin + wood). Resin is a woodcutting by-product; flint comes from lake shores.

### Dark Forest
- Without lanterns, scouts report it's too dark to scout; the mist over it turns black.
- Finewood trees (tier II bows and staffs), copper (smelted into ingots for tier II blades), herbs.
- Templates rich in copper, rich in finewood, and mixed.
- The boss unlocks the antidote recipe (resist poison).

### Swamp
- Without antidotes, scouts complain of a poison that won't let them stay; the mist turns green.
- Iron (tier III weapons and armour), petrified trees (the next tier of wood), new herbs for stronger
  potions.

### Mountains and Volcano
- Mountains: entered with warm cloaks. Silver and mithril, furs, frost lilies, crystals.
- Volcano: a small region, entered with frost salve. Late-game resources and the Necromancer.

### Possible later biomes
- **Coast:** fishing, salt, pearls, a shipwreck to explore. No entry item; an optional side region.
- **Frozen Tundra:** furs, ice crystals.
- **Desert or Badlands:** sand for glass, gold.
- **Crystal Caverns:** gems and mana crystals; dark, so lanterns are needed again.
- **Haunted Ruins:** relics, and silver to fight the undead.

## Resources (draft)

| | Meadows | Dark Forest | Swamp | Mountains | Volcano |
|---|---|---|---|---|---|
| **Wood** | Wood, resin | Finewood | Petrified wood | Ironbark | Emberwood |
| **Stone and metal** | Stone, clay, flint | Copper | Iron | Silver, mithril | Obsidian, adamantite |
| **Cloth and hide** | Flax, wool, hides | Spider silk, amber | Scaled hide | Furs | Fire silk, dragon scale |
| **Food** | Wheat, lemons, berries, fish, venison, honey, sugar cane | Mushrooms, nuts | Eels, wild rice | Goat cheese | Fire peppers |
| **Alchemy** | Herbs | Nightshade, moonleaf | Bog moss, toxins | Frost lily, crystals | Sulphur, fire bloom |

Gear tiers follow the rows:

| Tier | Hero levels | Blades | Bows and staffs | Armour |
|---|---|---|---|---|
| I | 1–3 | Wooden sword | Plain bow, plain staff | Rags |
| II | 4–7 | Copper | Finewood | Leather |
| III | 8–12 | Iron | Petrified wood | Chainmail or scale |
| IV | 13–17 | Mithril | Ironbark | Mithril or fur-lined |
| V | 18–20 | Obsidian | Emberwood | Dragon scale |

## Buildings (draft)

- **Food:** Wheat Farm, Windmill (wheat to flour), Bakery (flour to bread), Hunting Lodge (venison and
  hides), Slaughterhouse, Fishing Hut, Apiary (honey), Orchard, Brewery, Smokehouse, and a Tavern in town
  serving food and drink.
- **Materials:** Sawmill (wood to planks), Stonemason, Mine, Smelter (ore to ingots), Charcoal Kiln (fuel
  for smelting), Tannery (hides to leather), Weaver (flax and wool to cloth), Glassworks (glass for lanterns
  and potion bottles).
- **Equipment shops in town:** Blacksmith (blades and armour), Fletcher (bows and arrows), Staffmaker,
  Tailor (cloaks and robes), Luthier (Bard instruments).
- **Alchemy:** Herbalist, Apothecary, and later an Alchemist.
- **Services:** Inn (rest), Barracks (keeps ready heroes), Temple (healing), Warehouse, Ranger's Lodge (scouts).

## Risks and dependencies

1. **Moving goods between areas.** Carriers only work the town's own area today. With 91 tiles most
   resources will be elsewhere, so cart routes or stables need to come early, probably straight after the
   Meadows.
2. **Number of fights.** 91 tiles with about three enemy groups each is a lot; hence the boss tile as the
   goal rather than clearing everything.
3. **Number of recipes.** Weapon families and one armour line per tier keep it manageable; add more only
   where it makes the game more interesting.
4. **Scouting** has to be built before the biome gates can work.

## Open questions

- Exact town level thresholds, and what each level unlocks.
- How many provisions a scouting trip takes, and how long trips last.
- The bosses: who they are, and what makes each fight memorable.
- How many area templates each biome needs, and what's in each.

# The big rework: zone combat, the town deck, and one continuous world

Status: agreed design. Steps 2 to 5 are built: the engine in `Simulation/Combat/Zones` (tested in `ZoneBattleTests`, `ZoneBattleSessionTests` and `TownDeckTests`), the battle screen, the town deck and the continuous world. Where something below is marked *(default)*, it's my suggestion to start with
and is open to change once we can play it. Everything else was decided in discussion.

Why:
- **Combat isn't fun** because you never get used to your cards: each hero brings their own, so every fight's
  deck is different. You should build and hone a deck instead.
- **The map is fiddly**: jumping in and out of separate town, area and world screens. It should be one world you
  move around.

## Order of work

1. This spec. Done.
2. The new battle engine (simulation only, with tests and the auto-play balance harness). Done.
3. The battle screen: cards on the board, forecasts, red X, Undo, Fight. First pass done: `Game/UI/ZoneBattleView.cs`. The game fights with it.
4. The town deck: classes, town cards, town points, deck building and saved decks, the Fighters Guild and its flag. First pass done: town cards are content (`Content/TownCards`, `TownCardAsset`), `GameSession.TownDeck.cs` holds the collection, town points (3 a town level), saved decks and guild levels, and `TownDeckPanel` is the deck screen (the Deck button, the party picker and the guild's panel open it). The Fighters Guild costs 5 stone, 5 wood and the flag, which the tutorial skeleton drops; it has two upgrades, and 8 Fighter cards are sold at guild levels 1 to 3. Hero battle stats now come from their class (`BattleAttack`, `BattleShield` and so on). Only Fighters come until a class has a guild. General cards (the Town Hall) and the class achievement are still to do.
5. The continuous world: equal-size areas, WASD camera, T to centre, buildings anywhere. First pass done: the session has one `Map`, and each `Area` is a radius-3 hexagon on it, placed by `AreaLayout.Centre` (`session.AreaAt(coord)` finds a tile's area). One `MapView` draws everything; the town and world views, Tab and the gate arrow are gone. The camera pans with WASD, T recentres on town, M (or zooming out) gives the overview, and clicking the mist of a frontier area opens its panel. Shops can go anywhere you have cleared, and heroes walk to them. Saves are format 3 (older saves are refused). The town area is paved grey with nothing to gather; everything you start with (lemon tree, oaks, berry bush, fertile land, the quarry) is in The Shanty Fields next door, and both areas are in plain sight from the start. Brannoc's skeleton waits at the edge of town on the Shanty Fields side. Because the fields are visible, stone and berries count as found from the start (Worker Homes unlocked, heroes may ask for food). Tested in `ContinuousWorldTests`. Still to do: names and markers for areas in the overview, and cheaper mist (every fogged tile has its own mist object, about 20,000 objects; fine for now at 8 ms a frame in the editor).
6. Gathering: marked resources, workers carrying to the nearest store, huts as upgrades, then stables and carts.
7. The new opening: the Shanty Fields cutscene, the Elder's workers, Brannoc's fight, the Fighters Guild.

Combat goes first because it's the core loop and it's the part that isn't fun; it's also almost all pure simulation,
so it can be built and balanced with tests. The opening goes last because it needs both the new combat and the new map.

Each step changes the save format: bump `SaveData.CurrentVersion`. Old saves are thrown away, as agreed, unless loading them is easy (format 1 saves still load, with the starting collection).

---

# Part 1: Combat

## The board

The fight has one **zone** per **summoning pile**. Zones are rows, all on screen at once (the first fight has one).

```
          friendly slots            enemy slots
 [Camp]   [ 1 ] [ 2 ] [ 3 ]   |   [ 1 ] [ 2 ] [ 3 ]   [Pile]
  tent    back          front      front         back
```

- **The camp** is one tent to the left of every zone, shared by all of them. Its health comes from the town level
  (plus tech and card upgrades later). If it reaches 0 the battle is lost.
- **Friendly slots**: 3 per zone. You play units into any empty friendly slot in any zone. Slot 3 is the front, nearest
  the enemy: units there are hit first, so tanky units belong there.
- **Enemy slots**: 3 per zone. Enemies appear here from the pile.
- **The pile** sits in a fourth slot, furthest right. Each pile is themed by what it raises: a pile of bones for
  skeletons, ectoplasm for ghosts, and so on.

## Units

Heroes, militia and enemies are all units shown as cards on the board, with the same layout:
- **Health**, **shield** (soaks damage before health), **attack** and its **damage type**.
- **Retaliate X**: deals X back to whatever hits it, every time.
- **Multi-target N**: hits the N nearest enemies instead of one (the Archer's thing).
- Weaknesses and resistances by damage type stay (skeletons crumble to Blunt), and so do traits like Thick Hide.

Enemies stay where they spawned: they don't march forward. Curveball enemies that move about can come later.

## Targeting (automatic)

- A **friendly unit** attacks the nearest enemy in its own zone. If its zone has no enemies, it attacks the pile.
- An **enemy** attacks the nearest friendly unit in its zone (the front-most). If there's none, the hit goes to the camp.
- **Cards you play** that deal damage let you choose the target: any enemy, or a pile, even while enemies still stand in
  front of it. Only the units' own attacks won't pick a pile over an enemy.

## A round

1. **Plan.** Draw up to 5 cards and get 3 energy (agreed to start with). Play cards:
   - **Unit**: put a hero or militia unit into an empty friendly slot.
   - **Modifier**: raise a friendly unit's stat (max health, attack, shield, retaliate, multi-target).
   - **Direct damage**: hit a chosen enemy or pile straight away.
   - **Heal**: a friendly unit, or the camp.
   - **Move**: move a unit to another friendly slot (any zone).
2. **Forecast**, updated live as you play each card:
   - Above each enemy: the damage it will take this round, and a **big red X** if that's enough to kill it.
   - Above each friendly unit (and the camp): its health after the round, with a red X if it will die.
   - Above each pile: the damage it will take.
3. **Undo** takes back every card played this round (energy and cards return to how the round started).
4. **Fight!** The round plays out:
   - In each zone, ranks fight in turn from the front: friendly slot 3 and enemy slot 1 first, then the next rank back,
     then the last. At each rank the friendly unit strikes, then the enemy (agreed). A unit killed before its
     turn doesn't strike.
   - Zones resolve top to bottom.
5. **Spawn.** Piles with a warning showing spawn their units into their enemy slots, ready for next round.
6. Unplayed cards are discarded, and the next round starts.

**Everything in a round is deterministic.** No hit chances, no random targets, no random spawns. That's what makes the
forecast exact and Undo trivial (the forecast is just the round simulated on a copy). The only randomness is the order
you draw cards in.

## Summoning piles

- Each pile has **health**, a **spawn list** (what it raises, in order) and a **spawn budget** (how many more it can
  raise). It works through the list on a fixed schedule, e.g. one every other round (agreed).
- **Staggered starts** (agreed): with several piles, a random one starts raising in round 1, another in round 2, the next in round 3, and so on (the order is picked as the fight starts). Each then raises every other round, so with three piles: round 1 the first, round 2 the second, round 3 the third and the first again. They never all raise at once.
- **Warnings**: the round before a pile spawns, cards with a **?** appear in the enemy slots they'll fill. That's your
  chance to place a unit there, or play Move to shift one across.
  - If scouts have fully mapped the area, the warnings show what's actually coming instead of a ?.
- When the budget runs out the pile goes quiet and is easy to attack.
- **When a friendly unit dies, the pile in that zone can raise it**: it goes on the spawn list as a risen unit (a risen
  hero has its old stats), and the budget goes up by one.
- **Win** by destroying every pile. Any enemies still standing crumble (agreed).
- **Lose** when the camp falls. Heroes still alive survive: they do any after-battle town needs (healing, selling loot),
  then leave town.
- **A lost fight resets fully** for now: the piles and what they raise are back to how they were.
- An undead group's growth on the world map becomes extra spawn budget for its pile.

## Bosses

The Barrow Boar becomes a pile fight (agreed: the barrow is the pile; it raises the Boar first, then piglets, and the
Boar still calls for piglets at half health)*. The summon logic built for it carries over.

## Heroes and militia in battle

- **The party**: you still pick heroes to send (who's ready in town). One is the **lead hero**: always in your opening
  hand at **0 energy**. The others are shuffled into the draw pile as unit cards with a normal cost.
- **Heroes have no cards of their own any more.** A hero is a unit; its stats come from its class and level.
- **Heroes die permanently**, as now.
- **Militia** are town units in the town deck. They can never be the lead hero. They aren't named, so when one dies it
  stays in your deck; thematically it's a different militiaman next time.

## The town deck

- A battle deck is **10 town cards plus up to 4 hero cards** (the party).
- You **build decks and save them** (without heroes). Going into a fight you pick a saved deck or build a new one,
  e.g. a deck that works with 1 mage and 3 fighters, saved for when you're in that position.
- **Classes**: the game starts with only the **Fighter**. Each class, when unlocked, comes with a basic deck that's
  already owned.
- **Class buildings**: each class has a building (Fighters Guild, then an archery building for Archers, and so on).
  Upgrading it unlocks that class's town cards. They mostly help that class, but can help others too.
- **Unlocking isn't owning**: unlocked cards are bought with **town points**, earned when the town levels up.
- **Town Hall** (later): unlocks generic cards, such as better militia and raising the camp's health in battle.
- **Achievement idea**: beat the Necromancer with each class's deck alone (plus the Town Hall's generic cards).

## What goes

- Heroes' personal cards (`HeroDef.CardIds`) and the current card layer built on them.
- The Retreated and Exhausted outcomes. "The camp falls" replaces them.
- Brannoc's per-card coaching in the tutorial fight (the forecast does that job now).
- Kept: damage types and weaknesses, Thick Hide, summons, loot. Potions may come back as cards.

---

# Part 2: The world

## One continuous map

- Every area is the **same size**, a hexagon of hexes (agreed: radius 3, 37 hexes). Hexagons like this fit together
  with no gaps, so the whole world is one map. Areas still differ in how much **usable** space they have: some hexes
  are blocked terrain.
- **No separate town screen.** Town and production buildings are the same: both can go anywhere. The town area is
  like any other, except that heroes come in at its gate. Putting shops far from the gate is just bad layout, which
  the player learns: heroes' patience runs out if they have to walk two areas for a drink.
- **Camera**: WASD moves it (there's no player character on screen). **T** always jumps back to the town hex at the
  centre. Zooming right out gives an overview for planning routes and scouting.
- Fog, scouting, claiming areas and the Dark Forest gate all stay as they are.
- Clicking an undead group still opens the battle screen.

## Gathering

- **Right-click a resource to mark it.** Idle workers walk there, gather it, and carry it to the nearest store.
  The first store is the **town store**, at the edge of town.
- **Production huts are upgrades.** Without one, a worker chops one load of wood and walks it all the way to the
  nearest store. With a Woodcutter's hut, the worker is a specialist: they chop faster, and drop the wood in the hut
  until a free worker carries it on.
- **Stables** come later: workers take loads to the nearest stables, and you draw **cart routes** between stables to
  move goods over long distances.

## Specialists

Some workers are special and unlock buildings. The first is the **Chandler**, held captive by the Barrow Boar: beat the
boss, free the Chandler, unlock the Chandler's building and start making lanterns. Each biome's boss can hold the
specialist for that biome's key building (replacing `BuildingDef.UnlockedByBoss`).

---

# Part 3: The new opening

1. **Cutscene**: a horse and cart carries the player's body through the Shanty Fields for burial. A skeleton appears,
   the horse spooks, and the body is thrown off. As it hits the ground there's a connection with the soil: the player
   revives, and the skeleton backs away.
2. The shanty folk saw it: this must be the one the prophecy spoke of, who will restore Hero Town to its glory.
   **The Shanty Elder grants 4 workers**, with more to come once there's housing for them.
3. **Cutscene**: moving to the town.
4. **Brannoc** turns up (the one hero who comes before there's a guild). His first fight is the tutorial: one zone, one
   bone pile, a win that's assured.
5. The skeletons had stolen the **Fighters Guild Flag**, which once stood proud in Hero Town. It's in the loot, and
   Brannoc gives it to the town.
6. **Build the Fighters Guild** (stone, wood and the flag). Until it's built, no heroes visit. Once it is, Fighter
   heroes start to come.
7. Later, upgrading the guild unlocks Fighter town cards to buy with town points; other classes follow, each with
   their own building.

---

## Still open (decide when we get there)

- **Hero battle stats** now come from their class: Fighters hit for 4 (+1 a level) with 2 shield, Rogues 5 (+1.5), Rangers 4, Wizards 3 hitting 2 foes, Clerics 3 with shield and retaliate, Bards 2 with retaliate. First guesses, to tune in play.
- Camp health: 20 at town level 1, plus 5 a level (`GameRules.CampHpBase`, `CampHpPerTownLevel`).
- Pile health is a stand-in (10 + 5 per member) until piles are their own content.
- Hand size, energy per round, and camp health per town level (to be balanced with the auto-play harness).
- How often piles spawn, and their budgets per biome.
- How many town points a level gives, and card prices.
- Whether resources run out.
- How the Boar fight looks exactly as a pile.

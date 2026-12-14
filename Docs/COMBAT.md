# Combat redesign

> Being replaced: see [REWORK.md](REWORK.md) for the agreed zone-and-pile combat with a town deck.

Status: built (first pass, 2D battle screen). The proposal is kept below; "What was built" lists where it differs.

## What's wrong today
- Heroes attack on their own every round, and that alone wins. A level 1 Fighter deals 2 a round; a Skeleton (10 HP, 4 damage every 2 rounds) goes down in 5 rounds while dealing about 8. Cards only add a bit on top (+3 damage, block 3, heal), so skipping them barely matters.
- Every number is fixed, so a fight is decided before it starts.
- All enemies behave the same: hit the front hero, on a timer. Nothing asks you to answer anything.
- It's a text log. You can't *see* anything happen.

## Goals
1. Cards decide fights. Winning without playing well should be rare, except against groups far weaker than you.
2. Every round asks a question: the enemies show what they're about to do, and your hand is how you answer it.
3. Some uncertainty without feeling cheated: no "you chose the right card and it missed" moments.
4. Enemies differ in ways that link back to the town (what heroes you send, what weapons you sell them).
5. Readable and punchy: energy pips, intent icons, floating numbers, hits that shake.

## The round
1. **Plan.** You draw 5 cards and get 3 energy, shown as glowing pips. Each enemy shows an **intent** icon over its head: ⚔ 6 at Brannoc, 🛡 raising its guard, ✦ casting next round, 💤 resting.
2. Play cards. Each card belongs to one hero (their portrait sits on the card) and acts through that hero.
3. **Fight!** One button resolves the round. Units act in **speed order**: quick heroes and enemies first, slow ones last. Each action plays out one at a time (lunge, hit, number pops up) so you can follow it.
4. Leftover hand is discarded, block wears off, the next round begins.

## Heroes' own attacks
Heroes still attack on their own, which keeps the "cards enhance heroes" idea from the original notes, but the attack is now small: about 1–2 damage. Real damage comes from cards. A hero with no cards in hand this round still chips in, but won't carry the fight.

## Cards
Effects are built from a small set of parts, so new cards are just data in the card assets:
- **Damage** X of a damage type (Blunt, Slash, Pierce, Magic, Holy), to the front enemy, a chosen enemy, or all.
- **Block** X on this hero or on another hero (taunt or guard).
- **Heal** X.
- **Status**: Vulnerable (takes +50%), Weak (deals −25%), Stun (skips its next action), Bleed (X a round, then 1 less each round).
- **Draw** or **energy** (rare).

The player's own card, **Punch** (0 cost, 1 Blunt damage), goes into every deck. It's the "level 0 hero" joke, and it's never useless.

## Randomness: where and how much
- **Damage ranges** instead of fixed numbers: Power Strike does 4–6, not 5. Card text shows the range.
- **Critical hits**: about a 10% chance for double damage, with a big gold number. Some cards and heroes raise it.
- **The draw**: which cards come up is the main randomness, as in any deck game.
- **No general miss chance.** Missing only exists where an enemy trait says so (a Wraith's 30% dodge), it's shown on the enemy, and certain cards always hit (Magic, Holy, "true strike").

## Enemies: traits and resistances
Each enemy gets traits shown as small icons with tooltips, revealed by scouting:

| Enemy | Trait | Answer |
|---|---|---|
| Skeleton | Brittle: Slash and Pierce do half, Blunt does 50% more | Fighters with maces, Punch |
| Zombie | Tough (lots of HP), slow (acts last); regenerates 2 HP a round unless hit by Holy or Fire | Clerics, Fireball |
| Wraith | Incorporeal: 30% chance to dodge physical hits, Magic and Holy always land | Wizards, Clerics |
| Necromancer | Raises a fallen Skeleton every 3 rounds; shields itself (needs focus) | Burst damage, Stun |

Immunities are kept rare. A full immunity can make a party unable to win at all; "resists" gives the same pressure.

**Tie-in with the town:** the Weapon need can sell weapon *types* (a mace for Blunt damage, a blessed blade for Holy), so what the town builds shapes how fights go. That's a later step, but the damage types are designed to support it.

## Rows
Front and back rows stay. Enemies hit the front row unless their intent says otherwise (e.g. a "Leap" that targets the back). Ranged heroes can attack from the back. Some cards move a hero between rows (Step Up, Fall Back).

## How it looks (first pass)
- **The battle sim records what happened as events** (Hit, Crit, Blocked, Dodged, Status, Death, Wave). The view plays those events back one by one. Rules and presentation stay separate, so the 2D screen can later become a 3D diorama with KayKit models without touching the rules or the tests.
- **First pass is a full-screen UI overlay** with portraits or placeholder figures on a strip: heroes left, enemies right, intents over enemies, energy pips bottom left, hand bottom centre, Fight button bottom right.
- DOTween/Feel for the motion: a lunge on attack, a shake and flash on hit, floating numbers (white, grey for blocked, gold for crits), cards flying to their target.

## Build order
1. Simulation: the new card effect parts, damage types, traits, intents, speed order, ranges and crits, and the event log. Tests for each (brittle skeletons, zombie regeneration, wraith dodge, stun skipping a turn, seeded random results).
2. Rebalance the content: hero auto-attacks down, cards up, enemy stats, existing cards moved onto the new effect parts, a few new ones (Smite, Cleave, Taunt, Fall Back).
3. New battle view: pips, intents, Fight button, event playback with motion and numbers.
4. Play-test the two story fights and tune.

## Decisions
Heroes keep a small automatic attack; no general misses (only trait dodges); 2D overlay first; one shared deck.

## What was built
- **Rules** (`Scripts/Simulation/Combat/Battle.cs`): cards act straight away; Fight! plays the round in speed order; enemies cycle through a routine shown a round ahead (attack, guard, summon, rest); damage ranges, 10% crits, damage types with resistances (0.5), weaknesses (1.5) and immunity (0); dodge vs physical hits; regeneration stopped by chosen damage types; Vulnerable, Weak, Stun, Bleed. Every step is recorded as a `BattleEvent` that the screen plays back.
- **Energy and hand grow with the party**: 3 energy and 5 cards for one hero, +1 of each per extra hero (max 5 and 7). Otherwise a bigger party would play fewer cards per hero.
- **Nobody can be stunned two turns running**: after a stun wears off the enemy is "Steady" for a round. Small decks cycle fast, so without this a Rogue could stun-lock an enemy forever.
- **Hero cards grow with level**: +1 damage, block and healing for every two levels after the first.
- **Content**: 17 cards (Punch for you; five per class). Skeleton (brittle, guards), Zombie (slow, regenerates unless hit by Holy or Fire, bites cause bleeding), Wraith (quick, ghostly, goes for the back row, weakens), Necromancer (raises skeletons, bone shield, death wave). All numbers are on the card, class and enemy assets.
- **Balance** (checked by `CombatTests` over 60 seeded fights, with a simple "sensible player" auto-play): Brannoc beats the first skeleton every time with cards and never without; two random heroes beat the Skeleton Pair about 90% of the time; three beat the Skeleton Patrol about 80%. Without cards every fight is lost.
- **Screen** (`Scripts/Game/UI/BattleView.cs`): unit plates with HP bars, block badges, status and trait chips; intent badges; energy pips; cards coloured by damage type; click a card then an enemy to aim; floating numbers (gold crits, green "weak spot", blue blocks), hit flashes and lunges; turn order line; a tutorial tip on the first fight.

## Second pass
- **Brannoc's first fight is a coached lesson**: a tip bar reads the skeleton's next move and his hand (block an incoming hit with Shield Up, hit back with Shield Bash, go all out while it guards, heal when hurt), and he can be knocked to 1 HP but can't fall.
- **Punch is out of the deck** for now; the card stays, saved for the final battle.
- **Cards are grouped by hero** under a coloured banner matching the stripe on that hero's plate; a hero with no cards this round still gets a banner ("No cards this round"). Block and heal cards name who they affect ("Heal Rowan 4").
- **Party picker**: four party slots; click a ready hero to add or remove them, or drag them onto a slot (dropping on a filled slot swaps). Shows each hero's stats, deck and patience, the enemies' moves and traits, and the energy and cards per round the party will get.
- **Rangers got a Blunt Arrow** (replacing one Aimed Shot), so they have an answer to skeletons: a lone ranger now wins about 80% instead of 43%.

## Not built yet
- Cards that move heroes between rows.
- Weapon types sold in town feeding into damage types.
- An Auto button (the auto-play logic exists: `Battle.AutoPlay`).
- A 3D battle scene with real models.

# Third pass: stamina, combos and signature cards (plan)

Agreed in discussion; built in this order. Status of each step is noted.

## 1. Stamina (built)
- **Every hero brings a deck of about 8 cards**, shuffled into the party's shared deck. Each round the party draws a hand (3 + 1 per hero still fighting) and gets energy (2 + 1 per hero, up to 5). Cards you don't play are discarded at the end of the round, so **hand size sets the stamina clock** and **energy sets the tempo**: how much you get out of each hand.
- **Resting**: when the draw pile is empty at the start of a round, the party rests. **Every hero still fighting loses two of their own cards**: three of each hero's cards are shown, you pick two per hero (click again to un-pick), then press Rest. Everything else is shuffled into a new draw pile. (Losing one card per hero keeps every hero on the same clock: with one card per party, bigger parties had far more stamina per hero.) The screen shows how many rounds until the next rest.
- **One-shot cards** are strong but marked *Lost*: playing one sends it straight to the lost pile. Lost cards never come back (except, later, a Ratfolk's signature card).
- **Exhaustion**: a hero with no cards left anywhere (deck, hand or discard) is exhausted. They stop fighting and the enemies ignore them. If every hero still standing is exhausted, the battle ends in a **soft loss**: everyone alive goes home, there is **no loot**, the review is poor (2 stars), and they can still spend their gold on healing before they leave. Heroes at 0 HP are still gone for good. A fallen hero's cards are lost straight away.
- **Recovering stamina**: some support cards (the Cleric's *Renew*) put cards from the discard pile back into the draw pile, pushing the next rest further away. They never touch lost cards.
- **Energy and card draw**: extra energy is pure tempo (play more of the hand you already drew). Drawing extra cards brings the next rest closer, so draw effects are costly by design.
- **Built as described.** Decks are 8 cards per class: the old cards doubled up, plus one one-shot card each (Whirlwind, Assassinate, Rain of Arrows, Meteor, Holy Nova) and the Cleric's *Renew*. The tutorial's first fight leaves stamina off.
- **Balance finding:** in today's fights heroes run out of HP long before they run out of cards: exhaustion is 0-1% even against big groups, and a smaller hand only made fights harder. For stamina to matter, fights need to be longer and less lethal (more enemy HP, less damage per hit), or bigger enemy groups need waves that keep coming. To decide. Losing one card per hero didn't change that on its own (still 0-2%). A test with enemies on double HP and half damage stretched fights to 6-14 rounds and exhaustion rose to 8-17% in long fights, but win rates collapsed (regenerating zombies become walls), so a real retune is needed rather than a blunt multiplier. **Decision: lose 2 of 3 per hero, with today's enemies.** That makes exhaustion a real risk (4-7%) in mid-size and long fights while short fights end before the first rest; a solo hero's deck lasts about 6-7 rounds. (Both numbers are settings on the battle.) The bigger enemy retune waits for combos and the Hold slot.

## 2. Combos and the Hold slot (built)
- Setup-and-payoff through statuses: e.g. Backstab +4 against a Vulnerable enemy, Fighter cards that double against a Stunned one, a Ranger card dealing damage based on Bleed.
- Chain bonuses: "if you played a Blunt card this round, +2 Slash", "costs 0 if another hero played a card first".
- New combo statuses, starting with **Staggered** (applied by Blunt, spent by Slash).
- Combo text on cards and a glow on cards whose combo is live.
- **One Hold slot for the whole party**: keep one card from this round's hand into the next. Later, a combat tech tree could unlock a second slot.
- **Built:** combo parts on cards (condition, bonus damage, double, per-stack, free), shown as a "Combo:" line on the card. Cards whose combo is live glow purple, and so does the enemy it works on while you aim. The cost shows 0 in green when a free combo is live. **Blunt cards stagger** (purple chip); the next Slash on a Staggered enemy does +3 and uses it up. Combo cards: Backstab (+4 vs Vulnerable, set up by the Ranger's Mark Target), **Finishing Blow** (Fighter, double vs Stunned, set up by the Rogue's Cheap Shot), **Open Wound** (Ranger, +2 per Bleed, set up by the Rogue's Poisoned Blade), **Arcane Spark** (Wizard, free once another hero has acted). Hits that combo float "COMBO!". The "+2 Slash after a Blunt card" chain idea is covered by Staggered.
- **Hold slot built:** right-click a card to set it aside; it sits in the HOLD box by the hand (click it to take it back) and starts next round's hand, with one fewer card drawn, so holding also stretches the deck a little. The number of slots is a setting, ready for a tech-tree upgrade. The auto-player holds its best leftover card.
- Balance stayed about the same (Skeleton Pair 97%, Skeleton Patrol 85%). A lone Ranger now struggles against a zombie (48%): Pierce does nothing to stop regeneration, which fits.

## 3. Support classes (built)
- Healers heal HP and stamina (the discard pile, never lost cards). A Bard-type class for energy ("+1 energy now", "next card costs 1 less").
- **Built:** two new card parts, **gain energy** and **Encore** (returns the last card played this round, never a one-shot card, to the hand to play again). The Cleric already covers HP and stamina (Bless, Renew, Holy Nova).
- **The Bard** (new class, back row, Magic, 9 HP): Rousing Tune x2 (free, +1 energy), Encore x2 (free), Sour Note x2 (4-5 Magic + Weak), Lullaby (Stun, which sets up the Fighter's Finishing Blow), and the one-shot Ballad of Heroes (+2 energy, heal everyone 3, recover 2 cards). Random heroes can now be Bards.
- Balance: a Bard is weak alone against a zombie (56%) but lifts partners: Fighter + Bard beats two skeletons 97% of the time with 82% HP left (the best HP of any pair tested), Rogue + Bard 91% (better than Rogue + Ranger, 88%). Random two-hero parties 92%, three-hero parties against four skeletons 80%.

## 4. Signature cards and species (built)
- Each hero's **signature card is their class's one-shot card** (Fighter Whirlwind, Rogue Assassinate, Ranger Rain of Arrows, Wizard Meteor, Cleric Holy Nova, Bard Ballad of Heroes). The **class gives the base effect** and the **hero's species adds a twist** on top, so 6 classes x 12 species give 72 different signature cards from 18 pieces of data. Decks stay at 8 cards.
- Signature cards have a gold border, a SIGNATURE tag and the twist in place of the flavour text (the flavour moves to the tooltip). The hero panel and the party picker show each hero's signature and twist.
- Species are content assets (Content/Species): twist, its number, card text and how the species unlocks.
- **Unlocks:** Human, Dwarf and Halfling from the start. Rating unlocks need at least 3 reviews. Biome unlocks happen the first time you go into an area of that biome. A toast announces each new species. Orc, Ratfolk and Owlfolk wait for the tech tree.

| Species | Twist on the signature card | Unlock |
|---|---|---|
| Human | *Adaptable*: the first time it's played it's shuffled back into the deck instead of being used up | Start |
| Dwarf | *Stubborn*: everyone gains 4 block | Start |
| Halfling | *Lucky*: costs 0 and every hit is a critical | Start |
| Elf | *Graceful*: 2 cards come back from the discard pile into the hand | 3★ |
| Gnome | *Tinkerer*: a one-use copy (without the twist) goes into the hand | 3★ |
| Tiefling | *Infernal*: every enemy takes 3 Fire, then is made Vulnerable | 4★ |
| Catfolk | *Pounce*: this hero strikes first when you press Fight, from any row, for +5 | 4★ |
| Sylvan | *Rooted*: everyone gains 5 block and the enemies attack this hero this round | First Forest visit |
| Lizardfolk | *Cold-blooded*: everyone heals 2 at the end of each of the next 3 rounds | First Marsh visit |
| Minotaur | *Trample*: stuns up to 2 enemies (the stun rules still apply) | First Hills visit |
| Stoneborn | *Unyielding*: nobody in the party can drop below 1 HP this round | First Mountains visit |
| Revenant | *Deathless*: the next blow that would fell this hero this fight leaves them on 1 HP | First Necropolis visit |
| Orc / Ratfolk / Owlfolk | *Brutal* / *Scavenger* / *Foresight* (see the draft below) | Tech tree, not built |

- Changes from the draft: Minotaur stuns up to 2 rather than the whole front row, because every enemy stands in the front row. Revenant cheats death once rather than scaling with missing HP, because that did nothing for signatures without damage (Ballad of Heroes). Human and Gnome were the weakest in testing, so the Human card goes back into the deck rather than the discard pile, and the Gnome copy goes straight into the hand.
- **Balance** (auto-play, 300 fights each, random classes, everyone in the party the same species). Win rates for two heroes against three skeletons, and three heroes against four skeletons and a zombie:
  - No twist: 36% / 42%.
  - Start species: Human 46 / 52, Dwarf 53 / 66, Halfling 61 / 61.
  - Unlocked by rating: Elf 46 / 54, Gnome 57 / 61, Tiefling 65 / 71, Catfolk 47 / 58.
  - Unlocked by biome: Sylvan 60 / 77, Lizardfolk 44 / 55 (but the most HP left), Minotaur 63 / 74, Stoneborn 58 / 66, Revenant 53 / 61.
  - Later species are a little stronger, which fits them being rewards.
  - Story fights with random parties: Skeleton Pair 94%, Patrol (four skeletons) 88%.
  - The auto-player doesn't value twists, so a real player should do better.

### Species list (first draft, kept for the tech-tree species)
| Species | Signature twist | Suggested unlock |
|---|---|---|
| Human | *Adaptable*: the first time it's played it returns to the discard pile instead of being lost | Start |
| Dwarf | *Stubborn*: every hero also gains block | Start |
| Halfling | *Lucky*: costs 0 and always crits | Start |
| Elf | *Graceful*: return 2 cards from discard to hand (more turns, not a faster clock) | Town rating 3★ |
| Gnome | *Tinkerer*: puts a one-use copy into the discard pile | Town rating 3★ |
| Orc | *Brutal*: +50% damage, costs the hero 3 HP | Tech tree (arena / war camp) |
| Tiefling | *Infernal*: also makes enemies Vulnerable and burns them | Tech tree or 4★ |
| Sylvan (treefolk) | *Rooted*: big block for the party and draws attacks to this hero | First visit to a Forest |
| Lizardfolk | *Cold-blooded*: heals over the next 3 rounds | First visit to a Marsh |
| Minotaur | *Trample*: stuns every enemy in the front row | First visit to the Hills |
| Stoneborn (living rock) | *Unyielding*: can't drop below 1 HP this round | First visit to the Mountains |
| Catfolk | *Pounce*: acts first next round, with extra damage | Town rating 4★ |
| Ratfolk | *Scavenger*: returns one lost card (the only way back) | Tech tree (trade / thieves) |
| Owlfolk | *Foresight*: look at and reorder the next 3 cards; an extra Hold slot this round | Tech tree (library / arcane) |
| Revenant (freed undead) | *Deathless*: stronger the lower its HP; shrugs off undead tricks | First Necropolis visit, or a late story beat |

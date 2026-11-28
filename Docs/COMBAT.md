# Combat redesign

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

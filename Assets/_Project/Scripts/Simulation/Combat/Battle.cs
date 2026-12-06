using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>How a fight ended. Exhausted is the soft loss: the heroes ran out of cards and went home alive.</summary>
    public enum BattleOutcome { Ongoing, Victory, Defeat, Retreated, Exhausted }

    public sealed class CombatUnit
    {
        public string Name { get; }
        public bool IsHero => Hero != null;
        public Hero Hero { get; }
        public EnemySpec Enemy { get; }
        public int MaxHp { get; }
        public int Hp { get; internal set; }
        /// <summary>A hero's own small attack.</summary>
        public int Attack { get; }
        public int AttackInterval { get; }
        public DamageType AttackType { get; }
        public int Speed { get; }
        /// <summary>Rounds until this hero next attacks on their own (1 = this round).</summary>
        public int Timer { get; internal set; }
        public CombatRow Row { get; internal set; }
        public bool Ranged { get; }
        public int Block { get; internal set; }
        /// <summary>Added to the damage, block and healing of this hero's cards (grows with level).</summary>
        public int CardPower { get; }

        readonly Dictionary<StatusType, int> statuses = new Dictionary<StatusType, int>();
        public IReadOnlyDictionary<StatusType, int> Statuses => statuses;
        public int StatusOf(StatusType type) => statuses.TryGetValue(type, out var n) ? n : 0;

        // Enemy routine
        internal int MoveIndex;
        internal CombatUnit IntentTarget;
        internal bool RegenStopped;
        /// <summary>Rounds left shrugging off stuns: nobody can be stunned two turns running.</summary>
        internal int StunImmune;
        public bool ShrugsOffStun => StunImmune > 0;
        /// <summary>Has already called for help at half health (it only does once).</summary>
        internal bool CalledForHelp;

        /// <summary>Out of cards: has dropped out of the fight (alive, and ignored by the enemies).</summary>
        public bool Exhausted { get; internal set; }
        /// <summary>Alive and still in the fight.</summary>
        public bool Fighting => Alive && !Exhausted;
        /// <summary>How many cards this hero brought to the fight (for the stamina bar).</summary>
        public int StartingCards { get; internal set; }
        public bool Alive => Hp > 0;
        public bool CanReach => Ranged || Row == CombatRow.Front;
        public EnemyMove NextMove =>
            Enemy == null ? null : Enemy.Def.Moves.Length == 0 ? DefaultMove : Enemy.Def.Moves[MoveIndex % Enemy.Def.Moves.Length];

        static readonly EnemyMove DefaultMove = new EnemyMove { Name = "Attack", Kind = EnemyMoveKind.Attack, Amount = 2 };

        // ---------- species twists (see SpeciesTwist) ----------

        /// <summary>The hero's species (null for enemies, or a species the content doesn't know).</summary>
        public SpeciesDef Species { get; internal set; }
        /// <summary>Human: the signature card has already come back once this fight.</summary>
        internal bool AdaptUsed;
        /// <summary>Catfolk: acts first next round, attacking whatever their row, for this much extra.</summary>
        public int PounceBonus { get; internal set; }
        /// <summary>Sylvan: the enemies are turning on this hero this round.</summary>
        public bool Taunting { get; internal set; }
        /// <summary>Lizardfolk: heals <see cref="MendAmount"/> at the end of each of this many rounds.</summary>
        public int MendRounds { get; internal set; }
        internal int MendAmount;
        /// <summary>Revenant: the next blow that would fell this hero leaves them on 1 HP instead.</summary>
        public bool Deathless { get; internal set; }

        // ---------- equipment ----------

        /// <summary>Block this hero's armour gives at the start of every round.</summary>
        public int ArmourBlock { get; internal set; }
        /// <summary>Extra damage their weapon adds to their cards and their own attack.</summary>
        public int WeaponBonus { get; internal set; }
        /// <summary>The potion they carried in (an item id), or null once drunk or if they brought none.</summary>
        public string Potion { get; internal set; }

        internal CombatUnit(Hero hero)
        {
            Hero = hero;
            Name = hero.Name;
            MaxHp = hero.Def.MaxHp;
            Hp = MaxHp;
            Attack = hero.Def.Attack;
            AttackInterval = Math.Max(1, hero.Def.AttackInterval);
            AttackType = hero.Def.AttackType;
            Speed = hero.Def.Speed;
            Timer = 1;
            Row = hero.Def.PreferredRow;
            Ranged = hero.Def.Ranged;
            CardPower = Math.Max(0, (hero.Def.Level - 1) / 2);
        }

        internal CombatUnit(EnemySpec enemy, int startMove)
        {
            Enemy = enemy;
            Name = enemy.DisplayName;
            MaxHp = Hp = enemy.MaxHp;
            AttackType = enemy.Def.AttackType;
            Speed = enemy.Def.Speed;
            Row = CombatRow.Front;
            MoveIndex = startMove;
        }

        internal void AddStatus(StatusType type, int amount)
        {
            if (type == StatusType.None || amount <= 0) return;
            statuses[type] = StatusOf(type) + amount;
        }

        internal void ReduceStatus(StatusType type, int by = 1)
        {
            int left = StatusOf(type) - by;
            if (left > 0) statuses[type] = left;
            else statuses.Remove(type);
        }
    }

    public sealed class CardInstance
    {
        public CardDef Def { get; }
        /// <summary>The hero who plays it, or null for your own cards (the level 0 hero).</summary>
        public CombatUnit Owner { get; }
        public string OwnerName => Owner?.Name ?? "You";
        /// <summary>A Gnome's one-use copy of a signature card: no twist of its own.</summary>
        public bool IsCopy { get; }

        internal CardInstance(CardDef def, CombatUnit owner, bool isCopy = false)
        {
            Def = def;
            Owner = owner;
            IsCopy = isCopy;
        }
    }

    /// <summary>What an enemy is about to do, shown before you commit.</summary>
    public readonly struct EnemyIntent
    {
        public readonly EnemyMove Move;
        public readonly int Min;
        public readonly int Max;
        /// <summary>The hero it's going for (null when it hits everyone, or isn't attacking).</summary>
        public readonly CombatUnit Target;

        public EnemyIntent(EnemyMove move, int min, int max, CombatUnit target)
        {
            Move = move;
            Min = min;
            Max = max;
            Target = target;
        }

        public EnemyMoveKind Kind => Move.Kind;
        public string Range => Min == Max ? Min.ToString() : $"{Min}-{Max}";
    }

    public enum BattleEventType
    {
        RoundStarted, CardPlayed, Hit, Dodged, Healed, BlockGained, StatusApplied, StatusDamage,
        Regenerated, Stunned, Rested, Died, Summoned, WaveStarted, Victory, Defeat, Retreated,
        /// <summary>The party rests: the draw pile ran out and a card must be lost.</summary>
        PartyRest,
        CardLost, Recovered, HeroExhausted, Exhausted,
        EnergyGained, Encored,
        /// <summary>A species twist on a signature card (or a Revenant cheating death).</summary>
        Twist,
        /// <summary>A hero drank the potion they carried into battle.</summary>
        PotionDrunk,
    }

    /// <summary>How well a hit landed against the target's resistances.</summary>
    public enum Effectiveness { Normal, Effective, Resisted, Immune }

    /// <summary>
    /// One thing that happened in the fight. The battle screen plays these back one by one; the snapshot fields
    /// (HP and block afterwards) let it show each step without peeking at the final state.
    /// </summary>
    public sealed class BattleEvent
    {
        public BattleEventType Type;
        public CombatUnit Source;
        public CombatUnit Target;
        public CardDef Card;
        public int Amount;
        public int Blocked;
        public bool Crit;
        /// <summary>A combo (or a Slash on a Staggered enemy) added to this hit.</summary>
        public bool Combo;
        public DamageType DamageType;
        public StatusType Status;
        public Effectiveness Effectiveness;
        public int HpAfter;
        public int BlockAfter;
        public string Text;
    }

    /// <summary>
    /// Round-based fight. Each round you get energy and a hand of cards; cards act straight away through the hero
    /// who owns them. Enemies show what they'll do next. Fight! then plays out the round: everyone acts in speed
    /// order (heroes with their small attack, enemies with their next move), then bleeding, regeneration and
    /// status timers tick.
    /// </summary>
    public sealed class Battle
    {
        /// <summary>Heroes still in the fight (alive and not exhausted). At least 1, for the sums below.</summary>
        int ActiveHeroes => Math.Max(1, Heroes.Count(h => h.Fighting));
        /// <summary>Energy each round: 3 for a lone hero, one more for each extra hero still fighting (up to 5).</summary>
        public int MaxEnergy => Math.Min(5, 2 + ActiveHeroes);
        /// <summary>Cards drawn each round: 4 for a lone hero, one more for each extra hero still fighting (up to 7).</summary>
        public int HandSize => Math.Min(7, 3 + ActiveHeroes);

        /// <summary>
        /// Stamina rules (on by default): when the draw pile runs dry the party rests and loses a card of your
        /// choice; one-shot cards are lost when played; heroes out of cards are exhausted. Off, the discard pile is
        /// simply reshuffled (tests of other rules, and the tutorial's first fight).
        /// </summary>
        public bool UsesStamina { get; set; } = true;
        /// <summary>Waiting for the player to choose which card to lose (see <see cref="RestChoices"/>).</summary>
        public bool RestPending { get; private set; }
        public IReadOnlyList<CardInstance> RestChoices => restChoices;
        readonly List<CardInstance> restChoices = new List<CardInstance>();
        /// <summary>Cards shown for each hero when resting; they lose one of them.</summary>
        public int RestChoicesPerHero { get; set; } = 3;
        /// <summary>Cards each hero loses when the party rests (chosen from <see cref="RestChoicesPerHero"/>).</summary>
        public int RestLossesPerHero { get; set; } = 2;
        readonly Dictionary<CombatUnit, List<CardInstance>> restPicks = new Dictionary<CombatUnit, List<CardInstance>>();
        readonly List<CardInstance> lost = new List<CardInstance>();
        public int LostCount => lost.Count;
        /// <summary>Rounds the draw pile still covers; at 0 the party rests at the start of the next round.</summary>
        public int RoundsUntilRest => (int)Math.Ceiling(drawPile.Count / (float)HandSize);

        /// <summary>Cards this hero still has anywhere but the lost pile.</summary>
        public int CardsLeft(CombatUnit hero) =>
            drawPile.Count(c => c.Owner == hero) + discard.Count(c => c.Owner == hero) + Hand.Count(c => c.Owner == hero) + held.Count(c => c.Owner == hero);

        // ---------- the Hold slot ----------

        /// <summary>Cards that can be set aside each round to keep for the next (one for the whole party; a tech tree may add more).</summary>
        public int HoldSlots { get; set; } = 1;
        readonly List<CardInstance> held = new List<CardInstance>();
        /// <summary>Cards set aside this round: they skip the discard pile and start next round's hand.</summary>
        public IReadOnlyList<CardInstance> Held => held;

        public bool CanHold(CardInstance card) =>
            Outcome == BattleOutcome.Ongoing && !RestPending && Hand.Contains(card) && held.Count < HoldSlots;

        /// <summary>Sets a card from the hand aside for next round.</summary>
        public bool Hold(CardInstance card)
        {
            if (!CanHold(card)) return false;
            Hand.Remove(card);
            held.Add(card);
            return true;
        }

        /// <summary>Puts a held card back in the hand (to play it this round after all).</summary>
        public bool Unhold(CardInstance card)
        {
            if (Outcome != BattleOutcome.Ongoing || !held.Remove(card)) return false;
            Hand.Add(card);
            return true;
        }

        // ---------- combos ----------

        readonly List<CardInstance> playedThisRound = new List<CardInstance>();

        /// <summary>What a card costs right now (some combos make it free).</summary>
        public int CostOf(CardInstance card) =>
            (card.Def.ComboFree && ComboLive(card)) || TwistOf(card)?.Twist == SpeciesTwist.Lucky ? 0 : card.Def.Cost;

        /// <summary>The species twist this card carries: a hero's own signature card (not a Gnome's copy). Null if none.</summary>
        public SpeciesDef TwistOf(CardInstance card) =>
            card.Def.Signature && !card.IsCopy && card.Owner?.Species != null && card.Owner.Species.Twist != SpeciesTwist.None
                ? card.Owner.Species : null;

        /// <summary>
        /// Whether the card's combo would kick in: against <paramref name="target"/>, or (with no target) against any enemy
        /// standing. Slash cards also count as live while an enemy is Staggered.
        /// </summary>
        public bool ComboLive(CardInstance card, CombatUnit target = null)
        {
            var def = card.Def;
            if (def.Combo == ComboCondition.AnotherHeroActedFirst)
                return playedThisRound.Any(c => c.Owner != null && c.Owner != card.Owner);
            bool Check(CombatUnit e) => e.Alive && (ComboHolds(def.Combo, e) || (def.DealsDamage && def.DamageType == DamageType.Slash && e.StatusOf(StatusType.Staggered) > 0));
            return target != null ? Check(target) : Enemies.Any(Check);
        }

        static bool SetsUp(StatusType status, ComboCondition combo) =>
            (status == StatusType.Vulnerable && combo == ComboCondition.TargetVulnerable) ||
            (status == StatusType.Stun && combo == ComboCondition.TargetStunned) ||
            (status == StatusType.Bleed && combo == ComboCondition.TargetBleeding);

        static bool ComboHolds(ComboCondition combo, CombatUnit target)
        {
            switch (combo)
            {
                case ComboCondition.TargetVulnerable: return target.StatusOf(StatusType.Vulnerable) > 0;
                case ComboCondition.TargetStunned: return target.StatusOf(StatusType.Stun) > 0;
                case ComboCondition.TargetBleeding: return target.StatusOf(StatusType.Bleed) > 0;
                case ComboCondition.TargetStaggered: return target.StatusOf(StatusType.Staggered) > 0;
                default: return false;
            }
        }

        /// <summary>The extra damage (and doubling) a card's combo adds against this target.</summary>
        (int bonus, bool doubled) ComboBonus(CardDef def, CombatUnit owner, CombatUnit target)
        {
            bool holds = def.Combo == ComboCondition.AnotherHeroActedFirst
                ? playedThisRound.Any(c => c.Owner != null && c.Owner != owner)
                : ComboHolds(def.Combo, target);
            if (!holds || def.Combo == ComboCondition.None) return (0, false);
            int stacks = def.ComboPerStack && def.Combo == ComboCondition.TargetBleeding ? target.StatusOf(StatusType.Bleed) : 1;
            return (def.ComboDamage * stacks, def.ComboDouble);
        }
        /// <summary>Chance of a double-damage critical hit. Tests turn it off to check exact numbers.</summary>
        public float CritChance { get; set; } = 0.1f;

        /// <summary>Heroes can't drop below 1 HP (the tutorial's first fight can't be lost).</summary>
        public bool HeroesCannotFall { get; set; }

        int Floor(CombatUnit unit) => unit.IsHero && (HeroesCannotFall || Unyielding) ? 1 : 0;
        public const int MaxEnemiesOnField = 5;

        readonly Random rng;
        readonly ContentDb content;
        /// <summary>The content the battle runs on (rules, items...).</summary>
        public ContentDb Content => content;
        readonly List<CardInstance> drawPile = new List<CardInstance>();
        readonly List<CardInstance> discard = new List<CardInstance>();

        public EnemyGroup Group { get; }
        public List<CombatUnit> Heroes { get; } = new List<CombatUnit>();
        public List<CombatUnit> Enemies { get; } = new List<CombatUnit>();
        public List<CardInstance> Hand { get; } = new List<CardInstance>();
        public List<BattleEvent> Events { get; } = new List<BattleEvent>();
        public List<string> Log { get; } = new List<string>();
        public int Energy { get; private set; }
        public int Round { get; private set; }
        public BattleOutcome Outcome { get; private set; } = BattleOutcome.Ongoing;

        public int DrawPileCount => drawPile.Count;
        public int DiscardCount => discard.Count;

        readonly Queue<List<EnemySpec>> waves = new Queue<List<EnemySpec>>();
        /// <summary>Which wave is fighting now (1-based), out of <see cref="WaveCount"/>.</summary>
        public int Wave { get; private set; }
        public int WaveCount { get; }
        /// <summary>Every enemy from the group destroyed so far, across all waves (for loot, and partial progress).</summary>
        public List<EnemySpec> DefeatedEnemies { get; } = new List<EnemySpec>();

        public Battle(EnemyGroup group, IEnumerable<Hero> heroes, ContentDb content, Random rng, int waveSize = 0)
        {
            this.rng = rng;
            this.content = content;
            Group = group;
            foreach (var hero in heroes)
            {
                var unit = new CombatUnit(hero)
                {
                    Species = content.SpeciesNamed(hero.Def.Species),
                    ArmourBlock = content.Rules.ArmourBlockPerTier * Math.Max(0, hero.ArmourTier - 1),
                    WeaponBonus = content.Rules.WeaponDamagePerTier * Math.Max(0, hero.WeaponTier - 1),
                    Potion = hero.Consumable,
                };
                Heroes.Add(unit);
                foreach (var cardId in hero.Def.CardIds)
                    if (content.Cards.TryGet(cardId, out var card)) drawPile.Add(new CardInstance(card, unit));
                unit.StartingCards = drawPile.Count(c => c.Owner == unit);
            }
            foreach (var cardId in content.PlayerCardIds)
                if (content.Cards.TryGet(cardId, out var card)) drawPile.Add(new CardInstance(card, null));

            // Big groups come in waves; heroes keep their HP between waves.
            var members = group.Members.ToList();
            int size = waveSize > 0 ? waveSize : Math.Max(1, members.Count);
            for (int i = 0; i < members.Count; i += size) waves.Enqueue(members.Skip(i).Take(size).ToList());
            WaveCount = waves.Count;
            if (Heroes.Count == 0) throw new ArgumentException("A battle needs at least one hero");
            if (WaveCount == 0) throw new ArgumentException("A battle needs at least one enemy");

            Shuffle(drawPile);
            Add(new BattleEvent { Type = BattleEventType.RoundStarted, Text = $"The battle against {group.Name} begins!" });
            NextWave();
            StartRound();
        }

        // ---------- cards ----------

        public bool CanPlay(CardInstance card) =>
            Outcome == BattleOutcome.Ongoing && !RestPending && Hand.Contains(card) && Energy >= CostOf(card) && (card.Owner == null || card.Owner.Fighting);

        /// <summary>Plays a card. Enemy-targeting cards hit <paramref name="target"/>, or the first enemy standing.</summary>
        public bool Play(CardInstance card, CombatUnit target = null)
        {
            if (!CanPlay(card)) return false;
            var def = card.Def;
            var owner = card.Owner;
            var twist = TwistOf(card);
            Energy -= CostOf(card);
            Hand.Remove(card);
            // A Human's signature card comes back the first time instead of being used up.
            bool adapts = twist?.Twist == SpeciesTwist.Adaptable && !owner.AdaptUsed;
            if (adapts) owner.AdaptUsed = true;
            bool usedUp = def.Lost && UsesStamina && !adapts;
            if (usedUp) lost.Add(card);
            else if (adapts) drawPile.Insert(rng.Next(drawPile.Count + 1), card); // a Human's signature: back into the deck
            else discard.Add(card);
            Add(new BattleEvent { Type = BattleEventType.CardPlayed, Source = owner, Card = def, Text = $"{card.OwnerName}: {def.Name}." + (usedUp ? " (used up)" : string.Empty) });
            bool lucky = twist?.Twist == SpeciesTwist.Lucky;

            int power = owner?.CardPower ?? 0;
            if (def.AffectsEnemies)
            {
                var targets = def.Target == CardTarget.AllEnemies
                    ? Enemies.Where(e => e.Alive).ToList()
                    : new List<CombatUnit> { target != null && target.Alive && Enemies.Contains(target) ? target : Enemies.FirstOrDefault(e => e.Alive) };
                foreach (var t in targets.Where(t => t != null))
                {
                    if (def.DealsDamage)
                    {
                        var (bonus, doubled) = ComboBonus(def, owner, t);
                        int weapon = owner?.WeaponBonus ?? 0;
                        DealDamage(owner, t, def.DamageMin + power + weapon + bonus, def.DamageMax + power + weapon + bonus, def.DamageType, doubled: doubled, combo: bonus > 0 || doubled, forceCrit: lucky);
                        // Blunt cards knock enemies off balance, setting up a Slash.
                        if (def.DamageType == DamageType.Blunt && t.Alive && t.StatusOf(StatusType.Staggered) == 0) ApplyStatus(owner, t, StatusType.Staggered, 1);
                    }
                    if (def.Status != StatusType.None && t.Alive) ApplyStatus(owner, t, def.Status, def.StatusAmount);
                }
            }

            var party = def.WholeParty || owner == null ? Heroes.Where(h => h.Fighting).ToList() : new List<CombatUnit> { owner };
            if (def.Block > 0)
                foreach (var hero in party) GainBlock(hero, def.Block + power);
            if (def.Heal > 0)
                foreach (var hero in party) Heal(hero, def.Heal + power);

            if (twist != null) ApplyTwist(card, twist, adapts);
            playedThisRound.Add(card);
            if (def.Recover > 0) Recover(owner, def.Recover);
            if (def.GainEnergy > 0)
            {
                Energy += def.GainEnergy;
                Add(new BattleEvent { Type = BattleEventType.EnergyGained, Source = owner, Target = owner, Amount = def.GainEnergy, Text = $"{card.OwnerName} lifts the party: +{def.GainEnergy} energy." });
            }
            if (def.Encore)
            {
                var again = LastPlayedAgain(card);
                if (again != null)
                {
                    discard.Remove(again);
                    Hand.Add(again);
                    Add(new BattleEvent { Type = BattleEventType.Encored, Source = owner, Target = again.Owner, Card = again.Def, Text = $"Encore! {again.OwnerName}'s {again.Def.Name} is back in hand." });
                }
            }
            CheckExhaustion();
            CheckOutcome();
            return true;
        }

        // ---------- species twists ----------

        /// <summary>Nobody in the party drops below 1 HP until the end of this round (Stoneborn).</summary>
        public bool Unyielding { get; private set; }

        /// <summary>What the hero's species adds on top of their signature card.</summary>
        void ApplyTwist(CardInstance card, SpeciesDef species, bool adapted)
        {
            var owner = card.Owner;
            int amount = species.Amount;
            var party = Heroes.Where(h => h.Fighting).ToList();
            void Say(string what) => Add(new BattleEvent
            {
                Type = BattleEventType.Twist, Source = owner, Target = owner, Card = card.Def, HpAfter = owner.Hp, BlockAfter = owner.Block,
                Text = $"{species.Name} {species.TwistName}: {what}",
            });

            switch (species.Twist)
            {
                case SpeciesTwist.Adaptable:
                    if (adapted) Say($"{owner.Name} isn't done yet. {card.Def.Name} is shuffled back into the deck.");
                    break;
                case SpeciesTwist.Stubborn:
                    Say("everyone digs in.");
                    foreach (var hero in party) GainBlock(hero, amount);
                    break;
                case SpeciesTwist.Lucky:
                    Say("it cost nothing, and every hit was a critical!");
                    break;
                case SpeciesTwist.Graceful:
                {
                    var back = discard.Where(c => c != card).OrderBy(_ => rng.Next()).Take(amount).ToList();
                    foreach (var c in back)
                    {
                        discard.Remove(c);
                        Hand.Add(c);
                    }
                    Say(back.Count == 0 ? "nothing in the discard pile to take back." : $"{back.Count} card(s) back into your hand.");
                    break;
                }
                case SpeciesTwist.Tinkerer:
                    Hand.Add(new CardInstance(card.Def, owner, isCopy: true));
                    Say($"a one-use copy of {card.Def.Name} goes into your hand.");
                    break;
                case SpeciesTwist.Infernal:
                    Say("hellfire washes over the enemies.");
                    foreach (var enemy in Enemies.Where(e => e.Alive).ToList())
                    {
                        DealDamage(owner, enemy, amount, amount, DamageType.Fire);
                        ApplyStatus(owner, enemy, StatusType.Vulnerable, 1); // after the burn, so it sets up the next cards
                    }
                    break;
                case SpeciesTwist.Pounce:
                    owner.PounceBonus = amount;
                    Say($"{owner.Name} crouches, ready to strike first next round (+{amount}).");
                    break;
                case SpeciesTwist.Rooted:
                    Say($"{owner.Name} takes root and draws every attack.");
                    foreach (var hero in party) GainBlock(hero, amount);
                    foreach (var hero in Heroes) hero.Taunting = hero == owner;
                    foreach (var enemy in Enemies.Where(e => e.Alive)) PickIntentTarget(enemy);
                    break;
                case SpeciesTwist.ColdBlooded:
                    Say($"everyone heals {amount} at the end of each of the next 3 rounds.");
                    foreach (var hero in party)
                    {
                        hero.MendRounds = 3;
                        hero.MendAmount = Math.Max(hero.MendAmount, amount);
                    }
                    break;
                case SpeciesTwist.Trample:
                    Say("the charge flattens the front line.");
                    foreach (var enemy in Enemies.Where(e => e.Alive).Take(amount).ToList()) ApplyStatus(owner, enemy, StatusType.Stun, 1);
                    break;
                case SpeciesTwist.Unyielding:
                    Unyielding = true;
                    Say("nobody falls this round.");
                    break;
                case SpeciesTwist.Deathless:
                    owner.Deathless = true;
                    Say($"the next blow that would fell {owner.Name} won't.");
                    break;
            }
        }

        /// <summary>A Revenant marked Deathless shrugs off one killing blow.</summary>
        void CheatDeath(CombatUnit unit)
        {
            if (unit.Alive || !unit.IsHero || !unit.Deathless) return;
            unit.Deathless = false;
            unit.Hp = 1;
            Add(new BattleEvent { Type = BattleEventType.Twist, Target = unit, HpAfter = unit.Hp, BlockAfter = unit.Block, Text = $"{unit.Name} should be dead. {unit.Name} gets back up." });
        }

        /// <summary>
        /// Plays the hand the way a sensible player might: block what's coming, then hit where it hurts most.
        /// Used by tests and balance checks (and an Auto button, later).
        /// </summary>
        public void AutoPlay()
        {
            if (RestPending) AutoRest();
            while (Outcome == BattleOutcome.Ongoing)
            {
                CardInstance best = null;
                CombatUnit bestTarget = null;
                float bestScore = 0f;
                foreach (var card in Hand.Where(CanPlay))
                {
                    var (score, target) = Score(card);
                    score /= Math.Max(0.5f, CostOf(card));
                    if (card.Def.Lost && UsesStamina && !Worth(card, score)) continue; // save one-shot cards for when they matter
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = card;
                        bestTarget = target;
                    }
                }
                if (best == null) break;
                Play(best, bestTarget);
            }
            // Keep the best card left over for next round.
            if (Outcome == BattleOutcome.Ongoing && held.Count < HoldSlots && Hand.Count > 0)
                Hold(Hand.OrderByDescending(CardValue).First());
        }

        (float score, CombatUnit target) Score(CardInstance card)
        {
            var def = card.Def;
            int power = card.Owner?.CardPower ?? 0;
            float score = 0f;
            CombatUnit target = null;
            if (def.AffectsEnemies)
            {
                var alive = Enemies.Where(e => e.Alive).ToList();
                float Value(CombatUnit e)
                {
                    var (bonus, doubled) = ComboBonus(def, card.Owner, e);
                    float dmg = def.DealsDamage ? ((def.DamageMin + def.DamageMax) / 2f + power + bonus) * (doubled ? 2f : 1f) : 0f;
                    if (def.DealsDamage && def.DamageType == DamageType.Slash && e.StatusOf(StatusType.Staggered) > 0) dmg += 3f;
                    if (def.DealsDamage && def.DamageType == DamageType.Blunt && e.StatusOf(StatusType.Staggered) == 0 && Hand.Any(c => c != card && c.Def.DamageType == DamageType.Slash && c.Def.DealsDamage)) dmg += 2f;
                    dmg *= e.Enemy.Def.DamageMultiplier(def.DamageType);
                    if (def.DamageType.IsPhysical()) dmg *= 1f - e.Enemy.Def.DodgeChance;
                    if (dmg > 0f) dmg = Math.Max(1f, dmg - e.Enemy.Def.Hide);
                    float value = Math.Min(dmg, e.Hp + e.Block);
                    if (dmg >= e.Hp + e.Block) value += 4f; // finishing one off stops its attack
                    if (def.Status == StatusType.Stun && !e.ShrugsOffStun && IntentOf(e).Kind == EnemyMoveKind.Attack) value += IntentOf(e).Max;
                    if (def.Status == StatusType.Vulnerable || def.Status == StatusType.Bleed) value += def.StatusAmount;
                    // Setting up a combo another card in hand can cash in.
                    if (def.Status != StatusType.None && Hand.Any(c => c != card && SetsUp(def.Status, c.Def.Combo))) value += 4f;
                    if (def.DamageType == DamageType.Holy || def.DamageType == DamageType.Fire)
                        if (e.Enemy.Def.RegenStoppedBy.Contains(def.DamageType)) value += e.Enemy.Def.Regen;
                    return value;
                }
                if (def.Target == CardTarget.AllEnemies) score += alive.Sum(Value);
                else if (alive.Count > 0)
                {
                    target = alive.OrderByDescending(Value).First();
                    score += Value(target);
                }
            }

            var party = def.WholeParty || card.Owner == null ? Heroes.Where(h => h.Alive).ToList() : new List<CombatUnit> { card.Owner };
            if (def.Block > 0)
                foreach (var hero in party) score += Math.Min(def.Block + power, Math.Max(0, IncomingDamage(hero) - hero.Block)) * 1.1f;
            if (def.Heal > 0)
                foreach (var hero in party) score += Math.Min(def.Heal + power, hero.MaxHp - hero.Hp) * 0.8f;
            if (def.Recover > 0 && UsesStamina) score += Math.Min(def.Recover, discard.Count) * (RoundsUntilRest <= 1 ? 2.5f : 1f);
            if (def.GainEnergy > 0 && Hand.Any(c => c != card && c.Def.Cost > Energy - CostOf(card))) score += def.GainEnergy * 3f;
            if (def.Encore) { var again = LastPlayedAgain(card); if (again != null) score += CardValue(again) * 0.8f; }
            return (score, target);
        }

        /// <summary>A one-shot card is worth spending when it finishes the fight, saves a hero, or the party is running low.</summary>
        bool Worth(CardInstance card, float score)
        {
            int enemyHp = Enemies.Where(e => e.Alive).Sum(e => e.Hp + e.Block) + waves.Sum(w => w.Sum(s => s.MaxHp));
            bool lowStamina = drawPile.Count + discard.Count < HandSize * 2;
            bool heroInDanger = Heroes.Any(h => h.Fighting && IncomingDamage(h) >= h.Hp + h.Block);
            return score >= enemyHp * 0.6f || lowStamina || heroInDanger || score >= 12f;
        }

        /// <summary>Most damage the enemies say they'll deal to this hero this round.</summary>
        public int IncomingDamage(CombatUnit hero) =>
            Enemies.Where(e => e.Alive && e.StatusOf(StatusType.Stun) == 0).Select(IntentOf)
                .Where(i => i.Kind == EnemyMoveKind.Attack && (i.Target == hero || i.Target == null))
                .Sum(i => i.Max);

        // ---------- intents ----------

        public EnemyIntent IntentOf(CombatUnit enemy)
        {
            var move = enemy.NextMove;
            if (move == null) return default;
            int min = 0, max = 0;
            if (move.Kind == EnemyMoveKind.Attack) (min, max) = EnemyDamageRange(enemy, move);
            else if (move.Kind == EnemyMoveKind.Guard) min = max = enemy.Enemy.Scale(move.Amount);
            var target = move.Kind == EnemyMoveKind.Attack && move.Target != MoveTarget.AllHeroes ? enemy.IntentTarget : null;
            return new EnemyIntent(move, min, max, target);
        }

        (int min, int max) EnemyDamageRange(CombatUnit enemy, EnemyMove move)
        {
            int baseDamage = enemy.Enemy.Scale(move.Amount);
            float weak = enemy.StatusOf(StatusType.Weak) > 0 ? 0.75f : 1f;
            int min = Math.Max(1, (int)Math.Round(baseDamage * 0.8f * weak));
            int max = Math.Max(min, (int)Math.Round(baseDamage * 1.2f * weak));
            return (min, max);
        }

        void PickIntentTarget(CombatUnit enemy)
        {
            var move = enemy.NextMove;
            var taunting = Heroes.FirstOrDefault(h => h.Fighting && h.Taunting); // a Sylvan drawing every attack
            enemy.IntentTarget = move.Kind != EnemyMoveKind.Attack || move.Target == MoveTarget.AllHeroes ? null
                : taunting != null ? taunting
                : move.Target == MoveTarget.Back ? Heroes.FirstOrDefault(h => h.Fighting && h.Row == CombatRow.Back) ?? FrontTarget(Heroes)
                : FrontTarget(Heroes);
        }

        // ---------- the round ----------

        /// <summary>Plays out the round: everyone acts in speed order, then end-of-round effects, then a new hand.</summary>
        public void Fight()
        {
            if (Outcome != BattleOutcome.Ongoing || RestPending) return;

            var order = Heroes.Concat(Enemies).Where(u => u.Fighting)
                .Select((u, i) => (u, i))
                .OrderByDescending(x => x.u.PounceBonus > 0).ThenByDescending(x => x.u.Speed).ThenBy(x => x.u.IsHero ? 0 : 1).ThenBy(x => x.i)
                .Select(x => x.u).ToList();

            foreach (var unit in order)
            {
                if (Outcome != BattleOutcome.Ongoing) return;
                if (!unit.Fighting || (!unit.IsHero && !Enemies.Contains(unit))) continue;
                if (unit.StatusOf(StatusType.Stun) > 0)
                {
                    unit.ReduceStatus(StatusType.Stun);
                    unit.StunImmune = 2;
                    if (!unit.IsHero) unit.MoveIndex++;
                    Add(new BattleEvent { Type = BattleEventType.Stunned, Target = unit, Text = $"{unit.Name} is stunned and does nothing." });
                    continue;
                }
                if (unit.IsHero) HeroAct(unit);
                else EnemyAct(unit);
                CheckOutcome();
            }
            if (Outcome != BattleOutcome.Ongoing) return;

            EndOfRound();
            if (CheckOutcome()) return;

            foreach (var hero in Heroes) hero.Block = 0;
            discard.AddRange(Hand);
            Hand.Clear();
            StartRound();
        }

        public void Retreat()
        {
            if (Outcome != BattleOutcome.Ongoing) return;
            Outcome = BattleOutcome.Retreated;
            Add(new BattleEvent { Type = BattleEventType.Retreated, Text = "Your heroes retreat!" });
        }

        void StartRound()
        {
            Round++;
            foreach (var enemy in Enemies.Where(e => e.Alive)) PickIntentTarget(enemy);
            if (Round > 1) Add(new BattleEvent { Type = BattleEventType.RoundStarted, Text = $"Round {Round}." });
            // Out of cards to draw: rest first (the hand is drawn once a card has been chosen to lose).
            if (UsesStamina && drawPile.Count == 0 && Round > 1)
            {
                BeginRest();
                return;
            }
            DrawHand();
        }

        // ---------- equipment ----------

        readonly List<CombatUnit> potionsUsed = new List<CombatUnit>();

        /// <summary>Heroes who drank the potion they carried in (it's gone after the fight).</summary>
        public IReadOnlyList<CombatUnit> PotionsUsed => potionsUsed;

        public bool CanUsePotion(CombatUnit hero) =>
            Outcome == BattleOutcome.Ongoing && !RestPending && hero != null && hero.IsHero && hero.Fighting && hero.Potion != null
            && hero.Hp < hero.MaxHp; // healing potions only, for now: no use at full health

        /// <summary>The hero drinks the potion they carried in: once a fight, on themselves, for no energy.</summary>
        public bool UsePotion(CombatUnit hero)
        {
            if (!CanUsePotion(hero)) return false;
            string name = content.Items.TryGet(hero.Potion, out var item) ? item.Name : "potion";
            hero.Potion = null;
            potionsUsed.Add(hero);
            Add(new BattleEvent { Type = BattleEventType.PotionDrunk, Source = hero, Target = hero, HpAfter = hero.Hp, BlockAfter = hero.Block, Text = $"{hero.Name} drinks a {name}." });
            Heal(hero, content.Rules.PotionHeal);
            return true;
        }

        /// <summary>Armour: every hero still fighting starts the round with its block.</summary>
        void ArmourUp()
        {
            foreach (var hero in Heroes.Where(h => h.Fighting && h.ArmourBlock > 0)) GainBlock(hero, hero.ArmourBlock);
        }

        void DrawHand()
        {
            Energy = MaxEnergy;
            playedThisRound.Clear();
            ArmourUp();
            // Held cards start the hand; the rest is drawn as usual (so holding also stretches the deck a little).
            Hand.AddRange(held);
            held.Clear();
            while (Hand.Count < HandSize)
            {
                if (drawPile.Count == 0 && !UsesStamina)
                {
                    drawPile.AddRange(discard);
                    discard.Clear();
                    Shuffle(drawPile);
                }
                if (drawPile.Count == 0) break; // with stamina, a short hand: the rest comes next round
                Hand.Add(drawPile[drawPile.Count - 1]);
                drawPile.RemoveAt(drawPile.Count - 1);
            }
        }

        // ---------- stamina ----------

        void BeginRest()
        {
            if (discard.Count == 0)
            {
                // Nothing left at all: everyone still standing is spent.
                CheckExhaustion();
                CheckOutcome();
                return;
            }
            RestPending = true;
            Energy = 0;
            restChoices.Clear();
            restPicks.Clear();
            // Every hero still fighting loses one of their own cards: two of theirs are shown to choose between.
            foreach (var hero in Heroes.Where(h => h.Fighting))
                restChoices.AddRange(discard.Where(c => c.Owner == hero).OrderBy(_ => rng.Next()).Take(RestChoicesPerHero));
            if (restChoices.Count == 0)
            {
                // Only your own cards left (they're never lost to resting): just reshuffle.
                RestPending = false;
                drawPile.AddRange(discard);
                discard.Clear();
                Shuffle(drawPile);
                DrawHand();
                return;
            }
            Add(new BattleEvent { Type = BattleEventType.PartyRest, Text = RestLossesPerHero == 1 ? "The party rests. Each hero loses one card for the rest of the battle." : $"The party rests. Each hero loses {RestLossesPerHero} cards for the rest of the battle." });
        }

        /// <summary>Heroes who must lose a card in this rest (those with cards shown).</summary>
        public IEnumerable<CombatUnit> RestingHeroes => restChoices.Select(c => c.Owner).Where(o => o != null).Distinct();

        /// <summary>The card chosen so far for this hero to lose in the current rest (null if none yet).</summary>
        public IReadOnlyList<CardInstance> RestPicksFor(CombatUnit hero) =>
            restPicks.TryGetValue(hero, out var picks) ? picks : (IReadOnlyList<CardInstance>)Array.Empty<CardInstance>();

        /// <summary>How many cards this hero must lose in the current rest (fewer if fewer were shown).</summary>
        public int RestLossesFor(CombatUnit hero) => Math.Min(RestLossesPerHero, restChoices.Count(c => c.Owner == hero));

        /// <summary>Every resting hero has a card chosen, so <see cref="FinishRest"/> can go ahead.</summary>
        public bool RestReady => RestPending && RestingHeroes.All(h => RestPicksFor(h).Count == RestLossesFor(h));

        /// <summary>Chooses <paramref name="card"/> (one of <see cref="RestChoices"/>) as the card its hero loses; can be changed until the rest finishes.</summary>
        public bool ChooseLost(CardInstance card)
        {
            if (!RestPending || card.Owner == null || !restChoices.Contains(card)) return false;
            // Clicking toggles; picking more than the hero must lose drops their earliest pick.
            if (!restPicks.TryGetValue(card.Owner, out var picks)) restPicks[card.Owner] = picks = new List<CardInstance>();
            if (picks.Remove(card)) return true;
            picks.Add(card);
            while (picks.Count > RestLossesFor(card.Owner)) picks.RemoveAt(0);
            return true;
        }

        /// <summary>
        /// Finishes a rest: each chosen card is lost for the rest of the battle, the discard pile becomes the new
        /// draw pile, and the round's hand is drawn.
        /// </summary>
        public bool FinishRest()
        {
            if (!RestReady) return false;
            RestPending = false;
            foreach (var card in restPicks.Values.SelectMany(p => p))
            {
                discard.Remove(card);
                Lose(card, $"{card.OwnerName}'s {card.Def.Name} is lost for this battle.");
            }
            restChoices.Clear();
            restPicks.Clear();
            drawPile.AddRange(discard);
            discard.Clear();
            Shuffle(drawPile);
            CheckExhaustion();
            if (CheckOutcome()) return true;
            DrawHand();
            return true;
        }

        /// <summary>The card an Encore would bring back: the last one played this round that's still in the discard pile.</summary>
        public CardInstance LastPlayedAgain(CardInstance encore) =>
            playedThisRound.LastOrDefault(c => c != encore && discard.Contains(c));

        /// <summary>Rests the way a sensible player might: each hero gives up the weaker of their two cards.</summary>
        public void AutoRest()
        {
            if (!RestPending) return;
            foreach (var hero in RestingHeroes.ToList())
                foreach (var card in restChoices.Where(c => c.Owner == hero).OrderBy(CardValue).Take(RestLossesFor(hero)))
                    ChooseLost(card);
            FinishRest();
        }

        static float CardValue(CardInstance card)
        {
            var d = card.Def;
            float value = (d.DamageMin + d.DamageMax) / 2f * (d.Target == CardTarget.AllEnemies ? 1.8f : 1f) + d.Block + d.Heal + d.Recover * 2f;
            if (d.Status != StatusType.None) value += 3f;
            if (d.Lost) value += 6f; // the big one-shot cards are worth keeping
            return value - d.Cost;
        }

        void Lose(CardInstance card, string text)
        {
            lost.Add(card);
            Add(new BattleEvent { Type = BattleEventType.CardLost, Source = card.Owner, Card = card.Def, Text = text });
        }

        /// <summary>Puts up to <paramref name="count"/> cards from the discard pile back into the draw pile.</summary>
        void Recover(CombatUnit by, int count)
        {
            int moved = 0;
            foreach (var card in discard.OrderBy(_ => rng.Next()).Take(count).ToList())
            {
                discard.Remove(card);
                drawPile.Insert(rng.Next(drawPile.Count + 1), card);
                moved++;
            }
            if (moved > 0)
                Add(new BattleEvent { Type = BattleEventType.Recovered, Source = by, Target = by, Amount = moved, Text = $"{by?.Name ?? "You"} recovers {moved} card(s) from the discard pile." });
        }

        /// <summary>Heroes with no cards left anywhere drop out of the fight.</summary>
        void CheckExhaustion()
        {
            if (!UsesStamina) return;
            foreach (var hero in Heroes.Where(h => h.Fighting))
            {
                if (CardsLeft(hero) > 0) continue;
                hero.Exhausted = true;
                hero.Block = 0;
                Add(new BattleEvent { Type = BattleEventType.HeroExhausted, Target = hero, HpAfter = hero.Hp, Text = $"{hero.Name} is out of cards: exhausted, they drop out of the fight." });
            }
        }

        void HeroAct(CombatUnit hero)
        {
            if (hero.PounceBonus > 0)
            {
                // Catfolk pounce: first in the round, from any row, whatever the attack timer says.
                int bonus = hero.PounceBonus;
                hero.PounceBonus = 0;
                var prey = FrontTarget(Enemies);
                if (prey != null) DealDamage(hero, prey, hero.Attack + hero.WeaponBonus + bonus, hero.Attack + hero.WeaponBonus + bonus + 1, hero.AttackType);
                return;
            }
            hero.Timer--;
            if (hero.Timer > 0) return;
            hero.Timer = hero.AttackInterval;
            if (!hero.CanReach || hero.Attack <= 0) return;
            var target = FrontTarget(Enemies);
            if (target != null) DealDamage(hero, target, hero.Attack + hero.WeaponBonus, hero.Attack + hero.WeaponBonus + 1, hero.AttackType);
        }

        void EnemyAct(CombatUnit enemy)
        {
            var move = enemy.NextMove;
            enemy.MoveIndex++;
            enemy.Block = 0; // guard lasts until its next turn
            switch (move.Kind)
            {
                case EnemyMoveKind.Attack:
                {
                    var (min, max) = EnemyDamageRange(enemy, move);
                    var targets = move.Target == MoveTarget.AllHeroes
                        ? Heroes.Where(h => h.Fighting).ToList()
                        : new List<CombatUnit> { enemy.IntentTarget != null && enemy.IntentTarget.Fighting ? enemy.IntentTarget : FrontTarget(Heroes) };
                    foreach (var target in targets.Where(t => t != null))
                    {
                        DealDamage(enemy, target, min, max, enemy.AttackType, applyWeak: false);
                        if (move.Status != StatusType.None && target.Alive) ApplyStatus(enemy, target, move.Status, move.StatusAmount);
                    }
                    break;
                }
                case EnemyMoveKind.Guard:
                    GainBlock(enemy, enemy.Enemy.Scale(move.Amount));
                    break;
                case EnemyMoveKind.Summon:
                    Summon(enemy, move);
                    break;
                default:
                    Add(new BattleEvent { Type = BattleEventType.Rested, Source = enemy, Target = enemy, Text = $"{enemy.Name}: {move.Name ?? "rests"}." });
                    break;
            }
        }

        void Summon(CombatUnit summoner, EnemyMove move)
        {
            if (BringIn(summoner, move.SummonId, $"{summoner.Name} raises a") == null)
                Add(new BattleEvent { Type = BattleEventType.Rested, Source = summoner, Target = summoner, Text = $"{summoner.Name}'s spell fizzles." });
        }

        /// <summary>
        /// Adds an enemy to the fight on another's behalf (raised by a spell, or called in), a little weaker than the
        /// one who brought it. Null if there's no such enemy or no room on the field.
        /// </summary>
        CombatUnit BringIn(CombatUnit by, string enemyId, string verb)
        {
            if (!content.Enemies.TryGet(enemyId ?? string.Empty, out var def) || Enemies.Count(e => e.Alive) >= MaxEnemiesOnField) return null;
            var spec = new EnemySpec(def, level: Math.Max(def.Level, by.Enemy.Level - 2));
            var unit = new CombatUnit(spec, rng.Next(Math.Max(1, def.Moves.Length)));
            Enemies.Add(unit);
            PickIntentTarget(unit);
            Add(new BattleEvent { Type = BattleEventType.Summoned, Source = by, Target = unit, HpAfter = unit.Hp, Text = $"{verb} {unit.Name}!" });
            return unit;
        }

        /// <summary>The first time an enemy that calls for help drops to half health, its friends join the fight (a boss's second phase).</summary>
        void CallForHelp(CombatUnit enemy)
        {
            var def = enemy.Enemy?.Def;
            if (def == null || enemy.CalledForHelp || !enemy.Alive || def.HalfHpSummonId == null || def.HalfHpSummonCount <= 0) return;
            if (enemy.Hp * 2 > enemy.MaxHp) return;
            enemy.CalledForHelp = true;
            int came = 0;
            for (int i = 0; i < def.HalfHpSummonCount; i++)
                if (BringIn(enemy, def.HalfHpSummonId, $"{enemy.Name} squeals for help: in comes a") != null) came++;
            if (came == 0) Add(new BattleEvent { Type = BattleEventType.Rested, Source = enemy, Target = enemy, Text = $"{enemy.Name} squeals, but nothing comes." });
        }

        void EndOfRound()
        {
            foreach (var unit in Heroes.Concat(Enemies).Where(u => u.Fighting).ToList())
            {
                int bleed = unit.StatusOf(StatusType.Bleed);
                if (bleed > 0)
                {
                    unit.Hp = Math.Max(Floor(unit), unit.Hp - bleed);
                    unit.ReduceStatus(StatusType.Bleed);
                    Add(new BattleEvent
                    {
                        Type = BattleEventType.StatusDamage, Target = unit, Status = StatusType.Bleed, Amount = bleed, HpAfter = unit.Hp, BlockAfter = unit.Block,
                        Text = $"{unit.Name} bleeds for {bleed}.",
                    });
                    CheatDeath(unit);
                    if (!unit.Alive) Died(unit);
                    else CallForHelp(unit);
                }
                if (!unit.Alive) continue;

                if (!unit.IsHero && unit.Enemy.Def.Regen > 0 && unit.Hp < unit.MaxHp)
                {
                    if (unit.RegenStopped)
                        Log.Add($"{unit.Name}'s wounds are seared shut: no regeneration.");
                    else
                    {
                        int healed = Math.Min(unit.Enemy.Scale(unit.Enemy.Def.Regen), unit.MaxHp - unit.Hp);
                        unit.Hp += healed;
                        Add(new BattleEvent { Type = BattleEventType.Regenerated, Target = unit, Amount = healed, HpAfter = unit.Hp, BlockAfter = unit.Block, Text = $"{unit.Name} regenerates {healed}." });
                    }
                }
                unit.RegenStopped = false;
                unit.ReduceStatus(StatusType.Vulnerable);
                unit.ReduceStatus(StatusType.Weak);
                unit.ReduceStatus(StatusType.Staggered);
                if (unit.StunImmune > 0) unit.StunImmune--;

                // Lizardfolk mending: a little healing at the end of each of the next few rounds.
                if (unit.MendRounds > 0)
                {
                    unit.MendRounds--;
                    Heal(unit, unit.MendAmount);
                    if (unit.MendRounds == 0) unit.MendAmount = 0;
                }
                unit.Taunting = false;
            }
            Unyielding = false;
        }

        // ---------- effects ----------

        void DealDamage(CombatUnit source, CombatUnit target, int min, int max, DamageType type, bool applyWeak = true, bool doubled = false, bool combo = false, bool forceCrit = false)
        {
            if (target == null || !target.Alive) return;
            var enemyDef = target.Enemy?.Def;
            string from = source?.Name ?? "You";

            if (enemyDef != null && type.IsPhysical() && enemyDef.DodgeChance > 0f && rng.NextDouble() < enemyDef.DodgeChance)
            {
                Add(new BattleEvent { Type = BattleEventType.Dodged, Source = source, Target = target, DamageType = type, HpAfter = target.Hp, BlockAfter = target.Block, Text = $"{target.Name} drifts through {(source == null ? "your" : from + "'s")} blow!" });
                return;
            }

            float amount = rng.Next(Math.Min(min, max), Math.Max(min, max) + 1);
            if (doubled) amount *= 2f;
            // A Slash on a Staggered enemy: +3, and it steadies itself.
            bool staggerHit = type == DamageType.Slash && target.StatusOf(StatusType.Staggered) > 0;
            if (staggerHit)
            {
                amount += 3f;
                target.ReduceStatus(StatusType.Staggered, 99);
                combo = true;
            }
            bool crit = forceCrit || rng.NextDouble() < CritChance;
            if (crit) amount *= 2f;
            if (applyWeak && source != null && source.StatusOf(StatusType.Weak) > 0) amount *= 0.75f;

            float multiplier = enemyDef?.DamageMultiplier(type) ?? 1f;
            var effectiveness = multiplier <= 0f ? Effectiveness.Immune : multiplier < 1f ? Effectiveness.Resisted : multiplier > 1f ? Effectiveness.Effective : Effectiveness.Normal;
            amount *= multiplier;
            if (target.StatusOf(StatusType.Vulnerable) > 0) amount *= 1.5f;
            int damage = multiplier <= 0f ? 0 : Math.Max(1, (int)Math.Round(amount, MidpointRounding.AwayFromZero));
            // Thick hide takes the edge off every hit (but something always gets through).
            int hide = damage > 0 ? Math.Min(enemyDef?.Hide ?? 0, damage - 1) : 0;
            damage -= hide;

            int blocked = Math.Min(target.Block, damage);
            target.Block -= blocked;
            int dealt = damage - blocked;
            target.Hp = Math.Max(Floor(target), target.Hp - dealt);
            if (enemyDef != null && enemyDef.RegenStoppedBy.Contains(type) && dealt > 0) target.RegenStopped = true;

            string note = crit ? " Critical hit!" : string.Empty;
            if (combo) note += " Combo!";
            if (effectiveness == Effectiveness.Effective) note += " It's very effective!";
            if (effectiveness == Effectiveness.Resisted) note += " It shrugs some of it off.";
            if (effectiveness == Effectiveness.Immune) note += " It has no effect!";
            if (hide > 0) note += $" ({hide} turned by its hide)";
            if (blocked > 0) note += $" ({blocked} blocked)";
            Add(new BattleEvent
            {
                Type = BattleEventType.Hit, Source = source, Target = target, Amount = dealt, Blocked = blocked, Crit = crit, Combo = combo,
                DamageType = type, Effectiveness = effectiveness, HpAfter = target.Hp, BlockAfter = target.Block,
                Text = $"{from} {(source == null ? "hit" : "hits")} {target.Name} for {dealt} {type}.{note}",
            });
            CheatDeath(target);
            if (!target.Alive) Died(target);
            else CallForHelp(target);
        }

        void Died(CombatUnit unit)
        {
            Add(new BattleEvent { Type = BattleEventType.Died, Target = unit, Text = $"{unit.Name} falls!" });
            if (unit.Enemy != null && Group.Members.Contains(unit.Enemy)) DefeatedEnemies.Add(unit.Enemy);
            if (unit.IsHero)
            {
                // A fallen hero's cards go with them.
                foreach (var pile in new[] { drawPile, discard, Hand, held })
                    foreach (var card in pile.Where(c => c.Owner == unit).ToList())
                    {
                        pile.Remove(card);
                        lost.Add(card);
                    }
                restChoices.RemoveAll(c => c.Owner == unit);
                restPicks.Remove(unit);
            }
        }

        void ApplyStatus(CombatUnit source, CombatUnit target, StatusType status, int amount)
        {
            if (status == StatusType.None || amount <= 0 || !target.Alive) return;
            if (status == StatusType.Stun && target.ShrugsOffStun)
            {
                Add(new BattleEvent { Type = BattleEventType.StatusApplied, Source = source, Target = target, HpAfter = target.Hp, BlockAfter = target.Block, Text = $"{target.Name} shrugs off the stun." });
                return;
            }
            target.AddStatus(status, amount);
            string what = status == StatusType.Bleed ? $"bleeding ({amount})" : status == StatusType.Stun ? "stunned" : $"{status.ToString().ToLowerInvariant()} for {amount} round(s)";
            Add(new BattleEvent { Type = BattleEventType.StatusApplied, Source = source, Target = target, Status = status, Amount = amount, HpAfter = target.Hp, BlockAfter = target.Block, Text = $"{target.Name} is {what}." });
        }

        void GainBlock(CombatUnit unit, int amount)
        {
            if (amount <= 0 || !unit.Alive) return;
            unit.Block += amount;
            Add(new BattleEvent { Type = BattleEventType.BlockGained, Source = unit, Target = unit, Amount = amount, HpAfter = unit.Hp, BlockAfter = unit.Block, Text = $"{unit.Name} gains {amount} block." });
        }

        void Heal(CombatUnit unit, int amount)
        {
            int healed = Math.Min(amount, unit.MaxHp - unit.Hp);
            if (healed <= 0 || !unit.Alive) return;
            unit.Hp += healed;
            Add(new BattleEvent { Type = BattleEventType.Healed, Target = unit, Amount = healed, HpAfter = unit.Hp, BlockAfter = unit.Block, Text = $"{unit.Name} heals {healed}." });
        }

        /// <summary>Front row first; the back row is only exposed once the front row is down.</summary>
        static CombatUnit FrontTarget(List<CombatUnit> candidates) =>
            candidates.FirstOrDefault(u => u.Fighting && u.Row == CombatRow.Front) ?? candidates.FirstOrDefault(u => u.Fighting);

        void NextWave()
        {
            Enemies.Clear();
            foreach (var spec in waves.Dequeue())
                Enemies.Add(new CombatUnit(spec, rng.Next(Math.Max(1, spec.Def.Moves.Length))));
            Wave++;
            foreach (var enemy in Enemies) PickIntentTarget(enemy);
            if (Wave > 1) Add(new BattleEvent { Type = BattleEventType.WaveStarted, Text = $"Wave {Wave} of {WaveCount}: more undead shamble in!" });
        }

        bool CheckOutcome()
        {
            if (Outcome != BattleOutcome.Ongoing) return true;
            if (Enemies.All(e => !e.Alive) && waves.Count > 0)
            {
                NextWave();
                return false;
            }
            if (Enemies.All(e => !e.Alive))
            {
                Outcome = BattleOutcome.Victory;
                Add(new BattleEvent { Type = BattleEventType.Victory, Text = "Victory!" });
                return true;
            }
            if (Heroes.All(h => !h.Alive))
            {
                Outcome = BattleOutcome.Defeat;
                Add(new BattleEvent { Type = BattleEventType.Defeat, Text = "Defeat..." });
                return true;
            }
            if (Heroes.All(h => !h.Fighting))
            {
                Outcome = BattleOutcome.Exhausted;
                RestPending = false;
                Add(new BattleEvent { Type = BattleEventType.Exhausted, Text = "Your heroes are spent. They stagger home, alive but empty-handed." });
                return true;
            }
            return false;
        }

        void Add(BattleEvent e)
        {
            Events.Add(e);
            if (!string.IsNullOrEmpty(e.Text)) Log.Add(e.Text);
        }

        void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}

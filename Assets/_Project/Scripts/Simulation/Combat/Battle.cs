using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    public enum BattleOutcome { Ongoing, Victory, Defeat, Retreated }

    public sealed class CombatUnit
    {
        public string Name { get; }
        public bool IsHero => Hero != null;
        public Hero Hero { get; }
        public EnemySpec Enemy { get; }
        public int MaxHp { get; }
        public int Hp { get; internal set; }
        public int Attack { get; }
        public int AttackInterval { get; }
        /// <summary>Rounds until this unit next attacks (1 = attacks at the end of this round).</summary>
        public int Timer { get; internal set; }
        public CombatRow Row { get; internal set; }
        public bool Ranged { get; }
        public int Block { get; internal set; }
        public int BonusDamage { get; internal set; }

        public bool Alive => Hp > 0;
        public bool CanReach => Ranged || Row == CombatRow.Front;

        internal CombatUnit(Hero hero)
        {
            Hero = hero;
            Name = hero.Name;
            MaxHp = Hp = hero.Def.MaxHp;
            Attack = hero.Def.Attack;
            AttackInterval = Math.Max(1, hero.Def.AttackInterval);
            Timer = AttackInterval;
            Row = hero.Def.PreferredRow;
            Ranged = hero.Def.Ranged;
        }

        internal CombatUnit(EnemySpec enemy)
        {
            Enemy = enemy;
            Name = enemy.DisplayName;
            MaxHp = Hp = enemy.MaxHp;
            Attack = enemy.Attack;
            AttackInterval = Math.Max(1, enemy.Def.AttackInterval);
            Timer = AttackInterval;
            Row = CombatRow.Front;
        }
    }

    public sealed class CardInstance
    {
        public CardDef Def { get; }
        public CombatUnit Owner { get; }

        internal CardInstance(CardDef def, CombatUnit owner)
        {
            Def = def;
            Owner = owner;
        }
    }

    /// <summary>
    /// Round-based fight. Each round the player gets energy and a hand of cards; every card belongs to a hero
    /// and enhances that hero. Ending the round makes every unit whose timer runs out attack.
    /// </summary>
    public sealed class Battle
    {
        public const int StartingEnergy = 3;
        public const int HandSize = 4;

        readonly Random rng;
        readonly List<CardInstance> drawPile = new List<CardInstance>();
        readonly List<CardInstance> discard = new List<CardInstance>();

        public EnemyGroup Group { get; }
        public List<CombatUnit> Heroes { get; } = new List<CombatUnit>();
        public List<CombatUnit> Enemies { get; } = new List<CombatUnit>();
        public List<CardInstance> Hand { get; } = new List<CardInstance>();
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
        /// <summary>Every enemy destroyed so far, across all waves (for loot, and partial progress).</summary>
        public List<EnemySpec> DefeatedEnemies { get; } = new List<EnemySpec>();

        public Battle(EnemyGroup group, IEnumerable<Hero> heroes, ContentDb content, Random rng, int waveSize = 0)
        {
            this.rng = rng;
            Group = group;
            foreach (var hero in heroes)
            {
                var unit = new CombatUnit(hero);
                Heroes.Add(unit);
                foreach (var cardId in hero.Def.CardIds)
                    drawPile.Add(new CardInstance(content.Cards.Get(cardId), unit));
            }
            // Big groups come in waves; heroes keep their HP between waves.
            var members = group.Members.ToList();
            int size = waveSize > 0 ? waveSize : Math.Max(1, members.Count);
            for (int i = 0; i < members.Count; i += size) waves.Enqueue(members.Skip(i).Take(size).ToList());
            WaveCount = waves.Count;
            if (Heroes.Count == 0) throw new ArgumentException("A battle needs at least one hero");
            if (WaveCount == 0) throw new ArgumentException("A battle needs at least one enemy");
            NextWave();

            Shuffle(drawPile);
            Log.Add($"The battle against {group.Name} begins!");
            StartRound();
        }

        public bool CanPlay(CardInstance card) =>
            Outcome == BattleOutcome.Ongoing && Hand.Contains(card) && Energy >= card.Def.Cost && card.Owner.Alive;

        public bool Play(CardInstance card)
        {
            if (!CanPlay(card)) return false;
            Energy -= card.Def.Cost;
            Hand.Remove(card);
            discard.Add(card);

            var owner = card.Owner;
            switch (card.Def.Effect)
            {
                case CardEffect.BonusDamage:
                    owner.BonusDamage += card.Def.Amount;
                    Log.Add($"{owner.Name} readies {card.Def.Name}: +{card.Def.Amount} damage on next attack.");
                    break;
                case CardEffect.Block:
                    owner.Block += card.Def.Amount;
                    Log.Add($"{owner.Name} uses {card.Def.Name}: blocks {card.Def.Amount}.");
                    break;
                case CardEffect.Heal:
                    int healed = Math.Min(card.Def.Amount, owner.MaxHp - owner.Hp);
                    owner.Hp += healed;
                    Log.Add($"{owner.Name} uses {card.Def.Name}: heals {healed}.");
                    break;
            }
            return true;
        }

        /// <summary>What the enemy will do, shown to the player before they commit.</summary>
        public string IntentOf(CombatUnit enemy)
        {
            if (!enemy.Alive) return "Defeated";
            if (enemy.Timer > 1) return $"Attacks in {enemy.Timer} rounds";
            var target = ChooseTarget(Heroes);
            return target == null ? "Idle" : $"Attacks {target.Name} for {enemy.Attack}";
        }

        public void EndRound()
        {
            if (Outcome != BattleOutcome.Ongoing) return;

            foreach (var hero in Heroes.Where(h => h.Alive)) Act(hero, Enemies);
            if (CheckOutcome()) return;
            foreach (var enemy in Enemies.Where(e => e.Alive)) Act(enemy, Heroes);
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
            Log.Add("Your heroes retreat!");
        }

        void StartRound()
        {
            Round++;
            Energy = StartingEnergy;
            for (int i = 0; i < HandSize; i++)
            {
                if (drawPile.Count == 0)
                {
                    drawPile.AddRange(discard);
                    discard.Clear();
                    Shuffle(drawPile);
                }
                if (drawPile.Count == 0) break;
                // Cards of fallen heroes are useless; leave them in the deck to clog the hand.
                Hand.Add(drawPile[drawPile.Count - 1]);
                drawPile.RemoveAt(drawPile.Count - 1);
            }
        }

        void Act(CombatUnit unit, List<CombatUnit> opponents)
        {
            unit.Timer--;
            if (unit.Timer > 0) return;
            unit.Timer = unit.AttackInterval;

            if (!unit.CanReach)
            {
                Log.Add($"{unit.Name} can't reach anyone from the back row.");
                return;
            }

            var target = ChooseTarget(opponents);
            if (target == null) return;

            int damage = unit.Attack + unit.BonusDamage;
            unit.BonusDamage = 0;
            int blocked = Math.Min(target.Block, damage);
            target.Block -= blocked;
            int dealt = damage - blocked;
            target.Hp = Math.Max(0, target.Hp - dealt);

            string blockText = blocked > 0 ? $" ({blocked} blocked)" : string.Empty;
            Log.Add($"{unit.Name} hits {target.Name} for {dealt}{blockText}.");
            if (!target.Alive)
            {
                Log.Add($"{target.Name} falls!");
                if (target.Enemy != null) DefeatedEnemies.Add(target.Enemy);
            }
        }

        /// <summary>Front row first; the back row is only exposed once the front row is down.</summary>
        static CombatUnit ChooseTarget(List<CombatUnit> candidates) =>
            candidates.FirstOrDefault(u => u.Alive && u.Row == CombatRow.Front) ?? candidates.FirstOrDefault(u => u.Alive);

        void NextWave()
        {
            Enemies.Clear();
            foreach (var spec in waves.Dequeue()) Enemies.Add(new CombatUnit(spec));
            Wave++;
            if (Wave > 1) Log.Add($"Wave {Wave} of {WaveCount}: more undead shamble in!");
        }

        bool CheckOutcome()
        {
            if (Enemies.All(e => !e.Alive) && waves.Count > 0)
            {
                NextWave();
                return false;
            }
            if (Enemies.All(e => !e.Alive))
            {
                Outcome = BattleOutcome.Victory;
                Log.Add("Victory!");
                return true;
            }
            if (Heroes.All(h => !h.Alive))
            {
                Outcome = BattleOutcome.Defeat;
                Log.Add("Defeat...");
                return true;
            }
            return false;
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

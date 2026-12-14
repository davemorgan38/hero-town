using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    // The pieces of a zone battle (see Docs/REWORK.md). Every fight has one zone per summoning pile; each zone has
    // three friendly slots (0 at the back by the camp, 2 at the front) and three enemy slots (0 at the front, 2 at the
    // back by the pile). Units on both sides are ZoneUnits; cards are BattleCardDefs.

    public enum ZoneSide { Friendly, Enemy }

    /// <summary>A unit's fighting stats. Templates are copied onto units, so changing a unit never changes its template.</summary>
    public sealed class UnitStats
    {
        public int MaxHp = 1;
        public int Attack;
        public DamageType AttackType = DamageType.Slash;
        /// <summary>Soaks damage before health. It stays until it's used up.</summary>
        public int Shield;
        /// <summary>Hits back for this much whenever a unit's attack lands on it.</summary>
        public int Retaliate;
        /// <summary>How many of the nearest foes each attack hits.</summary>
        public int MultiTarget = 1;
        /// <summary>Every hit does this much less (at least 1 gets through).</summary>
        public int Hide;
        public Dictionary<DamageType, float> DamageTaken = new Dictionary<DamageType, float>();

        public float DamageMultiplier(DamageType type) => DamageTaken.TryGetValue(type, out var m) ? m : 1f;

        public UnitStats Copy() => new UnitStats
        {
            MaxHp = MaxHp, Attack = Attack, AttackType = AttackType, Shield = Shield, Retaliate = Retaliate,
            MultiTarget = MultiTarget, Hide = Hide, DamageTaken = new Dictionary<DamageType, float>(DamageTaken),
        };
    }

    /// <summary>What a pile raises, or what a unit card puts on the board.</summary>
    public sealed class UnitTemplate
    {
        public string Name;
        public UnitStats Stats;
        /// <summary>The enemy it is (null for friendly units and risen ones raised from them).</summary>
        public EnemyDef Enemy;
        /// <summary>The hero it was, for a risen hero.</summary>
        public Hero RisenFrom;
        public bool IsRisen;

        public static UnitTemplate ForEnemy(EnemySpec spec)
        {
            var def = spec.Def;
            int attack = def.Moves.Where(m => m.Kind == EnemyMoveKind.Attack).Select(m => spec.Scale(m.Amount)).DefaultIfEmpty(spec.Scale(2)).Max();
            return new UnitTemplate
            {
                Name = spec.DisplayName,
                Enemy = def,
                IsRisen = spec.IsRisenHero,
                Stats = new UnitStats
                {
                    MaxHp = spec.MaxHp, Attack = attack, AttackType = def.AttackType, Hide = def.Hide,
                    DamageTaken = new Dictionary<DamageType, float>(def.DamageTaken),
                },
            };
        }

        public static UnitTemplate ForEnemy(EnemyDef def) => ForEnemy(new EnemySpec(def));
    }

    public enum BattleCardKind
    {
        /// <summary>Puts a unit (a hero or militia) into an empty friendly slot.</summary>
        Unit,
        /// <summary>Raises one stat of a friendly unit.</summary>
        Modifier,
        /// <summary>Hits an enemy or a pile straight away.</summary>
        Damage,
        /// <summary>Heals a friendly unit or the camp.</summary>
        Heal,
        /// <summary>Moves a friendly unit to another empty friendly slot (any zone).</summary>
        Move,
    }

    public enum UnitStat { MaxHp, Attack, Shield, Retaliate, MultiTarget }

    /// <summary>A card in the town deck (heroes get one made for them in each battle).</summary>
    public sealed class BattleCardDef : IDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public int Cost { get; set; } = 1;
        public string Text { get; set; }
        public BattleCardKind Kind { get; set; }
        /// <summary>For a militia unit card: what it puts on the board.</summary>
        public UnitStats Unit { get; set; }
        /// <summary>For a Modifier card: which stat goes up.</summary>
        public UnitStat Stat { get; set; }
        /// <summary>How much: damage, healing, or the stat increase.</summary>
        public int Amount { get; set; }
        public DamageType DamageType { get; set; } = DamageType.Blunt;

        /// <summary>The class whose guild unlocks it (a class id), or null for a general town card.</summary>
        public string ClassId { get; set; }
        /// <summary>The guild level that unlocks it for buying: 1 once the guild is built, 2 after its first upgrade. 0: not sold (starting cards).</summary>
        public int GuildLevel { get; set; }
        /// <summary>Town points to buy a copy.</summary>
        public int Price { get; set; } = 1;
        /// <summary>Copies the town owns from the start (the Starter deck is made from these).</summary>
        public int StarterCopies { get; set; }
    }

    /// <summary>One card in a battle: a town card, or a hero (who has a card of their own made for the fight).</summary>
    public sealed class BattleCard
    {
        public int Id { get; }
        public BattleCardDef Def { get; }
        /// <summary>The hero this card puts on the board, or null.</summary>
        public Hero Hero { get; }
        /// <summary>What it costs in this battle (the lead hero is free).</summary>
        public int Cost { get; }
        public string Name => Hero?.Name ?? Def.Name;
        public BattleCardKind Kind => Def.Kind;

        internal BattleCard(int id, BattleCardDef def, Hero hero, int cost)
        {
            Id = id;
            Def = def;
            Hero = hero;
            Cost = cost;
        }
    }

    public sealed class ZoneUnit
    {
        public int Id { get; }
        public string Name { get; }
        public ZoneSide Side { get; }
        public UnitStats Stats { get; private set; }
        public int Hp { get; internal set; }
        public int Zone { get; internal set; }
        public int Slot { get; internal set; }
        /// <summary>The card that put it on the board (friendly units only).</summary>
        public BattleCard Card { get; }
        public Hero Hero => Card?.Hero;
        public EnemyDef Enemy { get; }
        public bool IsRisen { get; }
        public Hero RisenFrom { get; }
        internal bool CalledForHelp;

        public bool Alive => Hp > 0;
        public bool IsHero => Hero != null;
        public int MaxHp => Stats.MaxHp;
        public int Attack => Stats.Attack;
        public int Shield => Stats.Shield;

        internal ZoneUnit(int id, string name, ZoneSide side, UnitStats stats, BattleCard card, UnitTemplate template)
        {
            Id = id;
            Name = name;
            Side = side;
            Stats = stats.Copy();
            Hp = Stats.MaxHp;
            Card = card;
            Enemy = template?.Enemy;
            IsRisen = template?.IsRisen ?? false;
            RisenFrom = template?.RisenFrom;
        }

        ZoneUnit(ZoneUnit other)
        {
            Id = other.Id;
            Name = other.Name;
            Side = other.Side;
            Stats = other.Stats.Copy();
            Hp = other.Hp;
            Zone = other.Zone;
            Slot = other.Slot;
            Card = other.Card;
            Enemy = other.Enemy;
            IsRisen = other.IsRisen;
            RisenFrom = other.RisenFrom;
            CalledForHelp = other.CalledForHelp;
        }

        internal ZoneUnit Clone() => new ZoneUnit(this);

        /// <summary>What it would rise as if a pile raised it.</summary>
        internal UnitTemplate AsRisen() => new UnitTemplate
        {
            Name = $"Risen {Name}", Stats = WithFullHealth(), IsRisen = true, RisenFrom = Hero,
        };

        UnitStats WithFullHealth()
        {
            var s = Stats.Copy();
            s.Shield = Card?.Def.Unit?.Shield ?? 0;
            return s;
        }
    }

    /// <summary>How a pile is set up at the start of a fight.</summary>
    public sealed class PileSetup
    {
        public string Name;
        public int MaxHp;
        /// <summary>What it raises, in order. When the list runs out, the last one repeats while there's budget.</summary>
        public List<UnitTemplate> Spawns = new List<UnitTemplate>();
        /// <summary>How many units it can raise in all.</summary>
        public int Budget;
        /// <summary>Scouts have mapped the area: its warnings show what's coming instead of a "?".</summary>
        public bool Revealed;

        /// <summary>
        /// One undead group as one pile: it raises the group's members in order. Its health is a stand-in until piles
        /// are their own content (see Docs/REWORK.md).
        /// </summary>
        public static PileSetup FromGroup(EnemyGroup group, bool revealed)
        {
            var spawns = group.Members.OrderByDescending(m => m.Def.IsBoss).Select(UnitTemplate.ForEnemy).ToList();
            return new PileSetup
            {
                Name = PileName(group.Members.FirstOrDefault()?.Def),
                MaxHp = 10 + 5 * spawns.Count,
                Spawns = spawns,
                Budget = spawns.Count,
                Revealed = revealed,
            };
        }

        static string PileName(EnemyDef def)
        {
            if (def == null) return "Summoning pile";
            if (def.IsBoss) return $"The {def.Name}'s lair";
            string id = def.Id ?? string.Empty;
            if (id.Contains("ghost") || id.Contains("spirit")) return "Ectoplasm";
            if (id.Contains("skeleton")) return "Pile of bones";
            return "Summoning pile";
        }
    }

    public sealed class SummoningPile
    {
        public int Zone { get; }
        public string Name { get; }
        public int MaxHp { get; }
        public int Hp { get; internal set; }
        public bool Revealed { get; }
        /// <summary>The round it first raises something; after that, every SpawnInterval rounds.</summary>
        public int FirstSpawnRound { get; }
        /// <summary>How many more units it can raise.</summary>
        public int Budget { get; internal set; }
        internal readonly List<UnitTemplate> Queue;

        public bool Destroyed => Hp <= 0;
        /// <summary>Out of budget (or with nothing left to raise): it won't raise anything more.</summary>
        public bool Quiet => Budget <= 0 || Queue.Count == 0;
        /// <summary>What it raises next (null if it's quiet).</summary>
        public UnitTemplate Next => Quiet ? null : Queue[0];
        public IReadOnlyList<UnitTemplate> SpawnList => Queue;

        internal SummoningPile(int zone, PileSetup setup, int firstSpawnRound)
        {
            Zone = zone;
            Name = setup.Name;
            MaxHp = Hp = Math.Max(1, setup.MaxHp);
            Revealed = setup.Revealed;
            FirstSpawnRound = firstSpawnRound;
            Budget = setup.Budget;
            Queue = setup.Spawns.ToList();
        }

        SummoningPile(SummoningPile other)
        {
            Zone = other.Zone;
            Name = other.Name;
            MaxHp = other.MaxHp;
            Hp = other.Hp;
            Revealed = other.Revealed;
            FirstSpawnRound = other.FirstSpawnRound;
            Budget = other.Budget;
            Queue = other.Queue.ToList();
        }

        internal SummoningPile Clone() => new SummoningPile(this);

        internal UnitTemplate TakeNext()
        {
            var next = Queue[0];
            if (Queue.Count > 1) Queue.RemoveAt(0); // the last one repeats while there's budget
            Budget--;
            return next;
        }
    }

    /// <summary>Where a card is played.</summary>
    public readonly struct BattleTarget
    {
        public enum TargetKind { None, Slot, Unit, Pile, Camp }

        public TargetKind Kind { get; }
        public int Zone { get; }
        public int Slot { get; }
        public int UnitId { get; }

        BattleTarget(TargetKind kind, int zone, int slot, int unitId)
        {
            Kind = kind;
            Zone = zone;
            Slot = slot;
            UnitId = unitId;
        }

        public static BattleTarget None => default;
        /// <summary>An empty friendly slot (for unit cards).</summary>
        public static BattleTarget AtSlot(int zone, int slot) => new BattleTarget(TargetKind.Slot, zone, slot, 0);
        public static BattleTarget AtUnit(ZoneUnit unit) => new BattleTarget(TargetKind.Unit, unit.Zone, unit.Slot, unit.Id);
        public static BattleTarget AtPile(int zone) => new BattleTarget(TargetKind.Pile, zone, 0, 0);
        public static BattleTarget AtCamp => new BattleTarget(TargetKind.Camp, 0, 0, 0);
        /// <summary>For Move cards: which unit, and the empty slot it goes to.</summary>
        public static BattleTarget MoveTo(ZoneUnit unit, int zone, int slot) => new BattleTarget(TargetKind.Unit, zone, slot, unit.Id);
    }

    /// <summary>A pile about to raise something next round: shown as a "?" (or what's coming, if scouted) in that slot.</summary>
    public sealed class SpawnWarning
    {
        public int Zone;
        /// <summary>The enemy slot it will appear in, as things stand (-1 if every slot is taken).</summary>
        public int Slot;
        /// <summary>What's coming, or null if scouts haven't mapped the area.</summary>
        public UnitTemplate Unit;
    }

    /// <summary>What this round's fight will do, as the board stands now (it changes as you play cards).</summary>
    public sealed class RoundForecast
    {
        /// <summary>Damage each unit (by id) takes this round, shields included.</summary>
        public readonly Dictionary<int, int> DamageTaken = new Dictionary<int, int>();
        /// <summary>Health each unit ends the round on (0 if it dies).</summary>
        public readonly Dictionary<int, int> HpAfter = new Dictionary<int, int>();
        /// <summary>Damage each pile (by zone) takes.</summary>
        public readonly Dictionary<int, int> PileDamage = new Dictionary<int, int>();
        public readonly Dictionary<int, int> PileHpAfter = new Dictionary<int, int>();
        public int CampDamage;
        public int CampHpAfter;
        public ZoneBattleOutcome Outcome;

        /// <summary>The red X: this unit won't survive the round as things stand.</summary>
        public bool Dies(ZoneUnit unit) => HpAfter.TryGetValue(unit.Id, out var hp) && hp <= 0;
        public int Damage(ZoneUnit unit) => DamageTaken.TryGetValue(unit.Id, out var d) ? d : 0;
        public bool PileFalls(int zone) => PileHpAfter.TryGetValue(zone, out var hp) && hp <= 0;
    }

    public enum ZoneBattleOutcome { Ongoing, Victory, Defeat }

    /// <summary>Something that happened in the fight, in order, for the battle screen to play out.</summary>
    public sealed class ZoneBattleEvent
    {
        public enum EventKind { Spawned, Played, Hit, PileHit, CampHit, Retaliated, Healed, Died, PileDestroyed, CalledForHelp, Rose, Crumbled, Won, Lost, RoundStarted }

        public EventKind Kind;
        public int Round;
        /// <summary>The unit acting or affected (0 for none).</summary>
        public int SourceId, TargetId;
        public int Zone;
        public int Amount;
        /// <summary>The target's health and shield straight after (a unit, a pile, or the camp), for playing the fight back.</summary>
        public int HpAfter, ShieldAfter;
        public string Text;

        public override string ToString() => Text;
    }
}

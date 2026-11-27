using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    public enum HeroState
    {
        /// <summary>Walking in from the town entrance.</summary>
        Arriving,
        /// <summary>Has unmet needs and no building can serve them yet.</summary>
        Waiting,
        WalkingToBuilding,
        Consuming,
        /// <summary>Arrival needs met: available as a card in the tray, to fight or scout.</summary>
        Ready,
        InBattle,
        /// <summary>Away scouting an area; back in a few game hours.</summary>
        Scouting,
        Leaving,
        Gone,
        Dead,
    }

    /// <summary>Where a hero is in their visit: wants on arrival, the fight itself, then what the fight left them wanting.</summary>
    public enum VisitPhase { Arrival, AfterFight }

    public enum NeedKind
    {
        /// <summary>Buy and use an item from a town building (a drink, a meal, a potion).</summary>
        Buy,
        /// <summary>Sell the loot they're carrying to a building that buys it.</summary>
        SellLoot,
    }

    public sealed class HeroNeed
    {
        public string ItemId { get; }
        public NeedKind Kind { get; }
        public bool Met { get; internal set; }

        public HeroNeed(string itemId, NeedKind kind = NeedKind.Buy)
        {
            ItemId = itemId;
            Kind = kind;
        }
    }

    public sealed class Hero
    {
        public int Id { get; internal set; }
        public HeroDef Def { get; }
        public string Name => Def.Name;
        public int Level => Def.Level;
        public int Gold { get; internal set; }
        /// <summary>0..1; at 0 the hero leaves.</summary>
        public float Patience { get; internal set; } = 1f;
        public List<HeroNeed> Needs { get; }
        public HeroState State { get; internal set; }
        public VisitPhase Phase { get; internal set; }

        // Movement on the town map.
        public HexCoord Position { get; internal set; }
        public List<HexCoord> Path { get; } = new List<HexCoord>();
        /// <summary>0..1 progress from <see cref="Position"/> towards Path[0].</summary>
        public float StepProgress { get; internal set; }

        public Building TargetBuilding { get; internal set; }
        internal float Timer;

        /// <summary>HP after their last fight (heroes heal fully between visits).</summary>
        public int Hp { get; internal set; }
        /// <summary>Loot picked up in a fight, waiting to be sold.</summary>
        public Inventory Loot { get; } = new Inventory();
        /// <summary>The area they're scouting, and game hours until they're back.</summary>
        public Area ScoutingArea { get; internal set; }
        public float ScoutHoursLeft { get; internal set; }
        /// <summary>Star ratings for each part of this visit; averaged into the review they leave.</summary>
        internal readonly List<int> VisitRatings = new List<int>();
        internal bool WonFight;

        public Hero(HeroDef def, HexCoord position)
        {
            Def = def;
            Gold = def.Gold;
            Hp = def.MaxHp;
            Position = position;
            Needs = def.Needs.Select(id => new HeroNeed(id)).ToList();
        }

        /// <summary>Game time (minutes) the hero last left town; used to decide when they may return.</summary>
        public double DepartedAtMinutes { get; internal set; }
        /// <summary>How many times this hero has visited the town.</summary>
        public int Visits { get; internal set; } = 1;

        /// <summary>Gets a returning hero ready for a new visit: fresh needs and gold, full patience and HP.</summary>
        internal void ResetForVisit(IEnumerable<string> needs, int gold, HexCoord entrance)
        {
            Needs.Clear();
            Needs.AddRange(needs.Select(id => new HeroNeed(id)));
            Gold = gold;
            Hp = Def.MaxHp;
            Patience = 1f;
            Phase = VisitPhase.Arrival;
            Position = entrance;
            Path.Clear();
            StepProgress = 0f;
            TargetBuilding = null;
            Timer = 0f;
            VisitRatings.Clear();
            WonFight = false;
            ScoutingArea = null;
            foreach (var stack in Loot.Items.ToList()) Loot.Remove(stack.ItemId, stack.Amount);
            Visits++;
        }

        public bool AllNeedsMet => Needs.All(n => n.Met);
        public bool IsInTown => State != HeroState.Gone && State != HeroState.Dead;
        public bool IsAway => State == HeroState.Scouting || State == HeroState.InBattle;
        public bool IsWalking => Path.Count > 0;
        public HexCoord? NextStep => Path.Count > 0 ? Path[0] : (HexCoord?)null;
    }
}

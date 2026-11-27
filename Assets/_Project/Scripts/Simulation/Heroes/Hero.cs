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
        /// <summary>All needs met: available as a card in the tray.</summary>
        Ready,
        InBattle,
        Leaving,
        Gone,
        Dead,
    }

    public sealed class HeroNeed
    {
        public string ItemId { get; }
        public bool Met { get; internal set; }

        public HeroNeed(string itemId)
        {
            ItemId = itemId;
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

        // Movement on the town map.
        public HexCoord Position { get; internal set; }
        public List<HexCoord> Path { get; } = new List<HexCoord>();
        /// <summary>0..1 progress from <see cref="Position"/> towards Path[0].</summary>
        public float StepProgress { get; internal set; }

        public Building TargetBuilding { get; internal set; }
        internal float Timer;

        public Hero(HeroDef def, HexCoord position)
        {
            Def = def;
            Gold = def.Gold;
            Position = position;
            Needs = def.Needs.Select(id => new HeroNeed(id)).ToList();
        }

        /// <summary>Game time (minutes) the hero last left town; used to decide when they may return.</summary>
        public double DepartedAtMinutes { get; internal set; }
        /// <summary>How many times this hero has visited the town.</summary>
        public int Visits { get; internal set; } = 1;

        /// <summary>Gets a returning hero ready for a new visit: fresh needs and gold, full patience.</summary>
        internal void ResetForVisit(IEnumerable<string> needs, int gold, HexCoord entrance)
        {
            Needs.Clear();
            Needs.AddRange(needs.Select(id => new HeroNeed(id)));
            Gold = gold;
            Patience = 1f;
            Position = entrance;
            Path.Clear();
            StepProgress = 0f;
            TargetBuilding = null;
            Timer = 0f;
            Visits++;
        }

        public bool AllNeedsMet => Needs.All(n => n.Met);
        public bool IsInTown => State != HeroState.Gone && State != HeroState.Dead;
        public bool IsWalking => Path.Count > 0;
        public HexCoord? NextStep => Path.Count > 0 ? Path[0] : (HexCoord?)null;
    }
}

using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    public sealed class ResourceNode
    {
        public int Id { get; internal set; }
        public NodeDef Def { get; }
        public HexMap Map { get; }
        public HexCoord Coord { get; }

        public ResourceNode(NodeDef def, HexMap map, HexCoord coord)
        {
            Def = def;
            Map = map;
            Coord = coord;
        }

    }

    public sealed class Building
    {
        public int Id { get; internal set; }
        public BuildingDef Def { get; }
        public HexMap Map { get; }
        public HexCoord Coord { get; }
        public Inventory Output { get; }
        /// <summary>Which way it faces, in 60-degree steps (0-5). Chosen when placing.</summary>
        public int Rotation { get; internal set; }
        /// <summary>Upgrades bought (a guild unlocks more town cards at each level). Starts at 1.</summary>
        public int Level { get; internal set; } = 1;

        /// <summary>Recipe being made by hand (right-click), or null when idle.</summary>
        public RecipeDef ActiveRecipe { get; internal set; }
        /// <summary>0..1 progress of the hand-made batch.</summary>
        public float CraftProgress { get; internal set; }
        /// <summary>True when a finished craft is waiting for room in the output store.</summary>
        public bool OutputBlocked { get; internal set; }

        /// <summary>Items delivered here waiting to be processed.</summary>
        public Inventory Input { get; }
        /// <summary>Production workers assigned. Free workers carry goods instead (see <see cref="Carrier"/>).</summary>
        public int Workers { get; internal set; }
        public BuildingStatus Status { get; internal set; }
        /// <summary>0..1 progress of the current automatic production cycle.</summary>
        public float AutoProgress { get; internal set; }
        /// <summary>True once the current cycle's inputs have been taken.</summary>
        internal bool AutoCycleStarted;
        /// <summary>The node an extractor is gathering from, when connected.</summary>
        public ResourceNode LinkedNode { get; internal set; }

        public Building(BuildingDef def, HexMap map, HexCoord coord)
        {
            Def = def;
            Map = map;
            Coord = coord;
            Output = new Inventory(def.OutputCapacity);
            Input = new Inventory(def.InputCapacity);
        }

        public bool IsCrafting => ActiveRecipe != null;
        public bool IsProblem => Status >= BuildingStatus.NoWorkers;
    }

    /// <summary>What a building is doing; anything from NoWorkers onwards is a problem the player should see.</summary>
    public enum BuildingStatus
    {
        Idle,
        Working,
        /// <summary>A town shop with a full counter, waiting for heroes. Fine, not a problem.</summary>
        Stocked,
        NoWorkers,
        NoInput,
        OutputFull,
        NotConnected,
    }

    public enum CarrierState
    {
        /// <summary>Hanging around wherever they last dropped something off, waiting to be called.</summary>
        Idle,
        /// <summary>Walking to a building to pick up its output.</summary>
        Fetching,
        /// <summary>Walking to where the goods are wanted.</summary>
        Delivering,
    }

    /// <summary>
    /// A worker without a production job. Carriers wait where they are until the town needs something moved,
    /// then the nearest one walks over, picks up a load and takes it where it's wanted.
    /// </summary>
    public sealed class Carrier
    {
        public int Id { get; internal set; }
        public HexMap Map { get; }
        /// <summary>The tile they're on, or just left.</summary>
        public HexCoord Position { get; internal set; }
        public CarrierState State { get; internal set; }
        /// <summary>Tiles still to walk; the first is the next step. Empty when standing still.</summary>
        public List<HexCoord> Route { get; } = new List<HexCoord>();
        /// <summary>0..1 of the way from <see cref="Position"/> to the next tile on the route.</summary>
        public float StepProgress { get; internal set; }

        public Building Source { get; internal set; }
        public Building Destination { get; internal set; }
        public string ItemId { get; internal set; }
        /// <summary>Promised to this carrier at the source while they walk over (so two don't come for the same load).</summary>
        public int Reserved { get; internal set; }
        /// <summary>In their arms right now.</summary>
        public int Carrying { get; internal set; }

        internal Carrier(HexMap map, HexCoord position)
        {
            Map = map;
            Position = position;
        }

        public bool IsBusy => State != CarrierState.Idle;
        public HexCoord? NextStep => Route.Count > 0 ? Route[0] : (HexCoord?)null;

        internal void Reset()
        {
            State = CarrierState.Idle;
            Route.Clear();
            StepProgress = 0f;
            Source = Destination = null;
            ItemId = null;
            Reserved = Carrying = 0;
        }
    }

    /// <summary>One enemy within a group. Risen heroes reuse the group's base enemy stats under their own name.</summary>
    public sealed class EnemySpec
    {
        public EnemyDef Def { get; }
        public string DisplayName { get; }
        public bool IsRisenHero { get; }
        /// <summary>Enemies further from town are stronger versions of the same undead.</summary>
        public int Level { get; }
        public int MaxHp { get; }
        /// <summary>Multiplier on the enemy's move amounts for its level.</summary>
        public float Power { get; }

        public EnemySpec(EnemyDef def, string displayName = null, bool isRisenHero = false, int level = 0)
        {
            Def = def;
            DisplayName = displayName ?? def.Name;
            IsRisenHero = isRisenHero;
            Level = level > 0 ? level : def.Level;
            float scale = 1f + 0.35f * (Level - def.Level);
            MaxHp = System.Math.Max(1, (int)System.Math.Round(def.MaxHp * scale));
            Power = scale;
        }

        /// <summary>A move amount (damage or block) at this enemy's level.</summary>
        public int Scale(int amount) => amount <= 0 ? 0 : System.Math.Max(1, (int)System.Math.Round(amount * Power));
    }

    public sealed class EnemyGroup
    {
        public int Id { get; internal set; }
        public string Name { get; set; }
        public HexMap Map { get; }
        public HexCoord Coord { get; }
        public List<EnemySpec> Members { get; } = new List<EnemySpec>();
        /// <summary>True once scouted (or fought): the player can see exactly what's in it.</summary>
        public bool Revealed { get; set; }
        /// <summary>Scouts have found it: heroes can only fight groups that have been spotted.</summary>
        public bool Spotted { get; set; }
        /// <summary>Members gained by being left alone (capped by the rules).</summary>
        public int Grown { get; internal set; }
        /// <summary>Game hours towards the next growth.</summary>
        public float GrowthProgress { get; internal set; }
        public bool IsBoss => Members.Any(m => m.Def.IsBoss);
        /// <summary>An item handed to the town when this group is beaten (the tutorial skeleton has the Fighters Guild Flag), or null.</summary>
        public string Reward { get; set; }

        public EnemyGroup(string name, HexMap map, HexCoord coord)
        {
            Name = name;
            Map = map;
            Coord = coord;
        }
    }

    public sealed class Review
    {
        public string HeroName { get; }
        public int Stars { get; }
        public string Text { get; }
        /// <summary>The reviewer's level: stronger heroes' reviews count for more towards the town level.</summary>
        public int HeroLevel { get; }

        public Review(string heroName, int stars, string text, int heroLevel = 1)
        {
            HeroLevel = System.Math.Max(1, heroLevel);
            HeroName = heroName;
            Stars = stars;
            Text = text;
        }
    }
}

using System.Collections.Generic;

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

        /// <summary>Recipe being crafted, or null when idle.</summary>
        public RecipeDef ActiveRecipe { get; internal set; }
        /// <summary>0..1 progress of the active craft.</summary>
        public float CraftProgress { get; internal set; }
        /// <summary>True when a finished craft is waiting for room in the output store.</summary>
        public bool OutputBlocked { get; internal set; }

        /// <summary>Items delivered here waiting to be processed.</summary>
        public Inventory Input { get; }
        /// <summary>Production workers assigned (carters are counted in <see cref="Deliveries"/>).</summary>
        public int Workers { get; internal set; }
        /// <summary>One carter per delivery route.</summary>
        public List<Delivery> Deliveries { get; } = new List<Delivery>();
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
        public int Carters => Deliveries.Count;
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

    public enum CarterState { Idle, Delivering, Returning, Blocked }

    /// <summary>A carter who moves a building's output along paths to one destination and walks back.</summary>
    public sealed class Delivery
    {
        public Building Source { get; }
        public Building Destination { get; }
        /// <summary>Tiles from the source (index 0) to the destination (last), or null when not connected.</summary>
        public List<HexCoord> Route { get; internal set; }
        public CarterState State { get; internal set; }
        /// <summary>Tiles travelled along <see cref="Route"/> in the current direction.</summary>
        public float Progress { get; internal set; }
        public string CargoItemId { get; internal set; }
        public int CargoAmount { get; internal set; }

        internal Delivery(Building source, Building destination)
        {
            Source = source;
            Destination = destination;
        }

        public int Length => Route == null ? 0 : Route.Count - 1;
        public bool IsCarrying => CargoAmount > 0;
    }

    /// <summary>One enemy within a group. Risen heroes reuse the group's base enemy stats under their own name.</summary>
    public sealed class EnemySpec
    {
        public EnemyDef Def { get; }
        public string DisplayName { get; }
        public bool IsRisenHero { get; }

        public EnemySpec(EnemyDef def, string displayName = null, bool isRisenHero = false)
        {
            Def = def;
            DisplayName = displayName ?? def.Name;
            IsRisenHero = isRisenHero;
        }
    }

    public sealed class EnemyGroup
    {
        public int Id { get; internal set; }
        public string Name { get; set; }
        public HexMap Map { get; }
        public HexCoord Coord { get; }
        public List<EnemySpec> Members { get; } = new List<EnemySpec>();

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

        public Review(string heroName, int stars, string text)
        {
            HeroName = heroName;
            Stars = stars;
            Text = text;
        }
    }
}

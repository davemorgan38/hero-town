using System.Collections.Generic;

namespace HeroTown.Simulation
{
    public sealed class ResourceNode
    {
        public int Id { get; internal set; }
        public NodeDef Def { get; }
        public HexMap Map { get; }
        public HexCoord Coord { get; }
        public float Cooldown { get; internal set; }

        public ResourceNode(NodeDef def, HexMap map, HexCoord coord)
        {
            Def = def;
            Map = map;
            Coord = coord;
        }

        public bool CanHarvest => Cooldown <= 0f;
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

        public Building(BuildingDef def, HexMap map, HexCoord coord)
        {
            Def = def;
            Map = map;
            Coord = coord;
            Output = new Inventory(def.OutputCapacity);
        }

        public bool IsCrafting => ActiveRecipe != null;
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

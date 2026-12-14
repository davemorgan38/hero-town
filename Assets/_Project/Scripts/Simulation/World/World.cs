using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>The biomes, in the order they open up (the numbers are stored in content assets: don't reorder them).</summary>
    public enum Biome { Town = 0, Meadows = 1, DarkForest = 2, Coast = 3, Swamp = 4, Mountains = 5, Volcano = 6 }

    public static class Biomes
    {
        /// <summary>The name players see, e.g. "Dark Forest".</summary>
        public static string Name(Biome biome) => biome == Biome.DarkForest ? "Dark Forest" : biome.ToString();

        /// <summary>
        /// How far along the game a biome is: 1 for the Meadows (and the optional Coast beside them), then the Dark
        /// Forest, the Swamp, the Mountains and the Volcano. Sets how strong its undead are.
        /// </summary>
        public static int Step(Biome biome)
        {
            switch (biome)
            {
                case Biome.DarkForest: return 2;
                case Biome.Swamp: return 3;
                case Biome.Mountains: return 4;
                case Biome.Volcano: return 5;
                default: return 1;
            }
        }

        /// <summary>
        /// What scouts and heroes must carry to go in (one each, used up), or null if anyone can. Made from what the
        /// biome before gives: lanterns for the Dark Forest. Later biomes get theirs as they're built.
        /// </summary>
        public static string EntryItem(Biome biome) => biome == Biome.DarkForest ? Ids.Lantern : null;
    }

    /// <summary>How much scouts have learned about an area. Each trip moves it up a stage.</summary>
    public enum ScoutStage
    {
        /// <summary>Plain mist.</summary>
        Unknown,
        /// <summary>Its size and roughly how many groups; the next group to fight is spotted.</summary>
        Glimpsed,
        /// <summary>Every group spotted and what's in it; every resource seen through the mist.</summary>
        Surveyed,
        /// <summary>Everything (hidden extras will turn up here later).</summary>
        Mapped,
    }

    /// <summary>
    /// Where areas sit on the one big map. Every area is a hexagon of radius <see cref="Radius"/> (37 tiles), and hexagons
    /// that size fit together with no gaps when their centres sit on this lattice: area (q, r) on the world map has its
    /// centre at q x (R+1, R) + r x (-R, 2R+1). Neighbouring areas are then exactly 2R+1 apart and share an edge.
    /// </summary>
    public static class AreaLayout
    {
        public const int Radius = 3;

        /// <summary>The map coord at the centre of the area at this world-map coord.</summary>
        public static HexCoord Centre(HexCoord world) =>
            new HexCoord(world.Q * (Radius + 1) - world.R * Radius, world.Q * Radius + world.R * (2 * Radius + 1));
    }

    /// <summary>One area of the world: a hexagon of the big map with its own biome, resources and undead.</summary>
    public sealed class Area
    {
        public HexCoord WorldCoord { get; }
        public string Name { get; }
        public Biome Biome { get; }
        /// <summary>The map it's part of (the one world map).</summary>
        public HexMap Map { get; }
        /// <summary>Its middle tile, in map coords.</summary>
        public HexCoord Centre { get; }
        /// <summary>Distance from the town on the world map (0 = the town's own area).</summary>
        public int Ring => WorldCoord.DistanceTo(HexCoord.Zero);
        /// <summary>Cleared of undead: the mist lifts and you can build here.</summary>
        public bool Claimed { get; internal set; }
        /// <summary>How much scouts have learned here. Areas you hold are fully mapped.</summary>
        public ScoutStage Scouting { get; internal set; }
        /// <summary>How many scouts have come back from here.</summary>
        public int ScoutTrips { get; internal set; }
        /// <summary>True once scouts have been (or it's yours): its size is known.</summary>
        public bool SizeKnown => Scouting >= ScoutStage.Glimpsed || Claimed;
        /// <summary>The story area next to town with the shanty camp (where workers come from).</summary>
        public bool IsStoryArea { get; internal set; }
        /// <summary>What kind of place it is within its biome (a quarry, a lake...), or null.</summary>
        public string Template { get; internal set; }

        /// <summary>Makes an area and adds its tiles to the map.</summary>
        public Area(HexCoord worldCoord, string name, Biome biome, HexMap map)
        {
            WorldCoord = worldCoord;
            Name = name;
            Biome = biome;
            Map = map;
            Centre = AreaLayout.Centre(worldCoord);
            map.AddHexagon(Centre, AreaLayout.Radius);
        }

        public bool Contains(HexCoord coord) => coord.DistanceTo(Centre) <= AreaLayout.Radius;

        /// <summary>Its tiles: every tile within the area radius of the centre.</summary>
        public IEnumerable<HexTile> Tiles => HexCoord.Range(Centre, AreaLayout.Radius).Select(c => Map.Get(c));

        /// <summary>A map coord from one relative to the area's centre.</summary>
        public HexCoord At(HexCoord local) => Centre + local;
        public HexCoord Local(HexCoord coord) => coord - Centre;

        /// <summary>How much of it can be built on (water and rock take some): "open", "crowded" or "cramped".</summary>
        public string SizeName
        {
            get
            {
                int usable = Tiles.Count(t => t.Terrain != Terrain.Water);
                return usable >= 33 ? "open" : usable >= 27 ? "crowded" : "cramped";
            }
        }
    }

    /// <summary>The hex grid of areas, with the town at the centre. Generated from a seed so worlds can be shared.</summary>
    public sealed class WorldMap
    {
        readonly Dictionary<HexCoord, Area> areas = new Dictionary<HexCoord, Area>();
        readonly Dictionary<HexCoord, Area> byTile = new Dictionary<HexCoord, Area>();

        public int Seed { get; }
        public int Radius { get; }
        public IEnumerable<Area> Areas => areas.Values;
        public Area Home => areas[HexCoord.Zero];
        public Area StoryArea => areas.Values.FirstOrDefault(a => a.IsStoryArea);

        /// <summary>
        /// During the tutorial only one area beyond the town is shown; when set, every other area stays hidden
        /// until it's cleared (set back to null to reveal the whole world).
        /// </summary>
        public Area Spotlight { get; set; }

        bool Hidden(Area area) => Spotlight != null && area != Home && area != Spotlight;

        public WorldMap(int seed, int radius)
        {
            Seed = seed;
            Radius = radius;
        }

        internal void Add(Area area)
        {
            areas[area.WorldCoord] = area;
            foreach (var c in HexCoord.Range(area.Centre, AreaLayout.Radius)) byTile[c] = area;
        }

        public Area At(HexCoord coord) => areas.TryGetValue(coord, out var a) ? a : null;
        /// <summary>The area a map tile belongs to, or null if it's off the world.</summary>
        public Area AreaAt(HexCoord coord) => byTile.TryGetValue(coord, out var a) ? a : null;

        /// <summary>Unclaimed areas next to a claimed one: you can see them, scout them and fight there.</summary>
        public bool IsFrontier(Area area) => !Hidden(area) &&
            !area.Claimed && area.WorldCoord.Neighbors().Any(c => At(c)?.Claimed == true);

        /// <summary>Hidden areas aren't drawn at all on the world map.</summary>
        public bool IsShown(Area area) => !Hidden(area);

        /// <summary>Claimed areas can be entered; frontier areas can be looked at, scouted and fought over.</summary>
        public bool IsVisible(Area area) => !Hidden(area) && (area.Claimed || IsFrontier(area));
    }
}

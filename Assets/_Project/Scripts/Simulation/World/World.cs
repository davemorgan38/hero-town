using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    public enum Biome { Town, Grassland, Forest, Hills, Marsh, Mountains, Necropolis }

    /// <summary>One tile of the world map: an area with its own hex map, resources and undead.</summary>
    public sealed class Area
    {
        public HexCoord WorldCoord { get; }
        public string Name { get; }
        public Biome Biome { get; }
        public HexMap Map { get; }
        /// <summary>Distance from the town on the world map (0 = the town's own area).</summary>
        public int Ring => WorldCoord.DistanceTo(HexCoord.Zero);
        /// <summary>Cleared of undead: the mist lifts and you can build here.</summary>
        public bool Claimed { get; internal set; }
        /// <summary>How many scouts have come back from here.</summary>
        public int ScoutTrips { get; internal set; }
        /// <summary>True once anyone has scouted it: its size is known.</summary>
        public bool SizeKnown => ScoutTrips > 0 || Claimed;
        /// <summary>The story area next to town with the shanty camp (where workers come from).</summary>
        public bool IsStoryArea { get; internal set; }

        public Area(HexCoord worldCoord, string name, Biome biome, HexMap map)
        {
            WorldCoord = worldCoord;
            Name = name;
            Biome = biome;
            Map = map;
        }

        public string SizeName => Map.Radius <= 2 ? "small" : Map.Radius == 3 ? "medium" : "large";
    }

    /// <summary>The hex grid of areas, with the town at the centre. Generated from a seed so worlds can be shared.</summary>
    public sealed class WorldMap
    {
        readonly Dictionary<HexCoord, Area> areas = new Dictionary<HexCoord, Area>();
        readonly Dictionary<HexMap, Area> byMap = new Dictionary<HexMap, Area>();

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
            byMap[area.Map] = area;
        }

        public Area At(HexCoord coord) => areas.TryGetValue(coord, out var a) ? a : null;
        public Area AreaOf(HexMap map) => map != null && byMap.TryGetValue(map, out var a) ? a : null;

        /// <summary>Unclaimed areas next to a claimed one: you can see them, scout them and fight there.</summary>
        public bool IsFrontier(Area area) => !Hidden(area) &&
            !area.Claimed && area.WorldCoord.Neighbors().Any(c => At(c)?.Claimed == true);

        /// <summary>Hidden areas aren't drawn at all on the world map.</summary>
        public bool IsShown(Area area) => !Hidden(area);

        /// <summary>Claimed areas can be entered; frontier areas can be looked at, scouted and fought over.</summary>
        public bool IsVisible(Area area) => !Hidden(area) && (area.Claimed || IsFrontier(area));
    }
}

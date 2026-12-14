using System;
using System.Collections.Generic;

namespace HeroTown.Simulation
{
    public enum Terrain { Grass, Dirt, Stone, Water, Fertile }

    public sealed class HexTile
    {
        public HexCoord Coord { get; }
        public Terrain Terrain { get; set; }
        public bool Fogged { get; set; }
        public ResourceNode Node { get; set; }
        public Building Building { get; set; }
        public EnemyGroup Enemy { get; set; }
        /// <summary>Paths make carriers much quicker, and link extractors to the nodes they work.</summary>
        public bool HasPath { get; set; }
        /// <summary>Scouts have seen what's here, even though it's still in the mist.</summary>
        public bool Scouted { get; set; }

        public HexTile(HexCoord coord, Terrain terrain)
        {
            Coord = coord;
            Terrain = terrain;
        }

        public bool IsEmpty => Node == null && Building == null && Enemy == null && !HasPath;
        public bool IsBuildable => !Fogged && IsEmpty && Terrain != Terrain.Water;
        public bool IsWalkable => Terrain != Terrain.Water && Building == null && Node == null;
    }

    /// <summary>
    /// The world's tiles: one map for everything (Docs/REWORK.md). Areas are hexagons of it (see <see cref="AreaLayout"/>);
    /// tiles are added area by area as the world is made.
    /// </summary>
    public sealed class HexMap
    {
        readonly Dictionary<HexCoord, HexTile> tiles = new Dictionary<HexCoord, HexTile>();

        public string Name { get; }

        public HexMap(string name)
        {
            Name = name;
        }

        /// <summary>A map that starts as one hexagon of tiles round the centre.</summary>
        public HexMap(string name, int radius) : this(name)
        {
            AddHexagon(HexCoord.Zero, radius);
        }

        /// <summary>Adds grass tiles for every coord within <paramref name="radius"/> of <paramref name="centre"/> that isn't on the map yet.</summary>
        public void AddHexagon(HexCoord centre, int radius)
        {
            foreach (var c in HexCoord.Range(centre, radius))
                if (!tiles.ContainsKey(c)) tiles.Add(c, new HexTile(c, Terrain.Grass));
        }

        public IEnumerable<HexTile> Tiles => tiles.Values;
        public int Count => tiles.Count;

        public HexTile Get(HexCoord coord) =>
            tiles.TryGetValue(coord, out var tile) ? tile : throw new ArgumentOutOfRangeException(nameof(coord), $"{coord} is not on map {Name}");

        public bool TryGet(HexCoord coord, out HexTile tile) => tiles.TryGetValue(coord, out tile);

        public bool Contains(HexCoord coord) => tiles.ContainsKey(coord);
    }

    public static class HexPathfinder
    {
        /// <summary>
        /// A* over the map. Returns the steps after <paramref name="start"/> up to and including
        /// <paramref name="goal"/>, or null if unreachable. The goal tile is always enterable.
        /// </summary>
        public static List<HexCoord> FindPath(HexMap map, HexCoord start, HexCoord goal, Func<HexTile, bool> walkable)
        {
            if (!map.Contains(start) || !map.Contains(goal)) return null;
            if (start == goal) return new List<HexCoord>();

            // The world is one big map, so the open set is a heap (ordered by estimated total, then insertion order so
            // ties resolve the same way every time).
            var open = new SortedSet<(int f, int order, HexCoord c)>(Comparer<(int f, int order, HexCoord c)>.Create((a, b) =>
                a.f != b.f ? a.f.CompareTo(b.f) : a.order.CompareTo(b.order)));
            int order = 0;
            open.Add((start.DistanceTo(goal), order++, start));
            var cameFrom = new Dictionary<HexCoord, HexCoord>();
            var g = new Dictionary<HexCoord, int> { [start] = 0 };
            var closed = new HashSet<HexCoord>();

            while (open.Count > 0)
            {
                var best = open.Min;
                open.Remove(best);
                var current = best.c;
                if (closed.Contains(current)) continue;
                if (current == goal) return Reconstruct(cameFrom, start, goal);
                closed.Add(current);

                foreach (var next in current.Neighbors())
                {
                    if (closed.Contains(next) || !map.TryGet(next, out var tile)) continue;
                    if (next != goal && !walkable(tile)) continue;
                    int cost = g[current] + 1;
                    if (g.TryGetValue(next, out var known) && known <= cost) continue;
                    g[next] = cost;
                    cameFrom[next] = current;
                    open.Add((cost + next.DistanceTo(goal), order++, next));
                }
            }
            return null;
        }

        static List<HexCoord> Reconstruct(Dictionary<HexCoord, HexCoord> cameFrom, HexCoord start, HexCoord goal)
        {
            var path = new List<HexCoord>();
            var c = goal;
            while (c != start)
            {
                path.Add(c);
                c = cameFrom[c];
            }
            path.Reverse();
            return path;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Builds the world from a seed: rings of areas around the town, each with a biome, a size, resources,
    /// fertile land and groups of undead that get bigger and stronger further out. The Necromancer's
    /// lair is always somewhere in the outer ring.
    /// </summary>
    public static class WorldGenerator
    {
        public const string NecromancerId = "necromancer";

        static readonly string[] Adjectives =
        {
            "Whispering", "Gloomy", "Old", "Bleak", "Silent", "Hollow", "Ashen", "Crooked", "Misty", "Weeping",
            "Green", "Bramble", "Grey", "Lonely", "Sunken", "Restless", "Shattered", "Golden",
        };

        static readonly Dictionary<Biome, string[]> Nouns = new Dictionary<Biome, string[]>
        {
            [Biome.Grassland] = new[] { "Meadow", "Fields", "Downs", "Pasture", "Vale" },
            [Biome.Forest] = new[] { "Woods", "Thicket", "Grove", "Wildwood", "Copse" },
            [Biome.Hills] = new[] { "Hills", "Tors", "Ridge", "Heights", "Knolls" },
            [Biome.Marsh] = new[] { "Marsh", "Fen", "Bog", "Mire", "Wetlands" },
            [Biome.Mountains] = new[] { "Peaks", "Crags", "Spires", "Mountains", "Summits" },
        };

        public static WorldMap Generate(GameSession session, int seed, int radius)
        {
            var rng = new Random(seed * 7919 + 17);
            var world = new WorldMap(seed, radius);
            world.Add(new Area(HexCoord.Zero, "Hero Town", Biome.Town, session.AreaMap));

            var outerRing = HexCoord.Range(HexCoord.Zero, radius).Where(c => c.DistanceTo(HexCoord.Zero) == radius).ToList();
            var lair = outerRing[rng.Next(outerRing.Count)];
            // The story area: grassland next to town, like the start, with the shanty camp where workers come from.
            var firstRing = HexCoord.Range(HexCoord.Zero, 1).Where(c => c != HexCoord.Zero).ToList();
            var story = firstRing[rng.Next(firstRing.Count)];
            var usedNames = new HashSet<string>();

            foreach (var coord in HexCoord.Range(HexCoord.Zero, radius).Where(c => c != HexCoord.Zero).OrderBy(c => c.DistanceTo(HexCoord.Zero)))
            {
                int ring = coord.DistanceTo(HexCoord.Zero);
                var biome = coord == lair ? Biome.Necropolis : coord == story ? Biome.Grassland : PickBiome(ring, rng);
                int size = coord == lair || coord == story ? 3 : ring == 1 ? 2 + rng.Next(2) : 2 + rng.Next(3);
                string name = coord == lair ? "The Necromancer's Lair" : coord == story ? "The Shanty Fields" : UniqueName(biome, rng, usedNames);

                var map = new HexMap(name, MapKind.Area, size);
                foreach (var tile in map.Tiles) tile.Fogged = true;
                var area = new Area(coord, name, biome, map) { IsStoryArea = coord == story };
                world.Add(area);

                ShapeTerrain(area, rng);
                PlaceNodes(session, area, rng);
                if (coord == story) PlaceStoryEnemies(session, area);
                else PlaceEnemies(session, area, rng);
                if (coord == story && session.Content.Buildings.TryGet(Ids.ShantyCamp, out _))
                    session.AddBuilding(Ids.ShantyCamp, area.Map, HexCoord.Zero);
                if (coord == story) PlaceQuarry(session, area, rng);
            }
            return world;
        }

        static Biome PickBiome(int ring, Random rng)
        {
            var table = ring == 1
                ? new[] { (Biome.Grassland, 50), (Biome.Forest, 35), (Biome.Hills, 15) }
                : ring == 2
                    ? new[] { (Biome.Grassland, 20), (Biome.Forest, 30), (Biome.Hills, 25), (Biome.Marsh, 25) }
                    : new[] { (Biome.Forest, 15), (Biome.Hills, 25), (Biome.Marsh, 20), (Biome.Mountains, 40) };
            int roll = rng.Next(table.Sum(t => t.Item2));
            foreach (var (biome, weight) in table)
            {
                if (roll < weight) return biome;
                roll -= weight;
            }
            return table[0].Item1;
        }

        static string UniqueName(Biome biome, Random rng, HashSet<string> used)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var nouns = Nouns[biome];
                string name = $"{Adjectives[rng.Next(Adjectives.Length)]} {nouns[rng.Next(nouns.Length)]}";
                if (used.Add(name)) return name;
            }
            return $"{biome} {used.Count + 1}";
        }

        static List<HexTile> FreeTiles(HexMap map, Random rng, bool avoidCentre = true) =>
            map.Tiles.Where(t => t.IsEmpty && t.Terrain != Terrain.Water && (!avoidCentre || t.Coord != HexCoord.Zero))
                .OrderBy(_ => rng.Next()).ToList();

        static void ShapeTerrain(Area area, Random rng)
        {
            var tiles = area.Map.Tiles.OrderBy(_ => rng.Next()).ToList();
            int Count(float fraction) => (int)Math.Round(tiles.Count * fraction);
            void Paint(Terrain terrain, int count)
            {
                foreach (var t in tiles.Where(t => t.Terrain == Terrain.Grass && t.Coord != HexCoord.Zero).Take(count)) t.Terrain = terrain;
            }

            switch (area.Biome)
            {
                case Biome.Grassland: Paint(Terrain.Fertile, Count(0.15f) + rng.Next(3)); break;
                case Biome.Forest: Paint(Terrain.Fertile, rng.Next(3)); break;
                case Biome.Hills: Paint(Terrain.Stone, Count(0.2f)); Paint(Terrain.Fertile, rng.Next(2)); break;
                case Biome.Marsh: Paint(Terrain.Water, Count(0.15f)); Paint(Terrain.Fertile, 1 + rng.Next(2)); Paint(Terrain.Dirt, Count(0.1f)); break;
                case Biome.Mountains: Paint(Terrain.Stone, Count(0.45f)); break;
                case Biome.Necropolis: Paint(Terrain.Dirt, Count(0.4f)); Paint(Terrain.Stone, Count(0.2f)); break;
            }
        }

        static void PlaceNodes(GameSession session, Area area, Random rng)
        {
            var wanted = new List<(string id, int min, int max)>();
            switch (area.Biome)
            {
                case Biome.Grassland: wanted.Add((Ids.BerryBush, 1, 2)); wanted.Add((Ids.LemonTree, 0, 1)); wanted.Add((Ids.OakTree, 1, 2)); break;
                case Biome.Forest: wanted.Add((Ids.OakTree, 3, 5)); wanted.Add((Ids.HerbPatch, 1, 2)); wanted.Add((Ids.BerryBush, 0, 1)); break;
                case Biome.Hills: wanted.Add((Ids.StoneOutcrop, 2, 3)); wanted.Add((Ids.OakTree, 0, 2)); break;
                case Biome.Marsh: wanted.Add((Ids.HerbPatch, 2, 3)); wanted.Add((Ids.BerryBush, 1, 2)); break;
                case Biome.Mountains: wanted.Add((Ids.StoneOutcrop, 2, 3)); wanted.Add((Ids.SilverVein, 1, 2)); break;
                case Biome.Necropolis: wanted.Add((Ids.StoneOutcrop, 1, 2)); break;
            }

            var free = new Queue<HexTile>(FreeTiles(area.Map, rng));
            foreach (var (id, min, max) in wanted)
            {
                if (!session.Content.Nodes.TryGet(id, out _)) continue;
                int count = min + rng.Next(max - min + 1);
                // Small areas really are less useful: fewer resources fit.
                if (area.Map.Radius <= 2) count = Math.Min(count, Math.Max(min, 1));
                for (int i = 0; i < count && free.Count > 0; i++) session.AddNode(id, area.Map, free.Dequeue().Coord);
            }
        }

        static void PlaceEnemies(GameSession session, Area area, Random rng)
        {
            int ring = area.Ring;
            var pool = session.Content.Enemies.All.Where(e => !e.IsBoss && e.FirstRing <= ring).ToList();
            if (pool.Count == 0) return;

            int groups = area.Biome == Biome.Necropolis ? 2 : ring == 1 ? 1 + rng.Next(2) : ring == 2 ? 2 + rng.Next(2) : 3 + rng.Next(2);
            var free = new Queue<HexTile>(FreeTiles(area.Map, rng));
            for (int g = 0; g < groups && free.Count > 0; g++)
            {
                int members = ring == 1 ? 1 + rng.Next(2) : ring == 2 ? 2 + rng.Next(3) : 3 + rng.Next(4);
                var picks = Enumerable.Range(0, members).Select(_ => pool[rng.Next(pool.Count)]).ToList();
                var group = session.AddEnemyGroup(GroupName(picks), area.Map, free.Dequeue().Coord);
                foreach (var enemy in picks) group.Members.Add(new EnemySpec(enemy, level: enemy.Level + ring - 1));
            }

            if (area.Biome == Biome.Necropolis && session.Content.Enemies.TryGet(NecromancerId, out var boss) && free.Count > 0)
            {
                var lair = session.AddEnemyGroup("The Necromancer", area.Map, HexCoord.Zero);
                lair.Members.Add(new EnemySpec(boss));
                foreach (var guard in Enumerable.Range(0, 3).Select(_ => pool[rng.Next(pool.Count)]))
                    lair.Members.Add(new EnemySpec(guard, level: guard.Level + ring));
            }
        }

        /// <summary>
        /// The Shanty Fields are an old quarry: the only stone near town, so stone (and Worker Homes) come
        /// once the area is won back. Rocky ground plus a few outcrops.
        /// </summary>
        static void PlaceQuarry(GameSession session, Area area, Random rng)
        {
            if (!session.Content.Nodes.TryGet(Ids.StoneOutcrop, out _)) return;
            var free = FreeTiles(area.Map, rng).Where(t => t.Coord.DistanceTo(HexCoord.Zero) >= 1).ToList();
            foreach (var tile in free.Where(t => t.Terrain == Terrain.Grass).Take(4)) tile.Terrain = Terrain.Stone;
            foreach (var tile in free.Where(t => t.IsEmpty).Take(3)) session.AddNode(Ids.StoneOutcrop, area.Map, tile.Coord);
        }

        /// <summary>The story area always has two groups: 2 skeletons after the first two heroes, then 4 after three more.</summary>
        static void PlaceStoryEnemies(GameSession session, Area area)
        {
            if (!session.Content.Enemies.TryGet(Ids.Skeleton, out var skeleton)) return;
            // Two free tiles on opposite sides of the camp.
            var free = area.Map.Tiles.Where(t => t.IsEmpty && t.Terrain != Terrain.Water && t.Coord.DistanceTo(HexCoord.Zero) >= 2)
                .OrderBy(t => t.Coord.Q).ThenBy(t => t.Coord.R).ToList();
            var sizes = new[] { (tile: free.First(), count: 2, name: "Skeleton Pair"), (tile: free.Last(), count: 4, name: "Skeleton Patrol") };
            foreach (var (tile, count, name) in sizes)
            {
                var group = session.AddEnemyGroup(name, area.Map, tile.Coord);
                for (int i = 0; i < count; i++) group.Members.Add(new EnemySpec(skeleton));
            }
        }

        static string GroupName(List<EnemyDef> members)
        {
            var kinds = members.Select(m => m.Name).Distinct().ToList();
            if (kinds.Count > 1) return members.Count >= 5 ? "Undead Warband" : "Undead Rabble";
            string kind = kinds[0];
            return members.Count == 1 ? $"Lone {kind}" : members.Count <= 3 ? $"{kind} Patrol" : $"{kind} Horde";
        }
    }
}

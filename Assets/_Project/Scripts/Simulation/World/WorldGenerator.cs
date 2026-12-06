using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Builds the world from a seed. The town sits in the middle of the Meadows (the town's area and the two rings
    /// around it). Beyond them the other biomes grow outwards as joined-up regions, each next to the one before: the
    /// Dark Forest, the Swamp, the Mountains and, furthest out, the Volcano with the Necromancer's lair; the Coast
    /// sits beside the Meadows as an optional side region. Each area gets a size, terrain, resources and undead
    /// that are stronger the further along the biomes they are. Meadows areas also get a template (a quarry, a lake,
    /// farmland...) so they differ from world to world.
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
            [Biome.Meadows] = new[] { "Meadow", "Fields", "Downs", "Pasture", "Vale" },
            [Biome.DarkForest] = new[] { "Woods", "Thicket", "Grove", "Wildwood", "Copse" },
            [Biome.Coast] = new[] { "Shore", "Strand", "Cove", "Dunes", "Bay" },
            [Biome.Swamp] = new[] { "Marsh", "Fen", "Bog", "Mire", "Wetlands" },
            [Biome.Mountains] = new[] { "Peaks", "Crags", "Spires", "Mountains", "Summits" },
            [Biome.Volcano] = new[] { "Cinders", "Ashlands", "Caldera", "Embers", "Scorch" },
        };

        // ------------------------------------------------------------------ meadow templates

        public const string Quarry = "Quarry", Farmland = "Farmland", Lake = "Lake", Mixed = "Mixed", Barren = "Barren";

        static readonly (string template, int weight)[] MeadowTemplates =
        {
            (Mixed, 35), (Farmland, 20), (Quarry, 15), (Lake, 15), (Barren, 15),
        };

        static string PickTemplate(Random rng)
        {
            int roll = rng.Next(MeadowTemplates.Sum(t => t.weight));
            foreach (var (template, weight) in MeadowTemplates)
            {
                if (roll < weight) return template;
                roll -= weight;
            }
            return Mixed;
        }

        // ------------------------------------------------------------------ the world

        public static WorldMap Generate(GameSession session, int seed, int radius)
        {
            var rng = new Random(seed * 7919 + 17);
            var world = new WorldMap(seed, radius);
            world.Add(new Area(HexCoord.Zero, "Hero Town", Biome.Town, session.AreaMap));

            var biomes = AssignBiomes(radius, rng);
            // The story area: meadow next to town, like the start, with the shanty camp where workers come from.
            var firstRing = HexCoord.Range(HexCoord.Zero, 1).Where(c => c != HexCoord.Zero).ToList();
            var story = firstRing[rng.Next(firstRing.Count)];
            // The Necromancer's lair: as far out in the Volcano as it goes.
            var volcano = biomes.Where(p => p.Value == Biome.Volcano).Select(p => p.Key).ToList();
            HexCoord? lair = null;
            if (volcano.Count > 0)
            {
                int far = volcano.Max(c => c.DistanceTo(HexCoord.Zero));
                var farthest = volcano.Where(c => c.DistanceTo(HexCoord.Zero) == far).ToList();
                lair = farthest[rng.Next(farthest.Count)];
            }
            // The Meadows' boss: somewhere out in the far ring of the Meadows, never right by the town.
            var meadows = biomes.Where(p => p.Value == Biome.Meadows && p.Key != story).Select(p => p.Key).ToList();
            HexCoord? barrow = null, lake = null;
            if (meadows.Count > 0)
            {
                int far = meadows.Max(c => c.DistanceTo(HexCoord.Zero));
                var outer = meadows.Where(c => c.DistanceTo(HexCoord.Zero) == far).ToList();
                if (outer.Count > 0) barrow = outer[rng.Next(outer.Count)];
                // Every world has at least one lake in the Meadows: flint is found on its shore.
                var others = meadows.Where(c => c != barrow).ToList();
                if (others.Count > 0) lake = others[rng.Next(others.Count)];
            }
            var usedNames = new HashSet<string>();

            foreach (var coord in HexCoord.Range(HexCoord.Zero, radius).Where(c => c != HexCoord.Zero).OrderBy(c => c.DistanceTo(HexCoord.Zero)))
            {
                int ring = coord.DistanceTo(HexCoord.Zero);
                var biome = biomes[coord];
                bool isLair = coord == lair, isStory = coord == story;
                int size = isLair || isStory ? 3 : ring == 1 ? 2 + rng.Next(2) : 2 + rng.Next(3);
                string name = isLair ? "The Necromancer's Lair" : isStory ? "The Shanty Fields" : UniqueName(biome, rng, usedNames);

                var map = new HexMap(name, MapKind.Area, size);
                foreach (var tile in map.Tiles) tile.Fogged = true;
                var area = new Area(coord, name, biome, map) { IsStoryArea = isStory };
                // The Shanty Fields: an ordinary mixed meadow with an old quarry on top.
                if (isStory) area.Template = Mixed;
                else if (biome == Biome.Meadows) area.Template = coord == lake ? Lake : PickTemplate(rng);
                world.Add(area);

                ShapeTerrain(area, rng);
                PlaceNodes(session, area, rng);
                if (isStory)
                {
                    PlaceQuarry(session, area, rng);
                    area.Template = Quarry;
                }
                if (isStory) PlaceStoryEnemies(session, area);
                else PlaceEnemies(session, area, rng, isLair);
                if (coord == barrow) PlaceBoss(session, area, rng, Ids.BarrowBoar);
                if (isStory && session.Content.Buildings.TryGet(Ids.ShantyCamp, out _))
                    session.AddBuilding(Ids.ShantyCamp, area.Map, HexCoord.Zero);
            }
            return world;
        }

        /// <summary>
        /// Which biome each world tile is. The Meadows are the town and the two rings round it. The land beyond is cut
        /// into wedges around the town, in order: the Coast, the Dark Forest, the Swamp and the Mountains, sized in
        /// proportion (14, 18, 16 and 24 of 72), with the outer edge of the Mountains' wedge becoming the Volcano (8).
        /// Wedges are always joined up and each sits next to the one before; all but the Volcano reach the Meadows,
        /// and the Volcano is as far out as it gets. A seeded starting angle makes every world different.
        /// </summary>
        public static Dictionary<HexCoord, Biome> AssignBiomes(int radius, Random rng)
        {
            var all = HexCoord.Range(HexCoord.Zero, radius).ToList();
            var biomes = new Dictionary<HexCoord, Biome>();
            int meadowRings = Math.Min(2, radius);
            foreach (var c in all.Where(c => c.DistanceTo(HexCoord.Zero) <= meadowRings)) biomes[c] = Biome.Meadows;
            biomes[HexCoord.Zero] = Biome.Town;

            var outer = all.Where(c => !biomes.ContainsKey(c)).ToList();
            if (outer.Count == 0) return biomes;

            // Order the outer tiles by angle round the town, from a random start.
            double start = rng.NextDouble() * Math.PI * 2;
            double Angle(HexCoord c)
            {
                double x = Math.Sqrt(3) * (c.Q + c.R / 2.0), z = -1.5 * c.R;
                double a = Math.Atan2(z, x) - start;
                while (a < 0) a += Math.PI * 2;
                return a;
            }
            var ordered = outer.OrderBy(Angle).ToList();

            int n = ordered.Count;
            int coast = (int)Math.Round(n * 14 / 72.0), forest = (int)Math.Round(n * 18 / 72.0), swamp = (int)Math.Round(n * 16 / 72.0);
            for (int i = 0; i < n; i++)
            {
                var c = ordered[i];
                biomes[c] = i < coast ? Biome.Coast : i < coast + forest ? Biome.DarkForest : i < coast + forest + swamp ? Biome.Swamp : Biome.Mountains;
            }

            // The Volcano: a run of neighbouring tiles along the outer edge, in the middle of the Mountains' wedge.
            var mountains = ordered.Skip(coast + forest + swamp).ToList();
            int volcano = Math.Max(1, (int)Math.Round(n * 8 / 72.0));
            int far = mountains.Max(c => c.DistanceTo(HexCoord.Zero));
            var edge = mountains.Where(c => c.DistanceTo(HexCoord.Zero) == far).ToList(); // already in angle order
            int from = Math.Max(0, (edge.Count - volcano) / 2);
            foreach (var c in edge.Skip(from).Take(volcano)) biomes[c] = Biome.Volcano;
            return biomes;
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
            // Water gathers in one place (a lake, the sea's edge) rather than in scattered puddles.
            void Pool(int count)
            {
                var start = tiles.FirstOrDefault(t => t.Coord.DistanceTo(HexCoord.Zero) >= 1);
                if (start == null) return;
                var water = new List<HexTile> { start };
                start.Terrain = Terrain.Water;
                while (water.Count < count)
                {
                    var next = water.SelectMany(t => t.Coord.Neighbors()).Distinct()
                        .Select(c => area.Map.TryGet(c, out var t) ? t : null)
                        .Where(t => t != null && t.Terrain != Terrain.Water && t.Coord != HexCoord.Zero)
                        .OrderBy(_ => rng.Next()).FirstOrDefault();
                    if (next == null) break;
                    next.Terrain = Terrain.Water;
                    water.Add(next);
                }
            }

            switch (area.Biome)
            {
                case Biome.Meadows:
                    switch (area.Template)
                    {
                        case Farmland: Paint(Terrain.Fertile, Count(0.35f)); break;
                        case Quarry: Paint(Terrain.Stone, Count(0.25f)); break;
                        case Lake: Pool(Math.Max(2, Count(0.25f))); Paint(Terrain.Fertile, rng.Next(2)); break;
                        case Barren: Paint(Terrain.Dirt, Count(0.4f)); break;
                        default: Paint(Terrain.Fertile, Count(0.15f) + rng.Next(2)); break;
                    }
                    break;
                case Biome.DarkForest: Paint(Terrain.Fertile, rng.Next(2)); break;
                case Biome.Coast: Pool(Math.Max(2, Count(0.3f))); Paint(Terrain.Dirt, Count(0.1f)); break;
                case Biome.Swamp: Pool(Math.Max(2, Count(0.15f))); Paint(Terrain.Water, Count(0.05f)); Paint(Terrain.Dirt, Count(0.15f)); break;
                case Biome.Mountains: Paint(Terrain.Stone, Count(0.45f)); break;
                case Biome.Volcano: Paint(Terrain.Dirt, Count(0.4f)); Paint(Terrain.Stone, Count(0.3f)); break;
            }
        }

        static void PlaceNodes(GameSession session, Area area, Random rng)
        {
            var wanted = new List<(string id, int min, int max)>();
            switch (area.Biome)
            {
                case Biome.Meadows:
                    switch (area.Template)
                    {
                        case Farmland: wanted.Add((Ids.BerryBush, 1, 2)); wanted.Add((Ids.LemonTree, 1, 2)); break;
                        case Quarry: wanted.Add((Ids.StoneOutcrop, 3, 4)); wanted.Add((Ids.OakTree, 0, 1)); break;
                        case Lake: wanted.Add((Ids.HerbPatch, 1, 2)); wanted.Add((Ids.BerryBush, 0, 1)); wanted.Add((Ids.OakTree, 0, 1)); break;
                        case Barren: wanted.Add((Ids.OakTree, 0, 1)); break;
                        default: wanted.Add((Ids.BerryBush, 1, 2)); wanted.Add((Ids.LemonTree, 0, 1)); wanted.Add((Ids.OakTree, 1, 2)); wanted.Add((Ids.StoneOutcrop, 0, 1)); break;
                    }
                    break;
                case Biome.DarkForest: wanted.Add((Ids.OakTree, 3, 5)); wanted.Add((Ids.HerbPatch, 1, 2)); wanted.Add((Ids.BerryBush, 0, 1)); break;
                case Biome.Coast: wanted.Add((Ids.BerryBush, 1, 1)); wanted.Add((Ids.HerbPatch, 0, 1)); wanted.Add((Ids.OakTree, 0, 1)); break;
                case Biome.Swamp: wanted.Add((Ids.HerbPatch, 2, 3)); wanted.Add((Ids.BerryBush, 0, 1)); break;
                case Biome.Mountains: wanted.Add((Ids.StoneOutcrop, 2, 3)); wanted.Add((Ids.SilverVein, 1, 2)); break;
                case Biome.Volcano: wanted.Add((Ids.StoneOutcrop, 1, 2)); break;
            }

            // Flint lies on the shore: beside a lake, or along the coast.
            int flint = area.Template == Lake ? 2 + rng.Next(2) : area.Biome == Biome.Coast ? 1 + rng.Next(2) : 0;
            if (flint > 0 && session.Content.Nodes.TryGet(Ids.FlintBed, out _))
            {
                bool Shore(HexTile t) => t.Coord.Neighbors().Any(c => area.Map.TryGet(c, out var n) && n.Terrain == Terrain.Water);
                foreach (var tile in FreeTiles(area.Map, rng).Where(Shore).Take(flint)) session.AddNode(Ids.FlintBed, area.Map, tile.Coord);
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

        /// <summary>
        /// Undead get stronger biome by biome rather than by distance: the Meadows have small groups of level 1-2,
        /// each later biome adds two levels and bigger groups, and new kinds join from their first biome step.
        /// </summary>
        static void PlaceEnemies(GameSession session, Area area, Random rng, bool isLair)
        {
            int step = Biomes.Step(area.Biome);
            var pool = session.Content.Enemies.All.Where(e => !e.IsBoss && !e.SummonOnly && e.FirstStep <= step).ToList();
            if (pool.Count == 0) return;

            bool inner = area.Ring <= 1;
            int groups = isLair ? 2 : step == 1 ? (inner ? 1 + rng.Next(2) : 2 + rng.Next(2)) : 2 + rng.Next(2);
            var free = new Queue<HexTile>(FreeTiles(area.Map, rng));
            for (int g = 0; g < groups && free.Count > 0; g++)
            {
                int members = step == 1 ? (inner ? 1 + rng.Next(2) : 2 + rng.Next(2)) : Math.Min(6, 2 + step / 2 + rng.Next(3));
                var picks = Enumerable.Range(0, members).Select(_ => pool[rng.Next(pool.Count)]).ToList();
                var group = session.AddEnemyGroup(GroupName(picks), area.Map, free.Dequeue().Coord);
                int levels = 2 * (step - 1) + (step == 1 && !inner ? 1 : rng.Next(2));
                foreach (var enemy in picks) group.Members.Add(new EnemySpec(enemy, level: enemy.Level + levels));
            }

            if (isLair && session.Content.Enemies.TryGet(NecromancerId, out var boss))
            {
                var lair = session.AddEnemyGroup("The Necromancer", area.Map, HexCoord.Zero);
                lair.Members.Add(new EnemySpec(boss));
                foreach (var guard in Enumerable.Range(0, 3).Select(_ => pool[rng.Next(pool.Count)]))
                    lair.Members.Add(new EnemySpec(guard, level: guard.Level + 2 * (step - 1) + 1));
            }
        }

        /// <summary>
        /// A biome's boss, alone on a tile as far from the area's centre as possible. Scouts only find it once the
        /// area is fully mapped, and it's always the last group to fight there.
        /// </summary>
        static void PlaceBoss(GameSession session, Area area, Random rng, string bossId)
        {
            if (!session.Content.Enemies.TryGet(bossId, out var boss)) return;
            var tile = FreeTiles(area.Map, rng).OrderByDescending(t => t.Coord.DistanceTo(HexCoord.Zero)).FirstOrDefault();
            if (tile == null) return;
            var group = session.AddEnemyGroup(boss.Name, area.Map, tile.Coord);
            group.Members.Add(new EnemySpec(boss));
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

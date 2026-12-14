using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>
    /// Content ids that code relies on (tutorial, map layout, tests). The data itself lives in the
    /// ScriptableObject assets under Assets/_Project/Content; a test checks every id here exists there.
    /// </summary>
    public static class Ids
    {
        public const string Wood = "wood";
        public const string Lemon = "lemon";
        public const string SugarCane = "sugar_cane";
        public const string Lemonade = "lemonade";
        public const string Stone = "stone";
        public const string Berries = "berries";

        public const string LemonTree = "lemon_tree";
        public const string OakTree = "oak_tree";
        public const string StoneOutcrop = "stone_outcrop";
        public const string BerryBush = "berry_bush";

        public const string LemonadeRecipe = "make_lemonade";
        public const string LemonadeStand = "lemonade_stand";
        public const string LemonPicker = "lemon_picker";
        public const string SugarCaneFarm = "sugar_cane_farm";
        public const string Forager = "forager";
        public const string Woodcutter = "woodcutter";
        public const string Town = "town";
        public const string WorkerHome = "worker_home";
        public const string FruitStall = "fruit_stall";
        public const string BerryBowl = "berry_bowl";
        /// <summary>The landmark in the town square (rebuilt as the town levels up). The id predates the name.</summary>
        public const string TownLandmark = "town_statue";
        public const string RangersLodge = "rangers_lodge";
        public const string TownGate = "town_gate";
        public const string ShantyCamp = "shanty_camp";

        public const string Herbs = "herbs";
        public const string HealingPotion = "healing_potion";
        public const string Silver = "silver";
        public const string ScrapIron = "scrap_iron";
        public const string HerbPatch = "herb_patch";
        public const string SilverVein = "silver_vein";
        public const string Apothecary = "apothecary";
        public const string Herbalist = "herbalist";
        public const string SilverMine = "silver_mine";
        public const string TradingPost = "trading_post";
        public const string Zombie = "zombie";
        public const string Wraith = "wraith";
        public const string Necromancer = "necromancer";
        /// <summary>The Meadows' boss: beating it unlocks lanterns (the way into the Dark Forest).</summary>
        public const string BarrowBoar = "barrow_boar";
        public const string RottingPiglet = "rotting_piglet";

        public const string Resin = "resin";
        public const string Flint = "flint";
        public const string Lantern = "lantern";
        public const string FlintBed = "flint_bed";
        public const string FlintDigger = "flint_digger";
        public const string Chandler = "chandler";
        public const string LanternRecipe = "make_lantern";
        public const string ChopWood = "chop_wood";

        public const string PowerStrike = "power_strike";
        public const string ShieldUp = "shield_up";
        public const string SecondWind = "second_wind";

        public const string Brannoc = "brannoc";
        public const string Skeleton = "skeleton";
        public const string FightersGuild = "fighters_guild";
        public const string FightersGuildFlag = "fighters_guild_flag";
    }

    /// <summary>
    /// Lays out the abandoned town the player wakes up in, and the Shanty Fields next door. The town is hand-placed;
    /// the rest of the world comes from seeded world generation.
    /// </summary>
    public static class OpeningScenario
    {
        public static GameSession CreateSession(ContentDb content, int seed = 1)
        {
            var session = new GameSession(content, seed);
            var map = session.Map;

            // Hero Town's area: paved over, with nothing to gather (for now). A road runs in from the gate.
            var road = new[] { new HexCoord(0, 1), new HexCoord(0, 2), session.TownEntrance };
            foreach (var tile in map.Tiles) tile.Fogged = false;
            foreach (var c in road)
            {
                map.Get(c).Terrain = Terrain.Dirt;
                map.Get(c).HasPath = c != session.TownEntrance; // a paved road, out through the gate
            }

            // The town store at the heart of town: carriers bring goods here.
            session.AddBuilding(Ids.Town, map, HexCoord.Zero);
            // The town square beside it: the Town Landmark, in ruins for now. It's rebuilt, grander at every level, as the town levels up.
            session.AddBuilding(Ids.TownLandmark, map, new HexCoord(-1, 1));
            // The gate at the end of the road: heroes come and go through it.
            session.AddBuilding(Ids.TownGate, map, session.TownEntrance, rotation: 5); // arch across the road

            // Everything beyond the town: rings of areas generated from the seed.
            session.GenerateWorld(seed);
            var story = session.World.StoryArea;
            if (story != null) LayOutTheShantyFields(session, story);

            // Brannoc's first fight: a skeleton at the edge of town, on the Shanty Fields side. It carries the Fighters
            // Guild Flag: beating it lets the town build the guild.
            var towards = story?.Centre ?? new HexCoord(AreaLayout.Radius, -1);
            var lurk = session.World.Home.Tiles
                .Where(t => t.IsEmpty && t.Coord.DistanceTo(HexCoord.Zero) == AreaLayout.Radius && !road.Contains(t.Coord))
                .OrderBy(t => t.Coord.DistanceTo(towards)).ThenBy(t => t.Coord.Q).ThenBy(t => t.Coord.R).First();
            session.AddEnemyGroup("Lone Skeleton", map, lurk.Coord, Ids.Skeleton).Reward = Ids.FightersGuildFlag;

            return session;
        }

        /// <summary>
        /// The Shanty Fields next door hold everything the town starts with: seen from the start (no mist), with fertile
        /// land on the side nearest town, then a lemon tree, oaks and a berry bush, besides what the world made there.
        /// Nothing is put where it would wall off part of the fields from the town.
        /// </summary>
        static void LayOutTheShantyFields(GameSession session, Area story)
        {
            var map = session.Map;
            foreach (var tile in story.Tiles) tile.Fogged = false;
            var near = story.Tiles.Where(t => t.IsEmpty && t.Terrain != Terrain.Water)
                .OrderBy(t => t.Coord.DistanceTo(HexCoord.Zero)).ThenBy(t => t.Coord.Q).ThenBy(t => t.Coord.R).ToList();

            // Fertile land: farms can only go here (right-click a farm to grow sugar cane by hand). It can be walked on.
            foreach (var tile in near.Take(4)) tile.Terrain = Terrain.Fertile;

            var start = new HexCoord(0, 1); // the road in town
            var free = near.Skip(4).ToList();
            foreach (var id in new[] { Ids.LemonTree, Ids.OakTree, Ids.OakTree, Ids.OakTree, Ids.BerryBush, Ids.OakTree })
            {
                // The nearest tile that cuts nothing off: every other open tile, and everything already there, can still be reached.
                var before = Reachable(map, start, null);
                var spot = free.FirstOrDefault(t =>
                {
                    var after = Reachable(map, start, t.Coord);
                    return after.Count == before.Count - 1
                        && t.Coord.Neighbors().Any(after.Contains)
                        && session.Nodes.Where(n => story.Contains(n.Coord) && Touches(n.Coord, before)).All(n => Touches(n.Coord, after));
                });
                if (spot == null) break;
                session.AddNode(id, map, spot.Coord);
                free.Remove(spot);
            }
        }

        static bool Touches(HexCoord coord, HashSet<HexCoord> tiles) => coord.Neighbors().Any(tiles.Contains);

        /// <summary>The open tiles that can be walked to from a tile (pretending one more is blocked).</summary>
        static HashSet<HexCoord> Reachable(HexMap map, HexCoord from, HexCoord? blocked)
        {
            bool Open(HexCoord c) => c != blocked && map.TryGet(c, out var t) && t.IsWalkable && !t.Fogged;
            var seen = new HashSet<HexCoord> { from };
            var queue = new Queue<HexCoord>(seen);
            while (queue.Count > 0)
                foreach (var next in queue.Dequeue().Neighbors())
                    if (Open(next) && seen.Add(next)) queue.Enqueue(next);
            return seen;
        }
    }
}

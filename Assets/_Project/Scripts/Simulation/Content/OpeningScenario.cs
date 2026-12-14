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
    /// Lays out the abandoned town tile the player wakes up on. Hand-placed for the opening;
    /// later areas will come from seeded world generation.
    /// </summary>
    public static class OpeningScenario
    {
        public static GameSession CreateSession(ContentDb content, int seed = 1)
        {
            var session = new GameSession(content, seed, areaRadius: 4, townRadius: 3);

            // The area around the town: the inner part is yours, the outer ring is shrouded in mist until the skeleton is beaten.
            foreach (var tile in session.AreaMap.Tiles)
                tile.Fogged = tile.Coord.DistanceTo(HexCoord.Zero) > 2;
            session.AreaMap.Get(new HexCoord(2, 0)).Terrain = Terrain.Water;
            session.AreaMap.Get(new HexCoord(-2, 0)).Terrain = Terrain.Dirt;

            // The town sits at the centre of its own area: carters bring goods home to it.
            session.AddBuilding(Ids.Town, session.AreaMap, HexCoord.Zero);

            // Fertile land: farms can only go here. A little near the start (right-click a farm to grow sugar cane by hand), more once the mist clears.
            foreach (var c in new[] { new HexCoord(1, 1), new HexCoord(0, 2), new HexCoord(2, 1), new HexCoord(3, 0), new HexCoord(2, 2) })
                session.AreaMap.Get(c).Terrain = Terrain.Fertile;

            session.AddNode(Ids.LemonTree, session.AreaMap, new HexCoord(1, -1));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, 0));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-2, 1));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, 2));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(0, -2));

            // Hidden in the mist: rewards for clearing the area. (No stone here: that comes from the quarry in The Shanty Fields.)
            session.AddNode(Ids.BerryBush, session.AreaMap, new HexCoord(1, 3));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, -3));

            // Brannoc's first fight. The skeleton carries the Fighters Guild Flag: beating it lets the town build the guild.
            session.AddEnemyGroup("Lone Skeleton", session.AreaMap, new HexCoord(3, -1), Ids.Skeleton).Reward = Ids.FightersGuildFlag;

            // Town side: a dirt road leads in from the entrance.
            for (int r = 0; r <= session.TownMap.Radius; r++)
                session.TownMap.Get(new HexCoord(0, r)).Terrain = Terrain.Dirt;

            // The town square: the Town Landmark, in ruins for now. It's rebuilt, grander at every level, as the town levels up.
            session.AddBuilding(Ids.TownLandmark, session.TownMap, HexCoord.Zero);

            // The gate at the end of the road: heroes come and go through it, and clicking it takes you out of town.
            session.AddBuilding(Ids.TownGate, session.TownMap, session.TownEntrance, rotation: 5); // arch across the road

            // Everything beyond the town: rings of areas generated from the seed.
            session.GenerateWorld(seed);

            return session;
        }
    }
}

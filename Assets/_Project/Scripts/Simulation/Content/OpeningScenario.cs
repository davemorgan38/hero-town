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
        public const string TownStatue = "town_statue";
        public const string TownGate = "town_gate";
        public const string ShantyCamp = "shanty_camp";
        public const string SugarCanePatch = "sugar_cane_patch";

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

        public const string PowerStrike = "power_strike";
        public const string ShieldUp = "shield_up";
        public const string SecondWind = "second_wind";

        public const string Brannoc = "brannoc";
        public const string Skeleton = "skeleton";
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

            // Fertile land: farms can only go here. A little near the start, more once the mist clears.
            foreach (var c in new[] { new HexCoord(1, 1), new HexCoord(0, 2), new HexCoord(2, 1), new HexCoord(3, 0), new HexCoord(2, 2) })
                session.AreaMap.Get(c).Terrain = Terrain.Fertile;

            session.AddNode(Ids.LemonTree, session.AreaMap, new HexCoord(1, -1));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, 0));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-2, 1));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, 2));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(0, -2));
            // Wild sugar cane: so lemonade can be made by hand before there are farms (and workers to run them).
            if (session.Content.Nodes.TryGet(Ids.SugarCanePatch, out _))
                session.AddNode(Ids.SugarCanePatch, session.AreaMap, new HexCoord(-2, 2));

            // Hidden in the mist: rewards for clearing the area.
            session.AddNode(Ids.StoneOutcrop, session.AreaMap, new HexCoord(-3, 3));
            session.AddNode(Ids.StoneOutcrop, session.AreaMap, new HexCoord(-4, 2));
            session.AddNode(Ids.BerryBush, session.AreaMap, new HexCoord(1, 3));
            session.AddNode(Ids.OakTree, session.AreaMap, new HexCoord(-1, -3));

            session.AddEnemyGroup("Lone Skeleton", session.AreaMap, new HexCoord(3, -1), Ids.Skeleton);

            // Town side: a dirt road leads in from the entrance.
            for (int r = 0; r <= session.TownMap.Radius; r++)
                session.TownMap.Get(new HexCoord(0, r)).Terrain = Terrain.Dirt;

            // The town square: a ruined statue. Restoring it (and building it bigger) is how the town levels up.
            session.AddBuilding(Ids.TownStatue, session.TownMap, HexCoord.Zero);

            // The gate at the end of the road: heroes come and go through it, and clicking it takes you out of town.
            session.AddBuilding(Ids.TownGate, session.TownMap, session.TownEntrance, rotation: 5); // arch across the road

            // Everything beyond the town: rings of areas generated from the seed.
            session.GenerateWorld(seed);

            return session;
        }
    }
}

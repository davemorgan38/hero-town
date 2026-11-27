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
            var session = new GameSession(content, seed, factoryRadius: 4, townRadius: 3);

            // Factory side: the inner part is yours, the outer ring is shrouded in mist until the skeleton is beaten.
            foreach (var tile in session.FactoryMap.Tiles)
                tile.Fogged = tile.Coord.DistanceTo(HexCoord.Zero) > 2;
            session.FactoryMap.Get(new HexCoord(2, 0)).Terrain = Terrain.Water;
            session.FactoryMap.Get(new HexCoord(-2, 0)).Terrain = Terrain.Dirt;

            session.AddNode(Ids.LemonTree, session.FactoryMap, new HexCoord(1, -1));
            session.AddNode(Ids.OakTree, session.FactoryMap, new HexCoord(-1, 0));
            session.AddNode(Ids.OakTree, session.FactoryMap, new HexCoord(-2, 1));
            session.AddNode(Ids.OakTree, session.FactoryMap, new HexCoord(-1, 2));
            session.AddNode(Ids.OakTree, session.FactoryMap, new HexCoord(0, -2));

            // Hidden in the mist: rewards for clearing the area.
            session.AddNode(Ids.StoneOutcrop, session.FactoryMap, new HexCoord(-3, 3));
            session.AddNode(Ids.StoneOutcrop, session.FactoryMap, new HexCoord(-4, 2));
            session.AddNode(Ids.BerryBush, session.FactoryMap, new HexCoord(1, 3));
            session.AddNode(Ids.OakTree, session.FactoryMap, new HexCoord(-1, -3));

            session.AddEnemyGroup("Lone Skeleton", session.FactoryMap, new HexCoord(3, -1), Ids.Skeleton);

            // Town side: a dirt road leads in from the entrance.
            for (int r = 0; r <= session.TownMap.Radius; r++)
                session.TownMap.Get(new HexCoord(0, r)).Terrain = Terrain.Dirt;

            return session;
        }
    }
}

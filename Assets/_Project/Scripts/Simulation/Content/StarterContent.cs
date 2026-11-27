namespace HeroTown.Simulation
{
    /// <summary>Content ids used by code (tutorial, tests). Data itself lives in <see cref="StarterContent"/>.</summary>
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

    /// <summary>Hand-written content for the opening vertical slice.</summary>
    public static class StarterContent
    {
        public static ContentDb Create()
        {
            var db = new ContentDb();

            db.Items.Add(new ItemDef { Id = Ids.Wood, Name = "Wood", Category = ItemCategory.Resource, Price = 1 });
            db.Items.Add(new ItemDef { Id = Ids.Lemon, Name = "Lemon", Category = ItemCategory.Resource, Price = 1 });
            db.Items.Add(new ItemDef { Id = Ids.SugarCane, Name = "Sugar Cane", Category = ItemCategory.Resource, Price = 1 });
            db.Items.Add(new ItemDef { Id = Ids.Stone, Name = "Stone", Category = ItemCategory.Resource, Price = 1 });
            db.Items.Add(new ItemDef { Id = Ids.Berries, Name = "Berries", Category = ItemCategory.Food, Price = 2 });
            db.Items.Add(new ItemDef { Id = Ids.Lemonade, Name = "Lemonade", Category = ItemCategory.Drink, Price = 5 });

            db.Nodes.Add(new NodeDef { Id = Ids.LemonTree, Name = "Lemon Tree", YieldItemId = Ids.Lemon });
            db.Nodes.Add(new NodeDef { Id = Ids.OakTree, Name = "Oak Tree", YieldItemId = Ids.Wood });
            db.Nodes.Add(new NodeDef { Id = Ids.StoneOutcrop, Name = "Stone Outcrop", YieldItemId = Ids.Stone, HarvestCooldown = 0.8f });
            db.Nodes.Add(new NodeDef { Id = Ids.BerryBush, Name = "Berry Bush", YieldItemId = Ids.Berries });

            db.Recipes.Add(new RecipeDef
            {
                Id = Ids.LemonadeRecipe,
                Name = "Lemonade",
                Inputs = new[] { new ItemAmount(Ids.Lemon, 1), new ItemAmount(Ids.SugarCane, 1) },
                Output = new ItemAmount(Ids.Lemonade, 1),
                CraftSeconds = 3f,
            });

            db.Buildings.Add(new BuildingDef
            {
                Id = Ids.LemonadeStand,
                Name = "Lemonade Stand",
                Description = "A crude stand. Turns lemons and sugar cane into lemonade for thirsty heroes.",
                Placement = MapKind.Town,
                Cost = new[] { new ItemAmount(Ids.Wood, 3) },
                RecipeIds = new[] { Ids.LemonadeRecipe },
                OutputCapacity = 5,
                WorkerSlots = 1,
            });

            db.Cards.Add(new CardDef { Id = Ids.PowerStrike, Name = "Power Strike", Cost = 1, Effect = CardEffect.BonusDamage, Amount = 3, Text = "+3 damage on this hero's next attack." });
            db.Cards.Add(new CardDef { Id = Ids.ShieldUp, Name = "Shield Up", Cost = 1, Effect = CardEffect.Block, Amount = 4, Text = "Block the next 4 damage this round." });
            db.Cards.Add(new CardDef { Id = Ids.SecondWind, Name = "Second Wind", Cost = 2, Effect = CardEffect.Heal, Amount = 5, Text = "Heal this hero for 5." });

            db.Heroes.Add(new HeroDef
            {
                Id = Ids.Brannoc,
                Name = "Brannoc",
                Species = "Human",
                HeroClass = "Fighter",
                Level = 1,
                MaxHp = 12,
                Attack = 2,
                AttackInterval = 1,
                PreferredRow = CombatRow.Front,
                Needs = new[] { Ids.Lemonade },
                Gold = 15,
                PatienceDrainPerHour = 0f, // the tutorial hero waits for as long as it takes
                CardIds = new[] { Ids.PowerStrike, Ids.PowerStrike, Ids.ShieldUp, Ids.ShieldUp, Ids.SecondWind },
                VictoryQuote = "Lemonade was cold, skeleton was colder. Five stars, would get thirsty again.",
            });

            db.Enemies.Add(new EnemyDef { Id = Ids.Skeleton, Name = "Skeleton", Level = 1, MaxHp = 10, Attack = 4, AttackInterval = 2 });

            return db;
        }

        /// <summary>The abandoned town tile the player wakes up on.</summary>
        public static GameSession CreateOpeningSession(int seed = 1)
        {
            var session = new GameSession(Create(), seed, factoryRadius: 4, townRadius: 3);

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

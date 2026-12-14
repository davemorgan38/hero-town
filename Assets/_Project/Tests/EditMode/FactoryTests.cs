using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Paths, workers, automatic production, carriers and paydays, using the real content assets.</summary>
    public class FactoryTests
    {
        // The opening leaves the town bare, so these tests lay out a little farmstead in it (see LayOutFarmstead): the town
        // is at (0,0) and the Lemon Tree at (1,-1). (1,-2) touches the tree but not the town; a path on (0,-1) links it to
        // the town. (1,1), (2,1) and (1,2) are fertile.
        static readonly HexCoord PickerTile = new HexCoord(1, -2);
        static readonly HexCoord PathTile = new HexCoord(0, -1);

        GameSession session;
        Building town;

        [SetUp]
        public void SetUp()
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 7);
            LayOutFarmstead(session);
            session.PlayerInventory.Add(Ids.Wood, 100);
            town = session.Buildings.Single(b => b.Def.IsTown);
        }

        /// <summary>A lemon tree, an oak and some fertile land right in town, where the old opening had them.</summary>
        internal static void LayOutFarmstead(GameSession session)
        {
            session.AddNode(Ids.LemonTree, session.Map, new HexCoord(1, -1));
            session.AddNode(Ids.OakTree, session.Map, new HexCoord(-1, 0));
            foreach (var c in new[] { new HexCoord(1, 1), new HexCoord(2, 1), new HexCoord(1, 2) })
                session.Map.Get(c).Terrain = Terrain.Fertile;
        }

        void Run(float seconds, float step = 0.1f)
        {
            for (float t = 0; t < seconds; t += step) session.Tick(step);
        }

        /// <summary>Runs until the clock reaches a game time (minutes since day 1 00:00).</summary>
        void RunUntilMinute(double minute)
        {
            while (session.Clock.TotalMinutes < minute) session.Tick(0.25f);
        }

        Building Build(string id, HexMap map, HexCoord coord)
        {
            Assert.That(session.CreateBuildingCard(id), Is.True, $"card for {id}");
            var def = session.BuildingCards.Last(d => d.Id == id);
            var building = session.PlaceBuildingCard(def, map, coord);
            Assert.That(building, Is.Not.Null, $"place {id} at {coord}");
            return building;
        }

        /// <summary>Everything a building has made so far: still in its store, being carried, or already home.</summary>
        int Made(Building building, string itemId) =>
            building.Output.Count(itemId) + session.TownStock.Count(itemId)
            + session.Carriers.Where(c => c.ItemId == itemId).Sum(c => c.Carrying);

        /// <summary>A worker home in town, then waits for both workers to move in.</summary>
        void HireTwoWorkers()
        {
            session.PlayerInventory.Add(Ids.Stone, 5);
            Build(Ids.WorkerHome, session.Map, new HexCoord(1, 0));
            Run(65f, 0.5f);
            Assert.That(session.Workers, Is.EqualTo(2), "a worker every half game hour");
            session.Content.Rules.WorkerArrivalHours = 9999f; // keep it at two so payday maths stays simple
        }

        [Test]
        public void WorkerHome_NeedsStone_AndHousesEight()
        {
            Assert.That(session.CreateBuildingCard(Ids.WorkerHome), Is.False, "no stone yet");
            session.PlayerInventory.Add(Ids.Stone, 5);
            Assert.That(session.CreateBuildingCard(Ids.WorkerHome), Is.True);
            session.PlaceBuildingCard(session.BuildingCards.Single(), session.Map, new HexCoord(1, 0));
            Assert.That(session.WorkerCapacity, Is.EqualTo(8));
        }

        [Test]
        public void HandMaking_UsesTheTownsStock_WhenYourCardsAreShort()
        {
            session.ClaimArea(session.World.Home); // berries discovered, so the Fruit Stall is unlocked
            var stall = Build(Ids.FruitStall, session.Map, new HexCoord(2, -1));
            session.PlayerInventory.Add(Ids.Berries, 1);
            session.TownStock.Add(Ids.Berries, 5);
            Assert.That(session.CanWorkByHand(stall), Is.True, "1 in your cards + 5 in town covers the 2 needed");
            Assert.That(session.WorkByHand(stall), Is.True);
            Assert.That(session.PlayerInventory.Count(Ids.Berries), Is.EqualTo(0), "your cards are used first");
            Assert.That(session.TownStock.Count(Ids.Berries), Is.EqualTo(4));
        }

        [Test]
        public void Farm_RightClicked_GrowsSugarCaneIntoYourCards()
        {
            var farm = Build(Ids.SugarCaneFarm, session.Map, new HexCoord(1, 1));
            Assert.That(session.WorkByHand(farm), Is.True, "no workers needed to work it yourself");
            Assert.That(session.CanWorkByHand(farm), Is.False, "one batch at a time");
            Run(session.HandRecipe(farm).CraftSeconds + 0.5f);
            Assert.That(session.PlayerInventory.Count(Ids.SugarCane), Is.EqualTo(1), "straight into your cards, like gathering");
            Assert.That(farm.Output.IsEmpty, Is.True);
        }

        [Test]
        public void LaterBuildings_NeedWorkers_AndCantBeWorkedByHand()
        {
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            Assert.That(session.HandRecipe(picker), Is.Null);
            Assert.That(session.WorkByHand(picker), Is.False);
            Assert.That(session.HandWorkProblem(picker), Does.Contain("workers"));
        }

        [Test]
        public void TheTownGate_StandsAtTheEndOfTheRoad_AndHeroesComeThroughIt()
        {
            var gate = session.Buildings.Single(b => b.Def.Id == Ids.TownGate);
            Assert.That(gate.Coord, Is.EqualTo(session.TownEntrance));
            session.HeroArrivalsEnabled = false;
            var hero = session.SpawnHero(Ids.Brannoc);
            Assert.That(hero.Position, Is.EqualTo(session.TownEntrance));
            Run(5f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Waiting), "walked in from the gate");
        }

        [Test]
        public void Buildings_KeepTheDirectionTheyWerePlacedIn()
        {
            session.CreateBuildingCard(Ids.LemonadeStand);
            var stand = session.PlaceBuildingCard(session.BuildingCards.Single(), session.Map, new HexCoord(2, -1), rotation: 8);
            Assert.That(stand.Rotation, Is.EqualTo(2), "wraps around six hex sides");
        }

        [Test]
        public void TheTownSquare_HasTheTownLandmark()
        {
            var landmark = session.Buildings.Single(b => b.Def.Id == Ids.TownLandmark);
            Assert.That(landmark.Map, Is.EqualTo(session.Map));
            Assert.That(landmark.Coord, Is.EqualTo(new HexCoord(-1, 1)), "beside the town store");
            Assert.That(session.CreateBuildingCard(Ids.TownLandmark), Is.False, "it's rebuilt as the town levels up, not built");
            Assert.That(session.TownLevel, Is.EqualTo(1));
        }

        [Test]
        public void TheTown_SitsAtTheCentreOfTheArea_AndCannotBeBuilt()
        {
            Assert.That(town.Map, Is.EqualTo(session.Map));
            Assert.That(town.Coord, Is.EqualTo(HexCoord.Zero));
            Assert.That(session.CreateBuildingCard(Ids.Town), Is.False);
        }

        [Test]
        public void Paths_CostWood_AndAreRefunded()
        {
            int before = session.PlayerInventory.Count(Ids.Wood);
            Assert.That(session.LayPath(session.Map, PathTile), Is.True);
            Assert.That(session.Map.Get(PathTile).HasPath, Is.True);
            Assert.That(session.PlayerInventory.Count(Ids.Wood), Is.EqualTo(before - 1));
            Assert.That(session.LayPath(session.Map, PathTile), Is.False, "already a path");
            Assert.That(session.LayPath(session.Map, new HexCoord(1, -1)), Is.False, "tile has a node");
            Assert.That(session.LayPath(session.Map, HexCoord.Zero), Is.False, "the town is there");

            Assert.That(session.RemovePath(session.Map, PathTile), Is.True);
            Assert.That(session.PlayerInventory.Count(Ids.Wood), Is.EqualTo(before));
        }

        [Test]
        public void Routes_FollowPathsOnly()
        {
            var map = session.Map;
            Assert.That(GameSession.FindRoute(map, PickerTile, HexCoord.Zero), Is.Null, "no path yet");
            session.LayPath(map, PathTile);
            Assert.That(GameSession.FindRoute(map, PickerTile, HexCoord.Zero), Is.EqualTo(new[] { PickerTile, PathTile, HexCoord.Zero }));
        }

        [Test]
        public void Farm_CanOnlyBePlacedOnFertileLand()
        {
            var farm = session.Content.Buildings.Get(Ids.SugarCaneFarm);
            Assert.That(session.CanPlace(farm, session.Map, new HexCoord(-1, -1)), Is.False);
            Assert.That(session.PlacementProblem(farm, session.Map, new HexCoord(-1, -1)), Does.Contain("Fertile"));
            Assert.That(session.CanPlace(farm, session.Map, new HexCoord(1, 1)), Is.True);
        }

        [Test]
        public void Gatherer_NeedsConnectionAndWorker_ThenProduces()
        {
            var picker = Build(Ids.LemonPicker, session.Map, new HexCoord(-1, -1));
            Run(1f);
            Assert.That(picker.Status, Is.EqualTo(BuildingStatus.NoWorkers));

            HireTwoWorkers();
            Assert.That(session.AssignWorker(picker), Is.True);
            Run(1f);
            Assert.That(picker.Status, Is.EqualTo(BuildingStatus.NotConnected), "the lemon tree is across town");

            // Past the town: (-1,-1) -> (0,-1) -> tree at (1,-1).
            session.LayPath(session.Map, new HexCoord(0, -1));
            Run(13f);
            Assert.That(picker.LinkedNode?.Def.Id, Is.EqualTo(Ids.LemonTree));
            Assert.That(Made(picker, Ids.Lemon), Is.EqualTo(2), "one lemon per 6 seconds");
        }

        [Test]
        public void Farm_GrowsSugarCaneOnFertileLand()
        {
            HireTwoWorkers();
            var farm = Build(Ids.SugarCaneFarm, session.Map, new HexCoord(1, 1));
            session.AssignWorker(farm);
            Run(17f);
            Assert.That(Made(farm, Ids.SugarCane), Is.EqualTo(2), "one per 8 seconds");
        }

        [Test]
        public void FreeWorkers_CarryGoodsHome_WithoutAnyPaths()
        {
            HireTwoWorkers();
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            session.AssignWorker(picker);
            Run(0.1f);
            Assert.That(session.Carriers.Count, Is.EqualTo(1), "one worker picks, the other is free to carry");

            Run(30f);
            Assert.That(session.TownStock.Count(Ids.Lemon), Is.GreaterThanOrEqualTo(3));
            Assert.That(session.CarriedHome(Ids.Lemon), Is.EqualTo(session.TownStock.Count(Ids.Lemon)));
        }

        [Test]
        public void Paths_MakeCarriersQuicker()
        {
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            float overLand = session.TravelTime(session.Map, PickerTile, HexCoord.Zero).Value;
            session.LayPath(session.Map, PathTile);
            float alongPath = session.TravelTime(session.Map, PickerTile, HexCoord.Zero).Value;
            Assert.That(alongPath, Is.LessThan(overLand / 2f));
            Assert.That(picker, Is.Not.Null);
        }

        [Test]
        public void Carriers_TakeTheBiggestPileFirst_UnlessAResourceIsPrioritised([Values(false, true)] bool prioritiseLemons)
        {
            HireTwoWorkers();
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            var farm = Build(Ids.SugarCaneFarm, session.Map, new HexCoord(1, 1));
            session.AssignWorker(farm); // one worker left over: one carrier
            picker.Output.Add(Ids.Lemon, 3);
            farm.Output.Add(Ids.SugarCane, 6);
            if (prioritiseLemons) session.Prioritise(Ids.Lemon);

            Run(0.1f);
            var carrier = session.Carriers.Single();
            Assert.That(carrier.State, Is.EqualTo(CarrierState.Fetching));
            Assert.That(carrier.ItemId, Is.EqualTo(prioritiseLemons ? Ids.Lemon : Ids.SugarCane));
        }

        [Test]
        public void Priority_WearsOff_AfterAWhile()
        {
            session.Prioritise(Ids.Lemon);
            Assert.That(session.PriorityItemId, Is.EqualTo(Ids.Lemon));
            RunUntilMinute(session.Clock.TotalMinutes + session.Content.Rules.PriorityHours * 60 + 1);
            Assert.That(session.PriorityItemId, Is.Null);
        }

        [Test]
        public void TheNearestIdleCarrier_IsTheOneCalled()
        {
            HireTwoWorkers();
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            Run(0.1f);
            Assert.That(session.Carriers.Count, Is.EqualTo(2));
            // One carrier happens to be standing right by the hut; the other waits at the town.
            var near = session.Carriers[0];
            typeof(Carrier).GetProperty(nameof(Carrier.Position)).SetValue(near, new HexCoord(2, -2));
            picker.Output.Add(Ids.Lemon, 2);
            Run(0.1f);
            Assert.That(near.State, Is.EqualTo(CarrierState.Fetching));
            Assert.That(session.Carriers[1].State, Is.EqualTo(CarrierState.Idle), "two lemons is one load");
        }

        [Test]
        public void GivingACarrierAJob_TakesThemOffCarrying()
        {
            HireTwoWorkers();
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            Run(0.1f);
            Assert.That(session.Carriers.Count, Is.EqualTo(2));
            session.AssignWorker(picker);
            session.AssignWorker(Build(Ids.SugarCaneFarm, session.Map, new HexCoord(1, 1)));
            Run(0.1f);
            Assert.That(session.Carriers, Is.Empty);
        }

        [Test]
        public void LemonadeStand_MakesLemonadeFromTheTownStock_WhenStaffed()
        {
            HireTwoWorkers();
            var stand = Build(Ids.LemonadeStand, session.Map, new HexCoord(2, -1));
            session.TownStock.Add(Ids.Lemon, 2);
            session.TownStock.Add(Ids.SugarCane, 2);

            Run(4f);
            Assert.That(stand.Status, Is.EqualTo(BuildingStatus.NoWorkers));
            session.AssignWorker(stand);
            Run(7f);
            Assert.That(stand.Output.Count(Ids.Lemonade), Is.EqualTo(2));
            Assert.That(session.TownStock.Count(Ids.Lemon), Is.EqualTo(0));
            Run(1f);
            Assert.That(stand.Status, Is.EqualTo(BuildingStatus.NoInput));
        }

        [Test]
        public void FullTownShop_IsStocked_NotAProblem()
        {
            HireTwoWorkers();
            var stand = Build(Ids.LemonadeStand, session.Map, new HexCoord(2, -1));
            session.AssignWorker(stand);
            stand.Output.Add(Ids.Lemonade, 5);
            session.TownStock.Add(Ids.Lemon, 1);
            session.TownStock.Add(Ids.SugarCane, 1);
            Run(1f);
            Assert.That(stand.Status, Is.EqualTo(BuildingStatus.Stocked));
            Assert.That(stand.IsProblem, Is.False);

            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            session.AssignWorker(picker);
            picker.Output.Add(Ids.Lemon, 10);
            Run(1f);
            Assert.That(picker.Status, Is.EqualTo(BuildingStatus.OutputFull), "out in the area, a full hut means nobody is collecting");
            Assert.That(picker.IsProblem, Is.True);
        }

        [Test]
        public void DepositToTown_MovesThePlayersItems()
        {
            session.PlayerInventory.Add(Ids.Berries, 3);
            session.DepositToTown();
            Assert.That(session.TownStock.Count(Ids.Berries), Is.EqualTo(3));
            Assert.That(session.PlayerInventory.IsEmpty, Is.True);
        }

        [Test]
        public void Costs_ComeFromYourCardsFirst_ThenTheTownStock()
        {
            session.PlayerInventory.Remove(Ids.Wood, session.PlayerInventory.Count(Ids.Wood));
            session.PlayerInventory.Add(Ids.Wood, 2);
            session.TownStock.Add(Ids.Wood, 6);
            session.TownStock.Add(Ids.Stone, 5);
            Assert.That(session.Spendable(Ids.Wood), Is.EqualTo(8));
            Assert.That(session.CreateBuildingCard(Ids.WorkerHome), Is.True, "6 wood: 2 from the player, 4 from the town");
            Assert.That(session.PlayerInventory.Count(Ids.Wood), Is.EqualTo(0));
            Assert.That(session.TownStock.Count(Ids.Wood), Is.EqualTo(2));
            Assert.That(session.TownStock.Count(Ids.Stone), Is.EqualTo(0));
            Assert.That(session.LayPath(session.Map, PathTile), Is.True, "path paid from the town");
            Assert.That(session.TownStock.Count(Ids.Wood), Is.EqualTo(1));
        }

        [Test]
        public void Payday_FeedsWorkersFromTheTownStock()
        {
            HireTwoWorkers();
            session.TownStock.Add(Ids.Berries, 5);
            session.AddGold(10);
            RunUntilMinute(12 * 60 + 1);
            Assert.That(session.TownStock.Count(Ids.Berries), Is.EqualTo(3));
            Assert.That(session.Gold, Is.EqualTo(8), "two workers, one gold each");
            Assert.That(session.UnpaidStrikes, Is.EqualTo(0));
        }

        [Test]
        public void HungryWorkers_WarnFirst_ThenLeave_AndGiveUpTheirJobs()
        {
            HireTwoWorkers();
            var picker = Build(Ids.LemonPicker, session.Map, PickerTile);
            session.LayPath(session.Map, PathTile);
            session.AssignWorker(picker);

            RunUntilMinute(12 * 60 + 1);
            Assert.That(session.UnpaidStrikes, Is.EqualTo(1));
            Assert.That(session.Workers, Is.EqualTo(2), "first miss is only a warning");

            RunUntilMinute(24 * 60 + 1);
            Assert.That(session.Workers, Is.EqualTo(0));
            Assert.That(picker.Workers, Is.EqualTo(0));
            Assert.That(session.Carriers, Is.Empty);
        }
    }
}

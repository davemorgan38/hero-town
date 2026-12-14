using System;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>General needs and item quality; the story area, its camp, and workers unlocking.</summary>
    public class StoryAndNeedsTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 9);
            session.HeroArrivalsEnabled = false;
        }

        void Run(float seconds, float step = 0.25f)
        {
            for (float t = 0; t < seconds; t += step) session.Tick(step);
        }

        Hero ThirstyHero(int level)
        {
            var def = HeroGenerator.Generate(content, new Random(4), 1, $"thirsty_{level}");
            def.Level = level;
            def.Needs = new[] { NeedType.Thirst };
            def.Gold = 50;
            def.PatienceDrainPerHour = 0f;
            return session.SpawnHero(def);
        }

        Building StandWithLemonade()
        {
            session.PlayerInventory.Add(Ids.Wood, 3);
            session.CreateBuildingCard(Ids.LemonadeStand);
            var stand = session.PlaceBuildingCard(session.BuildingCards.Last(), session.Map, new HexCoord(2, -1));
            stand.Output.Add(Ids.Lemonade, 2);
            return stand;
        }

        [Test]
        public void AnyDrink_MeetsThirst()
        {
            StandWithLemonade();
            var hero = ThirstyHero(1);
            Run(15f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready));
            Assert.That(hero.Needs.Single().ItemId, Is.EqualTo(Ids.Lemonade));
            Assert.That(hero.Needs.Single().Disappointed, Is.False);
        }

        [Test]
        public void StrongHeroes_ServedBasicItems_MarkTheTownDown()
        {
            StandWithLemonade();
            var veteran = ThirstyHero(7); // expects quality 3; lemonade is quality 1
            Assert.That(veteran.Def.ExpectedQuality, Is.EqualTo(3));
            Run(15f);
            Assert.That(veteran.State, Is.EqualTo(HeroState.Ready), "the need is still met");
            Assert.That(veteran.Needs.Single().Disappointed, Is.True);

            var newcomer = ThirstyHero(1);
            Run(15f);
            Assert.That(newcomer.Needs.Single().Disappointed, Is.False);
        }

        [Test]
        public void TheStoryArea_IsGrasslandNextToTown_WithTwoFightsAndACamp()
        {
            var story = session.World.StoryArea;
            Assert.That(story, Is.Not.Null);
            Assert.That(story.Ring, Is.EqualTo(1));
            Assert.That(story.Biome, Is.EqualTo(Biome.Meadows));
            var groups = session.GroupsIn(story).ToList();
            Assert.That(groups.Count, Is.EqualTo(2));
            Assert.That(groups.Select(g => g.Members.Count), Is.EqualTo(new[] { 2, 4 }), "2 skeletons first, then 4");
            Assert.That(groups.SelectMany(g => g.Members).All(m => m.Def.Id == Ids.Skeleton), Is.True);
            Assert.That(session.Buildings.Single(b => b.Def.Id == Ids.ShantyCamp).Map, Is.EqualTo(story.Map));
        }

        [Test]
        public void NoWildSugarCane_TheFarmIsWorkedByHandInstead()
        {
            Assert.That(session.Nodes.Any(n => n.Def.YieldItemId == Ids.SugarCane), Is.False, "sugar cane only comes from farms");
            session.WorkersUnlocked = false;
            Assert.That(session.IsUnlocked(content.Buildings.Get(Ids.SugarCaneFarm)), Is.True, "a farm can be right-clicked before there are workers");
        }

        [Test]
        public void BeforeTheCamp_WorkerBuildingsAreLocked_ButHandWorkedOnesAreNot()
        {
            session.WorkersUnlocked = false;
            session.ClaimArea(session.World.Home); // stone and berries come into view
            Assert.That(session.IsUnlocked(content.Buildings.Get(Ids.WorkerHome)), Is.False);
            Assert.That(session.IsUnlocked(content.Buildings.Get(Ids.LemonPicker)), Is.False, "only works with a worker");
            Assert.That(session.IsUnlocked(content.Buildings.Get(Ids.LemonadeStand)), Is.True, "can be worked by hand");
            Assert.That(session.IsUnlocked(content.Buildings.Get(Ids.FruitStall)), Is.True);
        }

        [Test]
        public void Stone_ComesFromTheShantyFieldsQuarry_NotTheStartingArea()
        {
            Assert.That(session.Nodes.Any(n => n.Def.Id == Ids.StoneOutcrop && session.SameArea(n.Coord, HexCoord.Zero)), Is.False);
            Assert.That(session.Nodes.Count(n => n.Def.Id == Ids.StoneOutcrop && session.World.StoryArea.Contains(n.Coord)), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void TheCamp_CanOnlyBeVisitedOnceItsAreaIsClear_AndUnlocksWorkers()
        {
            session.WorkersUnlocked = false;
            Assert.That(session.VisitCamp(), Is.False, "undead still around");
            session.ClaimArea(session.World.StoryArea);
            Assert.That(session.VisitCamp(), Is.True);
            Assert.That(session.WorkersUnlocked, Is.True);
            Assert.That(session.VisitCamp(), Is.False, "only once");
        }

        [Test]
        public void TheSpotlight_ShowsOnlyTheStoryArea_UntilLifted()
        {
            var world = session.World;
            world.Spotlight = world.StoryArea;
            session.ClaimArea(world.Home);
            Assert.That(world.IsShown(world.StoryArea), Is.True);
            Assert.That(world.Areas.Count(world.IsShown), Is.EqualTo(2), "the town and the story area");
            Assert.That(session.CanView(world.StoryArea), Is.True);

            world.Spotlight = null;
            Assert.That(world.Areas.Count(a => a.Ring == 1 && session.CanView(a)), Is.EqualTo(6));
        }
    }
}

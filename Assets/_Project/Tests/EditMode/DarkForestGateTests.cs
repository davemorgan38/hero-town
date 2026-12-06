using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>
    /// The Dark Forest gate: it's too dark to go in without lanterns. Every scout and every hero going in uses one up,
    /// so the forest opens up as fast as the town can make lanterns.
    /// </summary>
    public class DarkForestGateTests
    {
        GameSession session;
        Area forest;
        EnemyGroup group;

        static void Set<T>(object target, string property, T value) =>
            target.GetType().GetProperty(property).SetValue(target, value);

        [SetUp]
        public void SetUp()
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 21);
            session.HeroArrivalsEnabled = false;
            session.World.Spotlight = null;
            // Hold everything but the Dark Forest, so one of its areas is on the frontier.
            foreach (var a in session.World.Areas.Where(a => a.Biome == Biome.Meadows || a.Biome == Biome.Town)) session.ClaimArea(a);
            forest = session.World.Areas.First(a => a.Biome == Biome.DarkForest && session.World.IsFrontier(a));
            group = session.NextGroup(forest);
            session.TownStock.Add(Ids.Berries, 10);
            session.PlayerInventory.Add(Ids.Wood, 20);
            session.PlayerInventory.Add(Ids.Stone, 5);
            Assert.That(session.CreateBuildingCard(Ids.RangersLodge), Is.True);
            var lodge = session.PlaceBuildingCard(session.BuildingCards.Last(), session.TownMap, new HexCoord(2, -1));
            Set(session, nameof(GameSession.Workers), 2);
            session.AssignWorker(lodge);
            session.AssignWorker(lodge);
        }

        Hero[] ReadyHeroes(int count) => Enumerable.Range(0, count).Select(i =>
        {
            var hero = session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(i), 2, $"gate_hero_{i}"));
            Set(hero, nameof(Hero.State), HeroState.Ready);
            return hero;
        }).ToArray();

        [Test]
        public void OnlyTheDarkForest_NeedsLanterns_ForNow()
        {
            Assert.That(Biomes.EntryItem(Biome.DarkForest), Is.EqualTo(Ids.Lantern));
            foreach (var biome in new[] { Biome.Meadows, Biome.Coast, Biome.Town })
                Assert.That(Biomes.EntryItem(biome), Is.Null, biome.ToString());
        }

        [Test]
        public void WithoutLanterns_ScoutsWontGoIn_AndPointYouAtTheBoar()
        {
            string problem = session.ScoutProblem(forest);
            Assert.That(problem, Does.Contain("dark").And.Contain("The Barrow Boar"), problem);
            Assert.That(session.SendScout(forest), Is.False);

            session.BeatBoss(Ids.BarrowBoar);
            problem = session.ScoutProblem(forest);
            Assert.That(problem, Does.Contain("lantern").And.Contain("Chandler"), "once you can make them, it says where");
        }

        [Test]
        public void EachScout_UsesUpALantern()
        {
            session.TownStock.Add(Ids.Lantern, 1);
            Assert.That(session.SendScout(forest), Is.True);
            Assert.That(session.Spendable(Ids.Lantern), Is.EqualTo(0));
            Assert.That(session.CanSendScout(forest), Is.False, "the second scout has no lantern");
        }

        [Test]
        public void HeroesFightingThere_NeedALanternEach()
        {
            session.SetScouting(forest, ScoutStage.Surveyed);
            var team = ReadyHeroes(3);
            session.TownStock.Add(Ids.Lantern, 2);
            Assert.That(session.FightProblem(group, 3), Does.Contain("you have 2"));
            Assert.That(session.StartBattle(group, team), Is.Null);
            Assert.That(session.Spendable(Ids.Lantern), Is.EqualTo(2), "nothing used up on a fight that didn't start");

            Assert.That(session.FightProblem(group, 2), Is.Null);
            Assert.That(session.StartBattle(group, team.Take(2)), Is.Not.Null);
            Assert.That(session.Spendable(Ids.Lantern), Is.EqualTo(0), "two heroes, two lanterns");
        }

        [Test]
        public void TheMeadows_StayFree()
        {
            var meadow = session.World.Areas.First(a => a.Biome == Biome.Meadows && !a.Claimed && session.World.IsFrontier(a) || a.Biome == Biome.Coast && session.World.IsFrontier(a));
            Assert.That(session.EntryItem(meadow), Is.Null);
            Assert.That(session.GateProblem(meadow, 4, "Your heroes"), Is.Null);
        }

        [Test]
        public void LookingIn_DoesntCountAsAVisit_ButAScoutGoingInDoes()
        {
            var forestFolk = session.Content.Species.All.Where(s => s.Unlock == SpeciesUnlock.Biome && s.UnlockBiome == Biome.DarkForest).ToList();
            Assume.That(forestFolk, Is.Not.Empty);
            session.VisitArea(forest);
            Assert.That(forestFolk.Any(session.IsSpeciesUnlocked), Is.False, "it's too dark to have really been there");

            session.TownStock.Add(Ids.Lantern, 1);
            Assert.That(session.SendScout(forest), Is.True);
            for (float t = 0; t < session.ScoutHours(forest) * 60f + 1f; t += 0.5f) session.Tick(0.5f);
            Assert.That(forestFolk.All(session.IsSpeciesUnlocked), Is.True, "word spreads once a scout has been in");
        }

        [Test]
        public void OnceClaimed_TheForestIsYours_AndNeedsNoLanterns()
        {
            session.ClaimArea(forest);
            Assert.That(session.EntryItem(forest), Is.Null);
        }
    }
}

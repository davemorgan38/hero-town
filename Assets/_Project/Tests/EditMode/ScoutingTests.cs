using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Scouting: workers at the Ranger's Lodge scout areas a stage at a time, and heroes can only fight what's been spotted.</summary>
    public class ScoutingTests
    {
        GameSession session;
        Area area;

        [SetUp]
        public void SetUp()
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 21);
            session.HeroArrivalsEnabled = false;
            session.ClaimArea(session.World.Home);
            area = session.World.Areas.Where(a => a.Ring == 1 && !a.IsStoryArea).OrderByDescending(a => session.GroupsIn(a).Count()).First();
            // Two groups, so a glimpse can be seen to spot just the next one.
            if (session.GroupsIn(area).Count() < 2)
            {
                var spot = area.Map.Tiles.First(t => t.IsEmpty && t.Terrain != Terrain.Water && t.Coord != HexCoord.Zero);
                session.AddEnemyGroup("Extra Skeleton", area.Map, spot.Coord, Ids.Skeleton);
            }
            session.TownStock.Add(Ids.Berries, 10);
        }

        void Run(float gameHours)
        {
            for (float t = 0; t < gameHours * 60f; t += 0.5f) session.Tick(0.5f);
        }

        Building BuildLodge(int scouts = 1)
        {
            session.PlayerInventory.Add(Ids.Wood, 20);
            session.PlayerInventory.Add(Ids.Stone, 5);
            Assert.That(session.CreateBuildingCard(Ids.RangersLodge), Is.True);
            var lodge = session.PlaceBuildingCard(session.BuildingCards.Last(), session.TownMap, new HexCoord(2, -1));
            Assert.That(lodge, Is.Not.Null);
            typeof(GameSession).GetProperty(nameof(GameSession.Workers)).SetValue(session, scouts);
            for (int i = 0; i < scouts; i++) Assert.That(session.AssignWorker(lodge), Is.True);
            return lodge;
        }

        Hero ReadyHero()
        {
            var hero = session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(3), 1, "scout_test_hero"));
            typeof(Hero).GetProperty(nameof(Hero.State)).SetValue(hero, HeroState.Ready);
            return hero;
        }

        [Test]
        public void TheTownArea_AndTheShantyFields_AreSeenFromTheWalls()
        {
            Assert.That(session.World.Home.Scouting, Is.EqualTo(ScoutStage.Mapped));
            var story = session.World.StoryArea;
            Assert.That(story.Scouting, Is.EqualTo(ScoutStage.Mapped));
            Assert.That(session.GroupsIn(story).All(g => g.Spotted && g.Revealed), Is.True, "the tutorial's fights need no scouting");
        }

        [Test]
        public void ElsewhereHeroes_CantFight_UntilScoutsSpotTheGroup()
        {
            Assert.That(area.Scouting, Is.EqualTo(ScoutStage.Unknown));
            var next = session.NextGroup(area);
            Assert.That(next.Spotted, Is.False);
            Assert.That(session.CanFight(next), Is.False);
            Assert.That(session.StartBattle(next, new[] { ReadyHero() }), Is.Null);
        }

        [Test]
        public void ScoutsComeFromTheLodge_AndTakeFood()
        {
            Assert.That(session.ScoutProblem(area), Does.Contain("Ranger's Lodge"));
            var lodge = BuildLodge();
            int food = session.TownStock.Count(Ids.Berries);
            Assert.That(session.SendScout(area), Is.True);
            Assert.That(session.TownStock.Count(Ids.Berries), Is.EqualTo(food - session.Content.Rules.ScoutProvisions));
            Assert.That(session.ScoutsHome, Is.EqualTo(0));
            Assert.That(session.ScoutProblem(area), Does.Contain("out on a trip"));
            Assert.That(lodge.Workers, Is.EqualTo(1), "a scout on a trip is still the lodge's worker");
        }

        [Test]
        public void NoFood_NoTrip()
        {
            BuildLodge();
            session.TownStock.Remove(Ids.Berries, session.TownStock.Count(Ids.Berries));
            Assert.That(session.ScoutProblem(area), Does.Contain("food"));
            Assert.That(session.SendScout(area), Is.False);
        }

        [Test]
        public void TheFirstTrip_GlimpsesTheArea_AndSpotsTheNextGroup()
        {
            BuildLodge();
            session.SendScout(area);
            Run(session.ScoutHours(area) + 0.1f);
            Assert.That(area.Scouting, Is.EqualTo(ScoutStage.Glimpsed));
            Assert.That(area.SizeKnown, Is.True);
            var next = session.NextGroup(area);
            Assert.That(next.Spotted, Is.True);
            Assert.That(next.Revealed, Is.False, "what's in it needs a survey");
            Assert.That(session.GroupsIn(area).Count(g => g.Spotted), Is.EqualTo(1));
            Assert.That(session.StartBattle(next, new[] { ReadyHero() }), Is.Not.Null);
        }

        [Test]
        public void MoreTrips_SurveyThenMapTheArea_ThenTheresNothingLeftToScout()
        {
            BuildLodge(scouts: 2);
            session.SendScout(area);
            session.SendScout(area);
            Run(session.ScoutHours(area) + 0.1f);
            Assert.That(area.Scouting, Is.EqualTo(ScoutStage.Surveyed));
            Assert.That(session.GroupsIn(area).All(g => g.Spotted && g.Revealed), Is.True);
            Assert.That(session.Nodes.Where(n => n.Map == area.Map).All(n => area.Map.Get(n.Coord).Scouted), Is.True, "resources show through the mist");

            session.SendScout(area);
            Assert.That(session.ScoutProblem(area), Does.Contain("on the way"), "the scout already out will finish it");
            Run(session.ScoutHours(area) + 0.1f);
            Assert.That(area.Scouting, Is.EqualTo(ScoutStage.Mapped));
            Assert.That(session.ScoutProblem(area), Does.Contain("mapped"));
            Assert.That(area.ScoutTrips, Is.EqualTo(3));
        }

        [Test]
        public void FarAreas_TakeLonger()
        {
            var far = session.World.Areas.First(a => a.Ring == 2);
            Assert.That(session.ScoutHours(far), Is.EqualTo(2 * session.ScoutHours(area)));
        }

        [Test]
        public void ClaimingAnArea_MapsIt()
        {
            session.ClaimArea(area);
            Assert.That(area.Scouting, Is.EqualTo(ScoutStage.Mapped));
            Assert.That(session.ScoutProblem(area), Does.Contain("yours"));
        }
    }
}

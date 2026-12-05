using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>The town level: earned from reviews, weighted by the reviewing hero's level, and never lost.</summary>
    public class TownLevelTests
    {
        GameSession session;
        List<GameEvent> levelUps;

        [SetUp]
        public void SetUp()
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build());
            levelUps = new List<GameEvent>();
            session.EventRaised += e => { if (e.Type == GameEventType.TownLevelUp) levelUps.Add(e); };
        }

        void Review(int stars, int heroLevel) => session.PostReview(new Review("Hero", stars, "...", heroLevel));

        [Test]
        public void TheTown_StartsAtLevelOne_WithNoScore()
        {
            Assert.That(session.TownLevel, Is.EqualTo(1));
            Assert.That(session.TownScore, Is.EqualTo(0));
            Assert.That(session.TownLevelProgress, Is.EqualTo(0f));
        }

        [TestCase(5, 1, 2)]
        [TestCase(4, 1, 1)]
        [TestCase(3, 7, 0)]
        [TestCase(2, 3, -3)]
        [TestCase(1, 4, -8)]
        [TestCase(5, 10, 20)]
        public void Reviews_MoveTheScore_ByStarsAndHeroLevel(int stars, int heroLevel, int expected)
        {
            Assert.That(GameSession.ScoreFor(new Review("Hero", stars, "...", heroLevel)), Is.EqualTo(expected));
        }

        [Test]
        public void EnoughScore_LevelsTheTownUp_AndShowsProgress()
        {
            for (int i = 0; i < 5; i++) Review(5, 1);
            Assert.That(session.TownScore, Is.EqualTo(10));
            Assert.That(session.TownLevelProgress, Is.EqualTo(0.5f).Within(0.001f), "halfway to the first threshold of 20");
            for (int i = 0; i < 5; i++) Review(5, 1);
            Assert.That(session.TownLevel, Is.EqualTo(2));
            Assert.That(levelUps.Count, Is.EqualTo(1));
            Assert.That(session.TownLevelProgress, Is.EqualTo(0f), "starting on level 3 (50) from 20");
        }

        [Test]
        public void ABigReview_CanJumpSeveralLevels()
        {
            Review(5, 25); // +50: past both 20 and 50
            Assert.That(session.TownLevel, Is.EqualTo(3));
            Assert.That(levelUps.Count, Is.EqualTo(2), "one announcement per level");
        }

        [Test]
        public void BadReviews_EatProgress_ButNeverCostALevel()
        {
            Review(5, 10); // +20: level 2
            Assert.That(session.TownLevel, Is.EqualTo(2));
            Review(5, 5);  // +10
            Review(1, 10); // -20, but no lower than level 2 needed
            Assert.That(session.TownLevel, Is.EqualTo(2));
            Assert.That(session.TownScore, Is.EqualTo(20));
            Assert.That(session.TownLevelProgress, Is.EqualTo(0f));
        }

        [Test]
        public void Thresholds_FollowTheList_ThenGrowBySteps()
        {
            var rules = session.Content.Rules;
            Assert.That(Enumerable.Range(2, 5).Select(session.ScoreForTownLevel), Is.EqualTo(rules.TownLevelThresholds));
            Assert.That(session.ScoreForTownLevel(7), Is.EqualTo(rules.TownLevelThresholds.Last() + rules.TownLevelStep));
        }

        [Test]
        public void TheTop_IsTheMaxTownLevel()
        {
            for (int i = 0; i < 200; i++) Review(5, 20);
            Assert.That(session.TownLevel, Is.EqualTo(session.Content.Rules.MaxTownLevel));
            Assert.That(session.TownLevelProgress, Is.EqualTo(1f));
        }

        [Test]
        public void ArrivingHeroes_AreAsStrongAsTheTownLevelAllows()
        {
            Review(5, 25); // level 3: heroes of level 2-5
            session.HeroArrivalsEnabled = true;
            session.Content.Rules.ReturnChance = 0f;
            session.Content.Rules.MaxHeroesInTown = 99;
            var levels = new List<int>();
            session.EventRaised += e => { if (e.Type == GameEventType.HeroArrived && e.Subject is Hero h) levels.Add(h.Level); };
            for (int i = 0; i < 400 && levels.Count < 12; i++) session.Tick(30f);
            Assert.That(levels.Count, Is.GreaterThan(5));
            Assert.That(levels, Is.All.InRange(2, 5));
        }
    }
}

using System;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Random heroes, returning heroes, reviews and reputation, using the real content assets.</summary>
    public class HeroArrivalTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 11);
            session.EarlyArrivals = true; // the tutorial's quicker pace keeps these tests short
        }

        void Run(float seconds, float step = 0.25f)
        {
            for (float t = 0; t < seconds; t += step) session.Tick(step);
        }

        [Test]
        public void NeedPool_OnlyHoldsThingsTownBuildingsMake()
        {
            var pool = HeroGenerator.NeedPool(content);
            Assert.That(pool, Is.EquivalentTo(new[] { NeedType.Thirst, NeedType.Hunger }));
        }

        [Test]
        public void Generator_MakesValidHeroesFromTheContent()
        {
            var rng = new Random(3);
            var pool = HeroGenerator.NeedPool(content);
            var classNames = content.HeroClasses.All.Select(c => c.Name).ToList();
            for (int i = 0; i < 100; i++)
            {
                var hero = HeroGenerator.Generate(content, rng, townLevel: 1, id: $"test_{i}");
                Assert.That(hero.Level, Is.EqualTo(1), "a new town only attracts level 1 heroes");
                Assert.That(classNames, Has.Member(hero.HeroClass));
                Assert.That(content.Species.All.Select(s => s.Name), Has.Member(hero.Species));
                Assert.That(content.HeroNames, Has.Member(hero.Name));
                Assert.That(hero.Needs, Has.Length.EqualTo(1));
                Assert.That(pool, Is.SupersetOf(hero.Needs));
                Assert.That(hero.CardIds.All(id => content.Cards.TryGet(id, out _)), Is.True);
                Assert.That(hero.Gold, Is.InRange(10, 20));
                Assert.That(hero.PatienceDrainPerHour, Is.GreaterThan(0f));
                Assert.That(!hero.Ranged && hero.PreferredRow == CombatRow.Back, Is.False, "melee heroes stand in front");
            }
        }

        [Test]
        public void HigherTownLevels_AttractStrongerHeroes()
        {
            Assert.That(HeroGenerator.MaxLevel(1), Is.EqualTo(1));
            Assert.That(GameSession.HeroLevelRange(3), Is.EqualTo((2, 5)));
            Assert.That(GameSession.HeroLevelRange(11), Is.EqualTo((17, 20)));

            var rng = new Random(5);
            var heroes = Enumerable.Range(0, 200).Select(i => HeroGenerator.Generate(content, rng, 3, $"h{i}")).ToList();
            Assert.That(heroes.Min(h => h.Level), Is.EqualTo(2));
            Assert.That(heroes.Max(h => h.Level), Is.EqualTo(5));
            Assert.That(heroes.Count(h => h.Level == 2), Is.GreaterThan(heroes.Count(h => h.Level == 5)), "low levels stay more common");
            Assert.That(heroes.Where(h => h.Level >= 2).All(h => h.Needs.Length == 2), Is.True, "stronger heroes want more");
        }

        [Test]
        public void Heroes_ArriveOnTheirOwn_WhenEnabled()
        {
            session.HeroArrivalsEnabled = false;
            Run(150f);
            Assert.That(session.Heroes, Is.Empty);

            session.HeroArrivalsEnabled = true;
            Run(125f); // 2 game hours at a 3-star rating
            Assert.That(session.Heroes.Count, Is.EqualTo(1));
            Assert.That(session.Heroes[0].Def.Id, Does.StartWith("visitor_"));
        }

        [Test]
        public void Arrivals_StopAtTheTownCap()
        {
            content.Rules.MaxHeroesInTown = 2;
            content.Rules.HeroArrivalHours = 0.2f;
            for (int i = 0; i < 400; i++)
            {
                session.Tick(0.5f);
                int staying = session.Heroes.Count(h => h.State != HeroState.Leaving);
                Assert.That(staying, Is.LessThanOrEqualTo(2));
            }
        }

        [Test]
        public void AfterTheTutorial_HeroesStillComeSlowly_ThenFasterWithMoreAndBetterReviews()
        {
            session.EarlyArrivals = false;
            Assert.That(session.ArrivalIntervalHours, Is.EqualTo(content.Rules.SlowestArrivalHours), "no reviews: the long cycle");

            session.PostReview(new Review("Fan", 5, "Great"));
            float oneGreat = session.ArrivalIntervalHours;
            Assert.That(oneGreat, Is.LessThan(content.Rules.SlowestArrivalHours));
            Assert.That(oneGreat, Is.GreaterThan(3f), "one glowing review doesn't bring a crowd");

            for (int i = 0; i < 24; i++) session.PostReview(new Review("Fan", 5, "Great"));
            float many = session.ArrivalIntervalHours;
            Assert.That(many, Is.LessThan(oneGreat / 2f), "lots of good reviews matter most");
            Assert.That(many, Is.GreaterThanOrEqualTo(content.Rules.FastestArrivalHours));

            var meh = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 11);
            for (int i = 0; i < 25; i++) meh.PostReview(new Review("Shrug", 2, "Meh"));
            Assert.That(meh.ArrivalIntervalHours, Is.GreaterThan(many), "the same number of poor reviews brings fewer heroes");
        }

        [Test]
        public void GoodReviews_BringHeroesFaster()
        {
            float average = session.ArrivalIntervalHours;
            for (int i = 0; i < 5; i++) session.PostReview(new Review("Fan", 5, "Great"));
            Assert.That(session.Rating, Is.EqualTo(5f));
            Assert.That(session.ArrivalIntervalHours, Is.LessThan(average));
        }

        [Test]
        public void ImpatientHeroes_LeaveABadReview_AndCanComeBackLater()
        {
            content.Rules.ReturnChance = 1f;
            content.Rules.MinDaysAway = 0f;
            var def = HeroGenerator.Generate(content, new Random(1), 1, "visitor_test");
            def.PatienceDrainPerHour = 2f; // gives up within half a game hour
            var hero = session.SpawnHero(def);
            session.HeroArrivalsEnabled = false;

            Run(60f);
            Assert.That(session.DepartedHeroes, Has.Member(hero), "nothing in town to serve them");
            Assert.That(session.Reviews.Last().Stars, Is.EqualTo(1));

            session.HeroArrivalsEnabled = true;
            for (int i = 0; i < 800 && !session.Heroes.Contains(hero); i++) session.Tick(0.25f);
            Assert.That(session.Heroes, Has.Member(hero), "returning hero");
            Assert.That(hero.Visits, Is.EqualTo(2));
            Assert.That(hero.Patience, Is.GreaterThan(0.9f), "patience refilled for the new visit");
            Assert.That(hero.Needs.All(n => !n.Met), Is.True, "fresh needs for the new visit");
        }

        [Test]
        public void ServedHeroes_PayAndReviewTheTown()
        {
            session.HeroArrivalsEnabled = false;
            var def = HeroGenerator.Generate(content, new Random(2), 1, "visitor_drinker");
            def.Needs = new[] { NeedType.Thirst };
            var hero = session.SpawnHero(def);
            int goldBefore = hero.Gold;

            session.PlayerInventory.Add(Ids.Wood, 3);
            session.CreateBuildingCard(Ids.LemonadeStand);
            var stand = session.PlaceBuildingCard(session.BuildingCards.Single(), session.TownMap, new HexCoord(2, -1));
            stand.Output.Add(Ids.Lemonade, 1);

            Run(20f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready));
            Assert.That(hero.Gold, Is.EqualTo(goldBefore - 5));
            Assert.That(session.Gold, Is.EqualTo(5));
            Assert.That(session.Reviews, Is.Empty, "heroes review on the way out, not when served");

            // Nobody to fight, so eventually they get bored and leave; that's not held against the town.
            def.PatienceDrainPerHour = 10f;
            Run(30f);
            var review = session.Reviews.Single();
            Assert.That(review.HeroName, Is.EqualTo(hero.Name));
            Assert.That(review.Stars, Is.GreaterThanOrEqualTo(4), "served quickly");
        }
    }
}

using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Zone battles in the town: starting one from an undead group, and what a win or a loss does back home.</summary>
    public class ZoneBattleSessionTests
    {
        GameSession session;
        EnemyGroup skeleton;

        static void Set<T>(object target, string property, T value) =>
            target.GetType().GetProperty(property).SetValue(target, value);

        [SetUp]
        public void SetUp()
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 4);
            session.HeroArrivalsEnabled = false;
            skeleton = session.EnemyGroups.First(g => session.SameArea(g.Coord, HexCoord.Zero));
        }

        Hero Ready(Hero hero)
        {
            Set(hero, nameof(Hero.State), HeroState.Ready);
            return hero;
        }

        Hero Brannoc() => Ready(session.SpawnHero(Ids.Brannoc));

        [Test]
        public void TheFirstHero_Leads_AndTheTownDeckComesToo()
        {
            var brannoc = Brannoc();
            var battle = session.StartZoneBattle(skeleton, new[] { brannoc });
            Assert.That(battle, Is.Not.Null);
            Assert.That(session.InBattle, Is.True);
            Assert.That(brannoc.State, Is.EqualTo(HeroState.InBattle));
            Assert.That(battle.Hand.Single(c => c.Hero == brannoc).Cost, Is.EqualTo(0));
            Assert.That(battle.Hand.Count + battle.DrawPileCount, Is.EqualTo(session.TownDeck.Count + 1));
            Assert.That(battle.CampMaxHp, Is.EqualTo(session.CampHp));
            Assert.That(session.SaveProblem, Does.Contain("battle"));
            Assert.That(session.StartZoneBattle(skeleton, new[] { brannoc }), Is.Null, "one fight at a time");
        }

        [Test]
        public void Brannoc_WinsTheTutorialFight_WithTheStarterDeck([Range(1, 8)] int seed)
        {
            session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: seed);
            skeleton = session.EnemyGroups.First(g => session.SameArea(g.Coord, HexCoord.Zero));
            var battle = session.StartZoneBattle(skeleton, new[] { Brannoc() });
            Assert.That(ZoneAutoPlay.PlayOut(battle), Is.EqualTo(ZoneBattleOutcome.Victory), string.Join("\n", battle.Events));
            Assert.That(battle.FallenHeroes, Is.Empty, "the first fight should be a sure thing");
        }

        [Test]
        public void Winning_ClearsTheGroup_AndTheHeroesComeBack()
        {
            var brannoc = Brannoc();
            var battle = session.StartZoneBattle(skeleton, new[] { brannoc });
            ZoneAutoPlay.PlayOut(battle);
            Assume.That(battle.Outcome, Is.EqualTo(ZoneBattleOutcome.Victory));
            session.FinishZoneBattle();

            Assert.That(session.InBattle, Is.False);
            Assert.That(session.EnemyGroups, Has.No.Member(skeleton));
            Assert.That(session.AreaCleared, Is.True, "it was the last group around town");
            Assert.That(session.Heroes, Has.Member(brannoc));
            Assert.That(brannoc.State, Is.Not.EqualTo(HeroState.InBattle));
            Assert.That(brannoc.Phase, Is.EqualTo(VisitPhase.AfterFight));
        }

        [Test]
        public void Losing_ResetsTheGroup_TheFallenStayDead_AndTheRestHeadHome()
        {
            var brannoc = Brannoc();
            var spare = Ready(session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(2), 1, "spare")));
            int members = skeleton.Members.Count;
            var battle = session.StartZoneBattle(skeleton, new[] { brannoc, spare });
            // Put Brannoc out front with nothing else, and let the camp fall.
            battle.Play(battle.Hand.Single(c => c.Hero == brannoc), BattleTarget.AtSlot(0, ZoneBattle.FrontSlot));
            for (int i = 0; i < 60 && battle.Outcome == ZoneBattleOutcome.Ongoing; i++) battle.Fight();
            Assume.That(battle.Outcome, Is.EqualTo(ZoneBattleOutcome.Defeat));
            bool brannocFell = battle.FallenHeroes.Contains(brannoc);
            session.FinishZoneBattle();

            Assert.That(session.EnemyGroups, Has.Member(skeleton));
            Assert.That(skeleton.Members.Count, Is.EqualTo(members), "a full reset: nothing joins the group on the map");
            Assert.That(spare.State, Is.Not.EqualTo(HeroState.InBattle), "the one never played walked away fine");
            Assert.That(spare.State == HeroState.Leaving || spare.Phase == VisitPhase.AfterFight, Is.True, "and is off home after any needs");
            if (brannocFell)
            {
                Assert.That(session.FallenHeroes, Has.Member(brannoc));
                Assert.That(session.Heroes, Has.No.Member(brannoc));
            }
        }

        [Test]
        public void TheCamp_GrowsWithTheTown()
        {
            int level1 = session.CampHp;
            Set(session, nameof(GameSession.TownLevel), 3);
            Assert.That(session.CampHp, Is.EqualTo(level1 + 2 * session.Content.Rules.CampHpPerTownLevel));
        }
    }
}

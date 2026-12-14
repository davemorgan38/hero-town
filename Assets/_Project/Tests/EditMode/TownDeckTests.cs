using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace HeroTown.Tests
{
    /// <summary>The town deck: the starting collection, town points, guilds and their cards, saved decks, and who comes to town.</summary>
    public class TownDeckTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 4);
            session.HeroArrivalsEnabled = false;
        }

        Building BuildGuild() => session.AddBuilding(Ids.FightersGuild, session.TownMap, new HexCoord(2, -1));

        static BattleCardDef FirstFor(ContentDb content, int guildLevel) =>
            content.TownCards.All.First(c => c.ClassId == GameSession.FirstClassId && c.GuildLevel == guildLevel);

        [Test]
        public void TheTown_StartsWithTenCards_InTheStarterDeck()
        {
            Assert.That(session.SavedDecks.Single().Name, Is.EqualTo(GameSession.StarterDeckName));
            Assert.That(session.TownDeck.Count, Is.EqualTo(GameSession.DeckSize));
            Assert.That(session.Owned("militia"), Is.EqualTo(4));
            Assert.That(session.TownPoints, Is.EqualTo(0));
            Assert.That(session.OwnedCards.All(c => c.GuildLevel == 0), Is.True, "no guild cards until they're bought");
        }

        [Test]
        public void GuildCards_NeedTheGuild_ThenTownPoints()
        {
            var card = FirstFor(content, 1);
            Assert.That(session.BuyProblem(card), Does.Contain("Build the Fighters Guild"));

            BuildGuild();
            Assert.That(session.BuyProblem(card), Does.Contain("town point"));

            session.AddTownPoints(card.Price);
            Assert.That(session.BuyCard(card.Id), Is.Null);
            Assert.That(session.Owned(card.Id), Is.EqualTo(1));
            Assert.That(session.TownPoints, Is.EqualTo(0));
        }

        [Test]
        public void UpgradingTheGuild_UnlocksMoreCards_AndCostsMaterials()
        {
            var guild = BuildGuild();
            var card = FirstFor(content, 2);
            session.AddTownPoints(10);
            Assert.That(session.BuyProblem(card), Does.Contain("level 2"));

            Assert.That(session.UpgradeProblem(guild), Does.StartWith("Needs"));
            foreach (var cost in session.UpgradeCost(guild)) session.TownStock.Add(cost.ItemId, cost.Amount);
            Assert.That(session.UpgradeBuilding(guild), Is.True);
            Assert.That(guild.Level, Is.EqualTo(2));
            Assert.That(session.TownStock.IsEmpty, Is.True, "the upgrade was paid for");
            Assert.That(session.BuyCard(card.Id), Is.Null);
        }

        [Test]
        public void LevellingUp_GivesTownPoints()
        {
            int before = session.TownPoints;
            while (session.TownLevel < 2) session.PostReview(new Review("Ada", 5, "Lovely", 5));
            Assert.That(session.TownPoints, Is.EqualTo(before + content.Rules.TownPointsPerLevel));
        }

        [Test]
        public void ADeck_IsTenCards_TheTownOwns()
        {
            var ids = session.ActiveDeck.CardIds.ToList();
            Assert.That(session.SaveDeck("Short", ids.Take(9)), Does.Contain("10 cards"));
            var fiveMilitia = ids.Where(id => id != "militia").Take(5).Concat(Enumerable.Repeat("militia", 5));
            Assert.That(session.SaveDeck("Greedy", fiveMilitia), Does.Contain("only owns 4"));

            var swapped = ids.ToList();
            swapped.Reverse();
            Assert.That(session.SaveDeck("Mine", swapped), Is.Null);
            Assert.That(session.ActiveDeckName, Is.EqualTo("Mine"), "a saved deck is the one you fight with");
            Assert.That(session.SavedDecks.Count, Is.EqualTo(2));

            Assert.That(session.DeleteDeck("Mine"), Is.True);
            Assert.That(session.ActiveDeckName, Is.EqualTo(GameSession.StarterDeckName));
            Assert.That(session.DeleteDeck(GameSession.StarterDeckName), Is.False, "one deck is always kept");
        }

        [Test]
        public void TheBattle_UsesTheActiveDeck()
        {
            var guild = BuildGuild();
            var card = FirstFor(content, 1);
            session.AddTownPoints(card.Price);
            session.BuyCard(card.Id);
            var ids = session.ActiveDeck.CardIds.Skip(1).Append(card.Id).ToList();
            Assert.That(session.SaveDeck("With guild card", ids), Is.Null);

            var brannoc = session.SpawnHero(Ids.Brannoc);
            typeof(Hero).GetProperty(nameof(Hero.State)).SetValue(brannoc, HeroState.Ready);
            var battle = session.StartZoneBattle(session.EnemyGroups.First(g => g.Map == session.AreaMap), new[] { brannoc });
            var all = battle.Hand.Concat(battle.DrawPile).Where(c => c.Hero == null).Select(c => c.Def.Id).ToList();
            Assert.That(all, Is.EquivalentTo(ids));
        }

        [Test]
        public void TheTutorialSkeleton_DropsTheFightersGuildFlag()
        {
            var brannoc = session.SpawnHero(Ids.Brannoc);
            typeof(Hero).GetProperty(nameof(Hero.State)).SetValue(brannoc, HeroState.Ready);
            var guild = content.Buildings.Get(Ids.FightersGuild);
            Assert.That(guild.Cost.Any(c => c.ItemId == Ids.FightersGuildFlag), Is.True, "the guild needs the flag");
            Assert.That(session.IsUnlocked(guild), Is.False);

            var battle = session.StartZoneBattle(session.EnemyGroups.First(g => g.Map == session.AreaMap), new[] { brannoc });
            Assert.That(ZoneAutoPlay.PlayOut(battle), Is.EqualTo(ZoneBattleOutcome.Victory));
            session.FinishZoneBattle();
            Assert.That(session.TownStock.Has(Ids.FightersGuildFlag, 1), Is.True);
            Assert.That(session.IsDiscovered(Ids.FightersGuildFlag), Is.True, "so the guild shows in the Build menu");
        }

        [Test]
        public void OnlyFighters_Come_UntilOtherGuildsAreBuilt()
        {
            var rng = new System.Random(1);
            for (int i = 0; i < 30; i++)
            {
                var hero = HeroGenerator.Generate(content, rng, 1, "h" + i, classAvailable: session.IsClassAttracted);
                Assert.That(hero.HeroClass, Is.EqualTo("Fighter"));
            }
            BuildGuild();
            Assert.That(session.IsClassAttracted(content.HeroClasses.Get("fighter")), Is.True);
            Assert.That(session.IsClassAttracted(content.HeroClasses.Get("wizard")), Is.False);
        }

        [Test]
        public void HeroStats_ComeFromTheirClass()
        {
            var brannoc = session.SpawnHero(Ids.Brannoc);
            var fighter = content.HeroClasses.Get("fighter");
            var stats = ZoneBattle.HeroStats(brannoc, content);
            Assert.That(stats.Attack, Is.GreaterThanOrEqualTo(fighter.BattleAttack));
            Assert.That(stats.Shield, Is.GreaterThanOrEqualTo(fighter.BattleShield));
            Assert.That(stats.MaxHp, Is.EqualTo(brannoc.Def.MaxHp));
        }

        [Test]
        public void TheTownDeck_SurvivesSavingAndLoading()
        {
            var guild = BuildGuild();
            foreach (var cost in session.UpgradeCost(guild)) session.TownStock.Add(cost.ItemId, cost.Amount);
            session.UpgradeBuilding(guild);
            var card = FirstFor(content, 1);
            session.AddTownPoints(5);
            session.BuyCard(card.Id);
            var ids = session.ActiveDeck.CardIds.Skip(1).Append(card.Id).ToList();
            session.SaveDeck("Saved", ids);

            var data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(session.Capture("test")));
            var warnings = new List<string>();
            var loaded = GameSession.Restore(content, data, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(loaded.TownPoints, Is.EqualTo(session.TownPoints));
            Assert.That(loaded.Owned(card.Id), Is.EqualTo(1));
            Assert.That(loaded.Owned("militia"), Is.EqualTo(4), "the starting cards aren't handed out twice");
            Assert.That(loaded.ActiveDeckName, Is.EqualTo("Saved"));
            Assert.That(loaded.ActiveDeck.CardIds, Is.EqualTo(ids));
            Assert.That(loaded.GuildLevel(GameSession.FirstClassId), Is.EqualTo(2));
        }

        [Test]
        public void SavesFromBeforeTheTownDeck_GetTheStarterCollection()
        {
            var data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(session.Capture("test")));
            data.Version = 1;
            data.OwnedCards.Clear();
            data.Decks.Clear();
            data.ActiveDeck = null;
            var loaded = GameSession.Restore(content, data);
            Assert.That(loaded.TownDeck.Count, Is.EqualTo(GameSession.DeckSize));
            Assert.That(loaded.Owned("militia"), Is.EqualTo(4));
        }
    }
}

using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Plays the whole opening (lemonade -> hero -> skeleton) through the simulation alone.</summary>
    public class OpeningSliceTests
    {
        GameSession session;

        [SetUp]
        public void SetUp() => session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 42);

        void Run(float seconds, float step = 0.1f)
        {
            for (float t = 0; t < seconds; t += step) session.Tick(step);
        }

        EnemyGroup HomeGroup() => session.EnemyGroups.Single(g => g.Map == session.AreaMap);

        void HarvestTimes(string nodeId, int times)
        {
            var node = session.Nodes.First(n => n.Def.Id == nodeId && !session.AreaMap.Get(n.Coord).Fogged);
            for (int i = 0; i < times; i++)
            {
                Assert.That(session.Harvest(node), Is.True, "harvest should start");
                Run(node.Def.HarvestSeconds + 0.1f);
            }
        }

        Hero MakeBrannocReady()
        {
            var hero = session.SpawnHero(Ids.Brannoc);
            session.PlayerInventory.Add(Ids.SugarCane, 2);
            HarvestTimes(Ids.LemonTree, 1);
            HarvestTimes(Ids.OakTree, 3);

            Assert.That(session.CreateBuildingCard(Ids.LemonadeStand), Is.True);
            var standDef = session.BuildingCards.Single();
            var stand = session.PlaceBuildingCard(standDef, session.TownMap, new HexCoord(2, -1));
            Assert.That(stand, Is.Not.Null);

            var recipe = session.Content.Recipes.Get(Ids.LemonadeRecipe);
            Assert.That(session.StartCraft(stand, recipe), Is.True);
            Run(30f);
            return hero;
        }

        [Test]
        public void Harvest_TakesTime_AndIgnoresFoggedNodes()
        {
            var lemon = session.Nodes.First(n => n.Def.Id == Ids.LemonTree);
            Assert.That(session.Harvest(lemon), Is.True);
            Assert.That(session.Harvest(lemon), Is.False, "already gathering from it");
            Assert.That(session.PlayerInventory.Count(Ids.Lemon), Is.EqualTo(0), "not instant");

            Run(lemon.Def.HarvestSeconds * 0.5f);
            Assert.That(session.HarvestProgress, Is.InRange(0.3f, 0.7f));
            Run(lemon.Def.HarvestSeconds * 0.5f + 0.1f);
            Assert.That(session.PlayerInventory.Count(Ids.Lemon), Is.EqualTo(1));
            Assert.That(session.HarvestingNode, Is.Null);

            var hidden = session.Nodes.First(n => session.AreaMap.Get(n.Coord).Fogged);
            Assert.That(session.Harvest(hidden), Is.False);
        }

        [Test]
        public void Harvest_SwitchingNodes_CancelsTheFirst()
        {
            var lemon = session.Nodes.First(n => n.Def.Id == Ids.LemonTree);
            var oak = session.Nodes.First(n => n.Def.Id == Ids.OakTree && !session.AreaMap.Get(n.Coord).Fogged);
            session.Harvest(lemon);
            Run(lemon.Def.HarvestSeconds * 0.5f);
            Assert.That(session.Harvest(oak), Is.True);
            Run(oak.Def.HarvestSeconds + 0.1f);
            Assert.That(session.PlayerInventory.Count(Ids.Lemon), Is.EqualTo(0));
            Assert.That(session.PlayerInventory.Count(Ids.Wood), Is.EqualTo(1));
        }

        [Test]
        public void BuildingCard_RequiresCost_AndPlacesOnlyOnMatchingMap()
        {
            Assert.That(session.CreateBuildingCard(Ids.LemonadeStand), Is.False);
            session.PlayerInventory.Add(Ids.Wood, 3);
            Assert.That(session.CreateBuildingCard(Ids.LemonadeStand), Is.True);
            Assert.That(session.PlayerInventory.Count(Ids.Wood), Is.EqualTo(0));

            var def = session.BuildingCards.Single();
            Assert.That(session.CanPlace(def, session.AreaMap, HexCoord.Zero), Is.False, "town building on factory map");
            Assert.That(session.PlaceBuildingCard(def, session.TownMap, new HexCoord(1, 0)), Is.Not.Null);
            Assert.That(session.BuildingCards, Is.Empty);
        }

        [Test]
        public void Hero_DrinksLemonade_PaysAndBecomesReady()
        {
            var hero = MakeBrannocReady();
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready));
            Assert.That(session.Gold, Is.EqualTo(5));
            Assert.That(hero.Gold, Is.EqualTo(10));
            Assert.That(session.ReadyHeroes, Has.Member(hero));
        }

        [Test]
        public void Battle_TutorialSkeleton_IsWinnableWithoutCards_AndClearsArea()
        {
            var hero = MakeBrannocReady();
            var skeleton = HomeGroup();
            var battle = session.StartBattle(skeleton, new[] { hero });
            Assert.That(battle, Is.Not.Null);
            Assert.That(hero.State, Is.EqualTo(HeroState.InBattle));

            for (int i = 0; i < 20 && battle.Outcome == BattleOutcome.Ongoing; i++) battle.EndRound();
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Victory));

            session.FinishBattle();
            Assert.That(session.AreaCleared, Is.True);
            Assert.That(session.AreaMap.Tiles.Any(t => t.Fogged), Is.False);
            Assert.That(session.Reviews.Count, Is.EqualTo(1), "one review, on the way out, covering the whole visit");
            Assert.That(session.Reviews.All(r => r.Stars == 5), Is.True);
            Assert.That(hero.State, Is.EqualTo(HeroState.Leaving));

            Run(20f);
            Assert.That(session.Heroes, Is.Empty);
            Assert.That(session.DepartedHeroes, Has.Member(hero));
        }

        [Test]
        public void Cards_SpendEnergyAndBoostOwner()
        {
            var hero = MakeBrannocReady();
            var battle = session.StartBattle(HomeGroup(), new[] { hero });
            Assert.That(battle.Hand.Count, Is.EqualTo(Battle.HandSize));

            var strike = battle.Hand.FirstOrDefault(c => c.Def.Effect == CardEffect.BonusDamage);
            Assume.That(strike, Is.Not.Null, "seed 42 should deal a Power Strike");
            Assert.That(battle.Play(strike), Is.True);
            Assert.That(battle.Energy, Is.EqualTo(Battle.StartingEnergy - 1));

            var skeleton = battle.Enemies.Single();
            battle.EndRound();
            Assert.That(skeleton.Hp, Is.EqualTo(skeleton.MaxHp - (2 + 3)));
        }

        [Test]
        public void Defeat_KillsHeroPermanently_AndTheyRiseWithTheEnemy()
        {
            var hero = MakeBrannocReady();
            var group = HomeGroup();
            group.Members.Add(new EnemySpec(session.Content.Enemies.Get(Ids.Skeleton)));
            group.Members.Add(new EnemySpec(session.Content.Enemies.Get(Ids.Skeleton)));
            group.Members.Add(new EnemySpec(session.Content.Enemies.Get(Ids.Skeleton)));

            var battle = session.StartBattle(group, new[] { hero });
            for (int i = 0; i < 50 && battle.Outcome == BattleOutcome.Ongoing; i++) battle.EndRound();
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Defeat));

            session.FinishBattle();
            Assert.That(hero.State, Is.EqualTo(HeroState.Dead));
            Assert.That(session.FallenHeroes, Has.Member(hero));
            Assert.That(group.Members.Count, Is.EqualTo(5));
            Assert.That(group.Members.Last().DisplayName, Is.EqualTo("Risen Brannoc"));
            Assert.That(session.AreaCleared, Is.False);
        }

        [Test]
        public void Building_StopsWhenOutputFull()
        {
            session.PlayerInventory.Add(Ids.Wood, 3);
            session.CreateBuildingCard(Ids.LemonadeStand);
            var stand = session.PlaceBuildingCard(session.BuildingCards.Single(), session.TownMap, new HexCoord(1, 0));
            stand.Output.Add(Ids.Lemonade, 4);
            session.PlayerInventory.Add(Ids.Lemon, 2);
            session.PlayerInventory.Add(Ids.SugarCane, 2);
            var recipe = session.Content.Recipes.Get(Ids.LemonadeRecipe);

            Assert.That(session.StartCraft(stand, recipe), Is.True);
            Run(4f);
            Assert.That(stand.Output.Count(Ids.Lemonade), Is.EqualTo(5));
            Assert.That(session.CanCraft(stand, recipe), Is.False, "output store is full");
        }

        [Test]
        public void Clock_RunsAtOneGameMinutePerSecond_AndPauses()
        {
            int startHour = session.Clock.Hour;
            Run(60f, 1f);
            Assert.That(session.Clock.Hour, Is.EqualTo(startHour + 1));
            session.Clock.Paused = true;
            Run(60f, 1f);
            Assert.That(session.Clock.Hour, Is.EqualTo(startHour + 1));
        }
    }
}

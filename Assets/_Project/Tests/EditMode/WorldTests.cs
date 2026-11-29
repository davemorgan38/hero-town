using System;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>World generation, frontier access, scouting, waves, enemy growth and what heroes want after a fight.</summary>
    public class WorldTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 21);
            session.HeroArrivalsEnabled = false;
        }

        void Run(float seconds, float step = 0.25f)
        {
            for (float t = 0; t < seconds; t += step) session.Tick(step);
        }

        Area Home => session.World.Home;
        Area Frontier() => session.World.Areas.Where(a => a.Ring == 1).OrderBy(a => a.Name).First();

        /// <summary>A hero whose arrival need (a lemonade) is met, so they're ready to fight or scout.</summary>
        Hero ReadyHero(string heroClass = "Fighter", float lootChance = 0f, int hp = 0)
        {
            var heroClassDef = content.HeroClasses.All.First(c => c.Name == heroClass);
            var def = HeroGenerator.Generate(content, new Random(5), 3f, 0, $"test_{heroClass}_{session.Heroes.Count}");
            def.HeroClass = heroClass;
            def.CardIds = heroClassDef.CardIds;
            def.Needs = new[] { NeedType.Thirst };
            def.LootChance = lootChance;
            def.PatienceDrainPerHour = 0f;
            def.Gold = 50; // enough for anything they might want
            if (hp > 0) def.MaxHp = hp;
            var hero = session.SpawnHero(def);
            var stand = session.Buildings.FirstOrDefault(b => b.Def.Id == Ids.LemonadeStand) ?? PlaceTownBuilding(Ids.LemonadeStand, new HexCoord(2, -1));
            stand.Output.Add(Ids.Lemonade, 1);
            for (int i = 0; i < 200 && hero.State != HeroState.Ready; i++) session.Tick(0.25f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready));
            return hero;
        }

        Building PlaceTownBuilding(string id, HexCoord coord)
        {
            session.PlayerInventory.Add(Ids.Wood, 20);
            session.PlayerInventory.Add(Ids.Stone, 20);
            session.PlayerInventory.Add(Ids.Herbs, 2); // discovered, so herb buildings are unlocked
            Assert.That(session.CreateBuildingCard(id), Is.True);
            return session.PlaceBuildingCard(session.BuildingCards.Last(d => d.Id == id), session.TownMap, coord);
        }

        [Test]
        public void World_HasRingsOfAreas_AroundTheTown()
        {
            var world = session.World;
            Assert.That(world.Areas.Count(), Is.EqualTo(37), "three rings around the town");
            Assert.That(Home.Map, Is.EqualTo(session.AreaMap));
            Assert.That(world.Areas.Where(a => a != Home).All(a => !a.Claimed && a.Map.Tiles.All(t => t.Fogged)), Is.True);

            var lair = world.Areas.Single(a => a.Biome == Biome.Necropolis);
            Assert.That(lair.Ring, Is.EqualTo(3), "the Necromancer is always in the outer ring");
            Assert.That(session.GroupsIn(lair).Any(g => g.IsBoss), Is.True);

            double Avg(int ring) => world.Areas.Where(a => a.Ring == ring && a.Biome != Biome.Necropolis)
                .Average(a => session.GroupsIn(a).Sum(g => g.Members.Sum(m => m.MaxHp)));
            Assert.That(Avg(3), Is.GreaterThan(Avg(1)), "further out is more dangerous");
        }

        [Test]
        public void SameSeed_SameWorld_DifferentSeed_DifferentWorld()
        {
            string Describe(GameSession s) => string.Join("|", s.World.Areas.OrderBy(a => a.WorldCoord.Q).ThenBy(a => a.WorldCoord.R).Select(a => $"{a.Name}:{a.Biome}:{a.Map.Radius}"));
            var again = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 21);
            var other = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 22);
            Assert.That(Describe(again), Is.EqualTo(Describe(session)));
            Assert.That(Describe(other), Is.Not.EqualTo(Describe(session)));
        }

        [Test]
        public void Frontier_OpensUp_OnceTheTownAreaIsClaimed()
        {
            var next = Frontier();
            Assert.That(session.CanView(Home), Is.True, "the town is always open");
            Assert.That(session.CanView(next), Is.False);
            session.ClaimArea(Home);
            Assert.That(session.CanView(next), Is.True);
            Assert.That(session.CanScout(next), Is.True);
            Assert.That(session.World.Areas.Where(a => a.Ring == 2).Any(session.CanView), Is.False, "only areas next to yours");
        }

        [Test]
        public void Scouts_AreAwayForAWhile_ThenRevealWhatsThere()
        {
            session.ClaimArea(Home);
            var area = Frontier();
            var hero = ReadyHero();
            Assert.That(session.SendScouts(area, new[] { hero }), Is.True);
            Assert.That(hero.State, Is.EqualTo(HeroState.Scouting));
            Assert.That(session.StartBattle(session.NextGroup(area), new[] { hero }), Is.Null, "can't fight while away");

            Run(session.ScoutHours(area) * 60f + 2f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready), "back and still up for a fight");
            Assert.That(area.ScoutTrips, Is.EqualTo(1));
            Assert.That(area.SizeKnown, Is.True);
            Assert.That(area.Map.Tiles.Count(t => t.Scouted), Is.GreaterThan(0));
        }

        [Test]
        public void BigGroups_FightInWaves()
        {
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            for (int i = 0; i < 4; i++) group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
            var battle = session.StartBattle(group, new[] { ReadyHero() });
            Assert.That(battle.WaveCount, Is.EqualTo(2));
            Assert.That(battle.Enemies.Count, Is.EqualTo(3), "three at a time");
        }

        [Test]
        public void UndeadDestroyed_InALostFight_StayDestroyed()
        {
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
            var battle = session.StartBattle(group, new[] { ReadyHero(hp: 100) });
            for (int i = 0; i < 50 && !battle.DefeatedEnemies.Any() && battle.Outcome == BattleOutcome.Ongoing; i++)
            {
                if (battle.RestPending) battle.AutoRest();
                // Hit only the first skeleton, so one falls well before the other.
                foreach (var card in battle.Hand.Where(c => c.Def.DealsDamage && c.Def.Target == CardTarget.Enemy).ToList())
                    battle.Play(card, battle.Enemies.FirstOrDefault(e => e.Alive));
                if (!battle.DefeatedEnemies.Any()) battle.Fight();
            }
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Ongoing));
            Assert.That(battle.DefeatedEnemies.Count, Is.EqualTo(1));
            battle.Retreat();
            session.FinishBattle();
            Assert.That(group.Members.Count, Is.EqualTo(1), "one of the two skeletons is gone for good");
        }

        [Test]
        public void UndeadAtTheEdge_GrowIfLeftAlone()
        {
            session.ClaimArea(Home);
            var group = session.NextGroup(Frontier());
            int before = group.Members.Count;
            Run(content.Rules.EnemyGrowthHours * 60f + 5f, 1f);
            Assert.That(group.Members.Count, Is.EqualTo(before + 1));
        }

        [Test]
        public void BeatingEveryGroup_ClaimsTheArea()
        {
            session.ClaimArea(Home);
            var area = Frontier();
            foreach (var group in session.GroupsIn(area).ToList())
            {
                group.Members.Clear();
                group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
                var battle = session.StartBattle(group, new[] { ReadyHero(hp: 100) });
                battle.FightOut();
                session.FinishBattle();
            }
            Assert.That(area.Claimed, Is.True);
            Assert.That(area.Map.Tiles.Any(t => t.Fogged), Is.False);
        }

        [Test]
        public void HurtHeroes_BuyAPotion_ThenLeaveAndReview()
        {
            var apothecary = PlaceTownBuilding(Ids.Apothecary, new HexCoord(-2, 1));
            apothecary.Output.Add(Ids.HealingPotion, 1);
            var hero = ReadyHero(hp: 20);
            // A one-hit wonder: it strikes first for 10-14, then falls to the hero's own attack.
            var brute = content.Enemies.Add(new EnemyDef
            {
                Id = "test_brute", Name = "Brute", MaxHp = 1, Speed = 5,
                Moves = new[] { new EnemyMove { Name = "Smash", Kind = EnemyMoveKind.Attack, Amount = 12 } },
            });
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            group.Members.Clear();
            group.Members.Add(new EnemySpec(brute));
            var battle = session.StartBattle(group, new[] { hero });
            battle.CritChance = 0f;
            battle.Fight();
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Victory));
            Assert.That(battle.Heroes[0].Hp, Is.InRange(6, 10), "hurt, well below 60%");
            session.FinishBattle();

            Assert.That(hero.Phase, Is.EqualTo(VisitPhase.AfterFight));
            Assert.That(hero.Needs.Single().Type, Is.EqualTo(NeedType.Healing));
            Assert.That(session.Reviews, Is.Empty, "no review until they leave");

            Run(20f);
            Assert.That(hero.Hp, Is.EqualTo(hero.Def.MaxHp), "the potion healed them");
            Assert.That(hero.State, Is.EqualTo(HeroState.Leaving).Or.EqualTo(HeroState.Gone));
            Assert.That(session.Reviews.Single().HeroName, Is.EqualTo(hero.Name));
        }

        [Test]
        public void Looters_SellTheirLoot_ToTheTown()
        {
            PlaceTownBuilding(Ids.TradingPost, new HexCoord(-2, 1));
            session.AddGold(20);
            var hero = ReadyHero("Rogue", lootChance: 1f, hp: 100);
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            var battle = session.StartBattle(group, new[] { hero });
            battle.FightOut();
            session.FinishBattle();

            Assert.That(hero.Loot.Count(Ids.ScrapIron), Is.EqualTo(1));
            Assert.That(hero.Needs.Single().Type, Is.EqualTo(NeedType.SellLoot));
            int townGold = session.Gold;
            Run(20f);
            Assert.That(session.TownStock.Count(Ids.ScrapIron), Is.EqualTo(1), "the loot is the town's now");
            Assert.That(session.Gold, Is.EqualTo(townGold - 3), "the town paid for it");
            Assert.That(hero.Loot.IsEmpty, Is.True);
        }

        [Test]
        public void AfterFightNeeds_TheTownCantServe_AreSkipped()
        {
            var hero = ReadyHero(lootChance: 1f, hp: 12);
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            var battle = session.StartBattle(group, new[] { hero });
            battle.FightOut();
            session.FinishBattle();
            Assert.That(hero.State, Is.EqualTo(HeroState.Leaving), "no apothecary or trading post: off home");
            Assert.That(session.Reviews.Single().Stars, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void ExhaustedHeroes_GoHomeAlive_WithNoLoot()
        {
            var lastGasp = content.Cards.Add(new CardDef { Id = "test_last_gasp", Name = "Last Gasp", Cost = 0, Text = "-", DamageMin = 1, DamageMax = 1, Lost = true });
            var hero = ReadyHero(lootChance: 1f, hp: 20);
            hero.Def.CardIds = new[] { lastGasp.Id };
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            var battle = session.StartBattle(group, new[] { hero });
            battle.Play(battle.Hand.Single());
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Exhausted));
            session.FinishBattle();

            Assert.That(hero.State, Is.Not.EqualTo(HeroState.Dead));
            Assert.That(hero.Loot.IsEmpty, Is.True, "no loot from a fight they didn't finish");
            Assert.That(session.EnemyGroups, Has.Member(group), "the undead are still there");
            Run(20f);
            Assert.That(session.Reviews.Single().Stars, Is.LessThan(5));
        }

        [Test]
        public void FallenHeroes_LeaveNoReview()
        {
            var group = session.EnemyGroups.Single(g => g.Map == session.AreaMap);
            for (int i = 0; i < 5; i++) group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton), level: 5));
            var battle = session.StartBattle(group, new[] { ReadyHero(hp: 5) });
            battle.FightOut();
            session.FinishBattle();
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Defeat));
            Assert.That(session.Reviews, Is.Empty);
        }
    }
}

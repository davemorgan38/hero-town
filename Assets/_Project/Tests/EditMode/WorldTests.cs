using System.Collections.Generic;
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

        /// <summary>A hero whose arrival need (a lemonade) is met, so they're ready to fight.</summary>
        Hero ReadyHero(string heroClass = "Fighter", float lootChance = 0f, int hp = 0)
        {
            var heroClassDef = content.HeroClasses.All.First(c => c.Name == heroClass);
            var def = HeroGenerator.Generate(content, new Random(5), 1, $"test_{heroClass}_{session.Heroes.Count}");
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
            return session.PlaceBuildingCard(session.BuildingCards.Last(d => d.Id == id), session.Map, coord);
        }

        [Test]
        public void World_HasFiveRingsOfAreas_AroundTheTown()
        {
            var world = session.World;
            Assert.That(world.Areas.Count(), Is.EqualTo(91), "five rings around the town");
            Assert.That(Home.Map, Is.EqualTo(session.Map));
            Assert.That(world.Areas.Where(a => a != Home).All(a => !a.Claimed), Is.True);
            Assert.That(world.Areas.Where(a => a != Home && a != world.StoryArea).All(a => a.Tiles.All(t => t.Fogged)), Is.True, "only the town and The Shanty Fields are in plain sight");

            var lair = world.Areas.Single(a => a.Name == "The Necromancer's Lair");
            Assert.That(lair.Biome, Is.EqualTo(Biome.Volcano));
            Assert.That(lair.Ring, Is.EqualTo(world.Areas.Where(a => a.Biome == Biome.Volcano).Max(a => a.Ring)), "as far out in the Volcano as it goes");
            Assert.That(session.GroupsIn(lair).Any(g => g.IsBoss), Is.True);
        }

        [TestCase(21)] [TestCase(22)] [TestCase(5)] [TestCase(99)] [TestCase(2)] [TestCase(4)] [TestCase(16)] [TestCase(19)]
        public void Biomes_GrowOutwards_AsJoinedUpRegions_EachNextToTheOneBefore(int seed)
        {
            var world = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: seed).World;
            var byCoord = world.Areas.ToDictionary(a => a.WorldCoord);
            Assert.That(world.Areas.Where(a => a.Ring is 1 or 2).All(a => a.Biome == Biome.Meadows), Is.True, "the Meadows are the town and the two rings round it");
            Assert.That(world.Areas.Where(a => a.Ring >= 3).All(a => a.Biome != Biome.Meadows), Is.True);

            bool Touches(Biome biome, Biome other) => world.Areas.Where(a => a.Biome == biome)
                .Any(a => a.WorldCoord.Neighbors().Any(n => byCoord.TryGetValue(n, out var b) && b.Biome == other));
            Assert.That(Touches(Biome.DarkForest, Biome.Meadows), Is.True);
            Assert.That(Touches(Biome.Swamp, Biome.DarkForest), Is.True);
            Assert.That(Touches(Biome.Mountains, Biome.Swamp), Is.True);
            Assert.That(Touches(Biome.Volcano, Biome.Mountains), Is.True);

            int Count(Biome b) => world.Areas.Count(a => a.Biome == b);
            Assert.That(Count(Biome.DarkForest), Is.InRange(15, 21));
            Assert.That(Count(Biome.Volcano), Is.InRange(5, 11));
            Assert.That(Count(Biome.Meadows), Is.EqualTo(18), "rings 1 and 2");

            // Each biome is one region: every area can reach every other of its biome without leaving it.
            foreach (var biome in new[] { Biome.DarkForest, Biome.Swamp, Biome.Mountains, Biome.Volcano })
            {
                var region = world.Areas.Where(a => a.Biome == biome).Select(a => a.WorldCoord).ToHashSet();
                var seen = new HashSet<HexCoord> { region.First() };
                var queue = new Queue<HexCoord>(seen);
                while (queue.Count > 0)
                    foreach (var n in queue.Dequeue().Neighbors().Where(n => region.Contains(n) && seen.Add(n))) queue.Enqueue(n);
                Assert.That(seen.Count, Is.EqualTo(region.Count), $"{biome} is joined up");
            }
        }

        [Test]
        public void TheUndead_GetStronger_BiomeByBiome()
        {
            double Level(Biome biome) => session.World.Areas.Where(a => a.Biome == biome && a.Name != "The Necromancer's Lair")
                .SelectMany(a => session.GroupsIn(a)).SelectMany(g => g.Members).Average(m => m.Level);
            Assert.That(Level(Biome.Meadows), Is.LessThan(Level(Biome.DarkForest)));
            Assert.That(Level(Biome.DarkForest), Is.LessThan(Level(Biome.Swamp)));
            Assert.That(Level(Biome.Swamp), Is.LessThan(Level(Biome.Mountains)));
            Assert.That(Level(Biome.Mountains), Is.LessThan(Level(Biome.Volcano)));
        }

        [Test]
        public void MeadowAreas_HaveTemplates_SoTheyDiffer()
        {
            var meadows = session.World.Areas.Where(a => a.Biome == Biome.Meadows).ToList();
            Assert.That(meadows.All(a => a.Template != null), Is.True);
            Assert.That(meadows.Select(a => a.Template).Distinct().Count(), Is.GreaterThanOrEqualTo(3));
            Assert.That(session.World.StoryArea.Template, Is.EqualTo(WorldGenerator.Quarry));
            foreach (var lake in meadows.Where(a => a.Template == WorldGenerator.Lake))
                Assert.That(lake.Map.Tiles.Count(t => t.Terrain == Terrain.Water), Is.GreaterThanOrEqualTo(2));
            foreach (var quarry in meadows.Where(a => a.Template == WorldGenerator.Quarry))
                Assert.That(session.Nodes.Count(n => quarry.Contains(n.Coord) && n.Def.Id == Ids.StoneOutcrop), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void SameSeed_SameWorld_DifferentSeed_DifferentWorld()
        {
            string Describe(GameSession s) => string.Join("|", s.World.Areas.OrderBy(a => a.WorldCoord.Q).ThenBy(a => a.WorldCoord.R).Select(a => $"{a.Name}:{a.Biome}:{a.SizeName}"));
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
            Assert.That(session.World.IsFrontier(next), Is.True);
            Assert.That(session.World.Areas.Where(a => a.Ring == 2).Any(session.CanView), Is.False, "only areas next to yours");
        }

        [Test]
        public void BigGroups_FightInWaves()
        {
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
            for (int i = 0; i < 4; i++) group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
            var battle = session.StartBattle(group, new[] { ReadyHero() });
            Assert.That(battle.WaveCount, Is.EqualTo(2));
            Assert.That(battle.Enemies.Count, Is.EqualTo(3), "three at a time");
        }

        [Test]
        public void UndeadDestroyed_InALostFight_StayDestroyed()
        {
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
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
            session.SetScouting(area, ScoutStage.Surveyed); // scouts have found every group
            foreach (var group in session.GroupsIn(area).ToList())
            {
                group.Members.Clear();
                group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
                var battle = session.StartBattle(group, new[] { ReadyHero(hp: 100) });
                battle.FightOut();
                session.FinishBattle();
            }
            Assert.That(area.Claimed, Is.True);
            Assert.That(area.Tiles.Any(t => t.Fogged), Is.False);
        }

        [Test]
        public void HurtHeroes_BuyAPotion_ThenLeaveAndReview()
        {
            var apothecary = PlaceTownBuilding(Ids.Apothecary, new HexCoord(-1, -1));
            apothecary.Output.Add(Ids.HealingPotion, 2); // one to carry into the fight, one for afterwards
            var hero = ReadyHero(hp: 20);
            Assert.That(hero.Consumable, Is.EqualTo(Ids.HealingPotion), "ready heroes pick up a potion for the fight");
            // A one-hit wonder: it strikes first for 10-14, then falls to the hero's own attack.
            var brute = content.Enemies.Add(new EnemyDef
            {
                Id = "test_brute", Name = "Brute", MaxHp = 1, Speed = 5,
                Moves = new[] { new EnemyMove { Name = "Smash", Kind = EnemyMoveKind.Attack, Amount = 12 } },
            });
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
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
            PlaceTownBuilding(Ids.TradingPost, new HexCoord(-1, -1));
            session.AddGold(20);
            var hero = ReadyHero("Rogue", lootChance: 1f, hp: 100);
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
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
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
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
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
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
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
            for (int i = 0; i < 5; i++) group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton), level: 5));
            var battle = session.StartBattle(group, new[] { ReadyHero(hp: 5) });
            battle.FightOut();
            session.FinishBattle();
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Defeat));
            Assert.That(session.Reviews, Is.Empty);
        }
    }
}

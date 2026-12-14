using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>
    /// The Meadows' boss (the Barrow Boar) and the lanterns it unlocks: where it hides, how it fights, and the
    /// flint, resin and Chandler that lanterns are made with.
    /// </summary>
    public class BarrowBoarTests
    {
        static void Set<T>(object target, string property, T value) =>
            target.GetType().GetProperty(property).SetValue(target, value);

        static EnemyGroup BoarGroup(GameSession session) =>
            session.EnemyGroups.Single(g => g.Members.Any(m => m.Def.Id == Ids.BarrowBoar));

        static Battle BoarFight(ContentDb content, out CombatUnit boar, int heroes = 3)
        {
            var group = new EnemyGroup("The Barrow Boar", new HexMap("test", 1), HexCoord.Zero);
            group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.BarrowBoar)));
            var rng = new System.Random(5);
            var party = Enumerable.Range(0, heroes).Select(i => new Hero(HeroGenerator.Generate(content, rng, 3, $"boar_test_{i}"), HexCoord.Zero)).ToList();
            var battle = new Battle(group, party, content, rng) { CritChance = 0f, UsesStamina = false };
            boar = battle.Enemies.Single();
            return battle;
        }

        [TestCase(21), TestCase(5), TestCase(99), TestCase(2)]
        public void EveryWorld_HasOneBarrowBoar_OutInTheFarMeadows(int seed)
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed);
            var group = BoarGroup(session);
            var area = session.AreaAt(group.Coord);
            Assert.That(area.Biome, Is.EqualTo(Biome.Meadows));
            Assert.That(area.Ring, Is.EqualTo(2), "never right next to the town");
            Assert.That(area.IsStoryArea, Is.False);
            Assert.That(group.IsBoss, Is.True);
            if (session.GroupsIn(area).Count() > 1) Assert.That(session.NextGroup(area), Is.Not.EqualTo(group), "it's the last to fight there");
        }

        [Test]
        public void TheBoar_StaysHidden_UntilScoutsHaveMappedItsArea()
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 21);
            var boar = BoarGroup(session);
            var area = session.AreaAt(boar.Coord);

            session.SetScouting(area, ScoutStage.Surveyed);
            Assert.That(session.GroupsIn(area).Where(g => g != boar).All(g => g.Spotted), Is.True, "a survey finds the ordinary undead");
            Assert.That(boar.Spotted, Is.False, "but not the boss");
            Assert.That(session.KnownGroupsIn(area), Has.No.Member(boar));
            Assert.That(session.CanFight(boar), Is.False);

            // Even with everything else beaten, a glimpse of "the next group" doesn't give it away.
            foreach (var g in session.GroupsIn(area).Where(g => g != boar).ToList()) session.EnemyGroups.Remove(g);
            session.SetScouting(area, ScoutStage.Surveyed);
            Assert.That(boar.Spotted, Is.False);
            Assert.That(session.HidesBoss(area), Is.True, "the area panel hints that something is still there");

            session.SetScouting(area, ScoutStage.Mapped);
            Assert.That(boar.Spotted && boar.Revealed, Is.True);
            Assert.That(session.KnownGroupsIn(area), Has.Member(boar));
            Assert.That(session.CanFight(boar), Is.True);
        }

        [Test]
        public void ThickHide_TakesTheEdgeOffEveryHit()
        {
            var content = TestContent.Load().Build();
            var battle = BoarFight(content, out var boar);
            for (int round = 0; round < 3 && battle.Outcome == BattleOutcome.Ongoing; round++)
            {
                battle.AutoPlay();
                battle.Fight();
            }
            var hits = battle.Events.Where(e => e.Type == BattleEventType.Hit && e.Target == boar && e.Amount + e.Blocked > 1).ToList();
            Assert.That(hits, Is.Not.Empty);
            Assert.That(hits.All(h => h.Text.Contains("turned by its hide")), Is.True, string.Join("\n", hits.Select(h => h.Text)));
        }

        [Test]
        public void AtHalfHealth_TheBoarCallsInTwoPiglets_Once()
        {
            var content = TestContent.Load().Build();
            var battle = BoarFight(content, out var boar);
            Set(boar, nameof(CombatUnit.Hp), boar.MaxHp / 2 + 1);
            for (int round = 0; round < 4 && battle.Outcome == BattleOutcome.Ongoing; round++)
            {
                battle.AutoPlay();
                battle.Fight();
            }
            int piglets = battle.Enemies.Count(e => e.Enemy.Def.Id == Ids.RottingPiglet);
            Assert.That(piglets, Is.EqualTo(2), string.Join("\n", battle.Log));
            Assert.That(battle.Events.Count(e => e.Type == BattleEventType.Summoned), Is.EqualTo(2), "it only calls for help once");
            Assert.That(content.Enemies.Get(Ids.RottingPiglet).SummonOnly, Is.True, "piglets never turn up in ordinary groups");
        }

        [Test]
        public void TheBoar_TelegraphsItsCharge_ARoundAhead()
        {
            var moves = TestContent.Load().Build().Enemies.Get(Ids.BarrowBoar).Moves;
            int charge = System.Array.FindIndex(moves, m => m.Name == "Charge");
            Assert.That(charge, Is.GreaterThan(0));
            Assert.That(moves[charge - 1].Kind, Is.EqualTo(EnemyMoveKind.Rest), "the round before, it paws the ground");
            Assert.That(moves[charge].Amount, Is.GreaterThan(moves.Where(m => m.Name != "Charge").Max(m => m.Amount) * 2 - 1), "and the charge really hurts");
        }

        [Test]
        public void BeatingTheBoar_UnlocksTheChandler()
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 21);
            session.HeroArrivalsEnabled = false;
            var chandler = session.Content.Buildings.Get(Ids.Chandler);
            foreach (var id in new[] { Ids.Flint, Ids.Resin, Ids.Wood, Ids.Stone }) session.TownStock.Add(id, 1);
            Assert.That(session.IsUnlocked(chandler), Is.False, "every material known, but the boar still lives");

            var boar = BoarGroup(session);
            session.SetScouting(session.AreaAt(boar.Coord), ScoutStage.Mapped);
            var hero = session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(3), 3, "boar_slayer"));
            Set(hero, nameof(Hero.State), HeroState.Ready);
            var battle = session.StartBattle(boar, new[] { hero });
            Assert.That(battle, Is.Not.Null);
            battle.UsesStamina = false;
            Set(battle.Enemies.Single(), nameof(CombatUnit.Hp), 1);
            for (int round = 0; round < 10 && battle.Outcome == BattleOutcome.Ongoing; round++)
            {
                battle.AutoPlay();
                battle.Fight();
            }
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Victory));
            session.FinishBattle();

            Assert.That(session.BeatenBosses, Has.Member(Ids.BarrowBoar));
            Assert.That(session.IsUnlocked(chandler), Is.True);
        }

        [Test]
        public void Lanterns_AreMadeFromFlintResinAndWood()
        {
            var content = TestContent.Load().Build();
            var recipe = content.Recipes.Get(Ids.LanternRecipe);
            Assert.That(recipe.Inputs.Select(i => i.ItemId), Is.EquivalentTo(new[] { Ids.Flint, Ids.Resin, Ids.Wood }));
            Assert.That(recipe.Output.ItemId, Is.EqualTo(Ids.Lantern));
            Assert.That(content.Buildings.Get(Ids.Chandler).AutoRecipeId, Is.EqualTo(Ids.LanternRecipe));
            Assert.That(content.Buildings.Get(Ids.Chandler).UnlockedByBoss, Is.EqualTo(Ids.BarrowBoar));
        }

        [Test]
        public void Woodcutters_SometimesFindResin()
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed: 7);
            session.HeroArrivalsEnabled = false;
            var chop = session.Content.Recipes.Get(Ids.ChopWood);
            Assert.That(chop.Byproduct?.ItemId, Is.EqualTo(Ids.Resin));
            Assert.That(chop.ByproductChance, Is.InRange(0.1f, 0.3f));
            chop.ByproductChance = 1f; // every tree, for the test
            FactoryTests.LayOutFarmstead(session);

            // Next to the Oak Tree at (-1,0), so it's connected.
            var lodge = session.AddBuilding(Ids.Woodcutter, session.Map, new HexCoord(-1, -1));
            Set(session, nameof(GameSession.Workers), 1);
            Assert.That(session.AssignWorker(lodge), Is.True);
            for (float t = 0; t < 30f && lodge.Output.Count(Ids.Wood) == 0; t += 0.1f) session.Tick(0.1f);
            Assert.That(lodge.Output.Count(Ids.Wood), Is.GreaterThan(0));
            Assert.That(lodge.Output.Count(Ids.Resin), Is.EqualTo(lodge.Output.Count(Ids.Wood)));
        }

        [TestCase(21), TestCase(5), TestCase(99)]
        public void EveryWorld_HasALakeInTheMeadows_WithFlintOnItsShore(int seed)
        {
            var session = OpeningScenario.CreateSession(TestContent.Load().Build(), seed);
            var lakes = session.World.Areas.Where(a => a.Biome == Biome.Meadows && a.Template == WorldGenerator.Lake).ToList();
            Assert.That(lakes, Is.Not.Empty);
            foreach (var lake in lakes)
            {
                var flint = session.Nodes.Where(n => lake.Contains(n.Coord) && n.Def.Id == Ids.FlintBed).ToList();
                Assert.That(flint, Is.Not.Empty, lake.Name);
                foreach (var node in flint)
                    Assert.That(node.Coord.Neighbors().Any(c => lake.Map.TryGet(c, out var t) && t.Terrain == Terrain.Water), Is.True, "flint lies on the shore");
            }
        }
    }
}

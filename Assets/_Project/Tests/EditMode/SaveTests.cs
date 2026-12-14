using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace HeroTown.Tests
{
    /// <summary>
    /// Saving and loading: a saved game comes back exactly as it was (saved again, it gives the same file), it keeps
    /// running afterwards, and saves from an older format are refused rather than half-loaded.
    /// </summary>
    public class SaveTests
    {
        ContentDb content;

        static void Set<T>(object target, string property, T value) =>
            target.GetType().GetProperty(property).SetValue(target, value);

        [SetUp]
        public void SetUp() => content = TestContent.Load().Build();

        /// <summary>Through JSON and back, the way the game writes it to disk.</summary>
        static SaveData ThroughJson(SaveData data) => JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));

        string Json(GameSession session) => JsonUtility.ToJson(Stamped(session.Capture("test")));

        static SaveData Stamped(SaveData data)
        {
            data.SavedAt = "now";
            return data;
        }

        GameSession RoundTrip(GameSession session)
        {
            var warnings = new List<string>();
            var loaded = GameSession.Restore(content, ThroughJson(session.Capture("test")), warnings);
            Assert.That(warnings, Is.Empty);
            return loaded;
        }

        /// <summary>A game some way in: areas claimed, buildings up, stock, heroes about, a scout out, the boar beaten.</summary>
        GameSession PlayedGame()
        {
            var session = OpeningScenario.CreateSession(content, seed: 33);
            session.HeroArrivalsEnabled = false;
            session.World.Spotlight = null;
            foreach (var a in session.World.Areas.Where(a => a.Biome == Biome.Town || a.Ring == 1 && a.Biome == Biome.Meadows)) session.ClaimArea(a);
            session.PlayerInventory.Add(Ids.Wood, 30);
            session.PlayerInventory.Add(Ids.Stone, 10);
            session.TownStock.Add(Ids.Berries, 12);
            session.AddGold(55);
            Assert.That(session.CreateBuildingCard(Ids.RangersLodge), Is.True);
            var lodge = session.PlaceBuildingCard(session.BuildingCards.Last(), session.Map, new HexCoord(2, -1));
            Set(session, nameof(GameSession.Workers), 2);
            session.AssignWorker(lodge);
            session.BeatBoss(Ids.BarrowBoar);

            var frontier = session.World.Areas.First(a => session.World.IsFrontier(a) && session.EntryItem(a) == null);
            Assert.That(session.SendScout(frontier), Is.True);

            for (int i = 0; i < 3; i++)
            {
                var hero = session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(i), 2, $"save_hero_{i}"));
                Set(hero, nameof(Hero.State), i == 0 ? HeroState.Ready : HeroState.Waiting);
            }
            session.SpawnHero(Ids.Brannoc);
            for (int i = 0; i < 20; i++) session.Tick(0.5f);
            session.PostReview(new Review("Old Tom", 4, "Nice lemonade.", 2));
            return session;
        }

        [Test]
        public void ANewGame_SavesAndLoads_ToTheSameFile()
        {
            var session = OpeningScenario.CreateSession(content, seed: 5);
            Assert.That(Json(RoundTrip(session)), Is.EqualTo(Json(session)));
        }

        [Test]
        public void AGameWellUnderWay_SavesAndLoads_ToTheSameFile()
        {
            var session = PlayedGame();
            // Heroes walking somewhere are settled on load, so compare once they've all stopped.
            foreach (var hero in session.Heroes) Set(hero, nameof(Hero.State), hero.State == HeroState.Ready ? HeroState.Ready : HeroState.Waiting);
            var loaded = RoundTrip(session);
            Assert.That(Json(loaded), Is.EqualTo(Json(session)));

            Assert.That(loaded.World.Areas.Count(), Is.EqualTo(session.World.Areas.Count()));
            Assert.That(loaded.Buildings.Select(b => b.Def.Id), Is.EqualTo(session.Buildings.Select(b => b.Def.Id)));
            Assert.That(loaded.BeatenBosses, Has.Member(Ids.BarrowBoar));
            Assert.That(loaded.ScoutTrips.Count, Is.EqualTo(1));
            Assert.That(loaded.Heroes.Single(h => h.Def.Id == Ids.Brannoc).Def, Is.SameAs(content.Heroes.Get(Ids.Brannoc)), "content heroes keep their def");
        }

        [Test]
        public void TilesAndThingsOnThem_ComeBackLinkedUp()
        {
            var session = PlayedGame();
            var loaded = RoundTrip(session);
            foreach (var node in loaded.Nodes) Assert.That(node.Map.Get(node.Coord).Node, Is.SameAs(node));
            foreach (var b in loaded.Buildings) Assert.That(b.Map.Get(b.Coord).Building, Is.SameAs(b));
            foreach (var g in loaded.EnemyGroups) Assert.That(g.Map.Get(g.Coord).Enemy, Is.SameAs(g));
            Assert.That(loaded.World.Home.Map, Is.SameAs(loaded.Map));
            Assert.That(loaded.World.Areas.All(a => a.Map == loaded.Map), Is.True, "one map for everything");
            Assert.That(loaded.Map.Tiles.Select(t => (t.Coord, t.Terrain, t.Fogged, t.HasPath)), Is.EquivalentTo(session.Map.Tiles.Select(t => (t.Coord, t.Terrain, t.Fogged, t.HasPath))));
        }

        [Test]
        public void ALoadedGame_KeepsRunning()
        {
            var session = PlayedGame();
            var loaded = RoundTrip(session);
            loaded.HeroArrivalsEnabled = true;
            double start = loaded.Clock.TotalMinutes;
            for (int i = 0; i < 600; i++) loaded.Tick(0.5f);
            Assert.That(loaded.Clock.TotalMinutes, Is.GreaterThan(start));
            Assert.That(loaded.ScoutTrips.Count, Is.EqualTo(0), "the scout came home");

            // Anything new gets an id of its own.
            var node = loaded.AddNode(Ids.OakTree, loaded.Map, new HexCoord(-3, 0));
            var ids = loaded.Nodes.Select(n => n.Id).Concat(loaded.Buildings.Select(b => b.Id)).Concat(loaded.EnemyGroups.Select(g => g.Id)).ToList();
            Assert.That(ids.Count(id => id == node.Id), Is.EqualTo(1));
        }

        [Test]
        public void HeroesOnTheMove_PickUpWhereTheyStood()
        {
            var session = PlayedGame();
            var walker = session.Heroes.First(h => h.Def.Id != Ids.Brannoc);
            Set(walker, nameof(Hero.State), HeroState.WalkingToBuilding);
            Set(walker, nameof(Hero.Position), new HexCoord(0, 1));
            var loaded = RoundTrip(session);
            var back = loaded.Heroes.Single(h => h.Id == walker.Id);
            Assert.That(back.State, Is.EqualTo(HeroState.Waiting), "they'll look for the shop again");
            Assert.That(back.Position, Is.EqualTo(new HexCoord(0, 1)));
            Assert.That(back.Name, Is.EqualTo(walker.Name));
            Assert.That(back.Def.Level, Is.EqualTo(walker.Def.Level));
        }

        [Test]
        public void YouCantSave_MidBattle()
        {
            var session = OpeningScenario.CreateSession(content, seed: 5);
            Assert.That(session.SaveProblem, Is.Null);
            var hero = session.SpawnHero(HeroGenerator.Generate(session.Content, new System.Random(1), 2, "fighter"));
            Set(hero, nameof(Hero.State), HeroState.Ready);
            var group = session.EnemyGroups.First(g => session.SameArea(g.Coord, HexCoord.Zero));
            Assert.That(session.StartBattle(group, new[] { hero }), Is.Not.Null);
            Assert.That(session.SaveProblem, Does.Contain("battle"));
        }

        [Test]
        public void SavesFromOtherVersions_AreRefused()
        {
            var data = OpeningScenario.CreateSession(content, seed: 5).Capture("old");
            data.Version = SaveData.OldestLoadableVersion - 1;
            Assert.That(GameSession.LoadProblem(data), Does.Contain("another version"));
            Assert.That(() => GameSession.Restore(content, data), Throws.InvalidOperationException);
        }

        [Test]
        public void ThingsNoLongerInTheGame_AreSkipped_WithAWarning()
        {
            var data = ThroughJson(PlayedGame().Capture("test"));
            data.PlayerItems.Add(new ItemSave { Id = "unobtainium", Amount = 3 });
            data.Buildings[data.Buildings.Count - 1].Def = "demolished_thing";
            var warnings = new List<string>();
            var loaded = GameSession.Restore(content, data, warnings);
            Assert.That(warnings, Has.Some.Contains("unobtainium").And.Some.Contains("demolished_thing"));
            Assert.That(loaded.PlayerInventory.Count("unobtainium"), Is.EqualTo(0));
            Assert.That(loaded.Buildings.Count, Is.EqualTo(data.Buildings.Count - 1));
        }
    }
}

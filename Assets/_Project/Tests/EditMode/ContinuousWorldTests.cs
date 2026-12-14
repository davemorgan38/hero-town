using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>The one continuous map: areas as equal hexagons that fit together, and building anywhere on your land.</summary>
    public class ContinuousWorldTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 3);
            session.HeroArrivalsEnabled = false;
        }

        [Test]
        public void EveryArea_IsTheSameSize_AndTheyFitTogetherWithNoGaps()
        {
            var areas = session.World.Areas.ToList();
            Assert.That(areas.All(a => a.Tiles.Count() == 37), Is.True);
            Assert.That(session.Map.Count, Is.EqualTo(areas.Count * 37), "no tile is in two areas");
            foreach (var tile in session.Map.Tiles)
                Assert.That(session.AreaAt(tile.Coord).Contains(tile.Coord), Is.True);

            // Areas next to each other on the world map share an edge: some tile of one touches a tile of the other.
            foreach (var area in areas)
                foreach (var next in area.WorldCoord.Neighbors().Select(c => session.World.At(c)).Where(a => a != null))
                    Assert.That(area.Tiles.Any(t => t.Coord.Neighbors().Any(next.Contains)), Is.True, $"{area.Name} touches {next.Name}");
        }

        [Test]
        public void TheTown_IsInTheMiddle_WithItsGateOnTheEdge()
        {
            var home = session.World.Home;
            Assert.That(home.Centre, Is.EqualTo(HexCoord.Zero));
            Assert.That(session.Buildings.Single(b => b.Def.IsTown).Coord, Is.EqualTo(HexCoord.Zero));
            var gate = session.Buildings.Single(b => b.Def.Id == Ids.TownGate);
            Assert.That(gate.Coord.DistanceTo(home.Centre), Is.EqualTo(AreaLayout.Radius));
            Assert.That(session.Map.Get(gate.Coord).Fogged, Is.False, "heroes can come in before the mist lifts");
        }

        [Test]
        public void Buildings_GoAnywhereOnYourLand_ButNotInTheMist()
        {
            var story = session.World.Areas.First(a => a != session.World.Home && a != session.World.StoryArea && a.Ring == 1);
            var stand = content.Buildings.Get(Ids.LemonadeStand);
            var open = story.Tiles.First(t => t.IsEmpty && t.Terrain != Terrain.Water);
            Assert.That(session.CanPlace(stand, session.Map, open.Coord), Is.False, "still shrouded");

            session.ClaimArea(story);
            Assert.That(session.CanPlace(stand, session.Map, open.Coord), Is.True, "a shop can go out in the fields");
            var farm = content.Buildings.Get(Ids.SugarCaneFarm);
            var fertile = session.World.StoryArea.Tiles.First(t => t.Terrain == Terrain.Fertile && t.IsEmpty);
            Assert.That(session.CanPlace(farm, session.Map, fertile.Coord), Is.True, "and a farm in The Shanty Fields, unclaimed but in plain sight");
        }

        [Test]
        public void Heroes_WalkToShopsInOtherAreas()
        {
            session.ClaimArea(session.World.Home);
            var story = session.World.StoryArea;
            session.ClaimArea(story);
            var spot = story.Tiles.Where(t => t.IsEmpty && t.Terrain != Terrain.Water).OrderBy(t => t.Coord.DistanceTo(HexCoord.Zero)).First();
            var stand = session.AddBuilding(Ids.LemonadeStand, session.Map, spot.Coord);
            stand.Output.Add(Ids.Lemonade, 2);

            var hero = session.SpawnHero(Ids.Brannoc);
            Assert.That(hero.Needs.Any(n => !n.Met && n.Type == NeedType.Thirst), Is.True, "Brannoc wants a drink");
            int furthest = 0;
            for (int i = 0; i < 4000 && hero.Needs.Any(n => !n.Met && n.Type == NeedType.Thirst); i++)
            {
                session.Tick(0.1f);
                furthest = System.Math.Max(furthest, hero.Position.DistanceTo(HexCoord.Zero));
            }
            Assert.That(hero.Needs.Where(n => n.Type == NeedType.Thirst).All(n => n.Met), Is.True, $"he got his drink (hero {hero.State} at {hero.Position}, stand at {stand.Coord}, path {string.Join(",", hero.Path)})");
            Assert.That(stand.Output.Count(Ids.Lemonade), Is.EqualTo(1), "bought from the stand in the next area");
            Assert.That(furthest, Is.GreaterThanOrEqualTo(AreaLayout.Radius), "walked to the edge of town to reach it");
        }

        [Test]
        public void TheTown_IsBare_AndTheShantyFieldsNextDoor_HoldWhatYouStartWith()
        {
            var home = session.World.Home;
            var story = session.World.StoryArea;
            Assert.That(session.Nodes.Any(n => home.Contains(n.Coord)), Is.False, "nothing to gather in town");
            Assert.That(home.Tiles.All(t => t.Terrain == Terrain.Grass || t.HasPath || t.Coord == session.TownEntrance), Is.True, "paved over");
            Assert.That(story.WorldCoord.DistanceTo(home.WorldCoord), Is.EqualTo(1));
            Assert.That(home.Tiles.Concat(story.Tiles).Any(t => t.Fogged), Is.False, "both areas in plain sight");
            foreach (var id in new[] { Ids.LemonTree, Ids.OakTree, Ids.BerryBush, Ids.StoneOutcrop })
                Assert.That(session.Nodes.Any(n => n.Def.Id == id && story.Contains(n.Coord)), Is.True, id);
            Assert.That(story.Tiles.Any(t => t.Terrain == Terrain.Fertile), Is.True);
            Assert.That(session.Buildings.Any(b => b.Def.Id == Ids.ShantyCamp && story.Contains(b.Coord)), Is.True);

            var skeleton = session.EnemyGroups.Single(g => home.Contains(g.Coord));
            Assert.That(skeleton.Reward, Is.EqualTo(Ids.FightersGuildFlag));
            Assert.That(skeleton.Coord.DistanceTo(story.Centre), Is.LessThan(session.TownEntrance.DistanceTo(story.Centre) + 1), "on the Shanty Fields side");
        }

        [TestCase(1), TestCase(3), TestCase(8), TestCase(21), TestCase(42)]
        public void TheShantyFields_CanBeWalkedTo_FromTown(int seed)
        {
            var s = OpeningScenario.CreateSession(content, seed);
            var story = s.World.StoryArea;
            bool Open(HexCoord c) => s.Map.TryGet(c, out var t) && t.IsWalkable && !t.Fogged;
            var seen = new System.Collections.Generic.HashSet<HexCoord> { new HexCoord(0, 1) };
            var queue = new System.Collections.Generic.Queue<HexCoord>(seen);
            while (queue.Count > 0)
                foreach (var next in queue.Dequeue().Neighbors())
                    if (Open(next) && seen.Add(next)) queue.Enqueue(next);

            foreach (var node in s.Nodes.Where(n => story.Contains(n.Coord) && n.Def.Id != Ids.StoneOutcrop))
                Assert.That(node.Coord.Neighbors().Any(seen.Contains), Is.True, $"{node.Def.Name} at {node.Coord} can be reached");
            var camp = s.Buildings.Single(b => b.Def.Id == Ids.ShantyCamp);
            Assert.That(camp.Coord.Neighbors().Any(seen.Contains), Is.True, "the camp can be reached");
        }

        [Test]
        public void AreaLayout_PutsNeighboursSevenApart()
        {
            foreach (var dir in HexCoord.Zero.Neighbors())
                Assert.That(AreaLayout.Centre(dir).DistanceTo(HexCoord.Zero), Is.EqualTo(2 * AreaLayout.Radius + 1));
        }
    }
}

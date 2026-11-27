using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    public class HexCoordTests
    {
        [Test]
        public void Neighbors_AreAllDistanceOne()
        {
            var c = new HexCoord(2, -1);
            Assert.That(c.Neighbors().Count(), Is.EqualTo(6));
            Assert.That(c.Neighbors().All(n => n.DistanceTo(c) == 1));
        }

        [Test]
        public void Range_HasExpectedTileCount()
        {
            // 1 + 3r(r+1)
            Assert.That(HexCoord.Range(HexCoord.Zero, 0).Count(), Is.EqualTo(1));
            Assert.That(HexCoord.Range(HexCoord.Zero, 2).Count(), Is.EqualTo(19));
            Assert.That(HexCoord.Range(HexCoord.Zero, 4).Count(), Is.EqualTo(61));
        }

        [Test]
        public void Pathfinder_RoutesAroundBlockedTiles()
        {
            var map = new HexMap("test", MapKind.Town, 3);
            map.Get(new HexCoord(1, 0)).Terrain = Terrain.Water;
            var path = HexPathfinder.FindPath(map, HexCoord.Zero, new HexCoord(2, 0), t => t.IsWalkable);
            Assert.That(path, Is.Not.Null);
            Assert.That(path.Last(), Is.EqualTo(new HexCoord(2, 0)));
            Assert.That(path, Has.No.Member(new HexCoord(1, 0)));
            Assert.That(path.Count, Is.EqualTo(3));
        }
    }

    public class InventoryTests
    {
        [Test]
        public void AddAndRemove_TrackCounts()
        {
            var inv = new Inventory();
            inv.Add("wood", 3);
            Assert.That(inv.Count("wood"), Is.EqualTo(3));
            Assert.That(inv.Remove("wood", 2), Is.True);
            Assert.That(inv.Count("wood"), Is.EqualTo(1));
            Assert.That(inv.Remove("wood", 2), Is.False);
        }

        [Test]
        public void StackLimit_CapsAdds()
        {
            var inv = new Inventory(stackLimit: 5);
            Assert.That(inv.Add("lemonade", 7), Is.EqualTo(5));
            Assert.That(inv.SpaceFor("lemonade"), Is.EqualTo(0));
        }

        [Test]
        public void RemoveAll_IsAllOrNothing()
        {
            var inv = new Inventory();
            inv.Add("lemon", 1);
            var cost = new[] { new ItemAmount("lemon", 1), new ItemAmount("sugar_cane", 1) };
            Assert.That(inv.RemoveAll(cost), Is.False);
            Assert.That(inv.Count("lemon"), Is.EqualTo(1));
        }
    }
}

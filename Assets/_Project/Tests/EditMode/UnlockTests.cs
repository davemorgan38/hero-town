using System;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Buildings stay hidden until you've discovered every material they involve.</summary>
    public class UnlockTests
    {
        ContentDb content;
        GameSession session;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 3);
        }

        BuildingDef Def(string id) => content.Buildings.Get(id);

        [Test]
        public void AtTheStart_OnlyBuildingsUsingWhatYouCanSee_AreUnlocked()
        {
            Assert.That(session.IsUnlocked(Def(Ids.LemonadeStand)), Is.True, "wood and lemons are in sight, sugar cane comes from Brannoc");
            Assert.That(session.IsUnlocked(Def(Ids.LemonPicker)), Is.True);
            Assert.That(session.IsUnlocked(Def(Ids.WorkerHome)), Is.True, "the Shanty Fields quarry is in plain sight from the start");
            Assert.That(session.IsUnlocked(Def(Ids.Apothecary)), Is.False, "nobody has found herbs");
            Assert.That(session.IsUnlocked(Def(Ids.SilverMine)), Is.False);
            Assert.That(session.IsUnlocked(Def(Ids.Town)), Is.False, "the town itself is never in the Build menu");
            Assert.That(session.MissingMaterials(Def(Ids.Apothecary)), Has.Member(Ids.Herbs));
        }

        [Test]
        public void SeeingANode_DiscoversWhatItGives()
        {
            Assert.That(session.IsDiscovered(Ids.Stone), Is.True, "the old quarry in The Shanty Fields is in plain sight");
            // Somewhere out in the mist is something nobody has found yet: claiming its area brings it into view.
            var hidden = session.Nodes.First(n => n.Def.YieldItemId != null && !session.IsDiscovered(n.Def.YieldItemId));
            session.ClaimArea(session.AreaAt(hidden.Coord));
            Assert.That(session.IsDiscovered(hidden.Def.YieldItemId), Is.True);
        }

        [Test]
        public void HavingSomeOnce_DiscoversIt_EvenAfterItsGone()
        {
            Assert.That(session.IsUnlocked(Def(Ids.Apothecary)), Is.False);
            session.PlayerInventory.Add(Ids.Herbs, 1);
            session.PlayerInventory.Remove(Ids.Herbs, 1);
            session.ClaimArea(session.World.Home);
            session.ClaimArea(session.World.StoryArea); // its stone comes from the quarry
            Assert.That(session.IsUnlocked(Def(Ids.Apothecary)), Is.True);
        }

        [Test]
        public void LockedBuildings_CantBeMade()
        {
            session.PlayerInventory.Add(Ids.Wood, 50);
            Assert.That(session.CreateBuildingCard(Ids.SilverMine), Is.False);
        }

        [Test]
        public void HeroesOnlyAskFor_ThingsYouCouldUnlock()
        {
            var pool = HeroGenerator.NeedPool(content, session.IsUnlocked);
            Assert.That(pool, Is.EquivalentTo(new[] { NeedType.Thirst, NeedType.Hunger }), "lemons and berries are in sight, but no herbs for healing");
            Assert.That(pool, Has.No.Member(NeedType.Healing));
        }
    }
}

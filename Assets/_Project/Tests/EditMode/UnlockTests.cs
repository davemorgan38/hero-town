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
            Assert.That(session.IsUnlocked(Def(Ids.WorkerHome)), Is.False, "the stone is still in the mist");
            Assert.That(session.IsUnlocked(Def(Ids.Apothecary)), Is.False, "nobody has found herbs");
            Assert.That(session.IsUnlocked(Def(Ids.SilverMine)), Is.False);
            Assert.That(session.IsUnlocked(Def(Ids.Town)), Is.False, "the town itself is never in the Build menu");
            Assert.That(session.MissingMaterials(Def(Ids.Apothecary)), Has.Member(Ids.Herbs));
        }

        [Test]
        public void SeeingANode_DiscoversWhatItGives()
        {
            session.ClaimArea(session.World.Home);
            Assert.That(session.IsDiscovered(Ids.Stone), Is.False, "no stone around the town itself");
            session.ClaimArea(session.World.StoryArea); // the old quarry in The Shanty Fields comes into view
            Assert.That(session.IsDiscovered(Ids.Stone), Is.True);
            Assert.That(session.IsUnlocked(Def(Ids.WorkerHome)), Is.True);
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
            Assert.That(pool, Is.EquivalentTo(new[] { NeedType.Thirst }), "no berries discovered yet, so nothing to eat");
            session.ClaimArea(session.World.Home); // berry bush comes into view
            Assert.That(HeroGenerator.NeedPool(content, session.IsUnlocked), Is.EquivalentTo(new[] { NeedType.Thirst, NeedType.Hunger }));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Hero equipment: armour and weapon tiers, upgrades heroes hope for, and the potion they carry into battle.</summary>
    public class EquipmentTests
    {
        ContentDb content;
        GameSession session;
        Building stand;
        int fights;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            session = OpeningScenario.CreateSession(content, seed: 21);
            session.HeroArrivalsEnabled = false;
            session.PlayerInventory.Add(Ids.Wood, 20);
            Assert.That(session.CreateBuildingCard(Ids.LemonadeStand), Is.True);
            stand = session.PlaceBuildingCard(session.BuildingCards.Last(), session.Map, new HexCoord(2, -1));
        }

        void Run(float seconds)
        {
            for (float t = 0; t < seconds; t += 0.25f) session.Tick(0.25f);
        }

        /// <summary>A hero who wants a lemonade (on the stand's counter), with the gear and upgrade hopes given.</summary>
        Hero Arrive(int level = 1, int armour = 1, int weapon = 1, string heroClass = "Fighter", params GearSlot[] wants)
        {
            var def = HeroGenerator.Generate(content, new Random(7), 1, $"gear_{session.Heroes.Count}");
            def.Level = level;
            def.HeroClass = heroClass;
            def.Needs = new[] { NeedType.Thirst };
            def.ArmourTier = armour;
            def.WeaponTier = weapon;
            def.GearWants = wants;
            def.Gold = 100;
            def.PatienceDrainPerHour = 0f;
            stand.Output.Add(Ids.Lemonade, 1);
            return session.SpawnHero(def);
        }

        void UntilReady(Hero hero)
        {
            for (int i = 0; i < 400 && hero.State != HeroState.Ready; i++) session.Tick(0.25f);
            Assert.That(hero.State, Is.EqualTo(HeroState.Ready));
        }

        [TestCase(1, 1)] [TestCase(3, 1)] [TestCase(4, 2)] [TestCase(7, 2)] [TestCase(8, 3)]
        [TestCase(12, 3)] [TestCase(13, 4)] [TestCase(17, 4)] [TestCase(18, 5)] [TestCase(20, 5)]
        public void HeroLevels_SetTheBestTierTheyCanUse(int level, int tier) =>
            Assert.That(Gear.MaxTierFor(level), Is.EqualTo(tier));

        [Test]
        public void GearHasNames_ByClassFamily()
        {
            Assert.That(Gear.Name(GearSlot.Weapon, 1, Gear.FamilyFor("Fighter")), Is.EqualTo("Wooden sword"));
            Assert.That(Gear.Name(GearSlot.Weapon, 2, Gear.FamilyFor("Ranger")), Is.EqualTo("Finewood bow"));
            Assert.That(Gear.Name(GearSlot.Weapon, 2, Gear.FamilyFor("Cleric")), Is.EqualTo("Finewood staff"));
            Assert.That(Gear.Name(GearSlot.Armour, 1, WeaponFamily.Blade), Is.EqualTo("Rags"));
        }

        [Test]
        public void NewHeroes_ArriveWithGearForTheirLevel_AndOnlyHopeForWhatTheyCanUse()
        {
            var rng = new Random(3);
            for (int i = 0; i < 300; i++)
            {
                var low = HeroGenerator.Generate(content, rng, 1, "low" + i);
                Assert.That(low.ArmourTier == 1 && low.WeaponTier == 1 && low.GearWants.Length == 0, Is.True, "level 1s have the basics and want nothing");

                var high = HeroGenerator.Generate(content, rng, 6, "high" + i); // levels 8-11: tier III at best
                int max = Gear.MaxTierFor(high.Level);
                Assert.That(high.ArmourTier, Is.InRange(max - 1, max));
                Assert.That(high.WeaponTier, Is.InRange(max - 1, max));
                if (high.GearWants.Contains(GearSlot.Armour)) Assert.That(high.ArmourTier, Is.LessThan(max));
                if (high.GearWants.Contains(GearSlot.Weapon)) Assert.That(high.WeaponTier, Is.LessThan(max));
            }
        }

        [Test]
        public void AMissingUpgrade_DoesntStopThemFighting_ButCostsTheVisit()
        {
            var notices = new List<string>();
            session.EventRaised += e => { if (e.Type == GameEventType.Notice) notices.Add(e.Message); };
            var hero = Arrive(level: 5, wants: GearSlot.Armour);
            UntilReady(hero);
            Assert.That(hero.GearWants.Single().Met, Is.False);
            Assert.That(notices.Any(n => n.Contains("better armour")), Is.True);
            Assert.That(HeroGenerator.VisitReview(hero, new Random(1)).Stars, Is.LessThan(5), "a 2-star mark for the missing armour");
        }

        [Test]
        public void AShopSellingAnUpgrade_ServesItBeforeTheFight()
        {
            content.Items.Add(new ItemDef
            {
                Id = "test_copper_sword", Name = "Copper sword", Category = ItemCategory.Equipment,
                Slot = GearSlot.Weapon, Tier = 2, Family = WeaponFamily.Blade, Price = 12,
            });
            content.Items.Add(new ItemDef
            {
                Id = "test_finewood_bow", Name = "Finewood bow", Category = ItemCategory.Equipment,
                Slot = GearSlot.Weapon, Tier = 2, Family = WeaponFamily.Bow, Price = 12,
            });
            stand.Output.Add("test_finewood_bow", 1);
            stand.Output.Add("test_copper_sword", 1);

            var hero = Arrive(level: 5, wants: GearSlot.Weapon);
            UntilReady(hero);
            Assert.That(hero.WeaponTier, Is.EqualTo(2));
            Assert.That(hero.GearWants.Single().Met, Is.True);
            Assert.That(stand.Output.Count("test_copper_sword"), Is.EqualTo(0), "a Fighter buys the blade...");
            Assert.That(stand.Output.Count("test_finewood_bow"), Is.EqualTo(1), "...not the bow");
            Assert.That(hero.Gold, Is.EqualTo(100 - 12 - content.Items.Get(Ids.Lemonade).Price));
        }

        [Test]
        public void TooGoodAnUpgrade_IsntBought()
        {
            content.Items.Add(new ItemDef
            {
                Id = "test_iron_sword", Name = "Iron sword", Category = ItemCategory.Equipment,
                Slot = GearSlot.Weapon, Tier = 3, Family = WeaponFamily.Blade, Price = 20,
            });
            stand.Output.Add("test_iron_sword", 1);
            var hero = Arrive(level: 5, wants: GearSlot.Weapon); // tier II at best
            UntilReady(hero);
            Assert.That(hero.WeaponTier, Is.EqualTo(1));
            Assert.That(stand.Output.Count("test_iron_sword"), Is.EqualTo(1));
        }

        Battle Fight(Hero hero, int enemyAttack = 0)
        {
            var dummy = content.Enemies.Add(new EnemyDef
            {
                Id = "test_dummy_" + fights++, Name = "Dummy", MaxHp = 999, Speed = 1,
                Moves = new[] { enemyAttack > 0 ? new EnemyMove { Name = "Hit", Kind = EnemyMoveKind.Attack, Amount = enemyAttack } : new EnemyMove { Name = "Rest", Kind = EnemyMoveKind.Rest } },
            });
            var group = session.EnemyGroups.Single(g => session.SameArea(g.Coord, HexCoord.Zero));
            group.Members.Clear();
            group.Members.Add(new EnemySpec(dummy));
            var battle = session.StartBattle(group, new[] { hero });
            battle.CritChance = 0f;
            return battle;
        }

        [Test]
        public void Armour_BlocksEveryRound_AndWeapons_HitHarder()
        {
            var basic = Arrive();
            UntilReady(basic);
            var basicUnit = Fight(basic).Heroes[0];
            Assert.That(basicUnit.ArmourBlock, Is.EqualTo(0), "tier I adds nothing: today's balance is unchanged");
            Assert.That(basicUnit.WeaponBonus, Is.EqualTo(0));
            session.ActiveBattle.Retreat();
            session.FinishBattle();

            var geared = Arrive(level: 10, armour: 3, weapon: 2);
            UntilReady(geared);
            var battle = Fight(geared);
            var unit = battle.Heroes[0];
            Assert.That(unit.ArmourBlock, Is.EqualTo(2 * content.Rules.ArmourBlockPerTier));
            Assert.That(unit.Block, Is.EqualTo(unit.ArmourBlock), "block from armour at the start of the round");
            Assert.That(unit.WeaponBonus, Is.EqualTo(content.Rules.WeaponDamagePerTier));
            battle.Fight();
            Assert.That(unit.Block, Is.EqualTo(unit.ArmourBlock), "and again next round");
        }

        [Test]
        public void ReadyHeroes_BuyAPotion_AndDrinkItOnceInBattle()
        {
            var apothecary = session.AddBuilding(Ids.Apothecary, session.Map, new HexCoord(-1, -1));
            apothecary.Output.Add(Ids.HealingPotion, 1);
            var hero = Arrive();
            UntilReady(hero);
            Assert.That(hero.Consumable, Is.EqualTo(Ids.HealingPotion));
            Assert.That(apothecary.Output.Count(Ids.HealingPotion), Is.EqualTo(0));

            var battle = Fight(hero, enemyAttack: 6);
            var unit = battle.Heroes[0];
            Assert.That(battle.CanUsePotion(unit), Is.False, "no use at full health");
            battle.Fight();
            int hurt = unit.Hp;
            Assert.That(hurt, Is.LessThan(unit.MaxHp));
            Assert.That(battle.UsePotion(unit), Is.True);
            Assert.That(unit.Hp, Is.EqualTo(Math.Min(unit.MaxHp, hurt + content.Rules.PotionHeal)));
            Assert.That(battle.CanUsePotion(unit), Is.False, "once per fight");
            battle.Retreat();
            session.FinishBattle();
            Assert.That(hero.Consumable, Is.Null, "drunk, so it's gone");
        }

        [Test]
        public void AnUndrunkPotion_IsKeptForTheNextFight()
        {
            var apothecary = session.AddBuilding(Ids.Apothecary, session.Map, new HexCoord(-1, -1));
            apothecary.Output.Add(Ids.HealingPotion, 1);
            var hero = Arrive();
            UntilReady(hero);
            Fight(hero).Retreat();
            session.FinishBattle();
            Assert.That(hero.Consumable, Is.EqualTo(Ids.HealingPotion));
        }
    }
}

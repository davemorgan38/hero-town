using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>Species: which can visit (and how the rest unlock), and the twist each puts on a class's signature card.</summary>
    public class SpeciesTests
    {
        ContentDb content;
        CardDef signature;
        CardDef filler;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            content.PlayerCardIds = Array.Empty<string>();
            signature = Card("signature", min: 5, max: 5, lost: true, isSignature: true);
            filler = Card("default_filler", cost: 0);
        }

        // ---------- helpers ----------

        CardDef Card(string id, int cost = 1, int min = 0, int max = 0, bool lost = false, bool isSignature = false, CardTarget target = CardTarget.Enemy)
        {
            var card = new CardDef
            {
                Id = "test_" + id, Name = id, Cost = cost, Text = id, DamageMin = min, DamageMax = max, DamageType = DamageType.Slash,
                Lost = lost, Signature = isSignature, Target = target,
            };
            content.Cards.Add(card);
            return card;
        }

        EnemyDef Enemy(string id, int hp = 30, int speed = 2, int attack = 0)
        {
            var move = attack > 0
                ? new EnemyMove { Name = "Attack", Kind = EnemyMoveKind.Attack, Amount = attack }
                : new EnemyMove { Name = "Rest", Kind = EnemyMoveKind.Rest };
            var def = new EnemyDef { Id = "test_" + id, Name = id, MaxHp = hp, Speed = speed, Moves = new[] { move } };
            content.Enemies.Add(def);
            return def;
        }

        Hero MakeHero(string species, string name = "Tester", int hp = 30, int attack = 0, int speed = 2, CombatRow row = CombatRow.Front, params string[] cards)
        {
            var def = new HeroDef
            {
                Id = name, Name = name, Species = species, HeroClass = "Fighter", MaxHp = hp, Attack = attack, Speed = speed, PreferredRow = row,
                CardIds = cards.Length > 0 ? cards : new[] { signature.Id, filler.Id, filler.Id },
            };
            return new Hero(def, HexCoord.Zero);
        }

        Battle Fight(IEnumerable<Hero> heroes, params EnemyDef[] enemies)
        {
            var group = new EnemyGroup("Test Group", new HexMap("Test", MapKind.Area, 1), HexCoord.Zero);
            foreach (var e in enemies) group.Members.Add(new EnemySpec(e));
            return new Battle(group, heroes, content, new Random(1)) { CritChance = 0f, UsesStamina = false };
        }

        CardInstance Signature(Battle battle) => battle.Hand.First(c => c.Def == signature);

        // ---------- content ----------

        [Test]
        public void EveryClass_HasOneSignatureCard_AndEverySpecies_HasATwist()
        {
            foreach (var heroClass in content.HeroClasses.All)
            {
                var signatures = heroClass.CardIds.Select(content.Cards.Get).Where(c => c.Signature).ToList();
                Assert.That(signatures.Count, Is.EqualTo(1), heroClass.Name);
                Assert.That(signatures[0].Lost, Is.True, $"{heroClass.Name}'s signature is a one-shot card");
            }
            Assert.That(content.Species.All.Count, Is.EqualTo(12));
            foreach (var species in content.Species.All)
                Assert.That(species.Twist, Is.Not.EqualTo(SpeciesTwist.None), species.Name);
        }

        [Test]
        public void AtFirst_OnlyHumansDwarvesAndHalflingsVisit()
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++)
                seen.Add(HeroGenerator.Generate(content, new Random(seed), 1, "h" + seed).Species);
            Assert.That(seen, Is.EquivalentTo(new[] { "Human", "Dwarf", "Halfling" }));
        }

        // ---------- unlocks ----------

        [Test]
        public void AGoodRating_WithAFewReviews_BringsNewSpecies()
        {
            var session = OpeningScenario.CreateSession(content);
            var elf = content.SpeciesNamed("Elf");
            var tiefling = content.SpeciesNamed("Tiefling");
            session.PostReview(new Review("A", 5, "Great"));
            session.PostReview(new Review("B", 5, "Great"));
            Assert.That(session.IsSpeciesUnlocked(elf), Is.False, "two reviews isn't enough to go on");
            session.PostReview(new Review("C", 2, "Meh"));
            Assert.That(session.IsSpeciesUnlocked(elf), Is.True, "4 stars average over 3 reviews");
            Assert.That(session.IsSpeciesUnlocked(tiefling), Is.True);
            Assert.That(session.IsSpeciesUnlocked(content.SpeciesNamed("Sylvan")), Is.False, "the Forest hasn't been visited");
        }

        [Test]
        public void VisitingABiome_ForTheFirstTime_BringsItsSpecies()
        {
            var session = OpeningScenario.CreateSession(content);
            // An ungated biome: looking into the Dark Forest without lanterns doesn't count (see DarkForestGateTests).
            var mountains = session.World.Areas.First(a => a.Biome == Biome.Mountains);
            var minotaur = content.SpeciesNamed("Minotaur");
            Assert.That(session.IsSpeciesUnlocked(minotaur), Is.False);
            var events = new List<GameEvent>();
            session.EventRaised += events.Add;
            session.VisitArea(mountains);
            session.VisitArea(mountains);
            Assert.That(session.IsSpeciesUnlocked(minotaur), Is.True);
            Assert.That(events.Count(e => e.Type == GameEventType.SpeciesUnlocked && e.Subject == minotaur), Is.EqualTo(1), "only the first visit");
            Assert.That(session.UnlockedSpecies.Select(s => s.Name), Has.Member("Minotaur"));
        }

        // ---------- twists ----------

        [Test]
        public void Human_SignatureComesBackTheFirstTime()
        {
            var battle = Fight(new[] { MakeHero("Human") }, Enemy("dummy"));
            battle.UsesStamina = true;
            Assert.That(battle.Play(Signature(battle)), Is.True);
            Assert.That(battle.LostCount, Is.EqualTo(0), "back on the discard pile instead");
            Assert.That(battle.CardsLeft(battle.Heroes[0]), Is.EqualTo(3), "the signature and two fillers");
        }

        [Test]
        public void Dwarf_GivesEveryoneBlock()
        {
            var battle = Fight(new[] { MakeHero("Dwarf"), MakeHero("Human", "Friend", cards: Card("filler").Id) }, Enemy("dummy"));
            battle.Play(Signature(battle));
            Assert.That(battle.Heroes.Select(h => h.Block), Is.EqualTo(new[] { 4, 4 }));
        }

        [Test]
        public void Halfling_CostsNothing_AndAlwaysCrits()
        {
            var battle = Fight(new[] { MakeHero("Halfling") }, Enemy("dummy"));
            var card = Signature(battle);
            Assert.That(battle.CostOf(card), Is.EqualTo(0));
            int energy = battle.Energy;
            battle.Play(card);
            Assert.That(battle.Energy, Is.EqualTo(energy));
            Assert.That(battle.Enemies[0].Hp, Is.EqualTo(20), "5 damage, doubled");
        }

        [Test]
        public void Elf_BringsCardsBackFromTheDiscardPile()
        {
            var filler = Card("cheap", cost: 0);
            var battle = Fight(new[] { MakeHero("Elf", cards: new[] { signature.Id, filler.Id, filler.Id, filler.Id }) }, Enemy("dummy"));
            foreach (var c in battle.Hand.Where(c => c.Def == filler).ToList()) battle.Play(c);
            Assert.That(battle.Hand.Count, Is.EqualTo(1));
            battle.Play(Signature(battle));
            Assert.That(battle.Hand.Count(c => c.Def == filler), Is.EqualTo(2));
        }

        [Test]
        public void Gnome_PutsACopyWithoutTheTwist_IntoTheHand()
        {
            var battle = Fight(new[] { MakeHero("Gnome") }, Enemy("dummy"));
            battle.UsesStamina = true;
            battle.Play(Signature(battle));
            var copy = battle.Hand.SingleOrDefault(c => c.Def == signature);
            Assert.That(copy, Is.Not.Null, "the copy goes straight into the hand");
            Assert.That(copy.IsCopy, Is.True);
            Assert.That(battle.TwistOf(copy), Is.Null);
            Assert.That(battle.Play(copy), Is.True);
            Assert.That(battle.LostCount, Is.EqualTo(2), "both used up; no copy of the copy");
        }

        [Test]
        public void Tiefling_BurnsEveryEnemy_AndMakesThemVulnerable()
        {
            var battle = Fight(new[] { MakeHero("Tiefling") }, Enemy("a"), Enemy("b"));
            battle.Play(Signature(battle), battle.Enemies[0]);
            var other = battle.Enemies[1];
            Assert.That(other.Hp, Is.EqualTo(30 - 3), "3 Fire to an enemy the card didn't hit");
            Assert.That(other.StatusOf(StatusType.Vulnerable), Is.GreaterThan(0));
        }

        [Test]
        public void Catfolk_StrikesFirst_FromTheBackRow()
        {
            var hero = MakeHero("Catfolk", attack: 1, speed: 1, row: CombatRow.Back);
            var battle = Fight(new[] { hero }, Enemy("fast", speed: 9));
            battle.Play(Signature(battle));
            int before = battle.Events.Count;
            battle.Fight();
            var firstHit = battle.Events.Skip(before).First(e => e.Type == BattleEventType.Hit);
            Assert.That(firstHit.Source, Is.EqualTo(battle.Heroes[0]), "before the much faster enemy");
            Assert.That(firstHit.Amount, Is.InRange(6, 7), "own attack 1-2, +5");
        }

        [Test]
        public void Sylvan_DrawsEveryAttack()
        {
            var front = MakeHero("Human", "Front", cards: Card("filler").Id);
            var sylvan = MakeHero("Sylvan", "Oak", row: CombatRow.Back);
            var battle = Fight(new[] { front, sylvan }, Enemy("brute", attack: 3));
            Assert.That(battle.IntentOf(battle.Enemies[0]).Target, Is.EqualTo(battle.Heroes[0]));
            battle.Play(Signature(battle));
            Assert.That(battle.IntentOf(battle.Enemies[0]).Target, Is.EqualTo(battle.Heroes[1]));
            Assert.That(battle.Heroes.Select(h => h.Block), Is.EqualTo(new[] { 5, 5 }));
        }

        [Test]
        public void Lizardfolk_HealsTheParty_OverThreeRounds()
        {
            var battle = Fight(new[] { MakeHero("Lizardfolk", cards: new[] { signature.Id, signature.Id, signature.Id, signature.Id }) }, Enemy("dummy", hp: 999));
            var hero = battle.Heroes[0];
            typeof(CombatUnit).GetProperty(nameof(CombatUnit.Hp)).SetValue(hero, 10);
            battle.Play(Signature(battle));
            for (int i = 0; i < 4; i++) battle.Fight();
            Assert.That(hero.Hp, Is.EqualTo(16), "2 a round for 3 rounds");
        }

        [Test]
        public void Minotaur_StunsUpToTwoEnemies()
        {
            var battle = Fight(new[] { MakeHero("Minotaur") }, Enemy("a"), Enemy("b"), Enemy("c"));
            battle.Play(Signature(battle));
            Assert.That(battle.Enemies.Count(e => e.StatusOf(StatusType.Stun) > 0), Is.EqualTo(2));
        }

        [Test]
        public void Stoneborn_KeepsEveryoneStandingThisRound()
        {
            var battle = Fight(new[] { MakeHero("Stoneborn", hp: 10) }, Enemy("brute", attack: 50));
            battle.Play(Signature(battle));
            battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.EqualTo(1));
            Assert.That(battle.Unyielding, Is.False, "only for the one round");
        }

        [Test]
        public void Revenant_ShrugsOffOneKillingBlow()
        {
            var battle = Fight(new[] { MakeHero("Revenant", hp: 10, cards: new[] { signature.Id, Card("filler").Id }) }, Enemy("brute", hp: 999, attack: 50));
            battle.Play(Signature(battle));
            battle.Fight();
            var hero = battle.Heroes[0];
            Assert.That(hero.Hp, Is.EqualTo(1));
            Assert.That(hero.Deathless, Is.False);
            battle.Fight();
            Assert.That(hero.Alive, Is.False, "only once");
        }

        [Test]
        public void ACopiedOrForeignSignature_HasNoTwist_AndOrdinaryCardsNeverDo()
        {
            var plain = Card("plain", min: 1, max: 1);
            var battle = Fight(new[] { MakeHero("Dwarf", cards: new[] { signature.Id, plain.Id }) }, Enemy("dummy"));
            Assert.That(battle.TwistOf(Signature(battle))?.Name, Is.EqualTo("Dwarf"));
            Assert.That(battle.TwistOf(battle.Hand.First(c => c.Def == plain)), Is.Null);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>
    /// The battle rules (damage types, traits, statuses, intents, speed) checked with made-up cards and enemies,
    /// plus balance checks on the real content: cards should decide fights.
    /// </summary>
    public class CombatTests
    {
        ContentDb content;

        [SetUp]
        public void SetUp()
        {
            content = TestContent.Load().Build();
            content.PlayerCardIds = Array.Empty<string>(); // no Punch: keeps the hands predictable
        }

        // ---------- helpers ----------

        CardDef Card(string id, int min = 0, int max = 0, DamageType type = DamageType.Slash, int cost = 1,
            StatusType status = StatusType.None, int statusAmount = 0, int block = 0, CardTarget target = CardTarget.Enemy)
        {
            var card = new CardDef
            {
                Id = "test_" + id, Name = id, Cost = cost, Text = id, DamageMin = min, DamageMax = max, DamageType = type,
                Status = status, StatusAmount = statusAmount, Block = block, Target = target,
            };
            content.Cards.Add(card);
            return card;
        }

        EnemyDef Enemy(string id, int hp = 30, int speed = 2, params EnemyMove[] moves)
        {
            var def = new EnemyDef { Id = "test_" + id, Name = id, MaxHp = hp, Speed = speed, Moves = moves.Length > 0 ? moves : new[] { Rest() } };
            content.Enemies.Add(def);
            return def;
        }

        static EnemyMove Attack(int amount, MoveTarget target = MoveTarget.Front) => new EnemyMove { Name = "Attack", Kind = EnemyMoveKind.Attack, Amount = amount, Target = target };
        static EnemyMove Rest() => new EnemyMove { Name = "Rest", Kind = EnemyMoveKind.Rest };

        Hero MakeHero(string name = "Tester", int hp = 30, int attack = 0, int speed = 2, params string[] cards)
        {
            var def = new HeroDef { Id = name, Name = name, HeroClass = "Fighter", MaxHp = hp, Attack = attack, Speed = speed, CardIds = cards };
            return new Hero(def, HexCoord.Zero);
        }

        Battle Fight(IEnumerable<Hero> heroes, params EnemyDef[] enemies)
        {
            var group = new EnemyGroup("Test Group", new HexMap("Test", MapKind.Area, 1), HexCoord.Zero);
            foreach (var e in enemies) group.Members.Add(new EnemySpec(e));
            return new Battle(group, heroes, content, new Random(1)) { CritChance = 0f, UsesStamina = false };
        }

        static CardInstance InHand(Battle battle, CardDef def) => battle.Hand.First(c => c.Def == def);

        // ---------- damage types and traits ----------

        [Test]
        public void Resistances_HalveDamage_AndWeaknesses_AddHalfAgain()
        {
            var slash = Card("slash", 4, 4, DamageType.Slash);
            var blunt = Card("blunt", 4, 4, DamageType.Blunt);
            var bones = Enemy("bones");
            bones.DamageTaken[DamageType.Slash] = 0.5f;
            bones.DamageTaken[DamageType.Blunt] = 1.5f;
            var battle = Fight(new[] { MakeHero(cards: new[] { slash.Id, blunt.Id }) }, bones);
            var enemy = battle.Enemies.Single();

            battle.Play(InHand(battle, slash), enemy);
            Assert.That(enemy.Hp, Is.EqualTo(30 - 2));
            battle.Play(InHand(battle, blunt), enemy);
            Assert.That(enemy.Hp, Is.EqualTo(30 - 2 - 6));
            var hits = battle.Events.Where(e => e.Type == BattleEventType.Hit).ToList();
            Assert.That(hits.Select(h => h.Effectiveness), Is.EqualTo(new[] { Effectiveness.Resisted, Effectiveness.Effective }));
        }

        [Test]
        public void GhostlyEnemies_DodgePhysicalHits_ButNotMagic()
        {
            var sword = Card("sword", 5, 5, DamageType.Slash);
            var bolt = Card("bolt", 5, 5, DamageType.Magic);
            var ghost = Enemy("ghost");
            ghost.DodgeChance = 1f;
            var battle = Fight(new[] { MakeHero(cards: new[] { sword.Id, bolt.Id }) }, ghost);
            var enemy = battle.Enemies.Single();

            battle.Play(InHand(battle, sword), enemy);
            Assert.That(enemy.Hp, Is.EqualTo(30));
            Assert.That(battle.Events.Last().Type, Is.EqualTo(BattleEventType.Dodged));
            battle.Play(InHand(battle, bolt), enemy);
            Assert.That(enemy.Hp, Is.EqualTo(25));
        }

        [Test]
        public void Regeneration_IsStoppedByHolyDamage()
        {
            var sword = Card("sword", 5, 5, DamageType.Slash, cost: 0);
            var smite = Card("smite", 5, 5, DamageType.Holy, cost: 0);
            var zombie = Enemy("zombie");
            zombie.Regen = 3;
            zombie.RegenStoppedBy = new[] { DamageType.Holy };
            var battle = Fight(new[] { MakeHero(cards: new[] { sword.Id, smite.Id }) }, zombie);
            var enemy = battle.Enemies.Single();

            battle.Play(InHand(battle, sword), enemy);
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(30 - 5 + 3), "regenerated after a sword cut");

            battle.Play(InHand(battle, smite), enemy);
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(30 - 5 + 3 - 5), "holy wounds don't close");
        }

        [Test]
        public void Immunity_DoesNothing_ButStillCountsAsAHit()
        {
            var bolt = Card("bolt", 5, 5, DamageType.Magic);
            var golem = Enemy("golem");
            golem.DamageTaken[DamageType.Magic] = 0f;
            var battle = Fight(new[] { MakeHero(cards: new[] { bolt.Id }) }, golem);
            battle.Play(InHand(battle, bolt));
            Assert.That(battle.Enemies.Single().Hp, Is.EqualTo(30));
            Assert.That(battle.Events.Last().Effectiveness, Is.EqualTo(Effectiveness.Immune));
        }

        // ---------- statuses ----------

        [Test]
        public void Stun_SkipsTheEnemysNextTurn()
        {
            var bash = Card("bash", status: StatusType.Stun, statusAmount: 1);
            var brute = Enemy("brute", moves: Attack(10));
            var hero = MakeHero(hp: 30, cards: new[] { bash.Id });
            var battle = Fight(new[] { hero }, brute);

            battle.Play(InHand(battle, bash));
            Assert.That(battle.IncomingDamage(battle.Heroes[0]), Is.EqualTo(0), "a stunned enemy threatens nothing");
            battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.EqualTo(30));
            Assert.That(battle.Events.Any(e => e.Type == BattleEventType.Stunned), Is.True);
            Assert.That(battle.Enemies.Single().StatusOf(StatusType.Stun), Is.EqualTo(0));

            battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.LessThan(30), "back to hitting next round");
        }

        [Test]
        public void Vulnerable_TakesHalfAgain_AndWearsOff()
        {
            var expose = Card("expose", status: StatusType.Vulnerable, statusAmount: 1, cost: 0);
            var hit = Card("hit", 4, 4, cost: 0);
            var dummy = Enemy("dummy");
            var battle = Fight(new[] { MakeHero(cards: new[] { expose.Id, hit.Id }) }, dummy);
            var enemy = battle.Enemies.Single();

            battle.Play(InHand(battle, expose));
            battle.Play(InHand(battle, hit));
            Assert.That(enemy.Hp, Is.EqualTo(30 - 6));
            battle.Fight();
            Assert.That(enemy.StatusOf(StatusType.Vulnerable), Is.EqualTo(0));
        }

        [Test]
        public void Bleed_HurtsAtTheEndOfEachRound_OneLessEachTime()
        {
            var cut = Card("cut", status: StatusType.Bleed, statusAmount: 3);
            var dummy = Enemy("dummy");
            var battle = Fight(new[] { MakeHero(cards: new[] { cut.Id }) }, dummy);
            var enemy = battle.Enemies.Single();

            battle.Play(InHand(battle, cut));
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(27));
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(25));
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(24));
            battle.Fight();
            Assert.That(enemy.Hp, Is.EqualTo(24), "all bled out");
        }

        // ---------- intents, block, speed ----------

        [Test]
        public void Enemies_ShowTheirNextMove_AndFollowTheirRoutine()
        {
            var brute = Enemy("brute", moves: new[] { Attack(5), new EnemyMove { Name = "Guard", Kind = EnemyMoveKind.Guard, Amount = 6 } });
            var hero = MakeHero("Brannoc", cards: Array.Empty<string>());
            var battle = Fight(new[] { hero }, brute);
            var enemy = battle.Enemies.Single();

            // It starts at a random point in its routine; line it up on the attack.
            if (battle.IntentOf(enemy).Kind != EnemyMoveKind.Attack) battle.Fight();
            var intent = battle.IntentOf(enemy);
            Assert.That(intent.Kind, Is.EqualTo(EnemyMoveKind.Attack));
            Assert.That(intent.Target, Is.SameAs(battle.Heroes[0]));
            Assert.That(intent.Min, Is.EqualTo(4));
            Assert.That(intent.Max, Is.EqualTo(6));

            int before = battle.Heroes[0].Hp;
            battle.Fight();
            Assert.That(before - battle.Heroes[0].Hp, Is.InRange(4, 6), "did what it said");
            Assert.That(battle.IntentOf(enemy).Kind, Is.EqualTo(EnemyMoveKind.Guard));
            battle.Fight();
            Assert.That(enemy.Block, Is.EqualTo(6), "guard holds until its next turn");
        }

        [Test]
        public void Block_SoaksUpDamage_AndClearsAtTheEndOfTheRound()
        {
            var shield = Card("shield", block: 5);
            var brute = Enemy("brute", moves: Attack(5));
            var battle = Fight(new[] { MakeHero(hp: 30, cards: new[] { shield.Id }) }, brute);
            int incoming = battle.IntentOf(battle.Enemies.Single()).Max;

            battle.Play(InHand(battle, shield));
            Assert.That(battle.Heroes[0].Block, Is.EqualTo(5));
            battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.GreaterThanOrEqualTo(30 - Math.Max(0, incoming - 5)), "the first 5 were blocked");
            Assert.That(battle.Heroes[0].Block, Is.EqualTo(0));
        }

        [Test]
        public void ProtectedHeroes_AreKnockedDown_ButNeverFall()
        {
            var brute = Enemy("brute", moves: Attack(50));
            var battle = Fight(new[] { MakeHero(hp: 10, cards: Array.Empty<string>()) }, brute);
            battle.HeroesCannotFall = true;
            for (int i = 0; i < 5; i++) battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.EqualTo(1));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Ongoing));
        }

        [Test]
        public void FasterUnits_ActFirst()
        {
            var quick = Enemy("quick", hp: 30, speed: 5, moves: Attack(3));
            var hero = MakeHero(attack: 2, speed: 1, cards: Array.Empty<string>());
            var battle = Fight(new[] { hero }, quick);
            battle.Fight();
            var firstHit = battle.Events.First(e => e.Type == BattleEventType.Hit);
            Assert.That(firstHit.Source.IsHero, Is.False, "the quick enemy struck first");
        }

        [Test]
        public void Summoners_RaiseMoreUndead_WhoDontCountAsTheGroupsLoot()
        {
            var minion = Enemy("minion", hp: 3);
            var caller = Enemy("caller", moves: new EnemyMove { Name = "Raise", Kind = EnemyMoveKind.Summon, SummonId = minion.Id });
            var nuke = Card("nuke", 50, 50, DamageType.Magic, cost: 0, target: CardTarget.AllEnemies);
            var battle = Fight(new[] { MakeHero(cards: new[] { nuke.Id }) }, caller);
            battle.Fight();
            Assert.That(battle.Enemies.Count, Is.EqualTo(2));
            Assert.That(battle.Events.Any(e => e.Type == BattleEventType.Summoned), Is.True);

            battle.Play(InHand(battle, nuke));
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Victory));
            Assert.That(battle.DefeatedEnemies.Count, Is.EqualTo(1), "only the group's own member");
        }

        [Test]
        public void SameSeed_SameFight()
        {
            string Run()
            {
                var group = new EnemyGroup("Pair", new HexMap("Test", MapKind.Area, 1), HexCoord.Zero);
                group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
                group.Members.Add(new EnemySpec(content.Enemies.Get(Ids.Skeleton)));
                var hero = new Hero(content.Heroes.Get(Ids.Brannoc), HexCoord.Zero);
                var battle = new Battle(group, new[] { hero }, content, new Random(7));
                battle.FightOut();
                return string.Join("\n", battle.Log);
            }
            Assert.That(Run(), Is.EqualTo(Run()));
        }

        // ---------- stamina ----------

        CardDef Raw(string id, int cost = 1, int min = 0, int max = 0, int block = 0, bool lost = false, int recover = 0)
        {
            var card = new CardDef
            {
                Id = "test_" + id, Name = id, Cost = cost, Text = id, DamageMin = min, DamageMax = max, Block = block,
                Lost = lost, Recover = recover,
            };
            content.Cards.Add(card);
            return card;
        }

        Battle StaminaFight(IEnumerable<Hero> heroes, params EnemyDef[] enemies)
        {
            var battle = Fight(heroes, enemies);
            battle.UsesStamina = true;
            return battle;
        }

        string[] Fillers(int count, string prefix = "filler") =>
            Enumerable.Range(0, count).Select(i => Raw($"{prefix}{i}", cost: 0, block: 1).Id).ToArray();

        [Test]
        public void WhenTheDeckRunsOut_ThePartyRests_AndLosesTheCardsYouChoose()
        {
            var hero = MakeHero(cards: Fillers(8));
            var battle = StaminaFight(new[] { hero }, Enemy("dummy"));
            Assert.That(battle.HandSize, Is.EqualTo(4), "a lone hero draws 4");
            battle.Fight(); // round 2 draws the last 4 cards
            Assert.That(battle.RoundsUntilRest, Is.EqualTo(0));
            battle.Fight(); // round 3: nothing left to draw
            Assert.That(battle.RestPending, Is.True);
            Assert.That(battle.RestChoices.Count, Is.EqualTo(3), "three of the hero's cards to choose from");
            Assert.That(battle.RestLossesFor(battle.Heroes[0]), Is.EqualTo(2), "and two of them go");
            Assert.That(battle.Hand, Is.Empty, "the hand is drawn after the rest");
            Assert.That(battle.CanPlay(battle.RestChoices[0]), Is.False);

            var gone = battle.RestChoices.Take(2).ToList();
            battle.ChooseLost(gone[0]);
            battle.ChooseLost(battle.RestChoices[2]);
            battle.ChooseLost(battle.RestChoices[2]); // clicking again un-picks it
            Assert.That(battle.RestReady, Is.False, "only one picked so far");
            battle.ChooseLost(gone[1]);
            Assert.That(battle.RestPending, Is.True, "nothing happens until you press Rest");
            Assert.That(battle.FinishRest(), Is.True);
            Assert.That(battle.RestPending, Is.False);
            Assert.That(battle.LostCount, Is.EqualTo(2));
            Assert.That(battle.Hand.Count, Is.EqualTo(4));
            Assert.That(battle.CardsLeft(battle.Heroes[0]), Is.EqualTo(6));

            for (int round = 0; round < 8 && battle.Outcome == BattleOutcome.Ongoing; round++)
            {
                Assert.That(battle.Hand.Intersect(gone), Is.Empty, "lost cards never come back");
                battle.Fight();
                if (battle.RestPending) battle.AutoRest();
            }
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Exhausted), "8 cards, two lost per rest: the hero runs dry");
        }

        [Test]
        public void WhenThePartyRests_EveryHeroLosesTwoOfTheirOwnCards()
        {
            var battle = StaminaFight(new[] { MakeHero("A", cards: Fillers(4, "a")), MakeHero("B", cards: Fillers(4, "b")) }, Enemy("dummy"));
            battle.Fight(); // round 2 draws the last 3
            battle.Fight(); // round 3: rest
            Assert.That(battle.RestPending, Is.True);
            var a = battle.Heroes[0];
            var b = battle.Heroes[1];
            Assert.That(battle.RestingHeroes, Is.EquivalentTo(new[] { a, b }));
            Assert.That(battle.RestChoices.Count(c => c.Owner == a), Is.EqualTo(3));
            Assert.That(battle.RestChoices.Count(c => c.Owner == b), Is.EqualTo(3));

            foreach (var card in battle.RestChoices.Where(c => c.Owner == a).Take(2).ToList()) battle.ChooseLost(card);
            Assert.That(battle.RestReady, Is.False, "B still has to choose");
            Assert.That(battle.FinishRest(), Is.False);
            foreach (var card in battle.RestChoices.Where(c => c.Owner == b).Take(2).ToList()) battle.ChooseLost(card);
            Assert.That(battle.FinishRest(), Is.True);
            Assert.That(battle.LostCount, Is.EqualTo(4));
            Assert.That(battle.CardsLeft(a), Is.EqualTo(2));
            Assert.That(battle.CardsLeft(b), Is.EqualTo(2));
        }

        [Test]
        public void OneShotCards_AreLostWhenPlayed()
        {
            var boom = Raw("boom", min: 5, max: 5, lost: true);
            var hero = MakeHero(cards: new[] { boom.Id }.Concat(Fillers(3)).ToArray());
            var battle = StaminaFight(new[] { hero }, Enemy("dummy"));
            var card = InHand(battle, boom);
            Assert.That(battle.Play(card), Is.True);
            Assert.That(battle.LostCount, Is.EqualTo(1));
            Assert.That(battle.DiscardCount, Is.EqualTo(0));
            Assert.That(battle.CardsLeft(battle.Heroes[0]), Is.EqualTo(3));
        }

        [Test]
        public void HeroesOutOfCards_AreExhausted_AndThatIsASoftLoss()
        {
            var lastGasp = Raw("last_gasp", min: 5, max: 5, lost: true);
            var hero = MakeHero(hp: 30, cards: new[] { lastGasp.Id });
            var battle = StaminaFight(new[] { hero }, Enemy("dummy"));
            battle.Play(InHand(battle, lastGasp));
            Assert.That(battle.Heroes[0].Exhausted, Is.True);
            Assert.That(battle.Heroes[0].Alive, Is.True);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Exhausted));
        }

        [Test]
        public void ExhaustedHeroes_DropOut_AndTheEnemiesIgnoreThem()
        {
            var lastGasp = Raw("last_gasp", min: 1, max: 1, lost: true);
            var spent = MakeHero("Spent", hp: 30, cards: new[] { lastGasp.Id });
            var fresh = MakeHero("Fresh", hp: 30, cards: Fillers(4)); // 5 cards in all: the whole deck is the first hand
            var brute = Enemy("brute", moves: Attack(5));
            var battle = StaminaFight(new[] { spent, fresh }, brute);
            battle.Play(InHand(battle, lastGasp));
            Assert.That(battle.Heroes[0].Exhausted, Is.True);
            Assert.That(battle.Outcome, Is.EqualTo(BattleOutcome.Ongoing), "one hero is still fighting");
            Assert.That(battle.HandSize, Is.EqualTo(4), "fewer heroes fighting, fewer cards drawn");
            battle.Fight();
            Assert.That(battle.Heroes[0].Hp, Is.EqualTo(30), "nobody hits an exhausted hero");
            Assert.That(battle.Heroes[1].Hp, Is.LessThan(30));
        }

        [Test]
        public void Recovering_PutsDiscardsBackInTheDeck_ButNeverLostCards()
        {
            var renew = Raw("renew", cost: 0, recover: 2);
            var hero = MakeHero(cards: new[] { renew.Id }.Concat(Fillers(7)).ToArray());
            var battle = StaminaFight(new[] { hero }, Enemy("dummy"));
            for (int i = 0; i < 12 && !(battle.Hand.Any(c => c.Def == renew) && battle.DiscardCount >= 2); i++)
            {
                battle.Fight();
                if (battle.RestPending) battle.AutoRest(); // gives up the plain cards before Renew
            }
            Assume.That(battle.Hand.Any(c => c.Def == renew) && battle.DiscardCount >= 2, "Renew came round with cards in the discard pile");
            int draw = battle.DrawPileCount, discarded = battle.DiscardCount, lostBefore = battle.LostCount;
            battle.Play(InHand(battle, renew));
            Assert.That(battle.DrawPileCount, Is.EqualTo(draw + 2));
            Assert.That(battle.DiscardCount, Is.EqualTo(discarded - 2 + 1), "two came back; Renew itself is discarded");
            Assert.That(battle.LostCount, Is.EqualTo(lostBefore));
        }

        [Test]
        public void AFallenHerosCards_AreLostWithThem()
        {
            var victim = MakeHero("Victim", hp: 3, cards: Fillers(4, "v"));
            var other = MakeHero("Other", hp: 50, cards: Fillers(4, "o"));
            var brute = Enemy("brute", moves: Attack(20));
            var battle = StaminaFight(new[] { victim, other }, brute);
            battle.Fight();
            Assert.That(battle.Heroes[0].Alive, Is.False);
            Assert.That(battle.CardsLeft(battle.Heroes[0]), Is.EqualTo(0));
            Assert.That(battle.LostCount, Is.EqualTo(4));
            Assert.That(battle.Hand.All(c => c.Owner == battle.Heroes[1]), Is.True);
        }

        // ---------- combos ----------

        CardDef ComboCard(string id, int dmg, DamageType type, ComboCondition when, int bonus = 0, bool twice = false, bool perStack = false, bool free = false, int cost = 0)
        {
            var card = new CardDef
            {
                Id = "test_" + id, Name = id, Cost = cost, Text = id, DamageMin = dmg, DamageMax = dmg, DamageType = type,
                Combo = when, ComboDamage = bonus, ComboDouble = twice, ComboPerStack = perStack, ComboFree = free,
            };
            content.Cards.Add(card);
            return card;
        }

        [Test]
        public void BluntHitsStagger_AndTheNextSlashCashesIn()
        {
            var bash = Card("bash", 4, 4, DamageType.Blunt, cost: 0);
            var cut = Card("cut", 4, 4, DamageType.Slash, cost: 0);
            var battle = Fight(new[] { MakeHero(cards: new[] { bash.Id, cut.Id }) }, Enemy("dummy"));
            var enemy = battle.Enemies.Single();
            Assert.That(battle.ComboLive(InHand(battle, cut)), Is.False);

            battle.Play(InHand(battle, bash));
            Assert.That(enemy.StatusOf(StatusType.Staggered), Is.EqualTo(1));
            Assert.That(battle.ComboLive(InHand(battle, cut)), Is.True, "a Slash card lights up");
            battle.Play(InHand(battle, cut));
            Assert.That(enemy.Hp, Is.EqualTo(30 - 4 - 7));
            Assert.That(enemy.StatusOf(StatusType.Staggered), Is.EqualTo(0), "the stagger is used up");
            Assert.That(battle.Events.Last(e => e.Type == BattleEventType.Hit).Combo, Is.True);
        }

        [Test]
        public void ComboBonus_KicksInAgainstAVulnerableEnemy()
        {
            var expose = Card("expose", status: StatusType.Vulnerable, statusAmount: 1, cost: 0);
            var stab = ComboCard("stab", 4, DamageType.Pierce, ComboCondition.TargetVulnerable, bonus: 4);
            var battle = Fight(new[] { MakeHero(cards: new[] { stab.Id, expose.Id, stab.Id }) }, Enemy("dummy"));
            var enemy = battle.Enemies.Single();
            battle.Play(InHand(battle, stab));
            Assert.That(enemy.Hp, Is.EqualTo(26), "no combo yet");
            battle.Play(InHand(battle, expose));
            battle.Play(InHand(battle, stab));
            Assert.That(enemy.Hp, Is.EqualTo(26 - 12), "(4 + 4) x 1.5 for Vulnerable");
        }

        [Test]
        public void ComboDouble_AgainstAStunnedEnemy()
        {
            var daze = Card("daze", status: StatusType.Stun, statusAmount: 1, cost: 0);
            var finish = ComboCard("finish", 3, DamageType.Pierce, ComboCondition.TargetStunned, twice: true);
            var battle = Fight(new[] { MakeHero(cards: new[] { daze.Id, finish.Id }) }, Enemy("dummy"));
            battle.Play(InHand(battle, daze));
            battle.Play(InHand(battle, finish));
            Assert.That(battle.Enemies.Single().Hp, Is.EqualTo(30 - 6));
        }

        [Test]
        public void PerStackCombo_GrowsWithBleed()
        {
            var cut = Card("cut", status: StatusType.Bleed, statusAmount: 3, cost: 0);
            var wound = ComboCard("wound", 2, DamageType.Pierce, ComboCondition.TargetBleeding, bonus: 2, perStack: true);
            var battle = Fight(new[] { MakeHero(cards: new[] { cut.Id, wound.Id }) }, Enemy("dummy"));
            battle.Play(InHand(battle, cut));
            battle.Play(InHand(battle, wound));
            Assert.That(battle.Enemies.Single().Hp, Is.EqualTo(30 - (2 + 2 * 3)));
        }

        [Test]
        public void FreeCombo_CostsNothingOnceAnotherHeroHasActed()
        {
            var nudge = Card("nudge", block: 1, cost: 1);
            var spark = ComboCard("spark", 3, DamageType.Magic, ComboCondition.AnotherHeroActedFirst, free: true, cost: 1);
            var battle = Fight(new[] { MakeHero("A", cards: new[] { nudge.Id }), MakeHero("B", cards: new[] { spark.Id }) }, Enemy("dummy"));
            var sparkCard = InHand(battle, spark);
            Assert.That(battle.CostOf(sparkCard), Is.EqualTo(1));
            battle.Play(InHand(battle, nudge));
            Assert.That(battle.CostOf(sparkCard), Is.EqualTo(0));
            int energy = battle.Energy;
            battle.Play(sparkCard);
            Assert.That(battle.Energy, Is.EqualTo(energy), "it was free");
        }

        // ---------- support: energy and Encore ----------

        CardDef Tempo(string id, int cost, int energy = 0, bool encore = false)
        {
            var card = new CardDef { Id = "test_" + id, Name = id, Cost = cost, Text = id, GainEnergy = energy, Encore = encore };
            content.Cards.Add(card);
            return card;
        }

        [Test]
        public void EnergyCards_LetThePartyPlayMoreThisRound()
        {
            var tune = Tempo("tune", 0, energy: 1);
            var battle = Fight(new[] { MakeHero(cards: new[] { tune.Id }) }, Enemy("dummy"));
            int before = battle.Energy;
            battle.Play(InHand(battle, tune));
            Assert.That(battle.Energy, Is.EqualTo(before + 1));
        }

        [Test]
        public void Encore_BringsBackTheLastCardPlayed()
        {
            var stab = Card("stab", 4, 4, DamageType.Pierce, cost: 1);
            var encore = Tempo("encore", 0, encore: true);
            var battle = Fight(new[] { MakeHero(cards: new[] { encore.Id, stab.Id }) }, Enemy("dummy"));
            var stabCard = InHand(battle, stab);
            Assert.That(battle.LastPlayedAgain(InHand(battle, encore)), Is.Null, "nothing played yet");
            battle.Play(stabCard);
            battle.Play(InHand(battle, encore));
            Assert.That(battle.Hand, Has.Member(stabCard), "back in hand");
            battle.Play(stabCard);
            Assert.That(battle.Enemies.Single().Hp, Is.EqualTo(30 - 8), "and played twice");
        }

        [Test]
        public void Encore_CantBringBackAOneShotCard()
        {
            var boom = Raw("boom", cost: 0, min: 5, max: 5, lost: true);
            var encore = Tempo("encore", 0, encore: true);
            var battle = StaminaFight(new[] { MakeHero(cards: new[] { boom.Id, encore.Id }.Concat(Fillers(2)).ToArray()) }, Enemy("dummy"));
            battle.Play(InHand(battle, boom));
            battle.Play(InHand(battle, encore));
            Assert.That(battle.Hand.Any(c => c.Def == boom), Is.False);
        }

        // ---------- the Hold slot ----------

        [Test]
        public void AHeldCard_StartsNextRoundsHand()
        {
            var hero = MakeHero(cards: Fillers(8));
            var battle = StaminaFight(new[] { hero }, Enemy("dummy"));
            var keep = battle.Hand[0];
            Assert.That(battle.Hold(keep), Is.True);
            Assert.That(battle.Hand, Has.No.Member(keep));
            Assert.That(battle.Held, Has.Member(keep));
            Assert.That(battle.CanHold(battle.Hand[0]), Is.False, "one slot for the whole party");
            Assert.That(battle.CardsLeft(battle.Heroes[0]), Is.EqualTo(8), "held cards still count");

            int deck = battle.DrawPileCount;
            battle.Fight();
            Assert.That(battle.Hand, Has.Member(keep));
            Assert.That(battle.Held, Is.Empty);
            Assert.That(battle.Hand.Count, Is.EqualTo(battle.HandSize));
            Assert.That(battle.DrawPileCount, Is.EqualTo(deck - (battle.HandSize - 1)), "one fewer drawn: holding stretches the deck");
        }

        [Test]
        public void AHeldCard_CanBeTakenBack()
        {
            var battle = Fight(new[] { MakeHero(cards: Fillers(4)) }, Enemy("dummy"));
            var card = battle.Hand[0];
            battle.Hold(card);
            Assert.That(battle.Unhold(card), Is.True);
            Assert.That(battle.Hand, Has.Member(card));
            Assert.That(battle.Held, Is.Empty);
        }

        // ---------- balance on the real content ----------

        /// <summary>Win rate over many seeds for a party (made by <paramref name="party"/>) against <paramref name="enemyIds"/>.</summary>
        float WinRate(Func<Random, Hero[]> party, string[] enemyIds, bool useCards, int fights = 60, int waveSize = 3)
        {
            int wins = 0;
            for (int seed = 0; seed < fights; seed++)
            {
                var rng = new Random(seed);
                var group = new EnemyGroup("Test", new HexMap("Test", MapKind.Area, 1), HexCoord.Zero);
                foreach (var id in enemyIds) group.Members.Add(new EnemySpec(content.Enemies.Get(id)));
                var battle = new Battle(group, party(rng), content, rng, waveSize);
                if (battle.FightOut(useCards) == BattleOutcome.Victory) wins++;
            }
            return (float)wins / fights;
        }

        Hero[] Brannoc(Random _) => new[] { new Hero(content.Heroes.Get(Ids.Brannoc), HexCoord.Zero) };

        Func<Random, Hero[]> RandomHeroes(int count) => rng =>
            Enumerable.Range(0, count).Select(i => new Hero(HeroGenerator.Generate(content, rng, 3f, 0, $"h{i}"), HexCoord.Zero)).ToArray();

        [Test]
        public void Balance_TheFirstSkeleton_IsBeatenWithCards_ButNotWithout()
        {
            float withCards = WinRate(Brannoc, new[] { Ids.Skeleton }, useCards: true);
            float without = WinRate(Brannoc, new[] { Ids.Skeleton }, useCards: false);
            TestContext.WriteLine($"Brannoc vs a skeleton: {withCards:P0} with cards, {without:P0} without");
            Assert.That(withCards, Is.GreaterThanOrEqualTo(0.9f));
            Assert.That(without, Is.LessThanOrEqualTo(0.25f));
        }

        [Test]
        public void Balance_TheSkeletonPair_NeedsTwoHeroesPlayingWell()
        {
            float withCards = WinRate(RandomHeroes(2), new[] { Ids.Skeleton, Ids.Skeleton }, useCards: true);
            float without = WinRate(RandomHeroes(2), new[] { Ids.Skeleton, Ids.Skeleton }, useCards: false);
            TestContext.WriteLine($"Two heroes vs two skeletons: {withCards:P0} with cards, {without:P0} without");
            Assert.That(withCards, Is.GreaterThanOrEqualTo(0.75f));
            Assert.That(without, Is.LessThanOrEqualTo(0.3f));
        }

        [Test]
        public void Balance_TheSkeletonPatrol_IsAChallengeForThree()
        {
            var four = Enumerable.Repeat(Ids.Skeleton, 4).ToArray();
            float withCards = WinRate(RandomHeroes(3), four, useCards: true);
            float without = WinRate(RandomHeroes(3), four, useCards: false);
            TestContext.WriteLine($"Three heroes vs four skeletons in waves: {withCards:P0} with cards, {without:P0} without");
            Assert.That(withCards, Is.GreaterThanOrEqualTo(0.6f));
            Assert.That(without, Is.LessThanOrEqualTo(0.2f));
        }
    }
}

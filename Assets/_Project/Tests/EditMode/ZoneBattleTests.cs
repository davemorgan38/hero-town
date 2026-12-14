using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using NUnit.Framework;

namespace HeroTown.Tests
{
    /// <summary>
    /// The zone battle engine (Docs/REWORK.md): placing units, automatic targeting, piles that raise undead on a
    /// staggered timer, the forecast, Undo, and winning or losing.
    /// </summary>
    public class ZoneBattleTests
    {
        ContentDb content;

        [SetUp]
        public void SetUp() => content = TestContent.Load().Build();

        // ------------------------------------------------------------------ helpers

        static UnitTemplate Foe(string name, int hp, int attack, int shield = 0) =>
            new UnitTemplate { Name = name, Stats = new UnitStats { MaxHp = hp, Attack = attack, Shield = shield } };

        static PileSetup Pile(int hp, int budget, params UnitTemplate[] spawns) =>
            new PileSetup { Name = "Pile of bones", MaxHp = hp, Budget = budget, Spawns = spawns.ToList() };

        static BattleCardDef Militia(int hp = 6, int attack = 2, int cost = 1) =>
            new BattleCardDef { Id = "militia", Name = "Militia", Cost = cost, Kind = BattleCardKind.Unit, Unit = new UnitStats { MaxHp = hp, Attack = attack } };

        static BattleCardDef Spell(BattleCardKind kind, int amount, int cost = 1, UnitStat stat = UnitStat.Attack) =>
            new BattleCardDef { Id = kind.ToString().ToLowerInvariant(), Name = kind.ToString(), Cost = cost, Kind = kind, Amount = amount, Stat = stat };

        Hero NewHero(int hp = 20, int attack = 3)
        {
            var def = new HeroDef { Id = "test_hero", Name = "Tester", MaxHp = hp, Attack = attack, HeroClass = "Fighter" };
            return new Hero(def, HexCoord.Zero);
        }

        static ZoneBattleSetup Setup(params PileSetup[] piles) => new ZoneBattleSetup { Piles = piles.ToList(), Seed = 3 };

        static BattleCard Card(ZoneBattle b, string name) => b.Hand.First(c => c.Name == name);

        // ------------------------------------------------------------------ the start

        [Test]
        public void TheLeadHero_IsAlwaysInTheOpeningHand_ForFree()
        {
            var lead = NewHero();
            var s = Setup(Pile(20, 1, Foe("Skeleton", 6, 2)));
            s.Heroes.Add(lead);
            s.Heroes.Add(NewHero());
            for (int i = 0; i < 6; i++) s.TownDeck.Add(Militia());
            s.Lead = lead;
            var b = new ZoneBattle(s);

            var leadCard = b.Hand.Single(c => c.Hero == lead);
            Assert.That(leadCard.Cost, Is.EqualTo(0));
            Assert.That(b.Hand.Count, Is.EqualTo(5));
            Assert.That(b.Energy, Is.EqualTo(3));
        }

        [Test]
        public void TheFirstPile_RaisesSomethingStraightAway()
        {
            var b = new ZoneBattle(Setup(Pile(20, 1, Foe("Skeleton", 6, 2))));
            Assert.That(b.ZoneCount, Is.EqualTo(1));
            Assert.That(b.EnemyAt(0, 0)?.Name, Is.EqualTo("Skeleton"), "it stands in the front enemy slot");
        }

        // ------------------------------------------------------------------ placing and playing

        [Test]
        public void Units_GoInEmptyFriendlySlots_AndCostEnergy()
        {
            var s = Setup(Pile(20, 1, Foe("Skeleton", 6, 2)));
            s.TownDeck.AddRange(new[] { Militia(), Militia() });
            var b = new ZoneBattle(s);
            var first = b.Hand[0];
            var second = b.Hand[1];

            Assert.That(b.Play(first, BattleTarget.AtSlot(0, 2)), Is.Null);
            Assert.That(b.Energy, Is.EqualTo(2));
            Assert.That(b.FriendlyAt(0, 2)?.Name, Is.EqualTo("Militia"));
            Assert.That(b.Play(second, BattleTarget.AtSlot(0, 2)), Does.Contain("taken"));
            Assert.That(b.Play(second, BattleTarget.AtSlot(0, 5)), Is.Not.Null, "no such slot");
            Assert.That(b.Play(second, BattleTarget.AtSlot(0, 1)), Is.Null);
        }

        [Test]
        public void NotEnoughEnergy_NoCard()
        {
            var s = Setup(Pile(20, 1, Foe("Skeleton", 6, 2)));
            s.TownDeck.Add(Militia(cost: 4));
            var b = new ZoneBattle(s);
            Assert.That(b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2)), Does.Contain("energy"));
        }

        [Test]
        public void Modifiers_RaiseAStat_OnAFriendlyUnit()
        {
            var s = Setup(Pile(20, 1, Foe("Skeleton", 6, 2)));
            s.TownDeck.AddRange(new[] { Militia(), Spell(BattleCardKind.Modifier, 4, stat: UnitStat.MaxHp), Spell(BattleCardKind.Modifier, 2, stat: UnitStat.Retaliate) });
            var b = new ZoneBattle(s);
            b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 2));
            var unit = b.FriendlyAt(0, 2);
            var skeleton = b.EnemyAt(0, 0);
            Assert.That(b.Play(b.Hand.First(), BattleTarget.AtUnit(skeleton)), Is.Not.Null, "not on an enemy");
            foreach (var card in b.Hand.ToList()) b.Play(card, BattleTarget.AtUnit(unit));
            Assert.That(unit.MaxHp, Is.EqualTo(10));
            Assert.That(unit.Hp, Is.EqualTo(10));
            Assert.That(unit.Stats.Retaliate, Is.EqualTo(2));
        }

        [Test]
        public void MoveCards_ShiftAUnit_EvenToAnotherZone()
        {
            var s = Setup(Pile(20, 1, Foe("Skeleton", 6, 2)), Pile(20, 1, Foe("Skeleton", 6, 2)));
            s.TownDeck.AddRange(new[] { Militia(), Spell(BattleCardKind.Move, 0) });
            var b = new ZoneBattle(s);
            b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 2));
            var unit = b.FriendlyAt(0, 2);
            Assert.That(b.Play(Card(b, "Move"), BattleTarget.MoveTo(unit, 1, 1)), Is.Null);
            Assert.That(b.FriendlyAt(1, 1), Is.SameAs(unit));
            Assert.That(b.FriendlyAt(0, 2), Is.Null);
        }

        // ------------------------------------------------------------------ the fight

        [Test]
        public void FriendlyUnitsStrikeFirst_SoAKillStopsTheBlow()
        {
            var s = Setup(Pile(50, 1, Foe("Skeleton", 4, 5)));
            s.TownDeck.Add(Militia(hp: 6, attack: 4));
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            b.Fight();
            Assert.That(b.EnemiesIn(0), Is.Empty, "the skeleton fell");
            Assert.That(b.FriendlyAt(0, 2).Hp, Is.EqualTo(6), "and never swung");
        }

        [Test]
        public void Enemies_HitTheNearestUnit_OrTheCampWhenTheresNone()
        {
            var s = Setup(Pile(50, 1, Foe("Skeleton", 30, 3)));
            s.TownDeck.AddRange(new[] { Militia(hp: 10, attack: 0), Militia(hp: 10, attack: 0) });
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 0));
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            b.Fight();
            Assert.That(b.FriendlyAt(0, 2).Hp, Is.EqualTo(7), "the front one takes it");
            Assert.That(b.FriendlyAt(0, 0).Hp, Is.EqualTo(10));

            var empty = new ZoneBattle(Setup(Pile(50, 1, Foe("Skeleton", 30, 3))));
            empty.Fight();
            Assert.That(empty.CampHp, Is.EqualTo(empty.CampMaxHp - 3));
        }

        [Test]
        public void WithNothingInTheWay_UnitsHitThePile_AndDestroyingEveryPileWins()
        {
            var s = Setup(Pile(5, 0));
            s.TownDeck.Add(Militia(attack: 5));
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            b.Fight();
            Assert.That(b.PileIn(0).Destroyed, Is.True);
            Assert.That(b.Outcome, Is.EqualTo(ZoneBattleOutcome.Victory));
        }

        [Test]
        public void UnitsWontPickThePile_OverAnEnemy_ButYourCardsCan()
        {
            var s = Setup(Pile(20, 1, Foe("Skeleton", 30, 0)));
            s.TownDeck.AddRange(new[] { Militia(attack: 3), Spell(BattleCardKind.Damage, 6) });
            var b = new ZoneBattle(s);
            b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 2));
            Assert.That(b.Play(Card(b, "Damage"), BattleTarget.AtPile(0)), Is.Null, "a card can hit the pile past the skeleton");
            Assert.That(b.PileIn(0).Hp, Is.EqualTo(14));
            b.Fight();
            Assert.That(b.PileIn(0).Hp, Is.EqualTo(14), "the militia went for the skeleton");
            Assert.That(b.EnemyAt(0, 0).Hp, Is.EqualTo(27));
        }

        [Test]
        public void WhenTheLastPileFalls_EverythingLeftCrumbles()
        {
            var s = Setup(Pile(6, 3, Foe("Skeleton", 30, 1)));
            s.TownDeck.Add(Spell(BattleCardKind.Damage, 6));
            var b = new ZoneBattle(s);
            Assert.That(b.Enemies.Count(), Is.EqualTo(1));
            b.Play(b.Hand[0], BattleTarget.AtPile(0));
            Assert.That(b.Outcome, Is.EqualTo(ZoneBattleOutcome.Victory));
            Assert.That(b.Enemies, Is.Empty);
            Assert.That(b.Events.Any(e => e.Kind == ZoneBattleEvent.EventKind.Crumbled), Is.True);
        }

        [Test]
        public void TheCampFalling_LosesTheBattle_ButHeroesOnTheBoardLive()
        {
            var hero = NewHero(hp: 50, attack: 0);
            var s = Setup(Pile(99, 1, Foe("Brute", 99, 10)), Pile(99, 1, Foe("Brute", 99, 10)));
            s.Heroes.Add(hero);
            s.CampHp = 15;
            var b = new ZoneBattle(s);
            b.Play(b.Hand.Single(c => c.Hero == hero), BattleTarget.AtSlot(0, 2)); // guards zone 0; zone 1 is open
            ZoneAutoPlay.PlayOut(b, 10);
            Assert.That(b.Outcome, Is.EqualTo(ZoneBattleOutcome.Defeat));
            Assert.That(b.SurvivingHeroes.Select(h => h.hero), Has.Member(hero));
        }

        [Test]
        public void HidesWeaknessesShieldsRetaliateAndMultiTarget_AllCount()
        {
            var bony = Foe("Skeleton", 20, 0, shield: 2);
            bony.Stats.Hide = 1;
            bony.Stats.DamageTaken[DamageType.Blunt] = 1.5f;
            var s = Setup(Pile(50, 1, bony));
            var club = Militia(attack: 4);
            club.Unit.AttackType = DamageType.Blunt;
            s.TownDeck.Add(club);
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            b.Fight();
            // 4 Blunt x1.5 = 6, less 1 for hide = 5: the shield soaks 2, 3 gets through.
            var skeleton = b.EnemyAt(0, 0);
            Assert.That(skeleton.Shield, Is.EqualTo(0));
            Assert.That(skeleton.Hp, Is.EqualTo(17));

            var spiky = Foe("Thornback", 30, 0);
            spiky.Stats.Retaliate = 2;
            var s2 = Setup(Pile(50, 3, spiky, spiky));
            s2.SpawnInterval = 1;
            var archer = Militia(hp: 10, attack: 1);
            archer.Unit.MultiTarget = 2;
            s2.TownDeck.Add(archer);
            var b2 = new ZoneBattle(s2);
            b2.Fight(); // a second one rises
            b2.Play(b2.Hand.First(c => c.Name == "Militia"), BattleTarget.AtSlot(0, 2));
            b2.Fight();
            Assert.That(b2.EnemiesIn(0).Take(2).Select(e => e.Hp), Is.All.EqualTo(29), "it hits the two nearest");
            Assert.That(b2.FriendlyAt(0, 2).Hp, Is.EqualTo(6), "and takes 2 back from each");
        }

        // ------------------------------------------------------------------ piles

        [Test]
        public void SeveralPiles_StartARoundApart_AndNeverAllAtOnce()
        {
            var s = Setup(Pile(99, 99, Foe("A", 1, 0)), Pile(99, 99, Foe("B", 1, 0)), Pile(99, 99, Foe("C", 1, 0)));
            s.SpawnInterval = 2;
            var b = new ZoneBattle(s);
            var spawnRounds = new Dictionary<int, List<int>>();
            for (int i = 0; i < 8; i++)
            {
                if (i > 0) b.Fight();
                foreach (var e in b.Events.Where(e => e.Kind == ZoneBattleEvent.EventKind.Spawned && e.Round == b.Round))
                {
                    if (!spawnRounds.ContainsKey(e.Round)) spawnRounds[e.Round] = new List<int>();
                    spawnRounds[e.Round].Add(e.Zone);
                }
                foreach (var enemy in b.Enemies.ToList()) typeof(ZoneUnit).GetProperty("Hp").SetValue(enemy, 0); // clear the board
                ClearDead(b);
            }
            Assert.That(spawnRounds[1].Count, Is.EqualTo(1), "one pile opens");
            Assert.That(spawnRounds[2].Count, Is.EqualTo(1), "then the next");
            Assert.That(spawnRounds[3].Count, Is.EqualTo(2), "then the third, with the first on its second go");
            Assert.That(spawnRounds.Values.Max(z => z.Count), Is.LessThan(3));
            Assert.That(spawnRounds[1].Concat(spawnRounds[2]).Concat(spawnRounds[3]).Distinct().Count(), Is.EqualTo(3), "each pile gets its own start");
        }

        static void ClearDead(ZoneBattle b)
        {
            var list = (List<ZoneUnit>)typeof(ZoneBattle).GetField("units", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(b);
            list.RemoveAll(u => !u.Alive);
        }

        [Test]
        public void APile_GoesQuiet_WhenItsBudgetRunsOut()
        {
            var s = Setup(Pile(99, 2, Foe("Skeleton", 1, 0)));
            s.SpawnInterval = 1;
            s.TownDeck.Add(Militia(attack: 1));
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            for (int i = 0; i < 4; i++) b.Fight();
            Assert.That(b.PileIn(0).Quiet, Is.True);
            Assert.That(b.Events.Count(e => e.Kind == ZoneBattleEvent.EventKind.Spawned), Is.EqualTo(2));
            Assert.That(b.PileIn(0).Hp, Is.LessThan(99), "with nothing left to raise, it takes the hits");
        }

        [Test]
        public void AFallenUnit_CanBeRaisedByThePile_WhichGetsMoreBudget()
        {
            var hero = NewHero(hp: 3, attack: 0);
            var s = Setup(Pile(99, 1, Foe("Skeleton", 99, 5)));
            s.Heroes.Add(hero);
            s.SpawnInterval = 1;
            var b = new ZoneBattle(s);
            b.Play(b.Hand.Single(c => c.Hero == hero), BattleTarget.AtSlot(0, 2));
            b.Fight();
            Assert.That(b.FallenHeroes, Has.Member(hero));
            Assert.That(b.Enemies.Any(e => e.Name == "Risen Tester" && e.IsRisen), Is.True, "it rises next round");
        }

        [Test]
        public void FallenMilitia_GoBackIntoTheDeck()
        {
            var s = Setup(Pile(99, 1, Foe("Skeleton", 99, 9)));
            s.TownDeck.Add(Militia(hp: 3, attack: 0));
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtSlot(0, 2));
            b.Fight();
            Assert.That(b.Hand.Count(c => c.Name == "Militia") + b.DrawPileCount + b.DiscardCount, Is.EqualTo(1), "the card is still yours");
        }

        [Test]
        public void Warnings_ShowAQuestionMark_UnlessScoutsMappedTheArea()
        {
            var hidden = Setup(Pile(99, 5, Foe("Skeleton", 9, 0)));
            hidden.SpawnInterval = 1;
            var warning = new ZoneBattle(hidden).Warnings().Single();
            Assert.That(warning.Unit, Is.Null);
            Assert.That(warning.Slot, Is.EqualTo(1), "behind the one already there");

            var mapped = Setup(Pile(99, 5, Foe("Skeleton", 9, 0)));
            mapped.Piles[0].Revealed = true;
            mapped.SpawnInterval = 1;
            Assert.That(new ZoneBattle(mapped).Warnings().Single().Unit?.Name, Is.EqualTo("Skeleton"));
        }

        // ------------------------------------------------------------------ forecast and undo

        [Test]
        public void TheForecast_IsExactlyWhatHappens()
        {
            var s = Setup(Pile(30, 3, Foe("Skeleton", 7, 3), Foe("Skeleton", 7, 3)), Pile(30, 3, Foe("Ghost", 5, 4)));
            s.SpawnInterval = 1;
            s.Heroes.Add(NewHero(hp: 12, attack: 4));
            s.TownDeck.AddRange(new[] { Militia(), Militia(), Spell(BattleCardKind.Damage, 3), Spell(BattleCardKind.Modifier, 2) });
            var b = new ZoneBattle(s);
            for (int round = 0; round < 6 && b.Outcome == ZoneBattleOutcome.Ongoing; round++)
            {
                foreach (var card in b.Hand.Where(c => c.Kind == BattleCardKind.Unit).ToList())
                {
                    int zone = round % b.ZoneCount;
                    int slot = Enumerable.Range(0, 3).Reverse().FirstOrDefault(sl => b.FriendlyAt(zone, sl) == null);
                    if (b.FriendlyAt(zone, slot) == null) b.Play(card, BattleTarget.AtSlot(zone, slot));
                }
                var forecast = b.Forecast();
                var before = b.Units.ToList();
                int campBefore = b.CampHp;
                b.Fight();
                foreach (var unit in before)
                {
                    var after = b.Unit(unit.Id);
                    Assert.That(after == null || !after.Alive ? 0 : after.Hp, Is.EqualTo(forecast.HpAfter[unit.Id]), $"{unit.Name} in round {round + 1}");
                    Assert.That(forecast.Dies(unit), Is.EqualTo(after == null));
                }
                Assert.That(campBefore - forecast.CampDamage, Is.EqualTo(forecast.CampHpAfter));
            }
        }

        [Test]
        public void TheForecast_ChangesAsYouPlay_AndShowsTheRedX()
        {
            var s = Setup(Pile(30, 1, Foe("Skeleton", 4, 2)));
            s.TownDeck.AddRange(new[] { Militia(attack: 2), Spell(BattleCardKind.Modifier, 2) });
            var b = new ZoneBattle(s);
            var skeleton = b.EnemyAt(0, 0);
            b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 2));
            var forecast = b.Forecast();
            Assert.That(forecast.Damage(skeleton), Is.EqualTo(2));
            Assert.That(forecast.Dies(skeleton), Is.False);

            b.Play(Card(b, "Modifier"), BattleTarget.AtUnit(b.FriendlyAt(0, 2)));
            forecast = b.Forecast();
            Assert.That(forecast.Damage(skeleton), Is.EqualTo(4));
            Assert.That(forecast.Dies(skeleton), Is.True, "red X");
            Assert.That(skeleton.Hp, Is.EqualTo(4), "the forecast doesn't touch the real board");
        }

        [Test]
        public void Undo_TakesBackEveryCardPlayedThisRound()
        {
            var s = Setup(Pile(30, 1, Foe("Skeleton", 9, 2)));
            s.TownDeck.AddRange(new[] { Militia(), Spell(BattleCardKind.Damage, 4) });
            var b = new ZoneBattle(s);
            var handBefore = b.Hand.Select(c => c.Id).ToList();
            Assert.That(b.CanUndo, Is.False);
            b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 2));
            b.Play(Card(b, "Damage"), BattleTarget.AtUnit(b.EnemyAt(0, 0)));
            Assert.That(b.EnemyAt(0, 0).Hp, Is.EqualTo(5));

            Assert.That(b.Undo(), Is.True);
            Assert.That(b.Hand.Select(c => c.Id), Is.EquivalentTo(handBefore));
            Assert.That(b.Energy, Is.EqualTo(3));
            Assert.That(b.Friendlies, Is.Empty);
            Assert.That(b.EnemyAt(0, 0).Hp, Is.EqualTo(9));
            Assert.That(b.CanUndo, Is.False);

            // And it still plays normally afterwards.
            Assert.That(b.Play(Card(b, "Militia"), BattleTarget.AtSlot(0, 1)), Is.Null);
            b.Fight();
            Assert.That(b.Round, Is.EqualTo(2));
        }

        // ------------------------------------------------------------------ real content

        [Test]
        public void TheBarrowBoar_StillCallsForPiglets_AtHalfHealth()
        {
            var boar = content.Enemies.Get(Ids.BarrowBoar);
            var s = Setup(new PileSetup { Name = "Barrow", MaxHp = 50, Budget = 1, Spawns = { UnitTemplate.ForEnemy(boar) } });
            s.Content = content;
            s.TownDeck.Add(Spell(BattleCardKind.Damage, boar.MaxHp / 2 + boar.Hide + 1, cost: 0));
            var b = new ZoneBattle(s);
            b.Play(b.Hand[0], BattleTarget.AtUnit(b.EnemyAt(0, 0)));
            Assert.That(b.EnemiesIn(0).Count(e => e.Enemy?.Id == Ids.RottingPiglet), Is.EqualTo(boar.HalfHpSummonCount));
        }

        [Test]
        public void ARealGroup_BecomesAPile_ThatRaisesItsMembers()
        {
            var session = OpeningScenario.CreateSession(content, seed: 4);
            var group = session.EnemyGroups.First(g => session.SameArea(g.Coord, HexCoord.Zero));
            var pile = PileSetup.FromGroup(group, revealed: true);
            Assert.That(pile.Name, Is.EqualTo("Pile of bones"));
            Assert.That(pile.Spawns.Select(t => t.Enemy), Is.EqualTo(group.Members.Select(m => m.Def)));
            Assert.That(pile.Budget, Is.EqualTo(group.Members.Count));
        }

        [Test]
        public void Brannoc_WinsTheFirstFight_WithAPlainPlayer()
        {
            var session = OpeningScenario.CreateSession(content, seed: 4);
            var brannoc = new Hero(content.Heroes.Get(Ids.Brannoc), HexCoord.Zero);
            var group = session.EnemyGroups.First(g => session.SameArea(g.Coord, HexCoord.Zero));
            var s = new ZoneBattleSetup { Piles = { PileSetup.FromGroup(group, true) }, Heroes = { brannoc }, Lead = brannoc, Content = content, Seed = 1 };
            s.TownDeck.AddRange(new[] { Militia(), Militia(), Spell(BattleCardKind.Damage, 4), Spell(BattleCardKind.Heal, 5), Spell(BattleCardKind.Modifier, 2) });
            var b = new ZoneBattle(s);
            Assert.That(ZoneAutoPlay.PlayOut(b), Is.EqualTo(ZoneBattleOutcome.Victory), string.Join("\n", b.Events));
            Assert.That(b.FallenHeroes, Is.Empty);
        }
    }
}

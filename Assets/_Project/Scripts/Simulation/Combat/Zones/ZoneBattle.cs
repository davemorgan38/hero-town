using System;
using System.Collections.Generic;
using System.Linq;

namespace HeroTown.Simulation
{
    /// <summary>Everything a zone battle needs to start.</summary>
    public sealed class ZoneBattleSetup
    {
        /// <summary>One zone per pile.</summary>
        public List<PileSetup> Piles = new List<PileSetup>();
        /// <summary>The town cards in the battle deck (no heroes: they're added from the party).</summary>
        public List<BattleCardDef> TownDeck = new List<BattleCardDef>();
        /// <summary>The heroes going in. The lead is always in the opening hand, at no cost.</summary>
        public List<Hero> Heroes = new List<Hero>();
        public Hero Lead;
        public int CampHp = 20;
        public int Seed = 1;
        public int HandSize = 5;
        public int EnergyPerRound = 3;
        /// <summary>A pile raises something every this many rounds once it has started.</summary>
        public int SpawnInterval = 2;
        /// <summary>What a hero other than the lead costs to play.</summary>
        public int HeroCost = 1;
        /// <summary>Used to look up what bosses call for help (optional).</summary>
        public ContentDb Content;
        /// <summary>A hero's stats in battle (defaults to <see cref="ZoneBattle.HeroStats"/>).</summary>
        public Func<Hero, UnitStats> HeroStats;
    }

    /// <summary>
    /// The zone battle (Docs/REWORK.md): one zone per summoning pile, units placed from cards, automatic targeting,
    /// and a round that's fully worked out in advance so the forecast is exact and Undo is free.
    ///
    /// A round: plan (play cards; <see cref="Forecast"/> shows what the fight will do; <see cref="Undo"/> takes it all
    /// back), then <see cref="Fight"/>: in each zone the ranks fight in turn from the front, the friendly unit then the
    /// enemy. Then piles due to raise something do, the hand is discarded and a new one drawn.
    ///
    /// Piles start one round apart, in a random order fixed at the start (so they don't all raise at once), and then raise
    /// every <see cref="ZoneBattleSetup.SpawnInterval"/> rounds while they have budget. Destroy every pile to win (what's
    /// left crumbles); lose if the camp falls.
    /// </summary>
    public sealed class ZoneBattle
    {
        public const int SlotsPerSide = 3;
        /// <summary>The friendly slot nearest the enemy.</summary>
        public const int FrontSlot = SlotsPerSide - 1;

        readonly Random rng;
        readonly ZoneBattleSetup setup;

        // ---- state (copied by Clone, put back by Undo) ----
        List<SummoningPile> piles = new List<SummoningPile>();
        List<ZoneUnit> units = new List<ZoneUnit>();
        List<BattleCard> drawPile = new List<BattleCard>();
        List<BattleCard> hand = new List<BattleCard>();
        List<BattleCard> discard = new List<BattleCard>();
        List<Hero> fallenHeroes = new List<Hero>();
        List<EnemyDef> defeatedEnemies = new List<EnemyDef>();
        int nextId = 1;

        public int Round { get; private set; }
        public int Energy { get; private set; }
        public int CampHp { get; private set; }
        public int CampMaxHp { get; private set; }
        public ZoneBattleOutcome Outcome { get; private set; }

        // ---- the round's start, for Undo; and what happened, for the battle screen ----
        ZoneBattle roundStart;
        readonly List<ZoneBattleEvent> events = new List<ZoneBattleEvent>();
        // Tallies for the forecast (only read from a copy).
        readonly Dictionary<int, int> damageTaken = new Dictionary<int, int>();
        readonly Dictionary<int, int> pileDamage = new Dictionary<int, int>();
        int campDamage;

        public int ZoneCount => piles.Count;
        public IReadOnlyList<SummoningPile> Piles => piles;
        public IEnumerable<ZoneUnit> Units => units;
        public IEnumerable<ZoneUnit> Friendlies => units.Where(u => u.Side == ZoneSide.Friendly);
        public IEnumerable<ZoneUnit> Enemies => units.Where(u => u.Side == ZoneSide.Enemy);
        public IReadOnlyList<BattleCard> Hand => hand;
        public int DrawPileCount => drawPile.Count;
        public IReadOnlyList<BattleCard> DrawPile => drawPile;
        public int DiscardCount => discard.Count;
        public IReadOnlyList<ZoneBattleEvent> Events => events;
        /// <summary>Heroes killed in this battle (they're dead for good).</summary>
        public IReadOnlyList<Hero> FallenHeroes => fallenHeroes;
        /// <summary>Every enemy destroyed (for loot and bosses beaten).</summary>
        public IReadOnlyList<EnemyDef> DefeatedEnemies => defeatedEnemies;
        public bool CanUndo => roundStart != null && Outcome == ZoneBattleOutcome.Ongoing && events.Count > roundStartEvents;
        int roundStartEvents;

        public ZoneBattle(ZoneBattleSetup setup)
        {
            if (setup.Piles.Count == 0) throw new ArgumentException("A battle needs at least one pile.");
            this.setup = setup;
            rng = new Random(setup.Seed);
            CampHp = CampMaxHp = Math.Max(1, setup.CampHp);

            // Piles start one round apart, in an order picked now: never all at once.
            var order = Enumerable.Range(0, setup.Piles.Count).OrderBy(_ => rng.Next()).ToList();
            for (int zone = 0; zone < setup.Piles.Count; zone++)
                piles.Add(new SummoningPile(zone, setup.Piles[zone], 1 + order.IndexOf(zone)));

            var lead = setup.Lead ?? setup.Heroes.FirstOrDefault();
            BattleCard leadCard = lead == null ? null : HeroCard(lead, 0);
            foreach (var def in setup.TownDeck) drawPile.Add(new BattleCard(nextId++, def, null, def.Cost));
            foreach (var hero in setup.Heroes.Where(h => h != lead)) drawPile.Add(HeroCard(hero, setup.HeroCost));
            Shuffle(drawPile);
            if (leadCard != null) hand.Add(leadCard);

            BeginRound();
        }

        ZoneBattle(ZoneBattle other)
        {
            setup = other.setup;
            rng = other.rng;
            CopyStateFrom(other);
        }

        static readonly BattleCardDef HeroCardDef = new BattleCardDef { Id = "hero", Name = "Hero", Kind = BattleCardKind.Unit };

        BattleCard HeroCard(Hero hero, int cost) => new BattleCard(nextId++, HeroCardDef, hero, cost);

        /// <summary>
        /// A hero's battle stats: their class's battle numbers for their level, plus their weapon and armour. Health is the
        /// hero's own. Without content (or a known class) it falls back to a plain level 1 fighter.
        /// </summary>
        public static UnitStats HeroStats(Hero hero, ContentDb content = null)
        {
            var rules = content?.Rules ?? new GameRules();
            var heroClass = content?.HeroClasses.All.FirstOrDefault(c => c.Name == hero.Def.HeroClass || c.Id == hero.Def.HeroClass);
            int level = Math.Max(1, hero.Level);
            int attack = heroClass == null ? 3 + (level - 1) : heroClass.BattleAttack + (int)Math.Floor(heroClass.BattleAttackPerLevel * (level - 1));
            return new UnitStats
            {
                MaxHp = hero.Def.MaxHp,
                Attack = Math.Max(1, attack) + rules.WeaponDamagePerTier * Math.Max(0, hero.WeaponTier - 1),
                AttackType = hero.Def.AttackType,
                Shield = (heroClass?.BattleShield ?? 0) + rules.ArmourBlockPerTier * Math.Max(0, hero.ArmourTier - 1),
                Retaliate = heroClass?.BattleRetaliate ?? 0,
                MultiTarget = Math.Max(1, heroClass?.BattleMultiTarget ?? 1),
            };
        }

        /// <summary>What a hero comes into this battle with.</summary>
        public UnitStats StatsFor(Hero hero) => (setup.HeroStats ?? (h => HeroStats(h, setup.Content)))(hero);

        // ------------------------------------------------------------------ copies (forecast and undo)

        void CopyStateFrom(ZoneBattle other)
        {
            piles = other.piles.Select(p => p.Clone()).ToList();
            units = other.units.Select(u => u.Clone()).ToList();
            drawPile = other.drawPile.ToList();
            hand = other.hand.ToList();
            discard = other.discard.ToList();
            fallenHeroes = other.fallenHeroes.ToList();
            defeatedEnemies = other.defeatedEnemies.ToList();
            nextId = other.nextId;
            Round = other.Round;
            Energy = other.Energy;
            CampHp = other.CampHp;
            CampMaxHp = other.CampMaxHp;
            Outcome = other.Outcome;
        }

        ZoneBattle Clone() => new ZoneBattle(this);

        /// <summary>Takes back every card played this round.</summary>
        public bool Undo()
        {
            if (!CanUndo) return false;
            CopyStateFrom(roundStart);
            events.RemoveRange(roundStartEvents, events.Count - roundStartEvents);
            damageTaken.Clear();
            pileDamage.Clear();
            campDamage = 0;
            return true;
        }

        /// <summary>What Fight would do right now: damage on every unit and pile, who dies, the camp, the outcome.</summary>
        public RoundForecast Forecast()
        {
            var copy = Clone();
            copy.Resolve();
            var forecast = new RoundForecast { CampDamage = copy.campDamage, CampHpAfter = copy.CampHp, Outcome = copy.Outcome };
            foreach (var unit in units)
            {
                var after = copy.units.FirstOrDefault(u => u.Id == unit.Id);
                forecast.HpAfter[unit.Id] = after != null && after.Alive ? after.Hp : 0;
                forecast.DamageTaken[unit.Id] = copy.damageTaken.TryGetValue(unit.Id, out var d) ? d : 0;
            }
            foreach (var pile in piles)
            {
                forecast.PileHpAfter[pile.Zone] = copy.piles[pile.Zone].Hp;
                forecast.PileDamage[pile.Zone] = copy.pileDamage.TryGetValue(pile.Zone, out var d) ? d : 0;
            }
            return forecast;
        }

        // ------------------------------------------------------------------ the board

        public SummoningPile PileIn(int zone) => piles[zone];

        public ZoneUnit FriendlyAt(int zone, int slot) => units.FirstOrDefault(u => u.Side == ZoneSide.Friendly && u.Zone == zone && u.Slot == slot);
        public ZoneUnit EnemyAt(int zone, int slot) => units.FirstOrDefault(u => u.Side == ZoneSide.Enemy && u.Zone == zone && u.Slot == slot);
        public ZoneUnit Unit(int id) => units.FirstOrDefault(u => u.Id == id);

        /// <summary>Enemies in a zone, nearest (front) first.</summary>
        public IEnumerable<ZoneUnit> EnemiesIn(int zone) => units.Where(u => u.Side == ZoneSide.Enemy && u.Zone == zone && u.Alive).OrderBy(u => u.Slot);
        /// <summary>Friendly units in a zone, nearest the enemy first.</summary>
        public IEnumerable<ZoneUnit> FriendliesIn(int zone) => units.Where(u => u.Side == ZoneSide.Friendly && u.Zone == zone && u.Alive).OrderByDescending(u => u.Slot);

        bool PileScheduled(SummoningPile pile, int round) =>
            round >= pile.FirstSpawnRound && (round - pile.FirstSpawnRound) % Math.Max(1, setup.SpawnInterval) == 0;

        /// <summary>Will this pile raise something at the start of the next round?</summary>
        public bool WillSpawnNextRound(SummoningPile pile) => !pile.Destroyed && !pile.Quiet && PileScheduled(pile, Round + 1);

        /// <summary>The "?" cards: what's due to appear at the start of next round, and where.</summary>
        public IEnumerable<SpawnWarning> Warnings() =>
            piles.Where(WillSpawnNextRound).Select(p => new SpawnWarning { Zone = p.Zone, Slot = FreeEnemySlot(p.Zone), Unit = p.Revealed ? p.Next : null });

        int FreeEnemySlot(int zone)
        {
            for (int slot = 0; slot < SlotsPerSide; slot++)
                if (EnemyAt(zone, slot) == null) return slot;
            return -1;
        }

        bool ValidSlot(int zone, int slot) => zone >= 0 && zone < ZoneCount && slot >= 0 && slot < SlotsPerSide;

        // ------------------------------------------------------------------ playing cards

        /// <summary>Why a card can't be played there (null if it can).</summary>
        public string PlayProblem(BattleCard card, BattleTarget target)
        {
            if (Outcome != ZoneBattleOutcome.Ongoing) return "The battle is over.";
            if (!hand.Contains(card)) return "That card isn't in your hand.";
            if (card.Cost > Energy) return "Not enough energy.";
            var unit = target.Kind == BattleTarget.TargetKind.Unit ? Unit(target.UnitId) : null;
            switch (card.Kind)
            {
                case BattleCardKind.Unit:
                    if (target.Kind != BattleTarget.TargetKind.Slot || !ValidSlot(target.Zone, target.Slot)) return "Put units in one of your slots.";
                    return FriendlyAt(target.Zone, target.Slot) != null ? "That slot is taken." : null;
                case BattleCardKind.Modifier:
                    return unit == null || unit.Side != ZoneSide.Friendly ? "Play it on one of your units." : null;
                case BattleCardKind.Damage:
                    if (target.Kind == BattleTarget.TargetKind.Pile)
                        return target.Zone < 0 || target.Zone >= ZoneCount || piles[target.Zone].Destroyed ? "There's no pile there." : null;
                    return unit == null || unit.Side != ZoneSide.Enemy ? "Aim it at an enemy or a pile." : null;
                case BattleCardKind.Heal:
                    if (target.Kind == BattleTarget.TargetKind.Camp) return null;
                    return unit == null || unit.Side != ZoneSide.Friendly ? "Heal one of your units, or the camp." : null;
                case BattleCardKind.Move:
                    if (unit == null || unit.Side != ZoneSide.Friendly) return "Move one of your units.";
                    if (!ValidSlot(target.Zone, target.Slot)) return "Move it to one of your slots.";
                    return FriendlyAt(target.Zone, target.Slot) != null ? "That slot is taken." : null;
                default:
                    return "That card can't be played.";
            }
        }

        public bool CanPlay(BattleCard card, BattleTarget target) => PlayProblem(card, target) == null;

        /// <summary>Plays a card. Returns why not, or null when it was played.</summary>
        public string Play(BattleCard card, BattleTarget target)
        {
            var problem = PlayProblem(card, target);
            if (problem != null) return problem;
            hand.Remove(card);
            Energy -= card.Cost;
            var def = card.Def;
            var unit = target.Kind == BattleTarget.TargetKind.Unit ? Unit(target.UnitId) : null;
            Log(ZoneBattleEvent.EventKind.Played, unit?.Id ?? 0, 0, target.Zone, card.Cost, $"Played {card.Name}.");

            switch (card.Kind)
            {
                case BattleCardKind.Unit:
                    PlaceUnit(card, target.Zone, target.Slot);
                    return null; // the card stays on the board with its unit
                case BattleCardKind.Modifier:
                    Modify(unit, def.Stat, def.Amount);
                    break;
                case BattleCardKind.Damage:
                    if (target.Kind == BattleTarget.TargetKind.Pile) HitPile(piles[target.Zone], def.Amount, null);
                    else Hit(unit, def.Amount, def.DamageType, null, isAttack: false);
                    break;
                case BattleCardKind.Heal:
                    if (target.Kind == BattleTarget.TargetKind.Camp) HealCamp(def.Amount);
                    else Heal(unit, def.Amount);
                    break;
                case BattleCardKind.Move:
                    unit.Zone = target.Zone;
                    unit.Slot = target.Slot;
                    break;
            }
            discard.Add(card);
            return null;
        }

        void PlaceUnit(BattleCard card, int zone, int slot)
        {
            ZoneUnit unit;
            if (card.Hero != null)
            {
                var stats = StatsFor(card.Hero);
                unit = new ZoneUnit(nextId++, card.Hero.Name, ZoneSide.Friendly, stats, card, null);
                if (card.Hero.Hp > 0) unit.Hp = Math.Min(unit.MaxHp, card.Hero.Hp); // they come in with the wounds they have
            }
            else
            {
                unit = new ZoneUnit(nextId++, card.Def.Name, ZoneSide.Friendly, card.Def.Unit ?? new UnitStats(), card, null);
            }
            unit.Zone = zone;
            unit.Slot = slot;
            units.Add(unit);
        }

        void Modify(ZoneUnit unit, UnitStat stat, int amount)
        {
            var s = unit.Stats;
            switch (stat)
            {
                case UnitStat.MaxHp:
                    s.MaxHp += amount;
                    unit.Hp += amount;
                    break;
                case UnitStat.Attack: s.Attack += amount; break;
                case UnitStat.Shield: s.Shield += amount; break;
                case UnitStat.Retaliate: s.Retaliate += amount; break;
                case UnitStat.MultiTarget: s.MultiTarget += amount; break;
            }
        }

        void Heal(ZoneUnit unit, int amount)
        {
            int healed = Math.Min(amount, unit.MaxHp - unit.Hp);
            unit.Hp += healed;
            Log(ZoneBattleEvent.EventKind.Healed, 0, unit.Id, unit.Zone, healed, $"{unit.Name} heals {healed}.");
            Stamp(unit.Hp, unit.Stats.Shield);
        }

        void HealCamp(int amount)
        {
            int healed = Math.Min(amount, CampMaxHp - CampHp);
            CampHp += healed;
            Log(ZoneBattleEvent.EventKind.Healed, 0, 0, 0, healed, $"The camp is patched up (+{healed}).");
            Stamp(CampHp, 0);
        }

        // ------------------------------------------------------------------ the fight

        /// <summary>Plays out the round, then starts the next one. Returns what happened, in order.</summary>
        public IReadOnlyList<ZoneBattleEvent> Fight()
        {
            if (Outcome != ZoneBattleOutcome.Ongoing) return Array.Empty<ZoneBattleEvent>();
            int from = events.Count;
            Resolve();
            if (Outcome == ZoneBattleOutcome.Ongoing)
            {
                discard.AddRange(hand);
                hand.Clear();
                BeginRound();
            }
            return events.Skip(from).ToList();
        }

        /// <summary>The fight itself: zone by zone, rank by rank from the front, the friendly unit then the enemy.</summary>
        void Resolve()
        {
            for (int zone = 0; zone < ZoneCount; zone++)
            {
                for (int rank = 0; rank < SlotsPerSide; rank++)
                {
                    var friend = FriendlyAt(zone, FrontSlot - rank);
                    if (friend != null && friend.Alive) FriendlyStrikes(friend);
                    if (Outcome != ZoneBattleOutcome.Ongoing) return;
                    var foe = EnemyAt(zone, rank);
                    if (foe != null && foe.Alive) EnemyStrikes(foe);
                    if (Outcome != ZoneBattleOutcome.Ongoing) return;
                }
            }
        }

        void FriendlyStrikes(ZoneUnit unit)
        {
            if (unit.Attack <= 0) return;
            var targets = EnemiesIn(unit.Zone).Take(Math.Max(1, unit.Stats.MultiTarget)).ToList();
            if (targets.Count == 0)
            {
                // Nothing left standing in the way: the pile itself.
                var pile = piles[unit.Zone];
                if (!pile.Destroyed) HitPile(pile, unit.Attack, unit);
                return;
            }
            foreach (var target in targets)
            {
                if (!unit.Alive || Outcome != ZoneBattleOutcome.Ongoing) return;
                if (target.Alive) Hit(target, unit.Attack, unit.Stats.AttackType, unit, isAttack: true);
            }
        }

        void EnemyStrikes(ZoneUnit unit)
        {
            if (unit.Attack <= 0) return;
            var targets = FriendliesIn(unit.Zone).Take(Math.Max(1, unit.Stats.MultiTarget)).ToList();
            if (targets.Count == 0)
            {
                HitCamp(unit);
                return;
            }
            foreach (var target in targets)
            {
                if (!unit.Alive || Outcome != ZoneBattleOutcome.Ongoing) return;
                if (target.Alive) Hit(target, unit.Attack, unit.Stats.AttackType, unit, isAttack: true);
            }
        }

        /// <summary>A hit on a unit: weaknesses, then hide, then shield, then health. Units' own attacks can be retaliated.</summary>
        void Hit(ZoneUnit target, int amount, DamageType type, ZoneUnit source, bool isAttack)
        {
            int damage = (int)Math.Round(amount * target.Stats.DamageMultiplier(type), MidpointRounding.AwayFromZero);
            if (damage > 0 && target.Stats.Hide > 0) damage = Math.Max(1, damage - target.Stats.Hide);
            if (damage <= 0) return;
            Wound(target, damage, source, $"{source?.Name ?? "A card"} hits {target.Name} for {damage}.");

            if (isAttack && source != null && source.Alive && target.Stats.Retaliate > 0)
            {
                int back = target.Stats.Retaliate;
                Log(ZoneBattleEvent.EventKind.Retaliated, target.Id, source.Id, target.Zone, back, $"{target.Name} hits back for {back}.");
                Wound(source, back, target, null);
            }
        }

        void Wound(ZoneUnit target, int damage, ZoneUnit source, string text)
        {
            int soaked = Math.Min(target.Stats.Shield, damage);
            target.Stats.Shield -= soaked;
            target.Hp -= damage - soaked;
            damageTaken[target.Id] = (damageTaken.TryGetValue(target.Id, out var d) ? d : 0) + damage;
            if (text != null) Log(ZoneBattleEvent.EventKind.Hit, source?.Id ?? 0, target.Id, target.Zone, damage, text);
            Stamp(target.Hp, target.Stats.Shield);
            if (!target.Alive) Die(target);
            else if (target.Side == ZoneSide.Enemy) MaybeCallForHelp(target);
        }

        void HitPile(SummoningPile pile, int amount, ZoneUnit source)
        {
            if (pile.Destroyed || amount <= 0) return;
            pile.Hp = Math.Max(0, pile.Hp - amount);
            pileDamage[pile.Zone] = (pileDamage.TryGetValue(pile.Zone, out var d) ? d : 0) + amount;
            Log(ZoneBattleEvent.EventKind.PileHit, source?.Id ?? 0, 0, pile.Zone, amount, $"{source?.Name ?? "A card"} hits the {pile.Name} for {amount}.");
            Stamp(pile.Hp, 0);
            if (!pile.Destroyed) return;
            Log(ZoneBattleEvent.EventKind.PileDestroyed, 0, 0, pile.Zone, 0, $"The {pile.Name} is destroyed!");
            if (piles.All(p => p.Destroyed)) Win();
        }

        void HitCamp(ZoneUnit source)
        {
            int damage = Math.Min(source.Attack, CampHp);
            CampHp -= damage;
            campDamage += damage;
            Log(ZoneBattleEvent.EventKind.CampHit, source.Id, 0, source.Zone, damage, $"{source.Name} reaches the camp and hits it for {damage}.");
            Stamp(CampHp, 0);
            if (CampHp > 0) return;
            Outcome = ZoneBattleOutcome.Defeat;
            Log(ZoneBattleEvent.EventKind.Lost, 0, 0, 0, 0, "The camp has fallen.");
        }

        void Win()
        {
            foreach (var enemy in Enemies.ToList())
            {
                units.Remove(enemy);
                if (enemy.Enemy != null) defeatedEnemies.Add(enemy.Enemy);
                Log(ZoneBattleEvent.EventKind.Crumbled, 0, enemy.Id, enemy.Zone, 0, $"{enemy.Name} crumbles to dust.");
            }
            Outcome = ZoneBattleOutcome.Victory;
            Log(ZoneBattleEvent.EventKind.Won, 0, 0, 0, 0, "Every pile is destroyed. Victory!");
        }

        void Die(ZoneUnit unit)
        {
            units.Remove(unit);
            if (unit.Side == ZoneSide.Enemy)
            {
                if (unit.Enemy != null) defeatedEnemies.Add(unit.Enemy);
                Log(ZoneBattleEvent.EventKind.Died, 0, unit.Id, unit.Zone, 0, $"{unit.Name} is destroyed.");
                return;
            }

            if (unit.Hero != null) fallenHeroes.Add(unit.Hero);
            else discard.Add(unit.Card); // militia aren't named: the card comes back, it's just someone else next time
            // The pile in that zone can raise them.
            var pile = piles[unit.Zone];
            string rises = string.Empty;
            if (!pile.Destroyed)
            {
                pile.Queue.Insert(0, unit.AsRisen());
                pile.Budget++;
                rises = $" The {pile.Name} will raise them.";
            }
            Log(ZoneBattleEvent.EventKind.Died, 0, unit.Id, unit.Zone, 0, $"{unit.Name} has fallen.{rises}");
        }

        /// <summary>Bosses like the Barrow Boar call for help once, when they drop to half health.</summary>
        void MaybeCallForHelp(ZoneUnit enemy)
        {
            var def = enemy.Enemy;
            if (enemy.CalledForHelp || def?.HalfHpSummonId == null || def.HalfHpSummonCount <= 0 || enemy.Hp * 2 > enemy.MaxHp) return;
            enemy.CalledForHelp = true;
            if (setup.Content == null || !setup.Content.Enemies.TryGet(def.HalfHpSummonId, out var help)) return;
            Log(ZoneBattleEvent.EventKind.CalledForHelp, enemy.Id, 0, enemy.Zone, def.HalfHpSummonCount, $"{enemy.Name} calls for help!");
            for (int i = 0; i < def.HalfHpSummonCount; i++)
                if (!BringIn(UnitTemplate.ForEnemy(help), enemy.Zone)) break;
        }

        // ------------------------------------------------------------------ rounds and spawning

        void BeginRound()
        {
            Round++;
            Energy = setup.EnergyPerRound;
            Log(ZoneBattleEvent.EventKind.RoundStarted, 0, 0, 0, Round, $"Round {Round}.");
            foreach (var pile in piles.Where(p => !p.Destroyed && !p.Quiet && PileScheduled(p, Round)))
                if (FreeEnemySlot(pile.Zone) >= 0) BringIn(pile.TakeNext(), pile.Zone);
            Draw(setup.HandSize - hand.Count);

            // Undo goes back to here.
            damageTaken.Clear();
            pileDamage.Clear();
            campDamage = 0;
            roundStart = Clone();
            roundStartEvents = events.Count;
        }

        /// <summary>Puts an enemy in the front-most free slot of a zone. False if the zone is full.</summary>
        bool BringIn(UnitTemplate template, int zone)
        {
            int slot = FreeEnemySlot(zone);
            if (slot < 0) return false;
            var unit = new ZoneUnit(nextId++, template.Name, ZoneSide.Enemy, template.Stats, null, template) { Zone = zone, Slot = slot };
            units.Add(unit);
            Log(template.IsRisen ? ZoneBattleEvent.EventKind.Rose : ZoneBattleEvent.EventKind.Spawned, 0, unit.Id, zone, 0,
                template.IsRisen ? $"{unit.Name} rises from the {piles[zone].Name}!" : $"{unit.Name} rises from the {piles[zone].Name}.");
            return true;
        }

        void Draw(int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (drawPile.Count == 0)
                {
                    if (discard.Count == 0) return;
                    drawPile.AddRange(discard);
                    discard.Clear();
                    Shuffle(drawPile);
                }
                hand.Add(drawPile[drawPile.Count - 1]);
                drawPile.RemoveAt(drawPile.Count - 1);
            }
        }

        void Shuffle(List<BattleCard> cards)
        {
            for (int i = cards.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (cards[i], cards[j]) = (cards[j], cards[i]);
            }
        }

        /// <summary>Notes the health (and shield) the last event left its target on.</summary>
        void Stamp(int hp, int shield)
        {
            var last = events[events.Count - 1];
            last.HpAfter = Math.Max(0, hp);
            last.ShieldAfter = shield;
        }

        void Log(ZoneBattleEvent.EventKind kind, int source, int target, int zone, int amount, string text) =>
            events.Add(new ZoneBattleEvent { Kind = kind, Round = Round, SourceId = source, TargetId = target, Zone = zone, Amount = amount, Text = text });

        // ------------------------------------------------------------------ results

        /// <summary>Heroes who came through, with the health they're left on.</summary>
        public IEnumerable<(Hero hero, int hp)> SurvivingHeroes =>
            units.Where(u => u.Side == ZoneSide.Friendly && u.Hero != null && u.Alive).Select(u => (u.Hero, u.Hp));
    }
}

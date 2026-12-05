using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>
    /// The fight screen. Heroes on the left, enemies on the right with what they'll do next, your hand and energy
    /// pips along the bottom. Cards act straight away; Fight! plays out the round. Everything the battle reports
    /// (hits, blocks, deaths...) is played back one event at a time, so you can follow what happened.
    /// </summary>
    public sealed class BattleView
    {
        readonly ModalHost modal;
        readonly Battle battle;
        readonly Action finished;

        readonly VisualElement heroesColumn = El("battle__side");
        readonly VisualElement enemiesColumn = El("battle__side battle__side--enemies");
        readonly VisualElement log = El("battle__log");
        readonly VisualElement hand = El("battle__hand");
        readonly VisualElement pips = El("battle__pips");
        readonly Label round = Text("", "battle__round");
        readonly Label order = Text("", "battle__order");
        readonly Label hint = Text("", "battle__hint");
        readonly Label piles = Text("", "battle__piles");
        readonly Label restClock = Text("", "battle__rest-clock");
        readonly VisualElement holdBox = El("battle__hold");
        readonly VisualElement restPanel = El("panel battle__rest");
        readonly VisualElement actions = El("battle__actions");

        readonly Dictionary<CombatUnit, VisualElement> plates = new Dictionary<CombatUnit, VisualElement>();
        readonly Dictionary<CombatUnit, (int hp, int block)> shown = new Dictionary<CombatUnit, (int hp, int block)>();
        List<CombatUnit> shownEnemies;
        int played;
        float wait;
        CardInstance selected;

        bool PlayingBack => played < battle.Events.Count;
        /// <summary>The round is being played out after Fight!: hands off until it finishes. (Card plays never lock the hand.)</summary>
        bool Busy => fightPlaying && PlayingBack;
        bool fightPlaying;

        /// <summary>Optional advice shown across the top of the fight, worked out fresh as it goes (the tutorial coaches the first battle).</summary>
        public static Func<Battle, string> Coach { get; set; }
        readonly Func<Battle, string> coach = Coach;
        readonly Label tip = Text("", "battle__tip");

        /// <summary>The fight on screen right now (for debugging and scripted play-tests).</summary>
        public static BattleView Current { get; private set; }

        public static void Open(ModalHost modal, Battle battle, Action finished) => Current = new BattleView(modal, battle, finished);

        BattleView(ModalHost modal, Battle battle, Action finished)
        {
            this.modal = modal;
            this.battle = battle;
            this.finished = finished;
            shownEnemies = battle.Enemies.ToList();
            played = battle.Events.Count; // the opening lines are just log text

            var header = El("battle__header", Text($"Battle: {battle.Group.Name}", "title"), round);
            var frame = El("panel battle",
                header,
                tip,
                order,
                El("battle__field", heroesColumn, log, enemiesColumn),
                hint,
                El("battle__bottom", El("battle__energy-box", pips, piles, restClock), holdBox, hand, actions),
                restPanel);
            UiKit.Show(restPanel, false);
            frame.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button == 1 && selected != null) Select(null);
            });
            modal.Open(frame, Update);
            Rebuild();
        }

        // ---------- playback ----------

        void Update(float dt)
        {
            if (!PlayingBack) return;
            wait -= dt;
            while (wait <= 0f && PlayingBack)
            {
                var e = battle.Events[played++];
                wait += Show(e);
                if (!PlayingBack)
                {
                    fightPlaying = false;
                    Rebuild();
                }
            }
        }

        /// <summary>Shows one event and returns how long to linger on it.</summary>
        float Show(BattleEvent e)
        {
            AddLog(e.Text, e.Type);
            if (e.Target != null && (e.Type != BattleEventType.Died && e.Type != BattleEventType.Summoned))
                shown[e.Target] = (e.HpAfter, e.BlockAfter);

            switch (e.Type)
            {
                case BattleEventType.CardPlayed:
                    return 0.12f;
                case BattleEventType.Hit:
                    Lunge(e.Source);
                    Flash(e.Target, "unit--hit");
                    Float(e.Target, e.Amount == 0 && e.Blocked > 0 ? "Blocked" : e.Amount.ToString(),
                        e.Crit ? "float--crit" : e.Combo ? "float--combo" : e.Effectiveness == Effectiveness.Effective ? "float--effective" : e.Amount == 0 ? "float--blocked" : "float--damage",
                        e.Crit ? "CRIT!" : e.Combo ? "COMBO!" : e.Effectiveness == Effectiveness.Effective ? "Weak spot!" : e.Effectiveness == Effectiveness.Resisted ? "Resisted" : e.Effectiveness == Effectiveness.Immune ? "Immune" : null);
                    RefreshPlate(e.Target);
                    return e.Source != null && !e.Source.IsHero ? 0.55f : 0.4f;
                case BattleEventType.Dodged:
                    Lunge(e.Source);
                    Float(e.Target, "Dodged", "float--blocked");
                    return 0.4f;
                case BattleEventType.Healed:
                case BattleEventType.Regenerated:
                    Float(e.Target, "+" + e.Amount, "float--heal");
                    RefreshPlate(e.Target);
                    return 0.3f;
                case BattleEventType.BlockGained:
                    Float(e.Target, "+" + e.Amount + " block", "float--block");
                    RefreshPlate(e.Target);
                    return 0.25f;
                case BattleEventType.StatusApplied:
                    Float(e.Target, e.Status == StatusType.None ? "Shrugs it off" : e.Status == StatusType.Stun ? "Stunned!" : e.Status.ToString(), "float--status");
                    RefreshPlate(e.Target);
                    return 0.3f;
                case BattleEventType.StatusDamage:
                    Flash(e.Target, "unit--hit");
                    Float(e.Target, e.Amount.ToString(), "float--bleed", "Bleed");
                    RefreshPlate(e.Target);
                    return 0.35f;
                case BattleEventType.Stunned:
                    Float(e.Target, "Stunned", "float--status");
                    return 0.35f;
                case BattleEventType.Rested:
                    Float(e.Target, "...", "float--status");
                    return 0.3f;
                case BattleEventType.Died:
                    shown[e.Target] = (0, 0);
                    RefreshPlate(e.Target);
                    return 0.45f;
                case BattleEventType.Summoned:
                    shownEnemies.Add(e.Target);
                    shown[e.Target] = (e.Target.MaxHp, 0);
                    RebuildUnits();
                    Flash(e.Target, "unit--arrive");
                    return 0.5f;
                case BattleEventType.WaveStarted:
                    shownEnemies = battle.Enemies.ToList();
                    foreach (var unit in shownEnemies) shown[unit] = (unit.MaxHp, 0);
                    RebuildUnits();
                    return 0.6f;
                case BattleEventType.PartyRest:
                    return 0.4f;
                case BattleEventType.CardLost:
                    Float(e.Source, "Card lost", "float--status");
                    return 0.35f;
                case BattleEventType.Recovered:
                    Float(e.Target, $"+{e.Amount} cards", "float--block");
                    return 0.3f;
                case BattleEventType.EnergyGained:
                    Float(e.Target, $"+{e.Amount} energy", "float--block");
                    return 0.25f;
                case BattleEventType.PotionDrunk:
                    Float(e.Target, "Potion!", "float--block");
                    return 0.3f;
                case BattleEventType.Encored:
                    Float(e.Target, "Encore!", "float--combo");
                    return 0.3f;
                case BattleEventType.Twist:
                    Float(e.Target, e.Source?.Species != null ? e.Source.Species.TwistName + "!" : "Deathless!", "float--combo");
                    RefreshPlate(e.Target);
                    return 0.45f;
                case BattleEventType.HeroExhausted:
                    Float(e.Target, "Exhausted", "float--status");
                    RefreshPlate(e.Target);
                    return 0.6f;
                case BattleEventType.RoundStarted:
                    return 0.15f;
                default:
                    return 0.3f;
            }
        }

        void Lunge(CombatUnit unit)
        {
            if (unit == null || !plates.TryGetValue(unit, out var plate)) return;
            string cls = unit.IsHero ? "unit--lunge-right" : "unit--lunge-left";
            plate.AddToClassList(cls);
            plate.schedule.Execute(() => plate.RemoveFromClassList(cls)).StartingIn(140);
        }

        void Flash(CombatUnit unit, string cls)
        {
            if (unit == null || !plates.TryGetValue(unit, out var plate)) return;
            plate.AddToClassList(cls);
            plate.schedule.Execute(() => plate.RemoveFromClassList(cls)).StartingIn(200);
        }

        /// <summary>A number that pops up over a unit and drifts away.</summary>
        void Float(CombatUnit unit, string text, string cls, string caption = null)
        {
            if (unit == null || !plates.TryGetValue(unit, out var plate)) return;
            var label = Text(caption == null ? text : $"{text}\n<size=14>{caption}</size>", "float " + cls);
            label.style.left = 140 + UnityEngine.Random.Range(-30, 30);
            plate.Add(label);
            label.schedule.Execute(() => label.AddToClassList("float--gone")).StartingIn(30);
            label.schedule.Execute(() => label.RemoveFromHierarchy()).StartingIn(1100);
        }

        void AddLog(string line, BattleEventType type)
        {
            if (string.IsNullOrEmpty(line)) return;
            var el = Text(line, "battle__log-line");
            if (type == BattleEventType.Victory || type == BattleEventType.Defeat || type == BattleEventType.WaveStarted) el.AddToClassList("battle__log-line--big");
            if (type == BattleEventType.RoundStarted) el.AddToClassList("battle__log-line--round");
            log.Add(el);
            while (log.childCount > 16) log.RemoveAt(0);
        }

        // ---------- building the screen ----------

        void Rebuild()
        {
            if (!PlayingBack)
            {
                shownEnemies = battle.Enemies.ToList();
                foreach (var unit in battle.Heroes.Concat(battle.Enemies)) shown[unit] = (unit.Hp, unit.Block);
            }
            if (log.childCount == 0)
                foreach (var line in battle.Log.Skip(Math.Max(0, battle.Log.Count - 6))) AddLog(line, BattleEventType.CardPlayed);

            round.text = battle.WaveCount > 1 ? $"Round {battle.Round}   ·   Wave {battle.Wave} of {battle.WaveCount}" : $"Round {battle.Round}";
            RebuildUnits();
            RebuildHand();
            RebuildActions();
        }

        void RebuildUnits()
        {
            plates.Clear();
            heroesColumn.Clear();
            heroesColumn.Add(Text("Your heroes", "battle__side-title"));
            foreach (var unit in battle.Heroes) heroesColumn.Add(BuildPlate(unit));

            enemiesColumn.Clear();
            enemiesColumn.Add(Text("Undead", "battle__side-title"));
            foreach (var unit in shownEnemies) enemiesColumn.Add(BuildPlate(unit));

            var living = battle.Heroes.Concat(battle.Enemies).Where(u => u.Alive)
                .Select((u, i) => (u, i)).OrderByDescending(x => x.u.Speed).ThenBy(x => x.u.IsHero ? 0 : 1).ThenBy(x => x.i).Select(x => x.u.Name);
            order.text = "Turn order:  " + string.Join("  >  ", living);
        }

        VisualElement BuildPlate(CombatUnit unit)
        {
            var plate = El("unit " + (unit.IsHero ? "unit--hero" : "unit--enemy"));
            if (unit.IsHero)
            {
                plate.style.borderLeftWidth = 8;
                plate.style.borderLeftColor = ColourOf(unit);
            }
            plates[unit] = plate;
            plate.userData = unit;
            if (!unit.IsHero)
                plate.RegisterCallback<ClickEvent>(_ =>
                {
                    if (selected != null && unit.Alive && !Busy) PlayOn(selected, unit);
                });
            RefreshPlate(unit);
            return plate;
        }

        void RefreshPlate(CombatUnit unit)
        {
            if (!plates.TryGetValue(unit, out var plate)) return;
            var floats = plate.Query<Label>(className: "float").ToList();
            plate.Clear();
            var (hp, block) = shown.TryGetValue(unit, out var s) ? s : (unit.Hp, unit.Block);
            bool alive = hp > 0;
            plate.EnableInClassList("unit--dead", !alive);
            plate.EnableInClassList("unit--targetable", alive && !unit.IsHero && selected != null);
            plate.EnableInClassList("unit--combo", alive && !unit.IsHero && selected != null && battle.ComboLive(selected, unit));

            var nameRow = El("row unit__top", Text(unit.Name, "unit__name"));
            if (unit.IsHero) nameRow.Add(Text($"Lv {unit.Hero.Level} {unit.Hero.Def.HeroClass}", "unit__sub"));
            else nameRow.Add(Text($"Lv {unit.Enemy.Level}", "unit__sub"));
            plate.Add(nameRow);

            if (!unit.IsHero && alive) plate.Add(IntentBadge(unit));

            var hpBar = Progress(unit.MaxHp == 0 ? 0 : (float)hp / unit.MaxHp, "hp unit__hp");
            hpBar.Add(Text($"{hp} / {unit.MaxHp}", "unit__hp-text"));
            var hpRow = El("row", hpBar);
            if (block > 0) hpRow.Add(Text(block.ToString(), "unit__block"));
            plate.Add(hpRow);

            var chips = El("row unit__chips");
            foreach (var status in unit.Statuses)
                chips.Add(Chip(StatusLabel(status.Key, status.Value), StatusTip(status.Key), "chip--status"));
            if (unit.ShrugsOffStun && unit.StatusOf(StatusType.Stun) == 0)
                chips.Add(Chip("Steady", "Just shook off a stun: can't be stunned again this round.", "chip--trait"));
            if (!unit.IsHero)
                foreach (var (label, text) in unit.Enemy.Def.Traits())
                    chips.Add(Chip(label, text, label.StartsWith("Weak") ? "chip--weak" : "chip--trait"));
            if (chips.childCount > 0) plate.Add(chips);

            if (unit.IsHero && alive && battle.UsesStamina)
            {
                int left = battle.CardsLeft(unit);
                var stamina = Progress(unit.StartingCards == 0 ? 0 : (float)left / unit.StartingCards, "unit__stamina");
                stamina.tooltip = "Stamina: cards this hero has left. Lost cards don't come back; at none they're exhausted.";
                plate.Add(El("row unit__stamina-row", Text($"Cards {left}/{unit.StartingCards}", "unit__stamina-text"), stamina));
            }
            if (unit.IsHero && alive && unit.Exhausted)
            {
                plate.AddToClassList("unit--exhausted");
                plate.Add(Text("Exhausted: out of cards, out of the fight", "unit__info"));
            }
            else if (unit.IsHero && alive)
            {
                int attack = unit.Attack + unit.WeaponBonus;
                string reach = unit.CanReach ? $"Own attack {attack}-{attack + 1} {unit.AttackType}" : "Can't reach from the back row";
                plate.Add(Text($"{reach}   ·   {unit.Row} row   ·   Speed {unit.Speed}", "unit__info"));

                // Gear: what it adds, and the potion they carried in.
                var gear = El("row unit__gear");
                var hero = unit.Hero;
                var armour = Chip($"{hero.ArmourName} {Gear.Roman(hero.ArmourTier)}",
                    unit.ArmourBlock > 0 ? $"Armour: {unit.ArmourBlock} block at the start of every round." : "Basic armour: no extra block.", "chip--trait");
                var weapon = Chip($"{hero.WeaponName} {Gear.Roman(hero.WeaponTier)}",
                    unit.WeaponBonus > 0 ? $"Weapon: +{unit.WeaponBonus} damage on this hero's cards and own attack." : "Basic weapon: no extra damage.", "chip--trait");
                gear.Add(armour);
                gear.Add(weapon);
                if (unit.Potion != null)
                {
                    var drink = Btn($"Drink potion (+{battle.Content.Rules.PotionHeal} HP)", () => UsePotion(unit), "btn unit__potion");
                    drink.tooltip = unit.Hp < unit.MaxHp ? "Once this fight, on this hero only. Costs no energy." : "They're unhurt: save it for when they need it.";
                    drink.SetEnabled(!Busy && battle.CanUsePotion(unit));
                    gear.Add(drink);
                }
                plate.Add(gear);
            }
            foreach (var f in floats) plate.Add(f);
        }

        VisualElement IntentBadge(CombatUnit enemy)
        {
            if (Busy) return El("intent intent--waiting", Text("...", "intent__text"));
            if (enemy.StatusOf(StatusType.Stun) > 0) return El("intent intent--rest", Text("STUNNED: skips its turn", "intent__text"));
            var intent = battle.IntentOf(enemy);
            var move = intent.Move;
            string name = string.IsNullOrEmpty(move.Name) ? move.Kind.ToString() : move.Name;
            switch (intent.Kind)
            {
                case EnemyMoveKind.Attack:
                    string who = move.Target == MoveTarget.AllHeroes ? "everyone" : intent.Target?.Name ?? "?";
                    string extra = move.Status != StatusType.None ? $" + {move.Status}" : string.Empty;
                    return El("intent intent--attack",
                        Text($"{name.ToUpperInvariant()}  {intent.Range} {enemy.AttackType}{extra}", "intent__text"),
                        Text($"at {who}", "intent__target"));
                case EnemyMoveKind.Guard:
                    return El("intent intent--guard", Text($"{name.ToUpperInvariant()}: +{intent.Max} block", "intent__text"));
                case EnemyMoveKind.Summon:
                    return El("intent intent--summon", Text($"{name.ToUpperInvariant()}", "intent__text"), Text("raises more undead", "intent__target"));
                default:
                    return El("intent intent--rest", Text(name, "intent__text"));
            }
        }

        static VisualElement Chip(string text, string tip, string cls)
        {
            var chip = Text(text, "chip " + cls);
            chip.tooltip = tip;
            return chip;
        }

        static string StatusLabel(StatusType status, int amount) =>
            status == StatusType.Stun ? "Stunned" : status == StatusType.Bleed ? $"Bleed {amount}" : $"{status} {amount}";

        static string StatusTip(StatusType status)
        {
            switch (status)
            {
                case StatusType.Vulnerable: return "Takes 50% more damage. Rounds left shown.";
                case StatusType.Weak: return "Deals 25% less damage. Rounds left shown.";
                case StatusType.Stun: return "Skips its next turn.";
                case StatusType.Bleed: return "Loses this much HP at the end of the round, then one less.";
                default: return status.ToString();
            }
        }

        static readonly Color[] HeroColours =
        {
            new Color(0.20f, 0.55f, 0.62f), new Color(0.80f, 0.48f, 0.16f), new Color(0.55f, 0.35f, 0.75f), new Color(0.35f, 0.60f, 0.28f),
        };

        /// <summary>Each hero's colour, shared by their plate, their banner and their cards. Your own cards are grey.</summary>
        Color ColourOf(CombatUnit hero)
        {
            int i = hero == null ? -1 : battle.Heroes.IndexOf(hero);
            return i < 0 ? new Color(0.45f, 0.42f, 0.38f) : HeroColour(i);
        }

        /// <summary>The colour of the hero at this place in the party (also used by the party picker).</summary>
        public static Color HeroColour(int index) => HeroColours[index % HeroColours.Length];

        void RebuildHand()
        {
            pips.Clear();
            for (int i = 0; i < battle.MaxEnergy; i++) pips.Add(El(i < battle.Energy ? "pip pip--full" : "pip"));
            piles.text = battle.UsesStamina
                ? $"Deck {battle.DrawPileCount}  ·  Discard {battle.DiscardCount}  ·  Lost {battle.LostCount}"
                : $"Draw {battle.DrawPileCount}   ·   Discard {battle.DiscardCount}";
            UiKit.Show(restClock, battle.UsesStamina && battle.Outcome == BattleOutcome.Ongoing);
            int rounds = battle.RoundsUntilRest;
            restClock.text = battle.RestPending ? "Resting" : rounds <= 0 ? "Rest next round" : rounds == 1 ? "Rest after this round" : $"Rest in {rounds} rounds";
            restClock.EnableInClassList("battle__rest-clock--soon", !battle.RestPending && rounds <= 1);
            restClock.tooltip = "When the deck runs out the party rests: you choose one card to lose for the rest of the battle, and the discard pile is shuffled into a new deck.";
            RebuildRest();
            RebuildHold();

            hand.Clear();
            bool over = battle.Outcome != BattleOutcome.Ongoing && !PlayingBack;
            if (!over)
            {
                // One group per hero, in the same order (and colour) as their plates, so it's clear whose card is whose.
                var owners = battle.Heroes.Cast<CombatUnit>().ToList();
                if (battle.Hand.Any(c => c.Owner == null)) owners.Add(null);
                foreach (var owner in owners)
                {
                    var cards = battle.Hand.Where(c => c.Owner == owner).ToList();
                    if (owner != null && !owner.Fighting && cards.Count == 0) continue;
                    var group = El("hgroup");
                    var banner = Text(owner == null ? "You" : !owner.Alive ? $"{owner.Name} (fallen)" : owner.Exhausted ? $"{owner.Name} (exhausted)" : owner.Name, "hgroup__banner");
                    banner.style.backgroundColor = ColourOf(owner);
                    group.Add(banner);
                    var row = El("hgroup__cards");
                    if (cards.Count == 0) row.Add(Text("No cards\nthis round", "hgroup__empty"));
                    foreach (var card in cards)
                    {
                        var el = BuildCard(card);
                        bool playable = battle.CanPlay(card) && !Busy;
                        el.EnableInClassList("card--disabled", !playable);
                        el.EnableInClassList("bcard--selected", card == selected);
                        el.EnableInClassList("bcard--combo-live", playable && battle.ComboLive(card));
                        var captured = card;
                        if (playable) el.RegisterCallback<ClickEvent>(_ => OnCardClicked(captured));
                        // Right-click sets the card aside for next round.
                        el.RegisterCallback<MouseDownEvent>(e =>
                        {
                            if (e.button != 1 || Busy) return;
                            e.StopPropagation();
                            HoldCard(captured);
                        });
                        row.Add(el);
                    }
                    group.Add(row);
                    hand.Add(group);
                }
            }
            hint.text = battle.RestPending && !Busy ? "The party is resting: choose the cards each hero loses, then press Rest."
                : selected != null ? $"Choose an enemy for {selected.Def.Name}  (right-click to cancel)"
                : battle.Outcome != BattleOutcome.Ongoing || Busy ? string.Empty
                : battle.Energy > 0 && battle.Hand.Any(battle.CanPlay) ? "Play cards, then press Fight! Right-click a card to hold it for next round."
                : "Out of moves. Press Fight!";
            string advice = Busy ? null : coach?.Invoke(battle);
            if (!string.IsNullOrEmpty(advice)) tip.text = advice;
            UiKit.Show(tip, coach != null && battle.Outcome == BattleOutcome.Ongoing);
        }

        /// <summary>The Hold slot: a card set aside this round starts next round's hand. Click it to take it back.</summary>
        void RebuildHold()
        {
            holdBox.Clear();
            bool show = battle.Outcome == BattleOutcome.Ongoing && battle.HoldSlots > 0;
            UiKit.Show(holdBox, show);
            if (!show) return;
            holdBox.Add(Text("HOLD", "battle__hold-label"));
            foreach (var card in battle.Held)
            {
                var el = BuildCard(card);
                el.AddToClassList("bcard--held");
                el.tooltip = "Kept for next round. Click to put it back in your hand.";
                el.RegisterCallback<ClickEvent>(_ => UnholdCard(card));
                holdBox.Add(el);
            }
            for (int i = battle.Held.Count; i < battle.HoldSlots; i++)
                holdBox.Add(Text("Right-click a card to keep it for next round", "battle__hold-empty"));
        }

        /// <summary>Same as right-clicking a card: sets it aside for next round.</summary>
        public void HoldCard(CardInstance card)
        {
            if (Busy) return;
            if (!battle.Hold(card))
            {
                if (battle.Held.Count >= battle.HoldSlots) hint.text = "The Hold slot is full: click the held card to take it back first.";
                return;
            }
            if (selected == card) selected = null;
            RebuildHand();
        }

        public void UnholdCard(CardInstance card)
        {
            if (Busy || !battle.Unhold(card)) return;
            RebuildHand();
        }

        /// <summary>The rest: the deck has run out, and each hero chooses one of two cards to lose.</summary>
        void RebuildRest()
        {
            bool show = battle.RestPending && !Busy && battle.Outcome == BattleOutcome.Ongoing;
            UiKit.Show(restPanel, show);
            restPanel.Clear();
            if (!show) return;
            restPanel.Add(Text("THE PARTY RESTS", "objective__label"));
            restPanel.Add(Text(battle.RestLossesPerHero == 1 ? "Each hero loses one card" : $"Each hero loses {battle.RestLossesPerHero} cards", "title"));
            restPanel.Add(Text($"The deck has run out. Choose {(battle.RestLossesPerHero == 1 ? "one card" : battle.RestLossesPerHero + " cards")} for each hero to lose for the rest of this battle; "
                + "everything else is shuffled into a new deck. A hero with no cards left is exhausted.", "subtle battle__rest-text"));
            var row = El("battle__rest-cards");
            foreach (var hero in battle.RestingHeroes)
            {
                var group = El("battle__rest-hero");
                var banner = Text(hero.Name, "hgroup__banner");
                banner.style.backgroundColor = ColourOf(hero);
                group.Add(banner);
                var cards = El("row");
                var picks = battle.RestPicksFor(hero);
                foreach (var card in battle.RestChoices.Where(c => c.Owner == hero))
                {
                    var el = BuildCard(card);
                    el.EnableInClassList("bcard--to-lose", picks.Contains(card));
                    el.EnableInClassList("bcard--kept", picks.Count == battle.RestLossesFor(hero) && !picks.Contains(card));
                    if (picks.Contains(card)) el.Add(Text("LOSE", "bcard__lose-tag"));
                    el.RegisterCallback<ClickEvent>(_ => ChooseLost(card));
                    cards.Add(el);
                }
                group.Add(cards);
                int left = battle.CardsLeft(hero) - battle.RestLossesFor(hero);
                group.Add(Text(left <= 0 ? $"{hero.Name} will be exhausted!" : $"{hero.Name} keeps {left}", left <= 0 ? "battle__rest-note battle__rest-note--warn" : "battle__rest-note"));
                row.Add(group);
            }
            restPanel.Add(row);
            var rest = Btn(battle.RestReady ? "Rest" : "Choose cards for each hero", FinishRest, "btn btn--fight battle__rest-button");
            rest.SetEnabled(battle.RestReady);
            restPanel.Add(rest);
        }

        /// <summary>Same as clicking a card in the rest panel: marks it as the one its hero loses.</summary>
        public void ChooseLost(CardInstance card)
        {
            if (Busy || !battle.ChooseLost(card)) return;
            RebuildRest();
        }

        /// <summary>Same as pressing Rest: loses the chosen cards and draws the new hand.</summary>
        public void FinishRest()
        {
            if (Busy || !battle.FinishRest()) return;
            wait = 0f;
            RebuildUnits();
            RebuildHand();
            RebuildActions();
        }

        VisualElement BuildCard(CardInstance card)
        {
            var def = card.Def;
            int power = card.Owner?.CardPower ?? 0;
            var el = El("bcard bcard--" + def.DamageType.ToString().ToLowerInvariant() + (def.DealsDamage ? string.Empty : " bcard--support"));
            int cost = battle.CostOf(card);
            var costLabel = Text(cost.ToString(), "bcard__cost" + (cost < def.Cost ? " bcard__cost--free" : string.Empty));
            el.Add(El("bcard__head", costLabel, Text(def.Name, "bcard__name")));
            el.Add(Text(Summary(def, power, card.Owner?.Name), "bcard__summary"));
            if (def.ComboText != null) el.Add(Text("Combo: " + def.ComboText, "bcard__combo"));
            // A signature card shows its species twist in place of the flavour text (which moves to the tooltip).
            var twist = battle.TwistOf(card);
            if (twist != null) el.Add(Text($"{twist.Name} {twist.TwistName}: {twist.TwistText}", "bcard__twist"));
            else el.Add(Text(def.Text, "bcard__text"));
            if (def.Lost && battle.UsesStamina)
            {
                el.AddToClassList("bcard--lost");
                el.Add(Text(card.IsCopy ? "COPY" : def.Signature ? "SIGNATURE" : "ONE USE", "bcard__lost-tag"));
            }
            if (twist != null) el.AddToClassList("bcard--signature");
            var stripe = Text(card.OwnerName, "bcard__owner");
            stripe.style.backgroundColor = ColourOf(card.Owner);
            el.Add(stripe);
            el.tooltip = twist != null ? $"{def.Text}\n\n{twist.Name} signature: {twist.TwistText}" : def.Text;
            return el;
        }

        /// <summary>The card's numbers in short, e.g. "4-6 Slash, Block 3".</summary>
        static string Summary(CardDef def, int power, string owner)
        {
            var parts = new List<string>();
            if (def.DealsDamage)
            {
                int min = def.DamageMin + power, max = def.DamageMax + power;
                parts.Add((def.Target == CardTarget.AllEnemies ? "All: " : string.Empty) + (min == max ? $"{min}" : $"{min}-{max}") + $" {def.DamageType}");
            }
            if (def.Block > 0) parts.Add(def.WholeParty || owner == null ? $"Block all {def.Block + power}" : $"Block {owner} {def.Block + power}");
            if (def.Heal > 0) parts.Add(def.WholeParty || owner == null ? $"Heal all {def.Heal + power}" : $"Heal {owner} {def.Heal + power}");
            if (def.Recover > 0) parts.Add($"Recover {def.Recover}");
            if (def.GainEnergy > 0) parts.Add($"+{def.GainEnergy} energy");
            if (def.Encore) parts.Add("Encore");
            if (def.DealsDamage && def.DamageType == DamageType.Blunt) parts.Add("Staggers");
            if (def.Status != StatusType.None) parts.Add(StatusLabel(def.Status, def.StatusAmount) + (!def.DealsDamage && def.Target == CardTarget.AllEnemies ? " (all)" : string.Empty));
            return string.Join("\n", parts);
        }

        void RebuildActions()
        {
            actions.Clear();
            if (battle.Outcome == BattleOutcome.Ongoing)
            {
                var fight = Btn("Fight!", PressFight, "btn btn--fight");
                fight.SetEnabled(!Busy && !battle.RestPending);
                actions.Add(fight);
                var retreat = Btn("Retreat", () =>
                {
                    if (Busy) return;
                    battle.Retreat();
                    Rebuild();
                }, "btn btn--secondary");
                retreat.SetEnabled(!Busy);
                actions.Add(retreat);
            }
            else if (!PlayingBack)
            {
                string result = battle.Outcome == BattleOutcome.Victory ? "Victory!" : battle.Outcome == BattleOutcome.Defeat ? "Defeat..." : battle.Outcome == BattleOutcome.Exhausted ? "Exhausted" : "Retreated";
                actions.Add(Text(result, "battle__result " + (battle.Outcome == BattleOutcome.Victory ? "battle__result--win" : "battle__result--loss")));
                actions.Add(Btn("Continue", () =>
                {
                    modal.Close();
                    finished?.Invoke();
                }, "btn btn--fight"));
            }
        }

        // ---------- playing cards ----------

        /// <summary>Plays out the round (the Fight! button).</summary>
        public void PressFight()
        {
            if (Busy || battle.Outcome != BattleOutcome.Ongoing) return;
            Select(null);
            fightPlaying = true;
            battle.Fight();
            wait = 0f;
            RebuildHand();
            RebuildActions();
            RebuildUnits();
        }

        /// <summary>Same as clicking a card in the hand.</summary>
        public void ClickCard(CardInstance card) => OnCardClicked(card);

        /// <summary>Same as clicking an enemy while a card waits for a target.</summary>
        public void ClickEnemy(CombatUnit enemy)
        {
            if (selected != null && enemy.Alive && !Busy) PlayOn(selected, enemy);
        }

        void OnCardClicked(CardInstance card)
        {
            if (Busy) return;
            if (selected == card)
            {
                Select(null);
                return;
            }
            if (card.Def.NeedsTarget && battle.Enemies.Count(e => e.Alive) > 1)
            {
                Select(card);
                return;
            }
            PlayOn(card, null);
        }

        /// <summary>Same as the hero's Drink potion button.</summary>
        public void UsePotion(CombatUnit hero)
        {
            if (Busy || !battle.UsePotion(hero)) return;
            wait = 0f;
            RebuildActions();
            foreach (var unit in plates.Keys.ToList()) RefreshPlate(unit);
        }

        void PlayOn(CardInstance card, CombatUnit target)
        {
            selected = null;
            if (!battle.Play(card, target)) return;
            wait = 0f;
            RebuildHand();
            RebuildActions();
            foreach (var unit in plates.Keys.ToList()) RefreshPlate(unit);
        }

        void Select(CardInstance card)
        {
            selected = card;
            RebuildHand();
            foreach (var unit in plates.Keys.ToList()) RefreshPlate(unit);
        }
    }
}

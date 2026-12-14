using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>
    /// The zone battle screen (Docs/REWORK.md). One row per zone: the camp on the far left, your three slots, the
    /// enemy's three slots and the summoning pile on the right. Pick a card from your hand, then click where it goes;
    /// the numbers above every unit, pile and the camp show what this round's fight will do (a red X: it won't survive).
    /// Undo takes back the round's cards; Fight! plays the round out, one blow at a time.
    /// </summary>
    public sealed class ZoneBattleView
    {
        readonly ModalHost modal;
        readonly ZoneBattle battle;
        readonly string title;
        readonly Action finished;

        readonly VisualElement camp = El("zb__camp");
        readonly VisualElement zones = El("zb__zones");
        readonly VisualElement log = El("battle__log zb__log");
        readonly VisualElement hand = El("battle__hand zb__hand");
        readonly VisualElement pips = El("battle__pips");
        readonly Label deckInfo = Text("", "battle__piles");
        readonly Label round = Text("", "battle__round");
        readonly Label hint = Text("", "battle__hint");
        readonly VisualElement actions = El("battle__actions");

        // What's on screen, by unit id / zone, so the fight can be played back in place.
        readonly Dictionary<int, UnitPlate> plates = new Dictionary<int, UnitPlate>();
        readonly Dictionary<int, UnitPlate> pilePlates = new Dictionary<int, UnitPlate>();
        UnitPlate campPlate;

        BattleCard selected;
        ZoneUnit moving; // a Move card's unit, waiting for where it goes
        int logged;
        int playback = -1; // the next event to play back after Fight!, or -1 when not playing
        float wait;

        sealed class UnitPlate
        {
            public VisualElement Root;
            public Label Hp;
            public Label Shield;
            public int MaxHp;
            public bool Enemy;
        }

        /// <summary>The fight on screen (for scripted play-tests).</summary>
        public static ZoneBattleView Current { get; private set; }

        public static void Open(ModalHost modal, ZoneBattle battle, string title, Action finished) =>
            Current = new ZoneBattleView(modal, battle, title, finished);

        ZoneBattleView(ModalHost modal, ZoneBattle battle, string title, Action finished)
        {
            this.modal = modal;
            this.battle = battle;
            this.title = title;
            this.finished = finished;

            var header = El("battle__header", Text($"Battle: {title}", "title"), round);
            var frame = El("panel battle zb",
                header,
                El("zb__field", camp, zones, log),
                hint,
                El("battle__bottom", El("battle__energy-box", pips, deckInfo), hand, actions));
            frame.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button == 1) Deselect();
            });
            modal.Open(frame, Update);
            Rebuild();
        }

        bool Playing => playback >= 0;

        // ------------------------------------------------------------------ drawing the board

        void Rebuild()
        {
            plates.Clear();
            pilePlates.Clear();
            var forecast = battle.Outcome == ZoneBattleOutcome.Ongoing ? battle.Forecast() : null;
            var warnings = battle.Warnings().ToList();

            round.text = $"Round {battle.Round}";
            BuildCamp(forecast);

            zones.Clear();
            for (int zone = 0; zone < battle.ZoneCount; zone++)
            {
                var row = El("zb__zone");
                for (int slot = 0; slot < ZoneBattle.SlotsPerSide; slot++) row.Add(FriendlySlot(zone, slot, forecast));
                row.Add(El("zb__divider"));
                for (int slot = 0; slot < ZoneBattle.SlotsPerSide; slot++)
                    row.Add(EnemySlot(zone, slot, forecast, warnings.FirstOrDefault(w => w.Zone == zone && w.Slot == slot)));
                row.Add(PileCell(battle.PileIn(zone), forecast));
                zones.Add(row);
            }

            RebuildHand();
            RebuildActions();
            ShowNewLog();
            hint.text = Hint();
        }

        void BuildCamp(RoundForecast forecast)
        {
            camp.Clear();
            var hp = Text($"{battle.CampHp}/{battle.CampMaxHp}", "zb__hp");
            campPlate = new UnitPlate { Root = camp, Hp = hp, MaxHp = battle.CampMaxHp };
            camp.Add(ForecastLabel(forecast?.CampDamage ?? 0, forecast != null && forecast.CampHpAfter <= 0 && forecast.CampDamage > 0, forecast?.CampHpAfter));
            camp.Add(El("zb__tent-box", El("zb__tent")));
            camp.Add(Text("Camp", "zb__name"));
            camp.Add(hp);
            camp.tooltip = "If the camp falls, the battle is lost. Enemies with nobody in front of them hit it.";
            Targetable(camp, BattleTarget.AtCamp);
        }

        VisualElement FriendlySlot(int zone, int slot, RoundForecast forecast)
        {
            var cell = El("zb__slot zb__slot--friendly");
            var unit = battle.FriendlyAt(zone, slot);
            if (unit == null)
            {
                cell.Add(Text(slot == ZoneBattle.FrontSlot ? "Front" : "", "zb__slot-label"));
                if (selected?.Kind == BattleCardKind.Unit) Targetable(cell, BattleTarget.AtSlot(zone, slot));
                else if (moving != null) Targetable(cell, BattleTarget.MoveTo(moving, zone, slot));
                return cell;
            }
            cell.Add(UnitCard(unit, forecast));
            return cell;
        }

        VisualElement EnemySlot(int zone, int slot, RoundForecast forecast, SpawnWarning warning)
        {
            var cell = El("zb__slot zb__slot--enemy");
            var unit = battle.EnemyAt(zone, slot);
            if (unit != null) cell.Add(UnitCard(unit, forecast));
            else if (warning != null)
            {
                var coming = El("zb__unit zb__unit--warning",
                    Text(warning.Unit == null ? "?" : warning.Unit.Name, warning.Unit == null ? "zb__question" : "zb__name"),
                    Text("Arrives next round", "zb__stat"));
                if (warning.Unit != null) coming.Add(Text($"HP {warning.Unit.Stats.MaxHp}   ATK {warning.Unit.Stats.Attack}", "zb__stat"));
                coming.tooltip = warning.Unit == null
                    ? "Something will rise from the pile here next round. Scouts who map the area can tell you what."
                    : $"{warning.Unit.Name} will rise from the pile here next round.";
                cell.Add(coming);
            }
            return cell;
        }

        VisualElement UnitCard(ZoneUnit unit, RoundForecast forecast)
        {
            var s = unit.Stats;
            var hp = Text($"HP {unit.Hp}/{unit.MaxHp}", "zb__hp");
            var shield = Text(s.Shield > 0 ? $"Shield {s.Shield}" : "", "zb__shield");
            var stats = new List<string> { $"ATK {s.Attack} {s.AttackType}" };
            if (s.MultiTarget > 1) stats.Add($"Hits {s.MultiTarget}");
            if (s.Retaliate > 0) stats.Add($"Retaliate {s.Retaliate}");
            if (s.Hide > 0) stats.Add($"Hide {s.Hide}");

            bool dies = forecast != null && forecast.Dies(unit);
            var card = El("zb__unit " + (unit.Side == ZoneSide.Friendly ? (unit.IsHero ? "zb__unit--hero" : "zb__unit--friendly") : unit.IsRisen ? "zb__unit--risen" : "zb__unit--enemy"),
                ForecastLabel(forecast?.Damage(unit) ?? 0, dies, forecast != null && unit.Side == ZoneSide.Friendly ? forecast.HpAfter[unit.Id] : (int?)null),
                Text(unit.Name, "zb__name"), hp, shield, Text(string.Join("   ", stats), "zb__stat"));
            if (unit.Enemy != null)
            {
                var chips = El("row unit__chips");
                foreach (var (label, text) in unit.Enemy.Traits())
                {
                    var chip = Text(label, "chip " + (label.StartsWith("Weak") ? "chip--weak" : "chip--trait"));
                    chip.tooltip = text;
                    chips.Add(chip);
                }
                if (chips.childCount > 0) card.Add(chips);
            }
            plates[unit.Id] = new UnitPlate { Root = card, Hp = hp, Shield = shield, MaxHp = unit.MaxHp, Enemy = unit.Side == ZoneSide.Enemy };

            if (unit.Side == ZoneSide.Friendly)
            {
                if (selected != null && (selected.Kind == BattleCardKind.Modifier || selected.Kind == BattleCardKind.Heal))
                    Targetable(card, BattleTarget.AtUnit(unit));
                else if (selected?.Kind == BattleCardKind.Move && moving == null && selected.Cost <= battle.Energy)
                {
                    card.AddToClassList("zb--targetable");
                    card.RegisterCallback<ClickEvent>(_ => ClickUnit(unit));
                }
                if (moving == unit) card.AddToClassList("zb__unit--moving");
            }
            else if (selected?.Kind == BattleCardKind.Damage) Targetable(card, BattleTarget.AtUnit(unit));
            return card;
        }

        VisualElement PileCell(SummoningPile pile, RoundForecast forecast)
        {
            var hp = Text($"HP {pile.Hp}/{pile.MaxHp}", "zb__hp");
            var cell = El("zb__pile" + (pile.Destroyed ? " zb__pile--destroyed" : string.Empty),
                ForecastLabel(forecast != null && forecast.PileDamage.TryGetValue(pile.Zone, out var d) ? d : 0, forecast != null && !pile.Destroyed && forecast.PileFalls(pile.Zone), null),
                Text(pile.Name, "zb__name"), hp);
            pilePlates[pile.Zone] = new UnitPlate { Root = cell, Hp = hp, MaxHp = pile.MaxHp };
            if (pile.Destroyed)
            {
                cell.Add(Text("Destroyed", "zb__stat"));
                return cell;
            }
            cell.Add(Text(pile.Quiet ? "Quiet: nothing left to raise" : $"Can raise {pile.Budget} more", "zb__stat"));
            if (battle.WillSpawnNextRound(pile)) cell.Add(Text("Raises one next round!", "zb__stat zb__stat--warn"));
            else if (!pile.Quiet && battle.Round < pile.FirstSpawnRound - 1) cell.Add(Text($"Stirs in round {pile.FirstSpawnRound}", "zb__stat"));
            cell.tooltip = "Destroy every pile to win. Your units only hit it when nothing stands in front of it; your cards can hit it any time.";
            if (selected?.Kind == BattleCardKind.Damage) Targetable(cell, BattleTarget.AtPile(pile.Zone));
            return cell;
        }

        /// <summary>The number above a unit: the damage it'll take this round (and its health after, for your side), with a red X if it won't survive.</summary>
        static VisualElement ForecastLabel(int damage, bool dies, int? hpAfter)
        {
            var box = El("zb__forecast");
            if (dies) box.Add(Text("X", "zb__x"));
            if (damage > 0) box.Add(Text($"-{damage}" + (hpAfter.HasValue && !dies ? $"  ({hpAfter})" : string.Empty), "zb__damage"));
            return box;
        }

        /// <summary>Makes an element clickable for the selected card, if the card can go there.</summary>
        void Targetable(VisualElement element, BattleTarget target)
        {
            if (selected == null || Playing) return;
            if (moving == null && selected.Kind == BattleCardKind.Move && target.Kind == BattleTarget.TargetKind.Slot) return;
            if (!battle.CanPlay(selected, target)) return;
            element.AddToClassList("zb--targetable");
            element.RegisterCallback<ClickEvent>(_ => PlayOn(target));
        }

        // ------------------------------------------------------------------ the hand

        void RebuildHand()
        {
            pips.Clear();
            for (int i = 0; i < Math.Max(3, battle.Energy); i++) pips.Add(El("pip" + (i < battle.Energy ? " pip--full" : string.Empty)));
            deckInfo.text = $"Draw {battle.DrawPileCount}   ·   Discard {battle.DiscardCount}";

            hand.Clear();
            foreach (var card in battle.Hand)
            {
                var el = El("zb__card" + (card.Hero != null ? " zb__card--hero" : string.Empty) + (card == selected ? " zb__card--selected" : string.Empty),
                    El("zb__card-top", Text(card.Cost.ToString(), "zb__cost"), Text(card.Name, "zb__card-name")),
                    Text(CardText(card), "zb__card-text"),
                    Text(KindName(card), "zb__card-kind"));
                bool affordable = card.Cost <= battle.Energy && battle.Outcome == ZoneBattleOutcome.Ongoing;
                if (!affordable || Playing) el.AddToClassList("card--disabled");
                el.RegisterCallback<ClickEvent>(_ => ClickCard(card));
                hand.Add(el);
            }
            if (battle.Hand.Count == 0) hand.Add(Text("No cards left this round.", "subtle"));
        }

        static string KindName(BattleCard card) => card.Hero != null ? $"Hero · Lv {card.Hero.Level} {card.Hero.Def.HeroClass}" : card.Kind.ToString();

        string CardText(BattleCard card)
        {
            if (card.Hero != null)
            {
                var s = ZoneBattle.HeroStats(card.Hero);
                return $"HP {card.Hero.Hp}/{s.MaxHp}\nATK {s.Attack} {s.AttackType}" + (s.Shield > 0 ? $"\nShield {s.Shield}" : string.Empty)
                    + (card.Cost == 0 ? "\nYour lead hero" : string.Empty);
            }
            if (card.Kind == BattleCardKind.Unit && card.Def.Unit != null)
                return $"HP {card.Def.Unit.MaxHp}\nATK {card.Def.Unit.Attack} {card.Def.Unit.AttackType}";
            return card.Def.Text ?? card.Name;
        }

        void RebuildActions()
        {
            actions.Clear();
            if (battle.Outcome == ZoneBattleOutcome.Ongoing || Playing)
            {
                var undo = Btn("Undo", PressUndo, "btn btn--secondary");
                undo.SetEnabled(!Playing && battle.CanUndo);
                undo.tooltip = "Take back every card played this round.";
                actions.Add(undo);
                var fight = Btn("Fight!", PressFight, "btn btn--fight");
                fight.SetEnabled(!Playing);
                actions.Add(fight);
                return;
            }
            bool won = battle.Outcome == ZoneBattleOutcome.Victory;
            actions.Add(Text(won ? "Victory!" : "The camp fell", "battle__result " + (won ? "battle__result--win" : "battle__result--loss")));
            actions.Add(Btn("Continue", () =>
            {
                modal.Close();
                Current = null;
                finished?.Invoke();
            }, "btn btn--fight"));
        }

        string Hint()
        {
            if (Playing) return "Fighting...";
            if (battle.Outcome == ZoneBattleOutcome.Victory) return "Every pile is destroyed: the rest crumble to dust.";
            if (battle.Outcome == ZoneBattleOutcome.Defeat) return "The camp has fallen. The heroes who lived will head home.";
            if (selected == null) return "Pick a card, then click where it goes. When you're happy, press Fight!";
            switch (selected.Kind)
            {
                case BattleCardKind.Unit: return $"Put {selected.Name} in one of your slots. The front slot is hit first.";
                case BattleCardKind.Damage: return "Click an enemy, or a pile (cards can hit a pile past the enemies in front of it).";
                case BattleCardKind.Heal: return "Click one of your units, or the camp.";
                case BattleCardKind.Move: return moving == null ? "Click the unit to move." : $"Click an empty slot for {moving.Name} (any zone).";
                default: return "Click one of your units.";
            }
        }

        // ------------------------------------------------------------------ clicks (public for scripted play-tests)

        public void ClickCard(BattleCard card)
        {
            if (Playing || battle.Outcome != ZoneBattleOutcome.Ongoing || card.Cost > battle.Energy) return;
            selected = selected == card ? null : card;
            moving = null;
            Rebuild();
        }

        /// <summary>Clicking one of your units while a Move card is picked: that's the one to move.</summary>
        public void ClickUnit(ZoneUnit unit)
        {
            if (selected?.Kind != BattleCardKind.Move || Playing) return;
            moving = unit;
            Rebuild();
        }

        public void PlayOn(BattleTarget target)
        {
            if (selected == null || Playing) return;
            var card = selected;
            int from = battle.Events.Count;
            if (battle.Play(card, target) != null) return;
            selected = null;
            moving = null;
            Rebuild();
            // Show what the card did straight away.
            for (int i = from; i < battle.Events.Count; i++) Animate(battle.Events[i]);
        }

        public void PressUndo()
        {
            if (Playing || !battle.Undo()) return;
            selected = null;
            moving = null;
            log.Clear();
            logged = 0;
            Rebuild();
        }

        /// <summary>Plays out the round: each blow is shown in turn, then the next round's board appears.</summary>
        public void PressFight()
        {
            if (Playing || battle.Outcome != ZoneBattleOutcome.Ongoing) return;
            selected = null;
            moving = null;
            playback = battle.Events.Count;
            ShowNewLog(); // anything played before the fight
            battle.Fight();
            wait = 0.15f;
            // Keep this round's board on screen while it plays out; only the buttons and hand change.
            RebuildHand();
            RebuildActions();
            hint.text = Hint();
            foreach (var p in plates.Values) p.Root.Q(className: "zb__forecast")?.Clear();
            foreach (var p in pilePlates.Values) p.Root.Q(className: "zb__forecast")?.Clear();
            camp.Q(className: "zb__forecast")?.Clear();
        }

        void Deselect()
        {
            if (selected == null) return;
            selected = null;
            moving = null;
            Rebuild();
        }

        // ------------------------------------------------------------------ playing the fight back

        void Update(float dt)
        {
            if (!Playing) return;
            wait -= dt;
            while (wait <= 0f && Playing)
            {
                if (playback >= battle.Events.Count || battle.Events[playback].Kind == ZoneBattleEvent.EventKind.RoundStarted)
                {
                    playback = -1; // the round's blows are done: show the new round
                    Rebuild();
                    return;
                }
                var e = battle.Events[playback++];
                AddLog(e);
                logged = playback;
                wait += Animate(e);
            }
        }

        /// <summary>Shows one event on the board and returns how long to linger on it.</summary>
        float Animate(ZoneBattleEvent e)
        {
            switch (e.Kind)
            {
                case ZoneBattleEvent.EventKind.Hit:
                case ZoneBattleEvent.EventKind.Retaliated:
                    Lunge(e.SourceId);
                    if (plates.TryGetValue(e.TargetId, out var hit))
                    {
                        hit.Hp.text = $"HP {e.HpAfter}/{hit.MaxHp}";
                        hit.Shield.text = e.ShieldAfter > 0 ? $"Shield {e.ShieldAfter}" : "";
                        Flash(hit.Root, "unit--hit");
                        Float(hit.Root, e.Amount.ToString(), "float--damage");
                    }
                    return 0.45f;
                case ZoneBattleEvent.EventKind.PileHit:
                    Lunge(e.SourceId);
                    if (pilePlates.TryGetValue(e.Zone, out var pile))
                    {
                        pile.Hp.text = $"HP {e.HpAfter}/{pile.MaxHp}";
                        Flash(pile.Root, "unit--hit");
                        Float(pile.Root, e.Amount.ToString(), "float--damage");
                    }
                    return 0.45f;
                case ZoneBattleEvent.EventKind.CampHit:
                    Lunge(e.SourceId);
                    campPlate.Hp.text = $"{e.HpAfter}/{campPlate.MaxHp}";
                    Flash(camp, "unit--hit");
                    Float(camp, e.Amount.ToString(), "float--damage");
                    return 0.55f;
                case ZoneBattleEvent.EventKind.Healed:
                    var healed = e.TargetId == 0 ? campPlate : plates.TryGetValue(e.TargetId, out var p) ? p : null;
                    if (healed != null)
                    {
                        healed.Hp.text = e.TargetId == 0 ? $"{e.HpAfter}/{healed.MaxHp}" : $"HP {e.HpAfter}/{healed.MaxHp}";
                        Float(healed.Root, "+" + e.Amount, "float--heal");
                    }
                    return 0.3f;
                case ZoneBattleEvent.EventKind.Died:
                case ZoneBattleEvent.EventKind.Crumbled:
                    if (plates.TryGetValue(e.TargetId, out var dead)) dead.Root.AddToClassList("unit--dead");
                    return 0.35f;
                case ZoneBattleEvent.EventKind.PileDestroyed:
                    if (pilePlates.TryGetValue(e.Zone, out var gone)) gone.Root.AddToClassList("zb__pile--destroyed");
                    return 0.6f;
                case ZoneBattleEvent.EventKind.Won:
                case ZoneBattleEvent.EventKind.Lost:
                    return 0.8f;
                default:
                    return 0.1f;
            }
        }

        void Lunge(int unitId)
        {
            if (unitId == 0 || !plates.TryGetValue(unitId, out var plate)) return;
            string cls = plate.Enemy ? "unit--lunge-left" : "unit--lunge-right";
            plate.Root.AddToClassList(cls);
            plate.Root.schedule.Execute(() => plate.Root.RemoveFromClassList(cls)).StartingIn(140);
        }

        static void Flash(VisualElement element, string cls)
        {
            element.AddToClassList(cls);
            element.schedule.Execute(() => element.RemoveFromClassList(cls)).StartingIn(220);
        }

        static void Float(VisualElement element, string text, string cls)
        {
            var label = Text(text, "float zb__float " + cls);
            element.Add(label);
            label.schedule.Execute(() => label.AddToClassList("float--gone")).StartingIn(30);
            label.schedule.Execute(() => label.RemoveFromHierarchy()).StartingIn(1100);
        }

        // ------------------------------------------------------------------ the log

        void ShowNewLog()
        {
            int upTo = Playing ? playback : battle.Events.Count;
            for (; logged < upTo; logged++) AddLog(battle.Events[logged]);
        }

        void AddLog(ZoneBattleEvent e)
        {
            if (e.Kind == ZoneBattleEvent.EventKind.Played && string.IsNullOrEmpty(e.Text)) return;
            string cls = e.Kind == ZoneBattleEvent.EventKind.RoundStarted ? "battle__log-line battle__log-line--round"
                : e.Kind == ZoneBattleEvent.EventKind.Won || e.Kind == ZoneBattleEvent.EventKind.Lost || e.Kind == ZoneBattleEvent.EventKind.PileDestroyed ? "battle__log-line battle__log-line--big"
                : "battle__log-line";
            log.Add(Text(e.Text, cls));
            while (log.childCount > 40) log.RemoveAt(0);
        }
    }
}

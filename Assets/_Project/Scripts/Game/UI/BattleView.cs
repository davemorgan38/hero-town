using System;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>The fight screen: heroes left, enemies right with their intents, log in the middle, hand below.</summary>
    public sealed class BattleView
    {
        readonly ModalHost modal;
        readonly Battle battle;
        readonly Action finished;
        readonly VisualElement heroesColumn = El("battle__side");
        readonly VisualElement enemiesColumn = El("battle__side");
        readonly VisualElement log = El("battle__log");
        readonly VisualElement hand = El("battle__hand");
        readonly Label energy = Text("", "battle__energy");
        readonly Label round = Text("", "subtle");
        readonly VisualElement actions = El("row");

        public static void Open(ModalHost modal, Battle battle, Action finished) => new BattleView(modal, battle, finished);

        BattleView(ModalHost modal, Battle battle, Action finished)
        {
            this.modal = modal;
            this.battle = battle;
            this.finished = finished;

            var frame = ModalHost.Frame($"Battle: {battle.Group.Name}", null,
                round,
                Text("Heroes attack on their own when their timer runs out. Play cards to boost them, then End Round. Enemies show what they will do next.", "subtle"),
                El("battle__field", heroesColumn, log, enemiesColumn),
                El("row", energy, hand),
                actions);
            frame.AddToClassList("battle");
            modal.Open(frame);
            Rebuild();
        }

        void Rebuild()
        {
            round.text = $"Round {battle.Round}";

            heroesColumn.Clear();
            heroesColumn.Add(Text("Your heroes", "unit__name"));
            foreach (var unit in battle.Heroes) heroesColumn.Add(Unit(unit, null));

            enemiesColumn.Clear();
            enemiesColumn.Add(Text("Undead", "unit__name"));
            foreach (var unit in battle.Enemies) enemiesColumn.Add(Unit(unit, battle.IntentOf(unit)));

            log.Clear();
            foreach (var line in battle.Log.Skip(Math.Max(0, battle.Log.Count - 14)))
                log.Add(Text(line, "battle__log-line"));

            energy.text = $"Energy {battle.Energy}/{Battle.StartingEnergy}";
            hand.Clear();
            foreach (var card in battle.Hand)
            {
                string footer = card.Owner.Alive ? $"{card.Owner.Name}  -  cost {card.Def.Cost}" : $"{card.Owner.Name} has fallen";
                var el = Card(card.Def.Name, card.Def.Cost.ToString(), footer, "card--play");
                el.Q(className: "card__art").Add(Text(card.Def.Text, "subtle"));
                el.Q<Label>(className: "card__art-text").style.fontSize = 22;
                el.style.width = 170;
                bool playable = battle.CanPlay(card);
                el.EnableInClassList("card--disabled", !playable);
                if (playable)
                {
                    var captured = card;
                    el.RegisterCallback<ClickEvent>(_ =>
                    {
                        battle.Play(captured);
                        Rebuild();
                    });
                }
                hand.Add(el);
            }

            actions.Clear();
            if (battle.Outcome == BattleOutcome.Ongoing)
            {
                actions.Add(Btn("End Round", () =>
                {
                    battle.EndRound();
                    Rebuild();
                }));
                actions.Add(Btn("Retreat", () =>
                {
                    battle.Retreat();
                    Rebuild();
                }, "btn btn--secondary"));
            }
            else
            {
                string result = battle.Outcome == BattleOutcome.Victory ? "Victory!" : battle.Outcome == BattleOutcome.Defeat ? "Defeat..." : "Retreated";
                actions.Add(Text(result, "title"));
                actions.Add(Btn("Continue", () =>
                {
                    modal.Close();
                    finished?.Invoke();
                }));
            }
        }

        static VisualElement Unit(CombatUnit unit, string intent)
        {
            var el = El("unit", Text(unit.Name, "unit__name"));
            if (!unit.Alive) el.AddToClassList("unit--dead");
            el.Add(Text($"HP {unit.Hp}/{unit.MaxHp}" + (unit.Block > 0 ? $"   Block {unit.Block}" : string.Empty), "body-text"));
            el.Add(Progress(unit.MaxHp == 0 ? 0 : (float)unit.Hp / unit.MaxHp, "hp"));
            if (unit.IsHero && unit.Alive)
            {
                string bonus = unit.BonusDamage > 0 ? $" (+{unit.BonusDamage})" : string.Empty;
                string when = unit.Timer <= 1 ? "attacks this round" : $"attacks in {unit.Timer} rounds";
                el.Add(Text($"{unit.Row} row - {when} for {unit.Attack}{bonus}", "subtle"));
            }
            if (intent != null && unit.Alive) el.Add(Text(intent, "unit__intent"));
            return el;
        }
    }
}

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
    /// Every hero in (or out from) town at a glance, down the right of the screen: what they're doing, what they
    /// still want (with a "!" when nobody can give it to them and they're stuck waiting), how far a scout has
    /// to go, and how much patience they have left. Click a hero for the full picture.
    /// </summary>
    public sealed class HeroRoster
    {
        readonly GameSession session;
        readonly VisualElement panel;
        readonly Label title = Text("HEROES", "objective__label roster__title");
        readonly Label summary = Text("", "roster__summary");
        readonly Button collapseButton;
        readonly ScrollView list = new ScrollView(ScrollViewMode.Vertical);
        readonly Dictionary<Hero, Row> rows = new Dictionary<Hero, Row>();
        string key;
        bool collapsed;

        sealed class Row
        {
            public VisualElement Root;
            public VisualElement Patience;
            public Label Detail;
            public VisualElement ScoutBar;
        }

        public event Action<Hero> HeroClicked;

        public HeroRoster(VisualElement root, GameSession session)
        {
            this.session = session;
            collapseButton = Btn("Hide", ToggleCollapsed, "btn btn--secondary roster__collapse");
            list.AddToClassList("roster__list");
            panel = El("panel roster", El("row roster__head", title, summary, El("top-bar__spacer"), collapseButton), list);
            root.Add(panel);
            Show(panel, false);
        }

        void ToggleCollapsed()
        {
            collapsed = !collapsed;
            collapseButton.text = collapsed ? "Show" : "Hide";
            Show(list, !collapsed);
        }

        /// <summary>Called every frame: rebuilds the rows when something changes, and keeps the bars moving.</summary>
        public void Update()
        {
            var heroes = session.Heroes.Where(h => h.IsInTown).OrderBy(h => h.Id).ToList();
            Show(panel, heroes.Count > 0);
            if (heroes.Count == 0) return;

            int ready = heroes.Count(h => h.State == HeroState.Ready);
            int stuck = heroes.Count(Stuck);
            title.text = $"HEROES {heroes.Count}";
            summary.text = string.Join("   ", new[]
            {
                ready > 0 ? $"{ready} ready" : null,
                stuck > 0 ? $"{stuck} waiting!" : null,
            }.Where(s => s != null));
            summary.EnableInClassList("roster__summary--alert", stuck > 0);

            string newKey = string.Join("|", heroes.Select(h =>
                $"{h.Id}:{h.State}:{h.Phase}:{h.TargetBuilding?.Def.Id}:{string.Join("", h.Needs.Select(n => n.Met ? "1" : "0"))}"));
            if (newKey != key)
            {
                key = newKey;
                Rebuild(heroes);
            }

            foreach (var hero in heroes)
            {
                if (!rows.TryGetValue(hero, out var row)) continue;
                SetProgress(row.Patience, hero.Patience);
                row.Patience.Q(className: "progress__fill").style.backgroundColor = PatienceColour(hero.Patience);
                if (hero.State == HeroState.Scouting && hero.ScoutingArea != null)
                {
                    float total = Mathf.Max(0.01f, session.ScoutHours(hero.ScoutingArea));
                    SetProgress(row.ScoutBar, 1f - hero.ScoutHoursLeft / total);
                    row.Detail.text = $"Scouting {hero.ScoutingArea.Name}   ·   back in {Hours(hero.ScoutHoursLeft)}";
                }
            }
        }

        /// <summary>Draws the eye to a hero's row for a moment (e.g. when they become ready to fight).</summary>
        public void Flash(Hero hero)
        {
            if (hero == null || !rows.TryGetValue(hero, out var row)) return;
            row.Root.AddToClassList("roster__row--flash");
            row.Root.schedule.Execute(() => row.Root.RemoveFromClassList("roster__row--flash")).StartingIn(1600);
            list.ScrollTo(row.Root);
        }

        /// <summary>Has unmet needs that nothing in town is meeting: they're just standing there losing patience.</summary>
        static bool Stuck(Hero hero) => hero.State == HeroState.Waiting && hero.Needs.Any(n => !n.Met);

        void Rebuild(List<Hero> heroes)
        {
            rows.Clear();
            list.Clear();
            foreach (var hero in heroes) list.Add(BuildRow(hero));
        }

        VisualElement BuildRow(Hero hero)
        {
            var row = new Row();
            var el = El("roster__row");
            el.RegisterCallback<ClickEvent>(_ => HeroClicked?.Invoke(hero));
            el.tooltip = "Click for details";
            row.Root = el;

            var (stateText, stateClass) = StateLabel(hero);
            el.Add(El("row roster__top",
                Text(hero.Name, "roster__name"),
                Text($"Lv {hero.Level} {hero.Def.HeroClass}", "roster__sub"),
                El("top-bar__spacer"),
                Text(stateText, "roster__state " + stateClass)));
            el.EnableInClassList("roster__row--stuck", Stuck(hero));
            el.EnableInClassList("roster__row--ready", hero.State == HeroState.Ready);

            el.Add(NeedChips(hero));

            row.Detail = Text("", "roster__detail");
            row.ScoutBar = Progress(0f, "roster__scout");
            if (hero.State == HeroState.Scouting)
            {
                el.Add(row.Detail);
                el.Add(row.ScoutBar);
            }
            else if (hero.State == HeroState.InBattle) el.Add(Text("Fighting right now", "roster__detail"));

            row.Patience = Progress(hero.Patience, "roster__patience");
            row.Patience.tooltip = "Patience: they leave town when it runs out. It drains fastest while they're stuck waiting.";
            bool patienceMatters = hero.State != HeroState.Scouting && hero.State != HeroState.InBattle && hero.State != HeroState.Leaving;
            if (patienceMatters) el.Add(row.Patience);

            rows[hero] = row;
            return el;
        }

        /// <summary>Small chips for the visit: needs (ticked, or "!" when stuck), the fight, then after-fight needs.</summary>
        VisualElement NeedChips(Hero hero)
        {
            var chips = El("row roster__needs");
            bool fought = hero.Phase == VisitPhase.AfterFight;
            void Need(HeroNeed need)
            {
                bool stuck = !need.Met && hero.State == HeroState.Waiting;
                var chip = Text(Panels.ShortNeed(need.Type) + (need.Met ? " ok" : stuck ? " !" : string.Empty),
                    "roster__need" + (need.Met ? " roster__need--met" : stuck ? " roster__need--stuck" : string.Empty));
                chip.tooltip = need.Met ? $"Had {HeroNeed.Describe(need.Type)}"
                    : stuck ? $"Wants {HeroNeed.Describe(need.Type)}, and nobody in town can give it to them right now"
                    : $"Wants {HeroNeed.Describe(need.Type)}";
                chips.Add(chip);
            }

            if (!fought) foreach (var need in hero.Needs) Need(need);
            var fight = Text(fought ? "FOUGHT" : "FIGHT", "roster__need roster__need--fight" + (fought ? " roster__need--met" : string.Empty));
            fight.EnableInClassList("roster__need--now", hero.State == HeroState.Ready);
            fight.tooltip = fought ? "Has had their fight" : hero.State == HeroState.Ready ? "Ready: send them to fight or scout" : "Fights once their needs are met";
            chips.Add(fight);
            if (fought) foreach (var need in hero.Needs) Need(need);
            return chips;
        }

        static (string text, string cls) StateLabel(Hero hero)
        {
            switch (hero.State)
            {
                case HeroState.Arriving: return ("Arriving", "roster__state--busy");
                case HeroState.Waiting: return ("Waiting", "roster__state--alert");
                case HeroState.WalkingToBuilding: return ($"Off to {hero.TargetBuilding?.Def.Name ?? "town"}", "roster__state--busy");
                case HeroState.Consuming: return ($"At {hero.TargetBuilding?.Def.Name ?? "a building"}", "roster__state--busy");
                case HeroState.Ready: return ("Ready to fight", "roster__state--ready");
                case HeroState.InBattle: return ("In battle", "roster__state--away");
                case HeroState.Scouting: return ("Scouting", "roster__state--away");
                case HeroState.Leaving: return ("Leaving", "roster__state--gone");
                default: return (hero.State.ToString(), "roster__state--busy");
            }
        }

        static Color PatienceColour(float patience) =>
            patience > 0.5f
                ? Color.Lerp(new Color(0.95f, 0.75f, 0.2f), new Color(0.35f, 0.75f, 0.3f), (patience - 0.5f) * 2f)
                : Color.Lerp(new Color(0.85f, 0.25f, 0.2f), new Color(0.95f, 0.75f, 0.2f), patience * 2f);

        static string Hours(float gameHours)
        {
            int minutes = Mathf.Max(0, Mathf.CeilToInt(gameHours * 60f));
            return minutes >= 60 ? $"{minutes / 60}h {minutes % 60:00}m" : $"{minutes}m";
        }
    }
}

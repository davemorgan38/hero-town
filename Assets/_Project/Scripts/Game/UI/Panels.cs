using System;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    /// <summary>One modal at a time, drawn over a dimmed screen. Panels refresh while open.</summary>
    public sealed class ModalHost
    {
        readonly VisualElement layer;
        Action<float> refresh;
        Action onClosed;

        public bool IsOpen { get; private set; }

        public ModalHost(VisualElement root)
        {
            layer = El("modal-layer");
            root.Add(layer);
            Show(layer, false);
        }

        public void Open(VisualElement content, Action<float> refreshEachFrame = null, Action closed = null)
        {
            CloseSilently();
            layer.Add(content);
            refresh = refreshEachFrame;
            onClosed = closed;
            IsOpen = true;
            Show(layer, true);
        }

        public void Close()
        {
            var closed = onClosed;
            CloseSilently();
            closed?.Invoke();
        }

        void CloseSilently()
        {
            layer.Clear();
            refresh = null;
            onClosed = null;
            IsOpen = false;
            Show(layer, false);
        }

        public void Update(float dt) => refresh?.Invoke(dt);

        public static VisualElement Frame(string title, Action close, params VisualElement[] body)
        {
            var header = El("modal__header", Text(title, "title"));
            if (close != null) header.Add(Btn("Close", close, "btn btn--secondary"));
            var frame = El("panel modal", header);
            foreach (var el in body) frame.Add(el);
            return frame;
        }
    }

    /// <summary>Builders for the smaller panels. Each returns its root and wires its own refresh.</summary>
    public static partial class Panels
    {
        /// <summary>Remembered between openings: whether the Build menu shows only buildings for where you are.</summary>
        static bool buildMenuHereOnly = true;

        /// <summary>
        /// The Build menu. Buildings whose materials you haven't discovered stay hidden, and by default it only
        /// lists buildings for where you are (town buildings in town, area buildings out in the area).
        /// </summary>
        public static void OpenBuildMenu(ModalHost modal, GameSession session, MapKind here, Action<BuildingDef> build)
        {
            var list = new ScrollView();
            list.style.maxHeight = 660;
            var filter = new Toggle(here == MapKind.Town ? "Only town buildings" : "Only buildings for out here") { value = buildMenuHereOnly };
            var hidden = Text("", "subtle");

            void Rebuild()
            {
                list.Clear();
                var unlocked = session.Content.Buildings.All.Where(d => session.IsUnlocked(d)).ToList();
                var shown = unlocked.Where(d => !buildMenuHereOnly || d.Placement == here)
                    .OrderBy(d => d.Placement != here).ThenBy(d => d.Name).ToList();
                foreach (var def in shown)
                {
                    var cost = El("row");
                    foreach (var c in def.Cost)
                    {
                        bool have = session.Spendable(c.ItemId) >= c.Amount;
                        cost.Add(Text($"{c.Amount} {session.Content.ItemName(c.ItemId)} ({session.Spendable(c.ItemId)})  ", have ? "ok" : "missing"));
                    }
                    var info = El(null,
                        Text(def.Name, "unit__name"),
                        Text(def.Description, "subtle"),
                        Text((def.Placement == MapKind.Town ? "Built in town" : "Built out in the area") + (def.RequiredTerrain != null ? $", on {def.RequiredTerrain} land only" : string.Empty) + (def.MaxCount > 0 ? $". Limit {def.MaxCount}." : string.Empty), "subtle"),
                        cost);
                    info.style.flexShrink = 1;
                    var button = Btn("Build", () => build(def));
                    button.SetEnabled(session.CanAfford(def) && !session.AtMaxCount(def));
                    list.Add(El("list-item", info, button));
                }
                if (shown.Count == 0) list.Add(Text("Nothing to build here yet.", "subtle"));

                int locked = session.Content.Buildings.All.Count(d => d.Buildable && !session.IsUnlocked(d) && (!buildMenuHereOnly || d.Placement == here));
                hidden.text = locked > 0 ? $"{locked} more building(s) will appear as you discover new materials." : string.Empty;
            }

            filter.RegisterValueChangedCallback(e =>
            {
                buildMenuHereOnly = e.newValue;
                Rebuild();
            });
            Rebuild();
            int version = session.Version;
            modal.Open(ModalHost.Frame("Build", modal.Close,
                    Text("Built buildings go into your card tray. Drag the card onto a tile to place it. Costs come from your cards first, then the town.", "subtle"),
                    filter, list, hidden),
                _ =>
                {
                    if (session.Version == version) return;
                    version = session.Version;
                    Rebuild();
                });
        }

        public static void OpenHero(ModalHost modal, GameSession session, Hero hero)
        {
            var needs = El();
            var state = Text("", "body-text");
            var gold = Text("", "body-text");
            var patience = Progress(1f);
            modal.Open(ModalHost.Frame(hero.Name, modal.Close,
                    Text($"Level {hero.Level} {hero.Def.Species} {hero.Def.HeroClass}" + (hero.Visits > 1 ? $" (visit {hero.Visits})" : string.Empty), "subtle"),
                    Text($"HP {hero.Def.MaxHp}   Attack {hero.Def.Attack} every {hero.Def.AttackInterval} round(s)   Row: {hero.Def.PreferredRow}", "subtle"),
                    state, gold, Text("Patience", "subtle"), patience, Text("Their visit", "unit__name"), needs),
                _ =>
                {
                    state.text = Describe(hero.State);
                    gold.text = $"Gold: {hero.Gold}";
                    SetProgress(patience, hero.Patience);
                    needs.Clear();
                    needs.Add(NeedSquares(session, hero));
                    foreach (var need in hero.Needs.Where(n => n.Met && n.ItemId != null))
                        needs.Add(Text($"Had the {session.Content.ItemName(need.ItemId)}" + (need.Disappointed ? " (hoped for better quality)" : string.Empty), need.Disappointed ? "missing" : "subtle"));
                });
        }

        static string Describe(HeroState state)
        {
            switch (state)
            {
                case HeroState.Arriving: return "Arriving in town";
                case HeroState.Waiting: return "Waiting for something to meet their needs";
                case HeroState.WalkingToBuilding: return "Heading to a building";
                case HeroState.Consuming: return "Enjoying themselves";
                case HeroState.Ready: return "Ready to fight!";
                case HeroState.InBattle: return "In battle";
                case HeroState.Leaving: return "Leaving town";
                default: return state.ToString();
            }
        }

        /// <summary>Choose which ready heroes fight an enemy group.</summary>
        public static void OpenHeroSelect(ModalHost modal, GameSession session, EnemyGroup group, Action<Hero[]> fight)
        {
            var chosen = session.ReadyHeroes.ToDictionary(h => h, _ => true);
            var heroList = El();
            foreach (var hero in chosen.Keys.ToList())
            {
                var toggle = new Toggle($"{hero.Name}  (Lv {hero.Level} {hero.Def.HeroClass}, HP {hero.Def.MaxHp}, {hero.Def.PreferredRow} row)") { value = true };
                toggle.RegisterValueChangedCallback(e => chosen[hero] = e.newValue);
                heroList.Add(toggle);
            }

            var enemies = El();
            foreach (var spec in group.Members)
                enemies.Add(Text($"{spec.DisplayName}  (Lv {spec.Def.Level}, HP {spec.Def.MaxHp}, hits for {spec.Def.Attack} every {spec.Def.AttackInterval} rounds)", spec.IsRisenHero ? "missing" : "body-text"));

            var fightButton = Btn("Fight!", () =>
            {
                var team = chosen.Where(kv => kv.Value).Select(kv => kv.Key).ToArray();
                if (team.Length > 0) fight(team);
            });

            modal.Open(ModalHost.Frame($"Fight: {group.Name}", modal.Close,
                Text("Enemies", "unit__name"), enemies,
                Text("Send heroes", "unit__name"),
                Text("Heroes who fall in battle are gone for good, and rise again to join the enemy.", "subtle"),
                heroList, fightButton));
        }
    }
}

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
    public static class Panels
    {
        public static void OpenBuildMenu(ModalHost modal, GameSession session, Action<BuildingDef> build)
        {
            var list = El();
            void Rebuild()
            {
                list.Clear();
                foreach (var def in session.Content.Buildings.All)
                {
                    var cost = El("row");
                    foreach (var c in def.Cost)
                    {
                        bool have = session.PlayerInventory.Has(c.ItemId, c.Amount);
                        cost.Add(Text($"{c.Amount} {session.Content.ItemName(c.ItemId)} ({session.PlayerInventory.Count(c.ItemId)})  ", have ? "ok" : "missing"));
                    }
                    var info = El(null,
                        Text(def.Name, "unit__name"),
                        Text(def.Description, "subtle"),
                        Text($"Placed in the {def.Placement} view", "subtle"),
                        cost);
                    info.style.flexShrink = 1;
                    var button = Btn("Build", () => build(def));
                    button.SetEnabled(session.CanAfford(def));
                    list.Add(El("list-item", info, button));
                }
            }
            Rebuild();
            int version = session.Version;
            modal.Open(ModalHost.Frame("Build", modal.Close,
                    Text("Built buildings go into your card tray. Drag the card onto a tile to place it.", "subtle"), list),
                _ =>
                {
                    if (session.Version == version) return;
                    version = session.Version;
                    Rebuild();
                });
        }

        public static void OpenBuilding(ModalHost modal, GameSession session, Building building)
        {
            var recipes = El();
            var status = Text("", "body-text");
            var progress = Progress(0f);
            var output = Text("", "body-text");
            var take = Btn("Take all output", () => session.TakeOutput(building), "btn btn--secondary");

            void Rebuild()
            {
                recipes.Clear();
                foreach (var id in building.Def.RecipeIds)
                {
                    var recipe = session.Content.Recipes.Get(id);
                    var inputs = El("row");
                    foreach (var input in recipe.Inputs)
                    {
                        bool have = session.PlayerInventory.Has(input.ItemId, input.Amount);
                        inputs.Add(Text($"{input.Amount} {session.Content.ItemName(input.ItemId)} ({session.PlayerInventory.Count(input.ItemId)})  ", have ? "ok" : "missing"));
                    }
                    var info = El(null, Text($"Make {recipe.Name}", "unit__name"), inputs,
                        Text($"Takes {recipe.CraftSeconds:0} seconds. Uses ingredients from your cards.", "subtle"));
                    var make = Btn("Make", () => session.StartCraft(building, recipe));
                    make.SetEnabled(session.CanCraft(building, recipe));
                    recipes.Add(El("list-item", info, make));
                }
            }

            Rebuild();
            int version = session.Version;
            modal.Open(ModalHost.Frame(building.Def.Name, modal.Close,
                    Text(building.Def.Description, "subtle"),
                    Text("Workers: none needed yet. You're running this one yourself.", "subtle"),
                    recipes, status, progress, output, take),
                _ =>
                {
                    if (building.IsCrafting)
                        status.text = building.OutputBlocked ? "Stopped: output store is full!" : $"Making {building.ActiveRecipe.Name}...";
                    else
                        status.text = "Idle";
                    SetProgress(progress, building.CraftProgress);
                    var stock = building.Output.Items.Select(s => $"{s.Amount} {session.Content.ItemName(s.ItemId)}").ToList();
                    output.text = $"Ready for heroes ({building.Def.OutputCapacity} max each): " + (stock.Count == 0 ? "nothing yet" : string.Join(", ", stock));
                    take.SetEnabled(!building.Output.IsEmpty);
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
                    Text($"Level {hero.Level} {hero.Def.Species} {hero.Def.HeroClass}", "subtle"),
                    Text($"HP {hero.Def.MaxHp}   Attack {hero.Def.Attack} every {hero.Def.AttackInterval} round(s)   Row: {hero.Def.PreferredRow}", "subtle"),
                    state, gold, Text("Patience", "subtle"), patience, Text("Needs", "unit__name"), needs),
                _ =>
                {
                    state.text = Describe(hero.State);
                    gold.text = $"Gold: {hero.Gold}";
                    SetProgress(patience, hero.Patience);
                    needs.Clear();
                    foreach (var need in hero.Needs)
                        needs.Add(Text((need.Met ? "[done] " : "[    ] ") + session.Content.ItemName(need.ItemId), need.Met ? "ok" : "missing"));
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

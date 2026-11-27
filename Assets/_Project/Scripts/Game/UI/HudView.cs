using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static HeroTown.Game.UI.UiKit;

namespace HeroTown.Game.UI
{
    public enum GameView { Area, Town }

    /// <summary>Always-on UI: top bar, objective, toasts, floating text and the card tray.</summary>
    public sealed class HudView
    {
        readonly GameSession session;
        readonly VisualElement root;
        readonly Label clock;
        readonly Label gold;
        readonly Label status;
        readonly Button viewButton;
        readonly VisualElement harvestBar;
        GameView currentView = GameView.Town;
        readonly Button pauseButton;
        readonly Button pathsButton;
        readonly Button reviewsButton;
        readonly Label workers;
        readonly Label store;
        readonly Label toolHint;
        readonly VisualElement objective;
        readonly Label objectiveTitle;
        readonly Label objectiveText;
        readonly VisualElement toasts;
        readonly VisualElement floaters;
        readonly VisualElement tray;
        readonly List<(Label label, float age)> activeFloaters = new List<(Label, float)>();
        int trayVersion = -1;

        // Drag state for building cards.
        VisualElement dragGhost;
        BuildingDef dragDef;

        public event Action<GameView> ViewRequested;
        public event Action PauseToggled;
        public event Action PathToolToggled;
        public event Action BuildClicked;
        public event Action TownStockClicked;
        public event Action ReviewsClicked;
        public event Action<Hero> HeroCardClicked;
        public event Action<BuildingDef, Vector2> BuildingCardDragged;
        public event Action<BuildingDef, Vector2> BuildingCardDropped;

        public bool IsDragging => dragDef != null;

        public HudView(VisualElement root, GameSession session)
        {
            this.root = root;
            this.session = session;

            clock = Text("", "top-bar__item");
            gold = Text("", "top-bar__item top-bar__gold");
            status = Text("", "top-bar__item subtle");
            viewButton = Btn("Leave Town", () => ViewRequested?.Invoke(currentView == GameView.Town ? GameView.Area : GameView.Town));
            pauseButton = Btn("Pause", () => PauseToggled?.Invoke(), "btn btn--secondary");
            pathsButton = Btn("Paths", () => PathToolToggled?.Invoke(), "btn btn--secondary");
            reviewsButton = Btn("Reviews", () => ReviewsClicked?.Invoke(), "btn btn--secondary");
            workers = Text("", "top-bar__item");
            root.Add(El("top-bar", Text("HERO TOWN", "top-bar__item title"), clock, gold, workers, status,
                El("top-bar__spacer"), reviewsButton, pathsButton, viewButton, pauseButton));

            store = Text("", "store-strip");
            store.tooltip = "Click to see the town's stock";
            store.RegisterCallback<ClickEvent>(_ => TownStockClicked?.Invoke());
            root.Add(store);

            harvestBar = Progress(0f, "harvest-bar");
            harvestBar.pickingMode = PickingMode.Ignore;
            root.Add(harvestBar);
            Show(harvestBar, false);
            toolHint = Text("Path tool: click or drag to lay paths (1 wood each, from your cards or the town). Right-click to remove. Esc or R to finish.", "panel tool-hint");
            toolHint.pickingMode = PickingMode.Ignore;
            root.Add(toolHint);
            Show(toolHint, false);

            objectiveTitle = Text("", "title");
            objectiveText = Text("", "body-text");
            objective = El("panel objective", Text("OBJECTIVE", "objective__label"), objectiveTitle, objectiveText);
            root.Add(objective);
            Show(objective, false);

            floaters = El();
            floaters.pickingMode = PickingMode.Ignore;
            floaters.style.position = Position.Absolute;
            floaters.style.left = floaters.style.top = floaters.style.right = floaters.style.bottom = 0;
            root.Add(floaters);

            tray = El("tray");
            root.Add(tray);

            toasts = El("toasts");
            toasts.pickingMode = PickingMode.Ignore;
            root.Add(toasts);

            root.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            root.RegisterCallback<PointerUpEvent>(OnPointerUp);
        }

        public void SetView(GameView view)
        {
            currentView = view;
            viewButton.text = view == GameView.Town ? "Leave Town" : "Enter Town";
        }

        /// <summary>The small bar over a resource while the player gathers it by hand (null hides it).</summary>
        public void ShowHarvest(Vector3? worldPos, float progress, Camera cam)
        {
            Show(harvestBar, worldPos.HasValue);
            if (!worldPos.HasValue) return;
            var screen = cam.WorldToScreenPoint(worldPos.Value);
            var panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            harvestBar.style.left = panelPos.x;
            harvestBar.style.top = panelPos.y;
            SetProgress(harvestBar, progress);
        }

        public void SetPathTool(bool on, bool available)
        {
            pathsButton.EnableInClassList("view-tab--active", on);
            pathsButton.SetEnabled(available);
            Show(toolHint, on);
        }

        public void SetObjective(string title, string text)
        {
            Show(objective, title != null);
            objectiveTitle.text = title ?? string.Empty;
            objectiveText.text = text ?? string.Empty;
        }

        public void Toast(string message, bool warning = false, float seconds = 4f)
        {
            var toast = Text(message, "panel toast" + (warning ? " toast--warning" : string.Empty));
            toasts.Add(toast);
            toast.schedule.Execute(() => toast.RemoveFromHierarchy()).StartingIn((long)(seconds * 1000));
            while (toasts.childCount > 5) toasts.RemoveAt(0);
        }

        /// <summary>A tip for the player: stays longer and is styled differently from news and warnings.</summary>
        public void Hint(string message)
        {
            var toast = Text("TIP: " + message, "panel toast toast--hint");
            toasts.Add(toast);
            toast.schedule.Execute(() => toast.RemoveFromHierarchy()).StartingIn(10000);
            while (toasts.childCount > 5) toasts.RemoveAt(0);
        }

        /// <summary>"+1 Lemon" style text that rises from a point in the world.</summary>
        public void Float(string message, Vector3 worldPos, Camera cam)
        {
            var screen = cam.WorldToScreenPoint(worldPos);
            var panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            var label = Text(message, "floater");
            label.pickingMode = PickingMode.Ignore;
            label.style.left = panelPos.x;
            label.style.top = panelPos.y;
            floaters.Add(label);
            activeFloaters.Add((label, 0f));
        }

        public void Update(float dt)
        {
            clock.text = session.Clock.Paused ? $"{session.Clock}  (paused)" : session.Clock.ToString();
            gold.text = $"{session.Gold} gold";
            status.text = session.AreaCleared ? "Area: yours" : $"Undead nearby: {session.EnemyGroups.Count}";
            pauseButton.text = session.Clock.Paused ? "Resume" : "Pause";
            workers.text = session.WorkerCapacity == 0 ? string.Empty : $"Workers {session.FreeWorkers} free / {session.Workers}";
            reviewsButton.text = session.Reviews.Count == 0 ? "Reviews" : $"Reviews {session.Rating:0.0}/5";
            workers.EnableInClassList("missing", session.UnpaidStrikes > 0);
            store.text = session.HasTown
                ? "In town: " + (session.TownStock.IsEmpty ? "nothing yet"
                    : string.Join("   ", session.TownStock.Items.Select(s => $"{s.Amount} {session.Content.ItemName(s.ItemId)}")))
                : string.Empty;
            Show(store, session.HasTown);

            for (int i = activeFloaters.Count - 1; i >= 0; i--)
            {
                var (label, age) = activeFloaters[i];
                age += dt;
                if (age > 1.2f)
                {
                    label.RemoveFromHierarchy();
                    activeFloaters.RemoveAt(i);
                    continue;
                }
                label.style.translate = new Translate(Length.Percent(-50), Length.Percent(-50 - age * 120));
                label.style.opacity = 1f - age / 1.2f;
                activeFloaters[i] = (label, age);
            }

            if (trayVersion != session.Version && !IsDragging) RebuildTray();
        }

        void RebuildTray()
        {
            trayVersion = session.Version;
            tray.Clear();
            tray.Add(Text("YOUR CARDS", "tray__label"));
            var build = Card("Build", "+", "New building", "card--build");
            build.tooltip = "Choose a building to make. It goes into your cards; drag it onto a tile.";
            build.RegisterCallback<ClickEvent>(_ => BuildClicked?.Invoke());
            tray.Add(build);

            foreach (var hero in session.ReadyHeroes)
            {
                var card = Card(hero.Name, Initials(hero.Name), $"Lv {hero.Level} {hero.Def.HeroClass}", "card--hero");
                card.RegisterCallback<ClickEvent>(_ => HeroCardClicked?.Invoke(hero));
                card.tooltip = "Ready to fight";
                tray.Add(card);
            }

            foreach (var def in session.BuildingCards)
            {
                var card = Card(def.Name, Initials(def.Name), "Drag to place", "card--building");
                var captured = def;
                card.RegisterCallback<PointerDownEvent>(evt => BeginDrag(captured, card, evt));
                tray.Add(card);
            }

            foreach (var stack in session.PlayerInventory.Items)
            {
                string name = session.Content.ItemName(stack.ItemId);
                tray.Add(Card(name, Initials(name), $"x{stack.Amount}", "card--resource"));
            }
        }

        static string Initials(string name) =>
            new string(name.Split(' ').Where(w => w.Length > 0).Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray());

        void BeginDrag(BuildingDef def, VisualElement card, PointerDownEvent evt)
        {
            if (evt.button != 0) return;
            dragDef = def;
            dragGhost = Card(def.Name, Initials(def.Name), "Drop on a tile", "card--building card-ghost");
            dragGhost.pickingMode = PickingMode.Ignore;
            dragGhost.Query<VisualElement>().ForEach(e => e.pickingMode = PickingMode.Ignore);
            dragGhost.style.left = evt.position.x;
            dragGhost.style.top = evt.position.y;
            root.Add(dragGhost);
            card.style.opacity = 0.3f;
            root.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent evt)
        {
            if (dragGhost == null) return;
            dragGhost.style.left = evt.position.x;
            dragGhost.style.top = evt.position.y;
            BuildingCardDragged?.Invoke(dragDef, ScreenPointer());
        }

        void OnPointerUp(PointerUpEvent evt)
        {
            if (dragDef == null) return;
            root.ReleasePointer(evt.pointerId);
            var def = dragDef;
            dragDef = null;
            dragGhost?.RemoveFromHierarchy();
            dragGhost = null;
            trayVersion = -1; // restore the card's look
            BuildingCardDropped?.Invoke(def, ScreenPointer());
        }

        static Vector2 ScreenPointer() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }
}

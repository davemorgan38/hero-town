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
        readonly Button pauseButton;
        readonly Button pathsButton;
        readonly Button reviewsButton;
        readonly Button worldButton;
        readonly Button areaInfoButton;
        readonly Button scoutButton;
        readonly Label locationLabel;
        readonly VisualElement mapControls;
        bool pathToolOn;
        const string PathHint = "Path tool: click or drag to lay paths (1 wood each, from your cards or the town). Right-click to remove. Esc or R to finish.";
        readonly Label workers;
        readonly Label townLevel;
        readonly VisualElement townLevelBar;
        readonly VisualElement townLevelBox;
        readonly TownStockBar stockBar;
        readonly Label toolHint;
        readonly VisualElement objective;
        readonly Label objectiveTitle;
        readonly Label objectiveText;
        readonly VisualElement checklistBox;
        readonly VisualElement toasts;
        readonly VisualElement floaters;
        readonly VisualElement tray;
        readonly List<(Label label, float age)> activeFloaters = new List<(Label, float)>();
        int trayVersion = -1;

        // Drag state for building cards.
        VisualElement dragGhost;
        BuildingDef dragDef;

        /// <summary>Back to the town (the Town button, or T).</summary>
        public event Action TownRequested;
        public event Action PauseToggled;
        public event Action PathToolToggled;
        public event Action BuildClicked;
        public event Action TownStockClicked;
        public event Action ReviewsClicked;
        public event Action DeckClicked;
        public event Action WorldRequested;
        public event Action AreaInfoClicked;
        public event Action ScoutClicked;
        /// <summary>-1 / +1 rotates the view a step; used by the map controls.</summary>
        public event Action<int> RotateRequested;
        /// <summary>Positive zooms out, negative zooms in.</summary>
        public event Action<float> ZoomRequested;
        public event Action<Hero> HeroCardClicked;
        public event Action<BuildingDef, Vector2> BuildingCardDragged;
        public event Action<BuildingDef, Vector2> BuildingCardDropped;
        /// <summary>Blueprint bar: turn the building (-1 / +1) or put the card back. Clicking the map builds it.</summary>
        public event Action<int> BlueprintTurned;
        public event Action BlueprintCancelled;

        readonly VisualElement blueprintBar;
        readonly Label blueprintTitle = Text("", "blueprint__title");
        readonly Label blueprintProblem = Text("", "blueprint__problem");

        /// <summary>The heroes panel down the right of the screen.</summary>
        public HeroRoster Roster { get; }

        public bool IsDragging => dragDef != null;

        public HudView(VisualElement root, GameSession session)
        {
            this.root = root;
            this.session = session;

            clock = Text("", "top-bar__item");
            gold = Text("", "top-bar__item top-bar__gold");
            status = Text("", "top-bar__item subtle");
            viewButton = Btn("Town", () => TownRequested?.Invoke(), "btn btn--secondary");
            viewButton.tooltip = "Back to the town square (T). Move the view with WASD.";
            worldButton = Btn("Overview", () => WorldRequested?.Invoke(), "btn btn--secondary");
            worldButton.tooltip = "Zoom right out over the whole world, or back in (M, or the mouse wheel).";
            areaInfoButton = Btn("Area info", () => AreaInfoClicked?.Invoke(), "btn btn--secondary");
            scoutButton = Btn("Scout", () => ScoutClicked?.Invoke());
            Show(areaInfoButton, false);
            Show(scoutButton, false);
            locationLabel = Text("", "top-bar__item subtle");
            pauseButton = Btn("Pause", () => PauseToggled?.Invoke(), "btn btn--secondary");
            pathsButton = Btn("Paths", () => PathToolToggled?.Invoke(), "btn btn--secondary");
            reviewsButton = Btn("Reviews", () => ReviewsClicked?.Invoke(), "btn btn--secondary");
            var deckButton = Btn("Deck", () => DeckClicked?.Invoke(), "btn btn--secondary");
            deckButton.tooltip = "The town deck: the cards your heroes fight with, and guild cards to buy.";
            workers = Text("", "top-bar__item");
            // Town level, with a bar towards the next one. The score behind it stays hidden.
            townLevel = Text("", "town-level__label");
            townLevelBar = Progress(0f, "town-level__bar");
            townLevelBox = El("town-level", townLevel, townLevelBar);
            townLevelBox.tooltip = "Good reviews raise the town level, and reviews from stronger heroes count for more. Higher levels attract stronger heroes.";
            stockBar = new TownStockBar(session);
            stockBar.OpenTownClicked += () => TownStockClicked?.Invoke();
            // No title text: the town stock needs the room.
            root.Add(El("top-bar", clock, townLevelBox, gold, workers, stockBar.Root, status,
                El("top-bar__spacer"), locationLabel, areaInfoButton, scoutButton, deckButton, reviewsButton, pathsButton, worldButton, viewButton, pauseButton));

            Button ViewBtn(string label, string tip, Action click)
            {
                var b = Btn(label, click, "btn btn--secondary map-controls__btn");
                b.tooltip = tip;
                return b;
            }
            mapControls = El("panel map-controls",
                Text("VIEW", "objective__label map-controls__label"),
                ViewBtn("<", "Rotate left (Q, or hold right-click and drag)", () => RotateRequested?.Invoke(-1)),
                ViewBtn(">", "Rotate right (E, or hold right-click and drag)", () => RotateRequested?.Invoke(1)),
                ViewBtn("+", "Zoom in (mouse wheel or +)", () => ZoomRequested?.Invoke(-1.2f)),
                ViewBtn("-", "Zoom out (mouse wheel or -)", () => ZoomRequested?.Invoke(1.2f)));
            root.Add(mapControls);
            Show(mapControls, false);

            harvestBar = Progress(0f, "harvest-bar");
            harvestBar.pickingMode = PickingMode.Ignore;
            root.Add(harvestBar);
            Show(harvestBar, false);
            toolHint = Text(PathHint, "panel tool-hint");
            toolHint.pickingMode = PickingMode.Ignore;
            root.Add(toolHint);
            Show(toolHint, false);

            blueprintBar = El("panel blueprint",
                El("row", Text("BLUEPRINT", "objective__label blueprint__label"), blueprintTitle),
                El("row blueprint__buttons",
                    Btn("< Turn", () => BlueprintTurned?.Invoke(-1), "btn btn--secondary"),
                    Btn("Turn >", () => BlueprintTurned?.Invoke(1), "btn btn--secondary"),
                    El("top-bar__spacer"),
                    Btn("Cancel", () => BlueprintCancelled?.Invoke(), "btn btn--secondary")),
                blueprintProblem,
                Text("Q / E or right-click turns it. Move the mouse to move it, left-click to build it. Esc cancels.", "subtle blueprint__hint"));
            root.Add(blueprintBar);
            Show(blueprintBar, false);

            objectiveTitle = Text("", "title");
            objectiveText = Text("", "body-text");
            checklistBox = El("checklist");
            objective = El("panel objective", Text("OBJECTIVE", "objective__label"), objectiveTitle, objectiveText, checklistBox);
            root.Add(objective);
            Show(objective, false);

            floaters = El();
            floaters.pickingMode = PickingMode.Ignore;
            floaters.style.position = Position.Absolute;
            floaters.style.left = floaters.style.top = floaters.style.right = floaters.style.bottom = 0;
            root.Add(floaters);

            tray = El("tray");
            tray.style.flexDirection = FlexDirection.Column;
            tray.style.alignItems = Align.Stretch;
            root.Add(tray);

            Roster = new HeroRoster(root, session);
            Roster.HeroClicked += hero => HeroCardClicked?.Invoke(hero);

            toasts = El("toasts");
            toasts.pickingMode = PickingMode.Ignore;
            root.Add(toasts);

            root.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            root.RegisterCallback<PointerUpEvent>(OnPointerUp);
        }

        /// <summary>The area name in the top bar (the area in the middle of the screen).</summary>
        public void SetLocation(string location)
        {
            locationLabel.text = location ?? string.Empty;
            Show(mapControls, true); // rotate and zoom work everywhere
        }

        public void SetOverview(bool on) => worldButton.text = on ? "Close overview" : "Overview";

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

        /// <summary>Shows Area info (and Scout, when it can be used) while looking at an area that isn't yours.</summary>
        public void SetAreaActions(bool showInfo, bool showScout, bool scoutEnabled, string scoutLabel, string scoutProblem = null)
        {
            scoutButton.tooltip = scoutProblem ?? "Send a scout from the Ranger's Lodge, with food from the town. Each trip learns more, and heroes can only fight what scouts have spotted.";
            Show(areaInfoButton, showInfo);
            Show(scoutButton, showScout);
            scoutButton.SetEnabled(scoutEnabled);
            scoutButton.text = scoutLabel;
        }

        /// <summary>Shows the blueprint bar for a building being placed (null hides it), with any reason it can't go there.</summary>
        public void ShowBlueprint(string buildingName, string problem)
        {
            Show(blueprintBar, buildingName != null);
            if (buildingName == null) return;
            blueprintTitle.text = buildingName;
            blueprintProblem.text = problem ?? string.Empty;
            Show(blueprintProblem, problem != null);
        }

        public void SetPathTool(bool on, bool available)
        {
            pathToolOn = on;
            pathsButton.EnableInClassList("view-tab--active", on);
            pathsButton.SetEnabled(available);
            Show(toolHint, on);
        }

        public void SetObjective(string title, string text) => SetObjective(title, text, null);

        /// <summary>
        /// Sets the objective panel. The checklist (if any) is re-read every frame, so ticks and progress bars
        /// follow the game as it happens; items can be added or removed as things change (heroes arriving...).
        /// </summary>
        public void SetObjective(string title, string text, Func<IEnumerable<ChecklistItem>> checklist)
        {
            Show(objective, title != null);
            objectiveTitle.text = title ?? string.Empty;
            objectiveText.text = text ?? string.Empty;
            Show(objectiveText, !string.IsNullOrEmpty(text));
            checklistSource = checklist;
            checklistKey = null;
            UpdateChecklist();
        }

        Func<IEnumerable<ChecklistItem>> checklistSource;
        string checklistKey;

        void UpdateChecklist()
        {
            if (checklistSource == null)
            {
                if (checklistKey != string.Empty) checklistBox.Clear();
                checklistKey = string.Empty;
                return;
            }
            var items = checklistSource().ToList();
            string key = string.Join("|", items.Select(i => $"{i.Label}:{i.Done}:{i.Have}:{i.Need}:{i.Indent}"));
            if (key == checklistKey) return;
            checklistKey = key;
            checklistBox.Clear();
            foreach (var item in items)
            {
                var box = El("check-box");
                box.EnableInClassList("check-box--done", item.Done);
                var label = Text(item.Label, "check-label");
                label.EnableInClassList("check-label--done", item.Done);
                label.EnableInClassList("check-label--header", item.Header);
                var row = El("check-row", box, label);
                row.style.marginLeft = item.Indent * 18;
                if (item.Need > 1)
                {
                    var bar = Progress(item.Need == 0 ? 0f : Mathf.Clamp01((float)item.Have / item.Need), "check-bar");
                    row.Add(bar);
                    row.Add(Text($"{Mathf.Min(item.Have, item.Need)}/{item.Need}", "check-count"));
                }
                checklistBox.Add(row);
            }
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
            UpdateChecklist();
            Roster.Update();
            clock.text = session.Clock.Paused ? $"{session.Clock}  (paused)" : session.Clock.ToString();
            gold.text = $"{session.Gold} gold";
            status.text = session.AreaCleared ? $"Areas held: {session.World?.Areas.Count(a => a.Claimed) ?? 1}" : $"Undead nearby: {session.EnemyGroups.Count(g => session.World == null || session.AreaAt(g.Coord) == session.World.Home)}";
            pauseButton.text = session.Clock.Paused ? "Resume" : "Pause";
            townLevel.text = $"TOWN LV {session.TownLevel}";
            SetProgress(townLevelBar, session.TownLevelProgress);
            workers.text = session.WorkerCapacity == 0 ? string.Empty : $"Workers {session.Workers} ({session.FreeWorkers} carrying)";
            reviewsButton.text = session.Reviews.Count == 0 ? "Reviews" : $"Reviews {session.Rating:0.0}/5";
            workers.EnableInClassList("missing", session.UnpaidStrikes > 0);
            stockBar.Update();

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

        /// <summary>Tabs along the top of the card tray, like Factory Planner's. The tray also flicks to the
        /// tab that matters when something happens (a building card is made, something is gathered...).
        /// Heroes live in the roster on the right, not in the tray.</summary>
        public enum TrayTab { All, Buildings, Resources, Goods }

        TrayTab trayTab = TrayTab.All;

        public void ShowTab(TrayTab tab)
        {
            if (trayTab == tab) return;
            trayTab = tab;
            trayVersion = -1;
        }

        bool IsGoods(string itemId) =>
            session.Content.Items.TryGet(itemId, out var def) &&
            (def.Category == ItemCategory.Food || def.Category == ItemCategory.Drink || def.Category == ItemCategory.Potion);

        void RebuildTray()
        {
            trayVersion = session.Version;
            tray.Clear();

            var buildings = session.BuildingCards.ToList();
            var resources = session.PlayerInventory.Items.Where(s => !IsGoods(s.ItemId)).ToList();
            var goods = session.PlayerInventory.Items.Where(s => IsGoods(s.ItemId)).ToList();

            var tabs = El("tray__tabs");
            void Tab(TrayTab tab, string label, int count)
            {
                var button = Btn(count > 0 && tab != TrayTab.All ? $"{label} {count}" : label, () => { ShowTab(tab); RebuildTray(); }, "tray__tab");
                button.EnableInClassList("tray__tab--active", tab == trayTab);
                tabs.Add(button);
            }
            Tab(TrayTab.All, "ALL CARDS", 0);
            Tab(TrayTab.Buildings, "BUILDINGS", buildings.Count);
            Tab(TrayTab.Resources, "RESOURCES", resources.Sum(s => s.Amount));
            Tab(TrayTab.Goods, "GOODS", goods.Sum(s => s.Amount));
            tray.Add(tabs);

            var cards = El("tray__cards");
            tray.Add(cards);
            var build = Card("Build", "+", "New building", "card--build");
            build.tooltip = "Choose a building to make. It goes into your cards; drag it onto a tile.";
            build.RegisterCallback<ClickEvent>(_ => BuildClicked?.Invoke());
            cards.Add(build);

            bool Showing(TrayTab tab) => trayTab == TrayTab.All || trayTab == tab;
            if (Showing(TrayTab.Buildings))
                foreach (var def in buildings)
                {
                    var card = Card(def.Name, Initials(def.Name), "Drag to place", "card--building");
                    var captured = def;
                    card.RegisterCallback<PointerDownEvent>(evt => BeginDrag(captured, card, evt));
                    cards.Add(card);
                }
            void Items(System.Collections.Generic.IEnumerable<ItemAmount> stacks, string kindClass)
            {
                foreach (var stack in stacks)
                {
                    string name = session.Content.ItemName(stack.ItemId);
                    cards.Add(Card(name, Initials(name), $"x{stack.Amount}", kindClass));
                }
            }
            if (Showing(TrayTab.Resources)) Items(resources, "card--resource");
            if (Showing(TrayTab.Goods)) Items(goods, "card--goods");

            if (cards.childCount == 1 && trayTab != TrayTab.All)
                cards.Add(Text("Nothing here yet.", "tray__empty"));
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
            toolHint.text = "Drop it on a tile. Right-click or Q / E to turn it.";
            Show(toolHint, true);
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
            toolHint.text = PathHint;
            Show(toolHint, pathToolOn);
            trayVersion = -1; // restore the card's look
            BuildingCardDropped?.Invoke(def, ScreenPointer());
        }

        static Vector2 ScreenPointer() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    }
}

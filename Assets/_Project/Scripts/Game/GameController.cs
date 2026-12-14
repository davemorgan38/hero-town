using System.Linq;
using HeroTown.Content;
using HeroTown.Game.UI;
using HeroTown.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace HeroTown.Game
{
    /// <summary>
    /// Scene entry point. Builds the simulation, the world views and the UI, ticks the game and routes player input.
    /// Drop this on one GameObject in an otherwise empty scene.
    /// </summary>
    public sealed class GameController : MonoBehaviour
    {
        static readonly Vector3 AreaOrigin = Vector3.zero;
        static readonly Vector3 TownOrigin = new Vector3(40f, 0f, 0f);
        static readonly Vector3 WorldOrigin = new Vector3(-80f, 0f, 0f);

        [SerializeField, Tooltip("All game content. Lives at Assets/_Project/Content/ContentDatabase.asset.")]
        ContentDatabase content;
        [SerializeField] int seed = 1;
        [SerializeField] bool playTutorial = true;

        public GameSession Session { get; private set; }
        public HudView Hud { get; private set; }
        public DialogueView Dialogue { get; private set; }
        public ModalHost Modal { get; private set; }
        public GameView CurrentView { get; private set; }

        CameraRig cameraRig;
        MapView areaView;
        WorldView worldView;
        readonly System.Collections.Generic.Dictionary<Area, MapView> areaViews = new System.Collections.Generic.Dictionary<Area, MapView>();

        /// <summary>The area shown in the Area view (the town's own area unless you've gone elsewhere).</summary>
        public Area CurrentArea { get; private set; }
        MapView townView;
        VisualElement uiRoot;
        GameObject hoverMarker;
        GameObject pointer;
        Transform pointerTarget;
        TutorialDirector tutorial;

        void Start()
        {
            if (content == null)
            {
                Debug.LogError("GameController has no Content Database assigned.", this);
                enabled = false;
                return;
            }
#if UNITY_EDITOR
            var problems = content.Validate();
            if (problems.Count > 0)
                Debug.LogError("Content Database has problems:\n- " + string.Join("\n- ", problems), content);
#endif
            // Loading a save reloads the scene with the save waiting here; otherwise it's a new game.
            var save = SaveSystem.Pending;
            SaveSystem.Pending = null;
            var loadWarnings = new System.Collections.Generic.List<string>();
            if (save != null)
            {
                Session = GameSession.Restore(content.Build(), save, loadWarnings);
            }
            else
            {
                Session = OpeningScenario.CreateSession(content.Build(), seed);
                Session.HeroArrivalsEnabled = !playTutorial; // the opening only has Brannoc; the tutorial switches arrivals on afterwards
                Session.EarlyArrivals = playTutorial;       // quicker tutorial pace until the tutorial is done
            }
            Session.EventRaised += OnGameEvent;

            SetUpLighting();
            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            cameraRig = cam.gameObject.AddComponent<CameraRig>();
            cameraRig.Init(cam);

            areaView = CreateMapView("Area Map", Session.AreaMap, AreaOrigin);
            townView = CreateMapView("Town Map", Session.TownMap, TownOrigin);
            areaViews[Session.World.Home] = areaView;
            worldView = new GameObject("World Map").AddComponent<WorldView>();
            worldView.transform.position = WorldOrigin;
            worldView.Init(Session);

            hoverMarker = Placeholders.Marker(transform, Color.green);
            hoverMarker.SetActive(false);
            pointer = Placeholders.Marker(transform, new Color(1f, 0.85f, 0.2f));
            pointer.transform.localScale = Vector3.one * 1.6f;
            pointer.SetActive(false);

            CreateUi();
            if (save != null)
            {
                ResumeFrom(save, loadWarnings);
                return;
            }
            SwitchView(playTutorial ? GameView.Town : GameView.Area, instant: true);

            if (playTutorial)
            {
                tutorial = new TutorialDirector(this);
                tutorial.Begin();
            }
        }

        // ------------------------------------------------------------------ saving and loading

        bool pauseMenuOpen;

        /// <summary>Picks a loaded game up where it was saved: the same view, and the tutorial step it was on.</summary>
        void ResumeFrom(SaveData save, System.Collections.Generic.List<string> warnings)
        {
            var parts = (save.Area ?? string.Empty).Split(',');
            if (parts.Length == 2 && int.TryParse(parts[0], out int q) && int.TryParse(parts[1], out int r))
            {
                var area = Session.World.At(new HexCoord(q, r));
                if (area != null && Session.CanView(area)) CurrentArea = area;
            }
            var view = System.Enum.TryParse(save.View, out GameView saved) ? saved : GameView.Area;
            SwitchView(view, instant: true);

            if (!string.IsNullOrEmpty(save.Tutorial))
            {
                tutorial = new TutorialDirector(this);
                tutorial.Resume(save.Tutorial);
            }
            Hud.Toast($"Loaded \"{save.Name}\".");
            foreach (var warning in warnings) Debug.LogWarning("Loading save: " + warning);
            if (warnings.Count > 0) Hud.Toast($"{warnings.Count} thing(s) in the save are no longer in the game and were left out.", warning: true);
        }

        /// <summary>Why the game can't be saved right now (null if it can).</summary>
        public string SaveProblem() =>
            Session.SaveProblem ?? (Dialogue.IsOpen ? "Finish the conversation first." : null);

        /// <summary>Saves under a name (replacing a save with the same name). Returns an error, or null when it worked.</summary>
        public string SaveGame(string name)
        {
            var problem = SaveProblem();
            if (problem != null) return problem;
            if (string.IsNullOrWhiteSpace(name)) return "Give the save a name.";
            var data = Session.Capture(name.Trim());
            data.Tutorial = tutorial?.StepName ?? string.Empty;
            data.View = CurrentView.ToString();
            data.Area = CurrentArea == null ? string.Empty : $"{CurrentArea.WorldCoord.Q},{CurrentArea.WorldCoord.R}";
            try
            {
                SaveSystem.Write(data);
                return null;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                return $"Couldn't write the save: {e.Message}";
            }
        }

        /// <summary>Loads a save: the scene restarts and picks it up.</summary>
        public void LoadGame(SaveData data)
        {
            var problem = GameSession.LoadProblem(data);
            if (problem != null)
            {
                Hud.Toast(problem, warning: true);
                return;
            }
            SaveSystem.Pending = data;
            Restart();
        }

        void QuickSave()
        {
            var error = SaveGame(SaveSystem.QuickSaveName);
            Hud.Toast(error ?? "Quick saved (F9 to load it).", warning: error != null);
        }

        void QuickLoad()
        {
            var path = SaveSystem.PathFor(SaveSystem.QuickSaveName);
            if (!System.IO.File.Exists(path))
            {
                Hud.Toast("There's no quick save yet. Press F5 to make one.", warning: true);
                return;
            }
            LoadGame(SaveSystem.TryRead(path));
        }

        /// <summary>Opens the pause menu (the clock stops until it's closed).</summary>
        public void OpenPauseMenu()
        {
            if (pauseMenuOpen) return;
            if (Modal.IsOpen) Modal.Close();
            bool wasPaused = Session.Clock.Paused;
            Session.Clock.Paused = true;
            pauseMenuOpen = true;
            Panels.OpenPauseMenu(Modal, SaveProblem, SaveGame, entry => LoadGame(SaveSystem.TryRead(entry.Path)), () =>
            {
                pauseMenuOpen = false;
                Session.Clock.Paused = wasPaused;
            });
        }

        MapView CreateMapView(string name, HexMap map, Vector3 origin)
        {
            var go = new GameObject(name);
            go.transform.position = origin;
            var view = go.AddComponent<MapView>();
            view.Init(Session, map, content.PrefabFor, content.ColourForClass, content.TileArt);
            return view;
        }

        static void SetUpLighting()
        {
            if (FindAnyObjectByType<Light>() == null)
            {
                var light = new GameObject("Sun").AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.2f;
                light.shadows = LightShadows.Soft;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
        }

        void CreateUi()
        {
            var go = new GameObject("UI");
            go.SetActive(false);
            var doc = go.AddComponent<UIDocument>();
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/HeroTownTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            doc.panelSettings = settings;
            go.SetActive(true);

            uiRoot = doc.rootVisualElement;
            uiRoot.styleSheets.Add(Resources.Load<StyleSheet>("UI/HeroTown"));
            uiRoot.AddToClassList("root");
            uiRoot.pickingMode = PickingMode.Ignore;

            Hud = new HudView(uiRoot, Session);
            Hud.ViewRequested += v =>
            {
                if (v == GameView.Town) EnterTown();
                else LeaveTown();
            };
            Hud.AreaInfoClicked += () => OpenAreaPanel(CurrentArea);
            Hud.ScoutClicked += () => SendScout(CurrentArea);
            Hud.RotateRequested += dir =>
            {
                if (dir < 0) cameraRig.RotateStepLeft();
                else cameraRig.RotateStepRight();
            };
            Hud.ZoomRequested += amount => cameraRig.ZoomBy(amount);
            Hud.WorldRequested += () => SwitchView(CurrentView == GameView.World ? GameView.Area : GameView.World, instant: false);
            Hud.PauseToggled += TogglePause;
            Hud.PathToolToggled += () => SetPathTool(!pathTool);
            Hud.DeckClicked += () =>
            {
                if (!Dialogue.IsOpen && !Session.InBattle) TownDeckPanel.Open(Modal, Session);
            };
            Hud.ReviewsClicked += () =>
            {
                if (!Dialogue.IsOpen) Panels.OpenReviews(Modal, Session);
            };
            Hud.BuildClicked += () =>
            {
                if (!Dialogue.IsOpen) OpenBuildMenu();
            };
            Hud.TownStockClicked += () =>
            {
                var town = Session.Buildings.FirstOrDefault(b => b.Def.IsTown);
                if (town != null && !Dialogue.IsOpen) Panels.OpenBuilding(Modal, Session, town);
            };
            Hud.HeroCardClicked += hero => Panels.OpenHero(Modal, Session, hero);
            Hud.BuildingCardDragged += (def, screen) => ShowPlacementPreview(def, screen);
            Hud.BuildingCardDropped += DropBuildingCard;
            Hud.BlueprintTurned += TurnPlacement;
            Hud.BlueprintCancelled += CancelBlueprint;

            Modal = new ModalHost(uiRoot);
            Dialogue = new DialogueView(uiRoot);
        }

        // ------------------------------------------------------------------ loop

        void Update()
        {
            float dt = Time.deltaTime;
            Session.Tick(dt);
            Hud.Update(dt);
            Modal.Update(dt);
            tutorial?.Update();
            HandleKeyboard();
            UpdatePlacementRotation();
            UpdateGateArrow();
            UpdateGrid();
            UpdateAreaActions();
            HandleWorldPointer();
            UpdatePointer();
        }

        void HandleKeyboard()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.spaceKey.wasPressedThisFrame && Dialogue.IsOpen) Dialogue.Advance();
            if (keyboard.escapeKey.wasPressedThisFrame && blueprint != null && !Modal.IsOpen) CancelBlueprint();
            else if (keyboard.escapeKey.wasPressedThisFrame && Modal.IsOpen && !Session.InBattle) Modal.Close();
            else if (keyboard.escapeKey.wasPressedThisFrame && pathTool) SetPathTool(false);
            else if (keyboard.escapeKey.wasPressedThisFrame && !Dialogue.IsOpen && !Session.InBattle) OpenPauseMenu();
            if (keyboard.rKey.wasPressedThisFrame && !Modal.IsOpen) SetPathTool(!pathTool);
            if (keyboard.pKey.wasPressedThisFrame && !pauseMenuOpen) TogglePause(); // (P typed into the save name isn't a pause)
            if (keyboard.f5Key.wasPressedThisFrame) QuickSave();
            if (keyboard.f9Key.wasPressedThisFrame && !Dialogue.IsOpen) QuickLoad();
            if (keyboard.tabKey.wasPressedThisFrame && !Modal.IsOpen)
                if (CurrentView == GameView.Town) LeaveTown(); else EnterTown();
            if (keyboard.mKey.wasPressedThisFrame && !Modal.IsOpen && !Dialogue.IsOpen)
                SwitchView(CurrentView == GameView.World ? GameView.Area : GameView.World, instant: false);
            cameraRig.InputEnabled = !Modal.IsOpen;
        }

        /// <summary>The hex grid only shows while it helps: placing a building or laying paths.</summary>
        void UpdateGrid()
        {
            bool show = IsPlacing || pathTool;
            townView.ShowGrid(show);
            foreach (var view in areaViews.Values) view.ShowGrid(show);
        }

        // ------------------------------------------------------------------ path tool

        bool pathTool;
        bool pathCostWarned;

        public bool PathToolActive => pathTool;

        public void SetPathTool(bool on)
        {
            bool canPave = CurrentView == GameView.Area && CurrentArea != null && (CurrentArea.Claimed || CurrentArea == Session.World.Home);
            pathTool = on && canPave;
            pathCostWarned = false;
            linkMadeThisSession = false;
            lastPathLaidAt = Time.unscaledTime;
            PathCursor.Show(pathTool);
            if (pathTool && !Session.CanPay(new[] { Session.Content.Rules.PathCost }))
            {
                pathTool = false;
                PathCursor.Show(false);
                Hud.Toast($"You need {Session.Content.ItemName(Session.Content.Rules.PathCost.ItemId).ToLowerInvariant()} to lay paths.", warning: true);
            }
            Hud.SetPathTool(pathTool, canPave);
            if (!pathTool) hoverMarker.SetActive(false);
        }

        // Path feedback: celebrate new links, and leave path mode on its own once the job looks done.
        const float PathIdleExitSeconds = 1.5f;
        float lastPathLaidAt;
        bool linkMadeThisSession;

        /// <summary>
        /// Everything on this map that paths currently join up (not just neighbours): huts to the town, and
        /// gatherers to the resource they need. Keyed so new links can be spotted; the value is the route.
        /// </summary>
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<HexCoord>> PathLinks(HexMap map, Building only = null, bool includeNeighbours = false)
        {
            var links = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<HexCoord>>();
            var town = Session.Buildings.FirstOrDefault(b => b.Map == map && b.Def.IsTown);
            int shortest = includeNeighbours ? 2 : 3; // a route of 2 tiles means the two are side by side
            foreach (var building in Session.Buildings.Where(b => b.Map == map && !b.Def.IsTown && b.Def.AutoRecipeId != null && (only == null || b == only)))
            {
                if (town != null)
                {
                    var route = GameSession.FindRoute(map, building.Coord, town.Coord);
                    if (route != null && route.Count >= shortest) links[$"{building.Id}>town"] = route;
                }
                if (building.Def.RequiredNodeId != null)
                {
                    var best = Session.Nodes
                        .Where(n => n.Map == map && n.Def.Id == building.Def.RequiredNodeId && !map.Get(n.Coord).Fogged)
                        .Select(n => GameSession.FindRoute(map, building.Coord, n.Coord))
                        .Where(r => r != null)
                        .OrderBy(r => r.Count)
                        .FirstOrDefault();
                    if (best != null && best.Count >= shortest) links[$"{building.Id}>node"] = best;
                }
            }
            return links;
        }

        /// <summary>A path just joined two things up: light the route and send sparkles up from both ends.</summary>
        void CelebrateLink(HexMap map, System.Collections.Generic.List<HexCoord> route)
        {
            var area = Session.AreaOf(map);
            if (area == null || !areaViews.TryGetValue(area, out var view)) return;
            view.FlashRoute(route);
            Placeholders.Sparkles(view.transform, view.WorldOf(route[0]) + Vector3.up * 0.8f);
            Placeholders.Sparkles(view.transform, view.WorldOf(route[route.Count - 1]) + Vector3.up * 0.8f);
        }

        /// <summary>Hold left to paint paths across tiles, hold right to remove them.</summary>
        void HandlePathTool(Mouse mouse)
        {
            // Joined something up and stopped laying path for a few seconds: the job looks done.
            if (linkMadeThisSession && !mouse.leftButton.isPressed && Time.unscaledTime - lastPathLaidAt > PathIdleExitSeconds)
            {
                SetPathTool(false);
                Hud.Toast("Connected! Path mode closed. Press Paths (or R) to lay more.");
                return;
            }

            var screen = mouse.position.ReadValue();
            TileRef tile = null;
            if (!Modal.IsOpen && !Dialogue.IsOpen && !IsOverUi(screen) && Raycast(screen, out var hit))
                tile = hit.collider.GetComponent<TileRef>();
            if (tile == null || tile.Map != CurrentArea?.Map)
            {
                hoverMarker.SetActive(false);
                return;
            }

            var tileData = tile.Map.Get(tile.Coord);
            bool canLay = Session.CanLayPath(tile.Map, tile.Coord);
            hoverMarker.SetActive(true);
            hoverMarker.transform.position = HexLayout.ToWorld(tile.Coord, MapOrigin(tile.Map)) + Vector3.up * 0.8f;
            hoverMarker.GetComponentInChildren<Renderer>().sharedMaterial =
                Placeholders.Mat(tileData.HasPath ? new Color(1f, 0.85f, 0.2f) : canLay ? Color.green : Color.red);

            if (mouse.leftButton.isPressed && !tileData.HasPath)
            {
                if (canLay)
                {
                    var before = PathLinks(tile.Map);
                    Session.LayPath(tile.Map, tile.Coord);
                    lastPathLaidAt = Time.unscaledTime;
                    foreach (var link in PathLinks(tile.Map).Where(l => !before.ContainsKey(l.Key)))
                    {
                        CelebrateLink(tile.Map, link.Value);
                        linkMadeThisSession = true;
                    }
                    if (!Session.CanPay(new[] { Session.Content.Rules.PathCost }))
                    {
                        SetPathTool(false);
                        Hud.Toast($"Out of {Session.Content.ItemName(Session.Content.Rules.PathCost.ItemId).ToLowerInvariant()}, so path mode has closed.", warning: true);
                        return;
                    }
                }
                else if (mouse.leftButton.wasPressedThisFrame && tileData.IsBuildable && !pathCostWarned)
                {
                    var cost = Session.Content.Rules.PathCost;
                    Hud.Toast($"Each path tile costs {cost.Amount} {Session.Content.ItemName(cost.ItemId)}.", warning: true);
                    pathCostWarned = true;
                }
            }
            else if (mouse.rightButton.isPressed && tileData.HasPath)
            {
                Session.RemovePath(tile.Map, tile.Coord);
            }
        }

        void HandleWorldPointer()
        {
            var mouse = Mouse.current;
            if (mouse == null || IsPlacing) return; // clicks move the blueprint while placing
            if (pathTool)
            {
                HandlePathTool(mouse);
                return;
            }
            // Right-click (a press and release without dragging the view round) works things by hand.
            if (mouse.rightButton.wasPressedThisFrame) rightPressedAt = mouse.position.ReadValue();
            if (mouse.rightButton.wasReleasedThisFrame)
            {
                var pressedAt = rightPressedAt;
                rightPressedAt = null;
                if (pressedAt.HasValue && (mouse.position.ReadValue() - pressedAt.Value).sqrMagnitude < RightClickSlop * RightClickSlop)
                {
                    HandleRightClick(mouse.position.ReadValue());
                    return;
                }
            }
            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (Modal.IsOpen || Dialogue.IsOpen) return;
            var screen = mouse.position.ReadValue();
            if (IsOverUi(screen)) return;
            if (!Raycast(screen, out var hit)) return;

            var worldTile = hit.collider.GetComponent<WorldTileRef>();
            if (worldTile != null)
            {
                if (Session.CanView(worldTile.Area)) EnterArea(worldTile.Area); // straight in: the area shows under its mist
                else OpenAreaPanel(worldTile.Area);
                return;
            }

            var entity = hit.collider.GetComponentInParent<EntityRef>();
            if (entity != null)
            {
                OnEntityClicked(entity);
                return;
            }

            var tile = hit.collider.GetComponent<TileRef>();
            if (tile != null) OnTileClicked(tile);
        }

        const float RightClickSlop = 8f;
        Vector2? rightPressedAt;

        /// <summary>Right-click: gather from a resource, or make one batch at a simple building (lemonade stand, farm...).</summary>
        void HandleRightClick(Vector2 screen)
        {
            if (Modal.IsOpen || Dialogue.IsOpen || IsOverUi(screen) || !Raycast(screen, out var hit)) return;
            var entity = hit.collider.GetComponentInParent<EntityRef>();
            switch (entity?.Entity)
            {
                case ResourceNode node:
                    Session.Harvest(node); // takes a moment; a bar shows progress and "+1" floats up when done
                    break;
                case Building building when building.Def.AutoRecipeId != null && !building.Def.IsTown:
                    var problem = Session.HandWorkProblem(building);
                    if (problem != null) Hud.Toast(problem, warning: true);
                    else
                    {
                        Session.WorkByHand(building);
                        Punch.On(ViewOfEntity(building));
                    }
                    break;
            }
        }

        bool Raycast(Vector2 screen, out RaycastHit hit) =>
            Physics.Raycast(cameraRig.Camera.ScreenPointToRay(screen), out hit, 500f);

        bool IsOverUi(Vector2 screen)
        {
            if (uiRoot?.panel == null) return false;
            var panelPos = RuntimePanelUtils.ScreenToPanel(uiRoot.panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = uiRoot.panel.Pick(panelPos);
            return picked != null && picked != uiRoot && uiRoot.Contains(picked);
        }

        void OnEntityClicked(EntityRef entity)
        {
            switch (entity.Entity)
            {
                case ResourceNode node:
                    Hud.Toast($"Right-click the {node.Def.Name} to gather from it.");
                    break;
                case Building building when building.Def.IsTown:
                    EnterTown(); // clicking the town zooms you into it
                    break;
                case Building building when building.Def.Id == Ids.ShantyCamp:
                    OnCampClicked(building);
                    break;
                case Building building when building.Def.Id == Ids.TownGate:
                    LeaveTown(); // through the gate and out into the area
                    break;
                    break;
                case Building building:
                    Panels.OpenBuilding(Modal, Session, building);
                    break;
                case Hero hero:
                    Panels.OpenHero(Modal, Session, hero);
                    break;
                case EnemyGroup group:
                    var groupArea = Session.AreaOf(group.Map);
                    if (groupArea != null && Session.NextGroup(groupArea) != group)
                    {
                        Hud.Toast($"Deal with the {Session.NextGroup(groupArea).Name} first.", warning: true);
                        return;
                    }
                    if (!Session.ReadyHeroes.Any())
                    {
                        Hud.Toast("No heroes are ready to fight. Meet a hero's needs to add them to your cards.", warning: true);
                        return;
                    }
                    Panels.OpenHeroSelect(Modal, Session, group, team => StartBattle(group, team));
                    break;
            }
        }

        void OnTileClicked(TileRef tileRef)
        {
            var tile = tileRef.Map.Get(tileRef.Coord);
            if (tile.Fogged)
            {
                Hud.Toast("This land is shrouded in mist. Defeat the undead here to claim it.");
                return;
            }
        }

        void OpenBuildMenu()
        {
            var here = CurrentView == GameView.Town ? MapKind.Town : MapKind.Area;
            Panels.OpenBuildMenu(Modal, Session, here, def =>
            {
                if (Session.CreateBuildingCard(def.Id))
                {
                    Modal.Close();
                    Hud.Toast($"{def.Name} added to your cards. Drag it onto a tile {WhereBuilt(def)}.");
                }
            });
        }

        public static string WhereBuilt(BuildingDef def) => def.Placement == MapKind.Town ? "in town" : "out in the area";

        void StartBattle(EnemyGroup group, Hero[] team)
        {
            var battle = Session.StartZoneBattle(group, team);
            if (battle == null) return;
            ZoneBattleView.Open(Modal, battle, group.Name, () => Session.FinishZoneBattle());
        }

        // ------------------------------------------------------------------ building placement

        // Placing a building: while you drag its card a see-through ghost follows the cursor. Dropping it leaves a
        // blueprint that follows the mouse: turn it (Q / E, right-click or the buttons), then left-click to build it
        // where it is (Esc or Cancel keeps the card).
        int placeRotation;
        GameObject placementGhost;
        BuildingDef ghostDef;
        Vector2 lastPlacementScreen;

        sealed class Blueprint
        {
            public BuildingDef Def;
            public HexMap Map;
            public HexCoord Coord;
        }

        Blueprint blueprint;

        /// <summary>True while a building is being dragged or sits as a blueprint waiting to be clicked into place.</summary>
        public bool IsPlacing => Hud.IsDragging || blueprint != null;

        void EnsureGhost(BuildingDef def)
        {
            if (placementGhost != null && ghostDef == def) return;
            if (placementGhost != null) Destroy(placementGhost);
            var prefab = content.PrefabFor(def.Id);
            placementGhost = prefab != null ? Instantiate(prefab, transform) : Placeholders.Building(def.Id, transform);
            foreach (var c in placementGhost.GetComponentsInChildren<Collider>()) Destroy(c);
            ghostDef = def;
        }

        void PositionGhost(BuildingDef def, HexMap map, HexCoord coord)
        {
            bool ok = Session.CanPlace(def, map, coord);
            var at = HexLayout.ToWorld(coord, MapOrigin(map));
            hoverMarker.SetActive(true);
            hoverMarker.transform.position = at + Vector3.up * 1.9f;
            hoverMarker.GetComponentInChildren<Renderer>().sharedMaterial = Placeholders.Mat(ok ? Color.green : Color.red);
            EnsureGhost(def);
            Placeholders.MakeBlueprint(placementGhost, ok);
            placementGhost.SetActive(true);
            placementGhost.transform.position = at;
            placementGhost.transform.rotation = Quaternion.Euler(0f, MapView.BuildingYaw(placeRotation), 0f);
        }

        void HideGhost()
        {
            hoverMarker.SetActive(false);
            if (placementGhost != null) Destroy(placementGhost);
            placementGhost = null;
            ghostDef = null;
        }

        TileRef TileUnder(Vector2 screen) =>
            !IsOverUi(screen) && Raycast(screen, out var hit) ? hit.collider.GetComponent<TileRef>() : null;

        void ShowPlacementPreview(BuildingDef def, Vector2 screen)
        {
            if (blueprint != null) CancelBlueprint(); // picking up another card replaces the blueprint
            lastPlacementScreen = screen;
            var tile = TileUnder(screen);
            if (tile == null)
            {
                hoverMarker.SetActive(false);
                if (placementGhost != null) placementGhost.SetActive(false);
                return;
            }
            PositionGhost(def, tile.Map, tile.Coord);
        }

        /// <summary>Called every frame: turns (and moves) the building being placed; the camera can't turn meanwhile.</summary>
        void UpdatePlacementRotation()
        {
            cameraRig.RotationLocked = IsPlacing;
            cameraRig.RightDragEnabled = !pathTool && !IsPlacing;
            if (!IsPlacing) return;
            int turn = 0;
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            bool overUi = mouse != null && IsOverUi(mouse.position.ReadValue());
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && !overUi) turn++;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame) turn++;
            if (keyboard != null && keyboard.qKey.wasPressedThisFrame) turn--;
            if (turn != 0) TurnPlacement(turn);

            if (blueprint == null || Modal.IsOpen || Dialogue.IsOpen) return;
            if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
            {
                ConfirmBlueprint();
                return;
            }
            if (mouse == null || overUi) return;
            // The blueprint follows the mouse around the map; a left click builds it where it is.
            var tile = TileUnder(mouse.position.ReadValue());
            if (tile != null && tile.Map == blueprint.Map && tile.Coord != blueprint.Coord)
            {
                blueprint.Coord = tile.Coord;
                RefreshBlueprint();
            }
            if (mouse.leftButton.wasPressedThisFrame) ConfirmBlueprint();
        }

        void TurnPlacement(int turn)
        {
            placeRotation = ((placeRotation + turn) % 6 + 6) % 6;
            if (blueprint != null) RefreshBlueprint();
            else if (ghostDef != null) ShowPlacementPreview(ghostDef, lastPlacementScreen);
        }

        void DropBuildingCard(BuildingDef def, Vector2 screen)
        {
            var tile = TileUnder(screen);
            if (tile == null)
            {
                HideGhost();
                if (!IsOverUi(screen) && Raycast(screen, out _)) Hud.Toast("That tile is already taken.", warning: true);
                return;
            }
            blueprint = new Blueprint { Def = def, Map = tile.Map, Coord = tile.Coord };
            RefreshBlueprint();
        }

        void RefreshBlueprint()
        {
            if (blueprint == null) return;
            PositionGhost(blueprint.Def, blueprint.Map, blueprint.Coord);
            Hud.ShowBlueprint(blueprint.Def.Name, Session.PlacementProblem(blueprint.Def, blueprint.Map, blueprint.Coord));
        }

        void ConfirmBlueprint()
        {
            if (blueprint == null) return;
            var bp = blueprint;
            var problem = Session.PlacementProblem(bp.Def, bp.Map, bp.Coord);
            if (problem != null)
            {
                Hud.Toast(problem, warning: true);
                return;
            }
            var placed = Session.PlaceBuildingCard(bp.Def, bp.Map, bp.Coord, placeRotation);
            EndBlueprint();
            // Placed right next to what it needs (or already joined by paths): celebrate the link straight away.
            if (placed != null)
                foreach (var link in PathLinks(bp.Map, placed, includeNeighbours: true).Values) CelebrateLink(bp.Map, link);
        }

        void CancelBlueprint() => EndBlueprint();

        // ------------------------------------------------------------------ the way out

        GameObject gateArrow;

        /// <summary>In town, with the mouse near the gate: a bouncy arrow points out through it (click to leave town).</summary>
        void UpdateGateArrow()
        {
            bool show = false;
            var mouse = Mouse.current;
            var gate = CurrentView == GameView.Town && !Modal.IsOpen && !Dialogue.IsOpen && !IsPlacing && !pathTool && mouse != null
                ? Session.Buildings.FirstOrDefault(b => b.Def.Id == Ids.TownGate) : null;
            if (gate != null)
            {
                var screen = mouse.position.ReadValue();
                var gatePos = HexLayout.ToWorld(gate.Coord, TownOrigin);
                var ray = cameraRig.Camera.ScreenPointToRay(screen);
                if (!IsOverUi(screen) && new Plane(Vector3.up, gatePos).Raycast(ray, out float distance))
                    show = Vector3.Distance(ray.GetPoint(distance), gatePos) < 1.6f;
                if (show)
                {
                    if (gateArrow == null) gateArrow = Placeholders.ExitArrow(transform, new Color(1f, 0.82f, 0.25f));
                    var outward = gatePos - HexLayout.ToWorld(HexCoord.Zero, TownOrigin);
                    outward.y = 0f;
                    outward.Normalize();
                    // Low along the road, so the whole bounce stays under the arch.
                    gateArrow.transform.position = gatePos - outward * 0.55f + Vector3.up * 0.3f;
                    gateArrow.transform.localScale = Vector3.one * 1.15f;
                    gateArrow.transform.rotation = Quaternion.LookRotation(outward);
                }
            }
            if (gateArrow != null && gateArrow.activeSelf != show) gateArrow.SetActive(show);
        }

        void EndBlueprint()
        {
            blueprint = null;
            HideGhost();
            Hud.ShowBlueprint(null, null);
        }

        Vector3 MapOrigin(HexMap map)
        {
            if (map == Session.TownMap) return TownOrigin;
            var area = Session.AreaOf(map);
            return area != null && areaViews.TryGetValue(area, out var view) ? view.Origin : AreaOrigin;
        }

        /// <summary>Each area gets its own spot far from the others; views are built the first time you go there.</summary>
        MapView AreaView(Area area)
        {
            if (areaViews.TryGetValue(area, out var view)) return view;
            var origin = new Vector3(200f + area.WorldCoord.Q * 25f, 0f, area.WorldCoord.R * -25f);
            view = CreateMapView($"Area {area.Name}", area.Map, origin);
            areaViews[area] = view;
            return view;
        }

        /// <summary>Goes to an area you hold (or looks at one at the edge of your land).</summary>
        public void EnterArea(Area area, bool instant = false)
        {
            if (!Session.CanView(area))
            {
                Hud.Toast("You can't reach that area yet. Claim one next to it first.", warning: true);
                return;
            }
            CurrentArea = area;
            tutorial?.OnAreaOpened(area);
            Session.VisitArea(area);
            SwitchView(GameView.Area, instant);
        }

        // ------------------------------------------------------------------ helpers used by the tutorial

        public void SwitchView(GameView view, bool instant)
        {
            CurrentView = view;
            if (CurrentArea == null) CurrentArea = Session.World.Home;
            Vector3 focus;
            string location;
            switch (view)
            {
                case GameView.Town:
                    focus = TownOrigin;
                    location = "Hero Town";
                    break;
                case GameView.World:
                    focus = worldView.Origin;
                    location = "World map";
                    break;
                default:
                    focus = AreaView(CurrentArea).Origin;
                    location = CurrentArea == Session.World.Home ? "Around town" : $"{CurrentArea.Name} ({Biomes.Name(CurrentArea.Biome)})";
                    break;
            }
            float zoom = view == GameView.World ? 8.5f : 7f;
            // Cut rather than slide between places, then settle with a short zoom out.
            cameraRig.LookAt(focus, instant: true);
            cameraRig.SetZoom(zoom);
            if (!instant) cameraRig.SnapZoom(zoom * 0.55f);
            Hud.SetView(view, location);
            SetPathTool(pathTool);
        }

        Coroutine transition;

        /// <summary>
        /// Zooms in on the town (if it's on screen), then cuts into town and settles back out,
        /// so entering feels like diving into it rather than sliding across.
        /// </summary>
        public void EnterTown()
        {
            if (CurrentView == GameView.Town) return;
            var town = Session.Buildings.FirstOrDefault(b => b.Def.IsTown);
            var townGo = CurrentView == GameView.Area && CurrentArea == Session.World.Home && town != null ? ViewOfEntity(town) : null;
            ZoomThen(townGo != null ? townGo.transform.position : (Vector3?)null, () => SwitchView(GameView.Town, instant: false));
        }

        /// <summary>Zooms in on the gate, then cuts out to the town's area, zoomed in on the town, and pulls back.</summary>
        public void LeaveTown()
        {
            var gate = Session.Buildings.FirstOrDefault(b => b.Def.Id == Ids.TownGate);
            var gateView = CurrentView == GameView.Town && gate != null ? ViewOfEntity(gate) : null;
            ZoomThen(gateView != null ? gateView.transform.position : (Vector3?)null, () =>
            {
                CurrentArea = Session.World.Home;
                SwitchView(GameView.Area, instant: false);
            });
        }

        void ZoomThen(Vector3? zoomPoint, System.Action cut)
        {
            if (transition != null) return;
            if (zoomPoint == null)
            {
                cut();
                return;
            }
            transition = StartCoroutine(ZoomThenRoutine(zoomPoint.Value, cut));
        }

        System.Collections.IEnumerator ZoomThenRoutine(Vector3 point, System.Action cut)
        {
            cameraRig.LookAt(point, instant: false);
            cameraRig.ZoomUnclamped(1.4f);
            yield return new WaitForSecondsRealtime(0.35f);
            cut();
            transition = null;
        }

        /// <summary>The shanty camp: once its area is safe, the townsfolk there agree to come home and work.</summary>
        void OnCampClicked(Building camp)
        {
            var area = Session.AreaOf(camp.Map);
            if (area == null || !area.Claimed)
            {
                Hud.Toast("Something stirs among the tents, but the undead are too close. Clear the area first.", warning: true);
                return;
            }
            if (Session.CampVisited)
            {
                Hud.Toast("The campers are packing up to move back to town.");
                return;
            }
            Dialogue.Play(StoryScenes.Camp(), () => Session.VisitCamp());
        }

        void OpenArea(Area area)
        {
            tutorial?.OnAreaOpened(area);
            OpenAreaPanel(area);
        }

        /// <summary>Scouting is held back until the tutorial has opened up the world (it needs explaining first).</summary>
        bool ScoutingAvailable => Session.World.Spotlight == null;

        /// <summary>What you know about an area. Opened from the area itself (Area info), or for areas out of reach.</summary>
        void OpenAreaPanel(Area area)
        {
            Panels.OpenArea(Modal, Session, area,
                enter: null, // you're already there, or can't go yet
                scout: ScoutingAvailable ? a => SendScout(a) : (System.Action<Area>)null,
                fight: group => Panels.OpenHeroSelect(Modal, Session, group, team => StartBattle(group, team)));
        }

        /// <summary>Sends a scout from the Ranger's Lodge, or says why one can't go.</summary>
        void SendScout(Area area)
        {
            if (area == null) return;
            var problem = Session.ScoutProblem(area);
            if (problem != null) Hud.Toast(problem, warning: true);
            else Session.SendScout(area);
        }

        /// <summary>Area info and Scout buttons in the top bar while you're looking at an area that isn't yours yet.</summary>
        void UpdateAreaActions()
        {
            bool inUnclaimedArea = CurrentView == GameView.Area && CurrentArea != null && CurrentArea != Session.World.Home;
            bool canScout = inUnclaimedArea && ScoutingAvailable && Session.World.IsFrontier(CurrentArea);
            var problem = canScout ? Session.ScoutProblem(CurrentArea) : null;
            Hud.SetAreaActions(inUnclaimedArea, canScout, canScout && problem == null,
                canScout ? $"Send a scout ({Session.ScoutHours(CurrentArea):0}h)" : "Scout", problem);
        }

        /// <summary>
        /// Pause (the button or P): opens the pause menu, or closes it if it's open. While another window is up (a
        /// battle, a building) it just stops or starts the clock.
        /// </summary>
        public void TogglePause()
        {
            if (pauseMenuOpen) Modal.Close();
            else if (Modal.IsOpen || Dialogue.IsOpen || Session.InBattle) Session.Clock.Paused = !Session.Clock.Paused;
            else OpenPauseMenu();
        }

        /// <summary>Shows a bouncing arrow over a world object (null hides it).</summary>
        public void PointAt(object entity)
        {
            var go = entity == null ? null : ViewOfEntity(entity);
            pointerTarget = go != null ? go.transform : null;
        }

        void UpdatePointer()
        {
            bool show = pointerTarget != null && pointerTarget.gameObject.activeInHierarchy;
            if (pointer.activeSelf != show) pointer.SetActive(show);
            if (show) pointer.transform.position = pointerTarget.position + Vector3.up * 2.2f;

            // One progress bar: over the resource being gathered, or else a building being worked by hand.
            object working = Session.HarvestingNode;
            float progress = Session.HarvestProgress;
            if (working == null)
            {
                var crafting = Session.Buildings.FirstOrDefault(b => b.IsCrafting && ViewOfEntity(b) is GameObject v && v.activeInHierarchy);
                working = crafting;
                progress = crafting?.CraftProgress ?? 0f;
            }
            var workView = working == null ? null : ViewOfEntity(working);
            Hud.ShowHarvest(workView != null ? workView.transform.position + Vector3.up * 1.7f : (Vector3?)null, progress, cameraRig.Camera);
        }

        GameObject ViewOfEntity(object entity)
        {
            if (entity is Area area) return worldView.ViewOf(area);
            return ViewOfMapEntity(entity);
        }

        GameObject ViewOfMapEntity(object entity)
        {
            var go = townView.ViewOf(entity);
            foreach (var view in areaViews.Values)
            {
                if (go != null) break;
                go = view.ViewOf(entity);
            }
            return go;
        }

        public void Restart() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        void OnGameEvent(GameEvent e)
        {
            AutoSwitchTray(e);
            HandleGameEvent(e);
        }

        /// <summary>Flicks the card tray to the tab that matters for what just happened.</summary>
        void AutoSwitchTray(GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.BuildingCardCreated: Hud.ShowTab(HudView.TrayTab.Buildings); break;
                case GameEventType.HeroReady: Hud.Roster.Flash(e.Subject as Hero); break;
                case GameEventType.Harvested: Hud.ShowTab(HudView.TrayTab.Resources); break;
            }
        }

        void HandleGameEvent(GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.HeroArrived when e.Subject is Hero arrived && Session.HeroArrivalsEnabled:
                    Hud.Toast(e.Message);
                    if (tutorial == null || !tutorial.ListsHeroTasks)
                        foreach (var hint in ServiceHints.For(Session, arrived)) Hud.Hint(hint);
                    break;
                case GameEventType.Notice:
                    Hud.Toast(e.Message, warning: true);
                    break;
                case GameEventType.Harvested when e.Subject is ResourceNode || e.Subject is Building:
                    var view = ViewOfEntity(e.Subject);
                    if (view != null)
                    {
                        Punch.On(view);
                        Hud.Float(e.Message, view.transform.position + Vector3.up * 1.5f, cameraRig.Camera);
                    }
                    break;
                case GameEventType.HeroArrived:
                case GameEventType.HeroNeedMet:
                case GameEventType.HeroReady:
                case GameEventType.ReviewPosted:
                case GameEventType.HeroDied:
                case GameEventType.CraftCompleted:
                case GameEventType.BuildingPlaced:
                case GameEventType.WorkerArrived:
                case GameEventType.Payday:
                    Hud.Toast(e.Message);
                    break;
                case GameEventType.TownLevelUp:
                    Hud.Toast(e.Message, seconds: 10f);
                    break;
                case GameEventType.SpeciesUnlocked:
                    Hud.Toast(e.Message, seconds: 8f);
                    break;
            }
            tutorial?.OnGameEvent(e);
        }
    }
}

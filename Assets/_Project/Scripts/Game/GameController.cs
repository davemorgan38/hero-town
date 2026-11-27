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
            Session = OpeningScenario.CreateSession(content.Build(), seed);
            Session.HeroArrivalsEnabled = !playTutorial; // the opening only has Brannoc; the tutorial switches arrivals on afterwards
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
            SwitchView(playTutorial ? GameView.Town : GameView.Area, instant: true);

            if (playTutorial)
            {
                tutorial = new TutorialDirector(this);
                tutorial.Begin();
            }
        }

        MapView CreateMapView(string name, HexMap map, Vector3 origin)
        {
            var go = new GameObject(name);
            go.transform.position = origin;
            var view = go.AddComponent<MapView>();
            view.Init(Session, map, content.PrefabFor, content.ColourForClass);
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
            Hud.RotateRequested += dir =>
            {
                if (dir < 0) cameraRig.RotateStepLeft();
                else cameraRig.RotateStepRight();
            };
            Hud.ZoomRequested += amount => cameraRig.ZoomBy(amount);
            Hud.WorldRequested += () => SwitchView(CurrentView == GameView.World ? GameView.Area : GameView.World, instant: false);
            Hud.PauseToggled += TogglePause;
            Hud.PathToolToggled += () => SetPathTool(!pathTool);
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
            HandleWorldPointer();
            UpdatePointer();
        }

        void HandleKeyboard()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.spaceKey.wasPressedThisFrame && Dialogue.IsOpen) Dialogue.Advance();
            if (keyboard.escapeKey.wasPressedThisFrame && Modal.IsOpen && Session.ActiveBattle == null) Modal.Close();
            else if (keyboard.escapeKey.wasPressedThisFrame && pathTool) SetPathTool(false);
            if (keyboard.rKey.wasPressedThisFrame && !Modal.IsOpen) SetPathTool(!pathTool);
            if (keyboard.pKey.wasPressedThisFrame) TogglePause();
            if (keyboard.tabKey.wasPressedThisFrame && !Modal.IsOpen)
                if (CurrentView == GameView.Town) LeaveTown(); else EnterTown();
            if (keyboard.mKey.wasPressedThisFrame && !Modal.IsOpen && !Dialogue.IsOpen)
                SwitchView(CurrentView == GameView.World ? GameView.Area : GameView.World, instant: false);
            cameraRig.InputEnabled = !Modal.IsOpen;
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
            Hud.SetPathTool(pathTool, canPave);
            if (!pathTool) hoverMarker.SetActive(false);
        }

        /// <summary>Hold left to paint paths across tiles, hold right to remove them.</summary>
        void HandlePathTool(Mouse mouse)
        {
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
                    Session.LayPath(tile.Map, tile.Coord);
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
            if (mouse == null || Hud.IsDragging) return;
            if (pathTool)
            {
                HandlePathTool(mouse);
                return;
            }
            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (Modal.IsOpen || Dialogue.IsOpen) return;
            var screen = mouse.position.ReadValue();
            if (IsOverUi(screen)) return;
            if (!Raycast(screen, out var hit)) return;

            var worldTile = hit.collider.GetComponent<WorldTileRef>();
            if (worldTile != null)
            {
                OpenArea(worldTile.Area);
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
                    Session.Harvest(node); // takes a moment; a bar shows progress and "+1" floats up when done
                    break;
                case Building building when building.Def.IsTown:
                    EnterTown(); // clicking the town zooms you into it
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
            var battle = Session.StartBattle(group, team);
            if (battle == null) return;
            BattleView.Open(Modal, battle, () => Session.FinishBattle());
        }

        // ------------------------------------------------------------------ building placement

        // Placing a building: a ghost of it follows the cursor; right-click or Q / E turns it a hex side at a time.
        int placeRotation;
        GameObject placementGhost;
        BuildingDef ghostDef;
        Vector2 lastPlacementScreen;

        void ShowPlacementPreview(BuildingDef def, Vector2 screen)
        {
            lastPlacementScreen = screen;
            TileRef tile = null;
            if (!IsOverUi(screen) && Raycast(screen, out var hit)) tile = hit.collider.GetComponent<TileRef>();
            if (tile == null)
            {
                hoverMarker.SetActive(false);
                if (placementGhost != null) placementGhost.SetActive(false);
                return;
            }

            bool ok = Session.CanPlace(def, tile.Map, tile.Coord);
            var at = HexLayout.ToWorld(tile.Coord, MapOrigin(tile.Map));
            hoverMarker.SetActive(true);
            hoverMarker.transform.position = at + Vector3.up * 1.9f;
            hoverMarker.GetComponentInChildren<Renderer>().sharedMaterial = Placeholders.Mat(ok ? Color.green : Color.red);

            if (placementGhost == null || ghostDef != def)
            {
                if (placementGhost != null) Destroy(placementGhost);
                var prefab = content.PrefabFor(def.Id);
                placementGhost = prefab != null ? Instantiate(prefab, transform) : Placeholders.Building(def.Id, transform);
                foreach (var c in placementGhost.GetComponentsInChildren<Collider>()) Destroy(c);
                ghostDef = def;
            }
            placementGhost.SetActive(true);
            placementGhost.transform.position = at;
            placementGhost.transform.rotation = Quaternion.Euler(0f, MapView.BuildingYaw(placeRotation), 0f);
        }

        /// <summary>Called every frame: turns the building being placed, and keeps the camera from turning meanwhile.</summary>
        void UpdatePlacementRotation()
        {
            cameraRig.RotationLocked = Hud.IsDragging;
            if (!Hud.IsDragging) return;
            int turn = 0;
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame) turn++;
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame) turn++;
            if (keyboard != null && keyboard.qKey.wasPressedThisFrame) turn--;
            if (turn == 0 || ghostDef == null) return;
            placeRotation = ((placeRotation + turn) % 6 + 6) % 6;
            ShowPlacementPreview(ghostDef, lastPlacementScreen);
        }

        void DropBuildingCard(BuildingDef def, Vector2 screen)
        {
            hoverMarker.SetActive(false);
            if (placementGhost != null) Destroy(placementGhost);
            placementGhost = null;
            ghostDef = null;
            if (IsOverUi(screen) || !Raycast(screen, out var hit)) return;
            var tile = hit.collider.GetComponent<TileRef>();
            if (tile == null)
            {
                Hud.Toast("That tile is already taken.", warning: true);
                return;
            }
            var problem = Session.PlacementProblem(def, tile.Map, tile.Coord);
            if (problem != null)
            {
                Hud.Toast(problem, warning: true);
                return;
            }
            Session.PlaceBuildingCard(def, tile.Map, tile.Coord, placeRotation);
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
                    location = CurrentArea == Session.World.Home ? "Around town" : $"{CurrentArea.Name} ({CurrentArea.Biome})";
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

        void OpenArea(Area area)
        {
            Panels.OpenArea(Modal, Session, area,
                enter: a =>
                {
                    Modal.Close();
                    EnterArea(a);
                },
                scout: a => Panels.OpenScoutSelect(Modal, Session, a, party =>
                {
                    if (Session.SendScouts(a, party)) Modal.Close();
                }),
                fight: group => Panels.OpenHeroSelect(Modal, Session, group, team => StartBattle(group, team)));
        }

        public void TogglePause()
        {
            Session.Clock.Paused = !Session.Clock.Paused;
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

            var gathering = Session.HarvestingNode;
            var nodeView = gathering == null ? null : ViewOfEntity(gathering);
            Hud.ShowHarvest(nodeView != null ? nodeView.transform.position + Vector3.up * 1.7f : (Vector3?)null,
                Session.HarvestProgress, cameraRig.Camera);
        }

        GameObject ViewOfEntity(object entity)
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
                case GameEventType.HeroReady: Hud.ShowTab(HudView.TrayTab.Heroes); break;
                case GameEventType.Harvested: Hud.ShowTab(HudView.TrayTab.Resources); break;
            }
        }

        void HandleGameEvent(GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.HeroArrived when e.Subject is Hero arrived && Session.HeroArrivalsEnabled:
                    Hud.Toast(e.Message);
                    foreach (var hint in ServiceHints.For(Session, arrived)) Hud.Hint(hint);
                    break;
                case GameEventType.Notice:
                    Hud.Toast(e.Message, warning: true);
                    break;
                case GameEventType.Harvested when e.Subject is ResourceNode node:
                    var view = ViewOfEntity(node);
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
            }
            tutorial?.OnGameEvent(e);
        }
    }
}

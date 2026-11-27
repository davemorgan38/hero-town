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
            Hud.ViewRequested += v => SwitchView(v, instant: false);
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
                SwitchView(CurrentView == GameView.Area ? GameView.Town : GameView.Area, instant: false);
            cameraRig.InputEnabled = !Modal.IsOpen;
        }

        // ------------------------------------------------------------------ path tool

        bool pathTool;
        bool pathCostWarned;

        public bool PathToolActive => pathTool;

        public void SetPathTool(bool on)
        {
            pathTool = on && CurrentView == GameView.Area;
            pathCostWarned = false;
            Hud.SetPathTool(pathTool, CurrentView == GameView.Area);
            if (!pathTool) hoverMarker.SetActive(false);
        }

        /// <summary>Hold left to paint paths across tiles, hold right to remove them.</summary>
        void HandlePathTool(Mouse mouse)
        {
            var screen = mouse.position.ReadValue();
            TileRef tile = null;
            if (!Modal.IsOpen && !Dialogue.IsOpen && !IsOverUi(screen) && Raycast(screen, out var hit))
                tile = hit.collider.GetComponent<TileRef>();
            if (tile == null || tile.Map != Session.AreaMap)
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
                    SwitchView(GameView.Town, instant: false); // clicking the town takes you back into it
                    break;
                case Building building:
                    Panels.OpenBuilding(Modal, Session, building);
                    break;
                case Hero hero:
                    Panels.OpenHero(Modal, Session, hero);
                    break;
                case EnemyGroup group:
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
            Panels.OpenBuildMenu(Modal, Session, def =>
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

        void ShowPlacementPreview(BuildingDef def, Vector2 screen)
        {
            TileRef tile = null;
            if (!IsOverUi(screen) && Raycast(screen, out var hit)) tile = hit.collider.GetComponent<TileRef>();
            if (tile != null)
            {
                bool ok = Session.CanPlace(def, tile.Map, tile.Coord);
                hoverMarker.SetActive(true);
                hoverMarker.transform.position = HexLayout.ToWorld(tile.Coord, MapOrigin(tile.Map)) + Vector3.up * 0.8f;
                hoverMarker.GetComponentInChildren<Renderer>().sharedMaterial = Placeholders.Mat(ok ? Color.green : Color.red);
            }
            else
            {
                hoverMarker.SetActive(false);
            }
        }

        void DropBuildingCard(BuildingDef def, Vector2 screen)
        {
            hoverMarker.SetActive(false);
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
            Session.PlaceBuildingCard(def, tile.Map, tile.Coord);
        }

        Vector3 MapOrigin(HexMap map) => map == Session.TownMap ? TownOrigin : AreaOrigin;

        // ------------------------------------------------------------------ helpers used by the tutorial

        public void SwitchView(GameView view, bool instant)
        {
            CurrentView = view;
            cameraRig.LookAt(view == GameView.Town ? TownOrigin : AreaOrigin, instant);
            Hud.SetView(view);
            SetPathTool(pathTool);
        }

        public void TogglePause()
        {
            Session.Clock.Paused = !Session.Clock.Paused;
        }

        /// <summary>Shows a bouncing arrow over a world object (null hides it).</summary>
        public void PointAt(object entity)
        {
            GameObject go = null;
            if (entity != null)
            {
                go = areaView.ViewOf(entity);
                if (go == null) go = townView.ViewOf(entity);
            }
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
            var go = areaView.ViewOf(entity);
            if (go == null) go = townView.ViewOf(entity);
            return go;
        }

        public void Restart() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        void OnGameEvent(GameEvent e)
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

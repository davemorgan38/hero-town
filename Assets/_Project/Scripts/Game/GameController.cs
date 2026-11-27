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
        static readonly Vector3 FactoryOrigin = Vector3.zero;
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
        MapView factoryView;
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
            Session.EventRaised += OnGameEvent;

            SetUpLighting();
            var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            cameraRig = cam.gameObject.AddComponent<CameraRig>();
            cameraRig.Init(cam);

            factoryView = CreateMapView("Factory Map", Session.FactoryMap, FactoryOrigin);
            townView = CreateMapView("Town Map", Session.TownMap, TownOrigin);

            hoverMarker = Placeholders.Marker(transform, Color.green);
            hoverMarker.SetActive(false);
            pointer = Placeholders.Marker(transform, new Color(1f, 0.85f, 0.2f));
            pointer.transform.localScale = Vector3.one * 1.6f;
            pointer.SetActive(false);

            CreateUi();
            SwitchView(playTutorial ? GameView.Town : GameView.Factory, instant: true);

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
            view.Init(Session, map, content.PrefabFor);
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
            if (keyboard.pKey.wasPressedThisFrame) TogglePause();
            if (keyboard.tabKey.wasPressedThisFrame && !Modal.IsOpen)
                SwitchView(CurrentView == GameView.Factory ? GameView.Town : GameView.Factory, instant: false);
            cameraRig.InputEnabled = !Modal.IsOpen;
        }

        void HandleWorldPointer()
        {
            var mouse = Mouse.current;
            if (mouse == null || Hud.IsDragging) return;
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
                    if (Session.Harvest(node))
                    {
                        Punch.On(entity.gameObject);
                        Hud.Float($"+{node.Def.YieldAmount} {Session.Content.ItemName(node.Def.YieldItemId)}", entity.transform.position + Vector3.up * 1.5f, cameraRig.Camera);
                    }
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
            if (!tile.IsBuildable) return;
            Panels.OpenBuildMenu(Modal, Session, def =>
            {
                if (Session.CreateBuildingCard(def.Id))
                {
                    Modal.Close();
                    Hud.Toast($"{def.Name} added to your cards. Drag it onto a tile in the {def.Placement} view.");
                }
            });
        }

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
            if (def.Placement != tile.Map.Kind)
            {
                Hud.Toast($"A {def.Name} goes in the {def.Placement} view.", warning: true);
                return;
            }
            if (Session.PlaceBuildingCard(def, tile.Map, tile.Coord) == null)
                Hud.Toast("You can't build there.", warning: true);
        }

        Vector3 MapOrigin(HexMap map) => map == Session.TownMap ? TownOrigin : FactoryOrigin;

        // ------------------------------------------------------------------ helpers used by the tutorial

        public void SwitchView(GameView view, bool instant)
        {
            CurrentView = view;
            cameraRig.LookAt(view == GameView.Town ? TownOrigin : FactoryOrigin, instant);
            Hud.SetView(view);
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
                go = factoryView.ViewOf(entity);
                if (go == null) go = townView.ViewOf(entity);
            }
            pointerTarget = go != null ? go.transform : null;
        }

        void UpdatePointer()
        {
            bool show = pointerTarget != null && pointerTarget.gameObject.activeInHierarchy;
            if (pointer.activeSelf != show) pointer.SetActive(show);
            if (show) pointer.transform.position = pointerTarget.position + Vector3.up * 2.2f;
        }

        public void Restart() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

        void OnGameEvent(GameEvent e)
        {
            switch (e.Type)
            {
                case GameEventType.Notice:
                    Hud.Toast(e.Message, warning: true);
                    break;
                case GameEventType.HeroNeedMet:
                case GameEventType.HeroReady:
                case GameEventType.ReviewPosted:
                case GameEventType.HeroDied:
                case GameEventType.CraftCompleted:
                case GameEventType.BuildingPlaced:
                    Hud.Toast(e.Message);
                    break;
            }
            tutorial?.OnGameEvent(e);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using HeroTown.Content;
using HeroTown.Simulation;
using UnityEngine;
using Terrain = HeroTown.Simulation.Terrain;

namespace HeroTown.Game
{
    /// <summary>Identifies a hex tile under the cursor.</summary>
    public sealed class TileRef : MonoBehaviour
    {
        [System.NonSerialized] public HexMap Map;
        [System.NonSerialized] public HexCoord Coord;
    }

    /// <summary>Links a GameObject back to the simulation object it shows (node, building, enemy group, hero).</summary>
    public sealed class EntityRef : MonoBehaviour
    {
        [System.NonSerialized] public object Entity;
    }

    /// <summary>
    /// Draws the world map and everything on it. Rebuilds pieces when the session version changes. Areas the tutorial
    /// is keeping hidden aren't drawn at all; each tile takes its colours from its area's biome.
    /// </summary>
    public sealed class MapView : MonoBehaviour
    {
        GameSession session;
        HexMap map;
        Mesh tileMesh;
        int seenVersion = -1;
        System.Func<string, GameObject> prefabFor;
        System.Func<string, Color> heroColour;

        readonly Dictionary<HexCoord, TileVisual> tiles = new Dictionary<HexCoord, TileVisual>();
        readonly Dictionary<object, GameObject> entities = new Dictionary<object, GameObject>();
        readonly Dictionary<Hero, GameObject> heroes = new Dictionary<Hero, GameObject>();

        sealed class TileVisual
        {
            public GameObject Go;
            public Renderer Renderer;
            public MeshFilter Filter;
            public bool IsRoad;
            public GameObject Mist;
            public GameObject Decor;
            public string DecorKind;
        }

        readonly Dictionary<Building, GameObject> problemMarkers = new Dictionary<Building, GameObject>();
        readonly Dictionary<Building, GameObject> questionMarks = new Dictionary<Building, GameObject>();
        readonly Dictionary<Carrier, GameObject> carters = new Dictionary<Carrier, GameObject>();

        public HexMap Map => map;
        public Vector3 Origin => transform.position;

        /// <summary>The ground the map covers (for keeping the camera over it).</summary>
        public Bounds Bounds
        {
            get
            {
                var b = new Bounds(WorldOf(HexCoord.Zero), Vector3.zero);
                foreach (var tile in map.Tiles) b.Encapsulate(WorldOf(tile.Coord));
                return b;
            }
        }

        readonly Dictionary<Area, GameObject> areaMarkers = new Dictionary<Area, GameObject>();

        /// <summary>An empty object over an area's centre (the tutorial points at areas with it).</summary>
        public GameObject AreaMarker(Area area)
        {
            if (!areaMarkers.TryGetValue(area, out var go))
            {
                go = new GameObject($"Area {area.Name}");
                go.transform.SetParent(transform, false);
                go.transform.position = WorldOf(area.Centre) + Vector3.up * 0.5f;
                areaMarkers[area] = go;
            }
            return go;
        }

        /// <param name="prefabFor">Returns the model for a content id, or null to use a placeholder.</param>
        public void Init(GameSession session, HexMap map, System.Func<string, GameObject> prefabFor, System.Func<string, Color> heroColour = null, TileArtAsset tileArt = null)
        {
            this.session = session;
            this.map = map;
            this.prefabFor = prefabFor;
            this.heroColour = heroColour;
            this.tileArt = tileArt;
            tileMesh = HexLayout.CreatePrism(HexLayout.Size * (tileArt != null ? 1f : 0.97f), HexLayout.TileHeight);

            foreach (var tile in map.Tiles)
            {
                var go = new GameObject($"Tile {tile.Coord}");
                go.transform.SetParent(transform, false);
                go.transform.position = HexLayout.ToWorld(tile.Coord, Origin);
                // The model hangs off the tile, which keeps the plain prism to click on.
                var top = new GameObject("Top");
                top.transform.SetParent(go.transform, false);
                var filter = top.AddComponent<MeshFilter>();
                var renderer = top.AddComponent<MeshRenderer>();
                go.AddComponent<MeshCollider>().sharedMesh = tileMesh;
                var tileRef = go.AddComponent<TileRef>();
                tileRef.Map = map;
                tileRef.Coord = tile.Coord;
                tiles[tile.Coord] = new TileVisual { Go = go, Filter = filter, Renderer = renderer };
            }
            Refresh();
        }

        public Vector3 WorldOf(HexCoord coord) => HexLayout.ToWorld(coord, Origin);

        public GameObject ViewOf(object entity)
        {
            if (entity is Hero hero) return heroes.TryGetValue(hero, out var h) ? h : null;
            return entity != null && entities.TryGetValue(entity, out var go) ? go : null;
        }

        void Update()
        {
            if (session == null) return;
            if (session.Version != seenVersion) Refresh();
            UpdateHeroes();
            UpdateCarters();
            UpdateFlashes();
        }

        void Refresh()
        {
            seenVersion = session.Version;
            FindRoadLinks();

            foreach (var tile in map.Tiles)
            {
                var visual = tiles[tile.Coord];
                bool shown = IsShown(tile.Coord);
                if (visual.Go.activeSelf != shown) visual.Go.SetActive(shown);
                if (!shown) continue;
                DrawGround(tile, visual);

                string decor = tile.Fogged ? null
                    : tile.HasPath && !visual.IsRoad ? "path"
                    : tile.Terrain == Terrain.Fertile && tile.Building == null && !tile.HasPath ? "furrows"
                    : null;
                if (decor != visual.DecorKind)
                {
                    if (visual.Decor != null) Destroy(visual.Decor);
                    visual.Decor = decor == "path" ? Placeholders.PathStones(visual.Go.transform, tile.Coord.GetHashCode())
                        : decor == "furrows" ? Placeholders.Furrows(visual.Go.transform)
                        : null;
                    visual.DecorKind = decor;
                }
                float y = tile.Terrain == Terrain.Water && tileArt == null ? -0.08f : 0f; // water models sit lower already
                var p = visual.Go.transform.position;
                visual.Go.transform.position = new Vector3(p.x, y, p.z);

                if (tile.Fogged && visual.Mist == null)
                {
                    visual.Mist = Placeholders.Mist(visual.Go.transform, tile.Coord.GetHashCode(), BiomeAt(tile.Coord));
                }
                else if (!tile.Fogged && visual.Mist != null)
                {
                    Destroy(visual.Mist);
                    visual.Mist = null;
                }
            }

            // Nodes: hidden while fogged.
            foreach (var node in session.Nodes.Where(n => n.Map == map))
            {
                var nodeTile = map.Get(node.Coord);
                bool visible = (!nodeTile.Fogged || nodeTile.Scouted) && IsShown(node.Coord);
                if (!entities.TryGetValue(node, out var go))
                {
                    // The biome's own model (snowy, dead...) if it has one.
                    string key = node.Def.Id + "@" + BiomeAt(node.Coord);
                    go = Visual(prefabFor?.Invoke(key) != null ? key : node.Def.Id, () => Placeholders.Node(node.Def.Id, transform));
                    Place(go, node.Coord, node);
                    entities[node] = go;
                }
                if (go.activeSelf != visible) go.SetActive(visible);
            }

            foreach (var building in session.Buildings.Where(b => b.Map == map))
            {
                // Some buildings change model as the town levels up (the landmark in the square).
                string key = ModelKey(building);
                if (entities.TryGetValue(building, out var built))
                {
                    if (buildingModels.TryGetValue(building, out var builtKey) && builtKey == key) continue;
                    Destroy(built);
                }
                buildingModels[building] = key;
                var go = Visual(key, () => Placeholders.Building(building.Def.Id, transform));
                Place(go, building.Coord, building);
                entities[building] = go;
                Punch.On(go);
            }

            // A bobbing "?" over the shanty camp until it has been visited.
            foreach (var camp in session.Buildings.Where(b => b.Map == map && b.Def.Id == Ids.ShantyCamp))
            {
                questionMarks.TryGetValue(camp, out var mark);
                bool showMark = !session.CampVisited && session.AreaAt(camp.Coord)?.Claimed == true; // only once both fights are won
                if (showMark && mark == null)
                {
                    mark = Placeholders.QuestionMark(transform);
                    mark.transform.position = WorldOf(camp.Coord) + Vector3.up * 1.4f;
                    mark.transform.localScale = Vector3.one * 1.6f;
                    questionMarks[camp] = mark;
                }
                else if (!showMark && mark != null)
                {
                    Destroy(mark);
                    questionMarks.Remove(camp);
                }
            }

            // A red marker over any building with a problem (no workers, output full...).
            foreach (var building in session.Buildings.Where(b => b.Map == map))
            {
                problemMarkers.TryGetValue(building, out var marker);
                bool problem = building.IsProblem && !(building.Status == BuildingStatus.NoWorkers && building.Def.HandWorkable);
                if (problem && marker == null)
                {
                    marker = Placeholders.Marker(transform, new Color(0.95f, 0.3f, 0.15f));
                    marker.transform.position = WorldOf(building.Coord) + Vector3.up * 1.7f;
                    problemMarkers[building] = marker;
                }
                else if (!problem && marker != null)
                {
                    Destroy(marker);
                    problemMarkers.Remove(building);
                }
            }

            // Enemy groups are always visible, even in the mist. Rebuild when membership changes (risen heroes).
            // Out in unclaimed land you only see the groups your scouts have spotted.
            var liveGroups = new HashSet<EnemyGroup>(session.EnemyGroups.Where(g =>
            {
                var area = session.AreaAt(g.Coord);
                return IsShown(g.Coord) && (area == null || area.Claimed || g.Spotted || area == session.World?.Home);
            }));
            foreach (var group in liveGroups)
            {
                if (entities.TryGetValue(group, out var existing) && existing.transform.childCount == Mathf.Min(group.Members.Count, 4) + 1)
                    continue;
                if (existing != null) Destroy(existing);
                var lead = group.Members.FirstOrDefault(m => m.Def.IsBoss) ?? group.Members[0];
                var go = Placeholders.Enemy(transform, group.Members.Count, prefabFor?.Invoke(lead.Def.Id), lead.Def.Id);
                var marker = Placeholders.Marker(go.transform, new Color(0.9f, 0.2f, 0.2f));
                marker.transform.localPosition = new Vector3(0, 1.6f, 0);
                Place(go, group.Coord, group);
                entities[group] = go;
            }
            foreach (var stale in entities.Keys.OfType<EnemyGroup>().Where(g => !liveGroups.Contains(g)).ToList())
            {
                Destroy(entities[stale]);
                entities.Remove(stale);
            }
        }

        TileArtAsset tileArt;

        /// <summary>Which biome's colours to draw a tile in (its area's).</summary>
        Biome BiomeAt(HexCoord coord) => session.AreaAt(coord)?.Biome ?? Biome.Town;

        /// <summary>The town's own area is paved grey (for now); everywhere else is countryside.</summary>
        MapKind KindAt(HexCoord coord) => session.World != null && session.AreaAt(coord) == session.World.Home ? MapKind.Town : MapKind.Area;

        /// <summary>Tiles in areas the tutorial is keeping hidden aren't drawn.</summary>
        bool IsShown(HexCoord coord)
        {
            var area = session.AreaAt(coord);
            return area == null || session.World.IsShown(area);
        }

        void DrawGround(HexTile tile, TileVisual visual)
        {
            visual.IsRoad = false;
            if (tileArt != null && !tile.Fogged && tileArt.TryGetRoad(RoadEdges(tile), out var road, out float yaw))
            {
                if (tileArt.TryGetGround(TileArtAsset.KindOf(tile, KindAt(tile.Coord), asRoad: true), BiomeAt(tile.Coord), out _, out var beside))
                {
                    visual.IsRoad = true;
                    visual.Filter.sharedMesh = road;
                    visual.Renderer.sharedMaterial = beside;
                    visual.Filter.transform.localScale = tileArt.Scale;
                    visual.Filter.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    return;
                }
            }
            visual.Filter.transform.localRotation = Quaternion.identity;
            if (tileArt != null && tileArt.TryGetGround(TileArtAsset.KindOf(tile, KindAt(tile.Coord)), BiomeAt(tile.Coord), out var mesh, out var material))
            {
                visual.Filter.sharedMesh = mesh;
                visual.Renderer.sharedMaterial = material;
                visual.Filter.transform.localScale = tileArt.Scale;
                return;
            }
            visual.Filter.sharedMesh = tileMesh;
            visual.Filter.transform.localScale = Vector3.one;
            visual.Renderer.sharedMaterial = Placeholders.Mat(tile.Fogged ? Placeholders.Fog
                : tile.HasPath ? Placeholders.PathColor
                : KindAt(tile.Coord) == MapKind.Town ? Placeholders.TownTileColor(tile.Terrain)
                : Placeholders.TerrainColor(tile.Terrain));
        }

        /// <summary>Paths (the road into town is one too).</summary>
        bool IsRoad(HexTile tile) => !tile.Fogged && tile.HasPath;

        /// <summary>
        /// The edges a road runs to (bit i is HexCoord.Neighbor(i)): other roads, buildings beside a path, and
        /// resources a path links to a hut (whose own tiles get a stub, so the road meets the model). The street also
        /// runs out through the town gate.
        /// </summary>
        int RoadEdges(HexTile tile)
        {
            int edges = 0;
            bool road = IsRoad(tile);
            for (int i = 0; i < 6; i++)
            {
                var coord = tile.Coord.Neighbor(i);
                if (!road)
                {
                    if (map.TryGet(coord, out var path) && path.HasPath && IsRoad(path)
                        && (tile.Building != null || linkedByRoad.Contains((coord, tile.Coord)))) edges |= 1 << i;
                    continue;
                }
                bool joins = map.TryGet(coord, out var next)
                    ? IsRoad(next) || (tile.HasPath && next.Building != null) || linkedByRoad.Contains((tile.Coord, coord))
                    : tile.Building?.Def.Id == Ids.TownGate && map.TryGet(tile.Coord.Neighbor(i + 3), out var back) && IsRoad(back);
                if (joins) edges |= 1 << i;
            }
            return edges;
        }

        /// <summary>The last step of each path from a hut to the resource it works: (path tile, resource tile).</summary>
        readonly HashSet<(HexCoord, HexCoord)> linkedByRoad = new HashSet<(HexCoord, HexCoord)>();

        void FindRoadLinks()
        {
            linkedByRoad.Clear();
            foreach (var building in session.Buildings)
            {
                if (building.Map != map || building.LinkedNode == null) continue;
                var route = GameSession.FindRoute(map, building.Coord, building.LinkedNode.Coord);
                if (route != null && route.Count > 2) linkedByRoad.Add((route[route.Count - 2], route[route.Count - 1]));
            }
        }

        GameObject grid;

        /// <summary>Thin lines round every tile (the tiles themselves sit flush).</summary>
        public void ShowGrid(bool show)
        {
            if (grid == null)
            {
                if (!show) return;
                grid = new GameObject("Grid");
                grid.transform.SetParent(transform, false);
                grid.AddComponent<MeshFilter>().sharedMesh = HexLayout.CreateGrid(map.Tiles.Select(t => t.Coord), 0.025f, 0.02f);
                var renderer = grid.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Placeholders.Mat(new Color(0.16f, 0.2f, 0.14f));
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (grid.activeSelf != show) grid.SetActive(show);
        }

        // Route glow: tiles along a newly linked path pulse brighter for a moment.
        readonly Dictionary<HexCoord, float> flashUntil = new Dictionary<HexCoord, float>();
        MaterialPropertyBlock flashBlock;
        const float FlashSeconds = 1.6f;

        /// <summary>Lights up the tiles along a route for a moment (a new path link).</summary>
        public void FlashRoute(IEnumerable<HexCoord> route)
        {
            foreach (var c in route) flashUntil[c] = Time.time + FlashSeconds;
        }

        void UpdateFlashes()
        {
            if (flashUntil.Count == 0) return;
            if (flashBlock == null) flashBlock = new MaterialPropertyBlock();
            foreach (var c in flashUntil.Keys.ToList())
            {
                if (!tiles.TryGetValue(c, out var visual)) continue;
                float left = flashUntil[c] - Time.time;
                if (left <= 0f)
                {
                    visual.Renderer.SetPropertyBlock(null);
                    flashUntil.Remove(c);
                    continue;
                }
                var baseColour = visual.Renderer.sharedMaterial.color;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 10f);
                // Textured ground is tinted past white, so the glow shows whatever colour is underneath.
                var glow = Color.Lerp(baseColour, tileArt != null ? new Color(1.9f, 1.75f, 1f) : new Color(1f, 0.95f, 0.6f), 0.35f + 0.35f * pulse * Mathf.Clamp01(left));
                flashBlock.SetColor("_BaseColor", glow);
                flashBlock.SetColor("_Color", glow);
                visual.Renderer.SetPropertyBlock(flashBlock);
            }
        }

        /// <summary>
        /// A little figure per carrier. Walking ones move between tiles (with a crate when loaded); idle ones
        /// stand around the edge of their tile so a crowd waiting at the town doesn't pile up in one spot.
        /// </summary>
        void UpdateCarters()
        {
            var live = new HashSet<Carrier>();
            foreach (var carrier in session.Carriers)
            {
                if (carrier.Map != map) continue;
                live.Add(carrier);
                if (!carters.TryGetValue(carrier, out var go))
                {
                    go = Placeholders.Carter(transform);
                    carters[carrier] = go;
                }

                var from = WorldOf(carrier.Position);
                Vector3 pos;
                Vector3 heading;
                if (carrier.NextStep is HexCoord next)
                {
                    var to = WorldOf(next);
                    pos = Vector3.Lerp(from, to, carrier.StepProgress);
                    heading = to - from;
                }
                else
                {
                    var angle = (carrier.Id * 137.5f) * Mathf.Deg2Rad; // golden-angle spread
                    var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (HexLayout.Size * 0.62f);
                    pos = from + offset;
                    heading = -offset;
                }
                go.transform.position = pos;
                if (heading.sqrMagnitude > 0.001f) go.transform.rotation = Quaternion.LookRotation(heading);
                go.transform.Find("Crate").gameObject.SetActive(carrier.Carrying > 0);
            }

            foreach (var gone in carters.Keys.Where(c => !live.Contains(c)).ToList())
            {
                Destroy(carters[gone]);
                carters.Remove(gone);
            }
        }

        readonly Dictionary<Building, string> buildingModels = new Dictionary<Building, string>();

        /// <summary>The building's model key: its own, or the one for the highest town level reached that has one.</summary>
        string ModelKey(Building building)
        {
            for (int level = session.TownLevel; level >= 2; level--)
            {
                string key = building.Def.Id + "#L" + level;
                if (prefabFor?.Invoke(key) != null) return key;
            }
            return building.Def.Id;
        }

        /// <summary>Buildings face one of six directions (a hex side each); step 0 faces the default camera.</summary>
        public static float BuildingYaw(int rotation) => rotation * 60f + 30f;

        /// <summary>The content's prefab if it has one (e.g. a KayKit model), otherwise the placeholder.</summary>
        GameObject Visual(string contentId, System.Func<GameObject> placeholder)
        {
            var prefab = prefabFor?.Invoke(contentId);
            if (prefab == null) return placeholder();
            var go = Instantiate(prefab, transform);
            EnsureClickable(go);
            return go;
        }

        /// <summary>Imported models often have no colliders; add a box around the renderers so they can be clicked.</summary>
        internal static void EnsureClickable(GameObject go)
        {
            if (go.GetComponentInChildren<Collider>() != null) return;
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            var box = go.AddComponent<BoxCollider>();
            box.center = go.transform.InverseTransformPoint(bounds.center);
            box.size = go.transform.InverseTransformVector(bounds.size);
        }

        void Place(GameObject go, HexCoord coord, object entity)
        {
            go.transform.position = WorldOf(coord);
            go.transform.rotation = Quaternion.Euler(0f, entity is Building b ? BuildingYaw(b.Rotation) : (coord.GetHashCode() & 3) * 30f, 0f);
            go.AddComponent<EntityRef>().Entity = entity;
        }

        /// <summary>How far each hero is nudged off the middle of their tile, eased so they slide rather than jump.</summary>
        readonly Dictionary<Hero, Vector3> heroNudge = new Dictionary<Hero, Vector3>();

        /// <summary>
        /// Heroes standing on the same tile (waiting at a stall, gathered in the square...) spread out in a little
        /// circle instead of all standing in one spot. Walking heroes keep to the middle of the road.
        /// </summary>
        Dictionary<Hero, Vector3> SpreadOffsets()
        {
            var offsets = new Dictionary<Hero, Vector3>();
            foreach (var group in session.Heroes.Where(h => !h.IsAway && !h.IsWalking).GroupBy(h => h.Position))
            {
                var crowd = group.OrderBy(h => h.Id).ToList();
                if (crowd.Count < 2) continue;
                float radius = crowd.Count <= 3 ? 0.3f : 0.4f;
                for (int i = 0; i < crowd.Count; i++)
                {
                    float angle = (i / (float)crowd.Count) * Mathf.PI * 2f + 0.4f;
                    offsets[crowd[i]] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                }
            }
            return offsets;
        }

        static readonly int MovingParam = Animator.StringToHash("Moving");

        void UpdateHeroes()
        {
            var spread = SpreadOffsets();
            foreach (var hero in session.Heroes)
            {
                if (!heroes.TryGetValue(hero, out var go))
                {
                    var tunic = heroColour?.Invoke(hero.Def.HeroClass) ?? new Color(0.25f, 0.45f, 0.85f);
                    // A named hero's own model, else their class's, else the placeholder.
                    go = Visual(prefabFor?.Invoke(hero.Def.Id) != null ? hero.Def.Id : "class:" + hero.Def.HeroClass, () => Placeholders.Hero(transform, tunic));
                    go.AddComponent<EntityRef>().Entity = hero;
                    var bubble = Placeholders.Marker(go.transform, new Color(1f, 0.9f, 0.3f));
                    bubble.name = "NeedBubble";
                    bubble.transform.localPosition = new Vector3(0, 1.2f, 0);
                    heroes[hero] = go;
                }

                bool inTown = !hero.IsAway;
                if (go.activeSelf != inTown) go.SetActive(inTown);
                if (!inTown) continue;

                var from = WorldOf(hero.Position);
                var to = hero.NextStep.HasValue ? WorldOf(hero.NextStep.Value) : from;
                var pos = Vector3.Lerp(from, to, hero.StepProgress);
                heroNudge.TryGetValue(hero, out var nudge);
                nudge = Vector3.Lerp(nudge, spread.TryGetValue(hero, out var target) ? target : Vector3.zero, Time.deltaTime * 6f);
                heroNudge[hero] = nudge;
                pos += nudge;
                go.transform.position = pos;
                if ((to - from).sqrMagnitude > 0.001f)
                    go.transform.rotation = Quaternion.Slerp(go.transform.rotation, Quaternion.LookRotation(to - from), Time.deltaTime * 10f);
                else if (hero.TargetBuilding != null)
                    go.transform.rotation = Quaternion.LookRotation(WorldOf(hero.TargetBuilding.Coord) - pos);

                go.transform.Find("NeedBubble").gameObject.SetActive(!hero.AllNeedsMet);
                // Models with an animator walk while moving and idle otherwise.
                var animator = go.GetComponentInChildren<Animator>();
                if (animator != null && animator.runtimeAnimatorController != null) animator.SetBool(MovingParam, (to - from).sqrMagnitude > 0.001f);
            }

            foreach (var gone in heroes.Keys.Where(h => !session.Heroes.Contains(h)).ToList())
            {
                Destroy(heroes[gone]);
                heroes.Remove(gone);
                heroNudge.Remove(gone);
            }
        }
    }
}

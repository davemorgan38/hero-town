using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using UnityEngine;
using Terrain = HeroTown.Simulation.Terrain;

namespace HeroTown.Game
{
    /// <summary>Identifies an area hex on the world map under the cursor.</summary>
    public sealed class WorldTileRef : MonoBehaviour
    {
        [System.NonSerialized] public Area Area;
    }

    /// <summary>
    /// The world map: one hex per area. Areas you hold show their biome; areas at the edge of your land show
    /// through thin mist with a marker if undead wait there; everything else is fog.
    /// </summary>
    public sealed class WorldView : MonoBehaviour
    {
        GameSession session;
        Mesh mesh;
        int seenVersion = -1;
        readonly Dictionary<Area, Visual> visuals = new Dictionary<Area, Visual>();

        sealed class Visual
        {
            public GameObject Go;
            public Renderer Renderer;
            public GameObject Decor;
            public string DecorKey;
        }

        public Vector3 Origin => transform.position;

        public void Init(GameSession session)
        {
            this.session = session;
            mesh = HexLayout.CreatePrism(HexLayout.Size * 0.96f, HexLayout.TileHeight);
            foreach (var area in session.World.Areas)
            {
                var go = new GameObject($"Area {area.Name}");
                go.transform.SetParent(transform, false);
                go.transform.position = HexLayout.ToWorld(area.WorldCoord, Origin);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
                go.AddComponent<WorldTileRef>().Area = area;
                visuals[area] = new Visual { Go = go, Renderer = renderer };
            }
            Refresh();
        }

        public Vector3 WorldOf(Area area) => HexLayout.ToWorld(area.WorldCoord, Origin);

        /// <summary>The hex drawn for an area (for pointing at it), or null if it isn't shown.</summary>
        public GameObject ViewOf(Area area) => area != null && visuals.TryGetValue(area, out var v) && v.Go.activeSelf ? v.Go : null;

        void Update()
        {
            if (session != null && session.Version != seenVersion) Refresh();
        }

        public static Color BiomeColour(Biome biome)
        {
            switch (biome)
            {
                case Biome.Town: return new Color(0.68f, 0.68f, 0.66f);
                case Biome.DarkForest: return new Color(0.27f, 0.5f, 0.27f);
                case Biome.Coast: return new Color(0.82f, 0.76f, 0.52f);
                case Biome.Swamp: return new Color(0.36f, 0.48f, 0.42f);
                case Biome.Mountains: return new Color(0.62f, 0.62f, 0.66f);
                case Biome.Volcano: return new Color(0.3f, 0.17f, 0.14f);
                default: return Placeholders.Grass;
            }
        }

        void Refresh()
        {
            seenVersion = session.Version;
            var world = session.World;
            foreach (var pair in visuals)
            {
                var area = pair.Key;
                var visual = pair.Value;
                bool shown = world.IsShown(area);
                if (visual.Go.activeSelf != shown) visual.Go.SetActive(shown);
                if (!shown) continue;
                bool known = area == world.Home || world.IsVisible(area);
                bool frontier = world.IsFrontier(area);
                // The Dark Forest shows through black mist until it's yours: you'll need lanterns to go in.
                bool dark = !area.Claimed && Biomes.EntryItem(area.Biome) != null;
                var fog = dark ? Color.Lerp(Placeholders.Fog, Color.black, 0.75f) : Placeholders.Fog;
                var colour = known ? BiomeColour(area.Biome) : fog;
                if (frontier) colour = Color.Lerp(colour, fog, 0.35f);
                visual.Renderer.sharedMaterial = Placeholders.Mat(colour);

                int groups = session.KnownGroupsIn(area).Count();
                bool boss = session.KnownGroupsIn(area).Any(g => g.IsBoss);
                string key = !known ? "fog" : $"{area.Biome}|{area.Claimed}|{frontier}|{groups}|{boss}";
                if (key == visual.DecorKey) continue;
                if (visual.Decor != null) Destroy(visual.Decor);
                visual.Decor = BuildDecor(area, known, frontier, groups, boss);
                visual.DecorKey = key;
            }
        }

        GameObject BuildDecor(Area area, bool known, bool frontier, int groups, bool boss)
        {
            var root = new GameObject("Decor");
            root.transform.SetParent(visuals[area].Go.transform, false);
            var t = root.transform;

            if (!known)
            {
                Placeholders.Mist(t, area.WorldCoord.GetHashCode(), area.Biome).transform.localScale = Vector3.one * 1.1f;
                return root;
            }

            switch (area.Biome)
            {
                case Biome.Town:
                    var town = Placeholders.Building(Ids.Town, t);
                    town.transform.localScale = Vector3.one * 0.7f;
                    break;
                case Biome.DarkForest:
                    foreach (var p in new[] { new Vector3(-0.3f, 0, 0.2f), new Vector3(0.3f, 0, -0.1f), new Vector3(0, 0, -0.4f) })
                    {
                        var tree = Placeholders.Node(Ids.OakTree, t);
                        tree.transform.localPosition = p;
                        tree.transform.localScale = Vector3.one * 0.55f;
                    }
                    break;
                case Biome.Coast:
                    // The sea's edge: water along one side of the sand.
                    Placeholders.Part(t, PrimitiveType.Cylinder, Placeholders.Water, new Vector3(0.25f, 0.01f, -0.2f), new Vector3(0.9f, 0.01f, 0.7f));
                    break;
                case Biome.Swamp:
                    Placeholders.Part(t, PrimitiveType.Cylinder, Placeholders.Water, new Vector3(0.1f, 0.01f, 0.1f), new Vector3(0.9f, 0.01f, 0.6f));
                    break;
                case Biome.Mountains:
                    Placeholders.Part(t, PrimitiveType.Cube, new Color(0.55f, 0.55f, 0.6f), new Vector3(-0.15f, 0.25f, 0f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(45, 20, 45));
                    Placeholders.Part(t, PrimitiveType.Cube, new Color(0.9f, 0.92f, 0.95f), new Vector3(-0.15f, 0.55f, 0f), new Vector3(0.2f, 0.2f, 0.2f), new Vector3(45, 20, 45));
                    Placeholders.Part(t, PrimitiveType.Cube, new Color(0.5f, 0.5f, 0.55f), new Vector3(0.35f, 0.15f, 0.25f), new Vector3(0.35f, 0.35f, 0.35f), new Vector3(45, 60, 45));
                    break;
                case Biome.Volcano:
                    // A smoking cone with fire at the top.
                    Placeholders.Part(t, PrimitiveType.Cylinder, new Color(0.18f, 0.12f, 0.1f), new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.3f, 0.6f));
                    Placeholders.Part(t, PrimitiveType.Cylinder, new Color(0.22f, 0.14f, 0.11f), new Vector3(0, 0.65f, 0), new Vector3(0.35f, 0.15f, 0.35f));
                    Placeholders.Part(t, PrimitiveType.Sphere, new Color(1f, 0.45f, 0.1f), new Vector3(0, 0.82f, 0), new Vector3(0.22f, 0.12f, 0.22f));
                    break;
            }

            if (area.Claimed && area.Biome != Biome.Town)
            {
                Placeholders.Part(t, PrimitiveType.Cube, Placeholders.Wood, new Vector3(0.55f, 0.35f, 0.35f), new Vector3(0.04f, 0.7f, 0.04f));
                Placeholders.Part(t, PrimitiveType.Cube, new Color(0.25f, 0.45f, 0.85f), new Vector3(0.68f, 0.6f, 0.35f), new Vector3(0.24f, 0.15f, 0.02f));
            }

            if (frontier)
            {
                var mist = Placeholders.Mist(t, area.WorldCoord.GetHashCode(), area.Biome);
                mist.transform.localScale = new Vector3(1f, 0.5f, 1f);
                if (groups > 0)
                {
                    var marker = Placeholders.Marker(t, boss ? new Color(0.6f, 0.2f, 0.7f) : new Color(0.9f, 0.2f, 0.2f));
                    marker.transform.localPosition = new Vector3(0, 1.2f, 0);
                    marker.transform.localScale = Vector3.one * (1f + 0.25f * Mathf.Min(groups, 4));
                }
            }

            foreach (var c in root.GetComponentsInChildren<Collider>()) Destroy(c); // clicks go to the hex itself
            return root;
        }
    }
}

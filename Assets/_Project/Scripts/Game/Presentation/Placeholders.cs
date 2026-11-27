using System.Collections.Generic;
using HeroTown.Simulation;
using UnityEngine;
using Terrain = HeroTown.Simulation.Terrain;

namespace HeroTown.Game
{
    /// <summary>
    /// Primitive-shape stand-ins for models until the KayKit packs are imported.
    /// Every visual for a content id is created here, so swapping in real prefabs later touches one file.
    /// </summary>
    public static class Placeholders
    {
        static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();
        static Shader litShader;

        public static readonly Color Grass = new Color(0.47f, 0.70f, 0.35f);
        public static readonly Color Dirt = new Color(0.68f, 0.53f, 0.36f);
        public static readonly Color Stone = new Color(0.58f, 0.58f, 0.6f);
        public static readonly Color Water = new Color(0.30f, 0.58f, 0.86f);
        public static readonly Color Fog = new Color(0.62f, 0.66f, 0.72f);
        public static readonly Color Wood = new Color(0.45f, 0.30f, 0.18f);
        public static readonly Color Leaf = new Color(0.25f, 0.55f, 0.25f);

        public static Material Mat(Color color)
        {
            if (Materials.TryGetValue(color, out var mat) && mat != null) return mat;
            if (litShader == null)
                litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(litShader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
            Materials[color] = mat;
            return mat;
        }

        public static Color TerrainColor(Terrain terrain)
        {
            switch (terrain)
            {
                case Terrain.Dirt: return Dirt;
                case Terrain.Stone: return Stone;
                case Terrain.Water: return Water;
                default: return Grass;
            }
        }

        public static GameObject Part(Transform parent, PrimitiveType type, Color color, Vector3 pos, Vector3 scale, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.transform.localEulerAngles = euler;
            go.GetComponent<Renderer>().sharedMaterial = Mat(color);
            return go;
        }

        static GameObject Root(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        public static GameObject Node(string nodeId, Transform parent)
        {
            var root = Root(nodeId, parent);
            var t = root.transform;
            switch (nodeId)
            {
                case Ids.LemonTree:
                    Part(t, PrimitiveType.Cylinder, Wood, new Vector3(0, 0.3f, 0), new Vector3(0.18f, 0.3f, 0.18f));
                    Part(t, PrimitiveType.Sphere, new Color(0.3f, 0.6f, 0.2f), new Vector3(0, 0.85f, 0), new Vector3(0.95f, 0.8f, 0.95f));
                    var lemon = new Color(1f, 0.88f, 0.2f);
                    Part(t, PrimitiveType.Sphere, lemon, new Vector3(0.35f, 0.8f, 0.2f), Vector3.one * 0.2f);
                    Part(t, PrimitiveType.Sphere, lemon, new Vector3(-0.3f, 0.95f, 0.25f), Vector3.one * 0.2f);
                    Part(t, PrimitiveType.Sphere, lemon, new Vector3(0.05f, 0.7f, -0.42f), Vector3.one * 0.2f);
                    Part(t, PrimitiveType.Sphere, lemon, new Vector3(-0.25f, 0.65f, -0.25f), Vector3.one * 0.18f);
                    break;
                case Ids.OakTree:
                    Part(t, PrimitiveType.Cylinder, Wood, new Vector3(0, 0.35f, 0), new Vector3(0.2f, 0.35f, 0.2f));
                    Part(t, PrimitiveType.Sphere, Leaf, new Vector3(0, 0.95f, 0), new Vector3(0.85f, 0.85f, 0.85f));
                    Part(t, PrimitiveType.Sphere, Leaf, new Vector3(0, 1.35f, 0), new Vector3(0.6f, 0.6f, 0.6f));
                    break;
                case Ids.StoneOutcrop:
                    Part(t, PrimitiveType.Cube, Stone, new Vector3(0, 0.2f, 0), new Vector3(0.6f, 0.45f, 0.5f), new Vector3(0, 20, 8));
                    Part(t, PrimitiveType.Cube, Stone * 0.9f, new Vector3(0.3f, 0.15f, 0.25f), new Vector3(0.35f, 0.3f, 0.35f), new Vector3(10, 40, 0));
                    break;
                case Ids.BerryBush:
                    Part(t, PrimitiveType.Sphere, new Color(0.2f, 0.5f, 0.25f), new Vector3(0, 0.25f, 0), new Vector3(0.8f, 0.5f, 0.8f));
                    var berry = new Color(0.8f, 0.15f, 0.3f);
                    Part(t, PrimitiveType.Sphere, berry, new Vector3(0.3f, 0.35f, 0.1f), Vector3.one * 0.12f);
                    Part(t, PrimitiveType.Sphere, berry, new Vector3(-0.2f, 0.4f, -0.2f), Vector3.one * 0.12f);
                    Part(t, PrimitiveType.Sphere, berry, new Vector3(0f, 0.45f, 0.3f), Vector3.one * 0.12f);
                    break;
                default:
                    Part(t, PrimitiveType.Cube, Color.magenta, new Vector3(0, 0.3f, 0), Vector3.one * 0.5f);
                    break;
            }
            return root;
        }

        public static GameObject Building(string buildingId, Transform parent)
        {
            var root = Root(buildingId, parent);
            var t = root.transform;
            switch (buildingId)
            {
                case Ids.LemonadeStand:
                    var plank = new Color(0.72f, 0.52f, 0.32f);
                    Part(t, PrimitiveType.Cube, plank, new Vector3(0, 0.3f, 0), new Vector3(1.0f, 0.6f, 0.5f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(-0.45f, 0.85f, -0.2f), new Vector3(0.08f, 0.6f, 0.08f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0.45f, 0.85f, -0.2f), new Vector3(0.08f, 0.6f, 0.08f));
                    Part(t, PrimitiveType.Cube, new Color(1f, 0.9f, 0.3f), new Vector3(-0.25f, 1.2f, 0), new Vector3(0.5f, 0.1f, 0.75f), new Vector3(15, 0, 0));
                    Part(t, PrimitiveType.Cube, Color.white, new Vector3(0.25f, 1.2f, 0), new Vector3(0.5f, 0.1f, 0.75f), new Vector3(15, 0, 0));
                    Part(t, PrimitiveType.Cylinder, new Color(1f, 0.95f, 0.5f), new Vector3(0.25f, 0.72f, 0.05f), new Vector3(0.18f, 0.12f, 0.18f));
                    break;
                default:
                    Part(t, PrimitiveType.Cube, Color.magenta, new Vector3(0, 0.4f, 0), Vector3.one * 0.8f);
                    break;
            }
            return root;
        }

        /// <summary>Up to four figures for an enemy group; uses <paramref name="memberPrefab"/> when one is set.</summary>
        public static GameObject Enemy(Transform parent, int memberCount, GameObject memberPrefab = null)
        {
            var root = Root("EnemyGroup", parent);
            var bone = new Color(0.93f, 0.92f, 0.86f);
            for (int i = 0; i < Mathf.Min(memberCount, 4); i++)
            {
                var offset = i == 0 ? Vector3.zero : Quaternion.Euler(0, 120 * i, 0) * new Vector3(0.4f, 0, 0);
                if (memberPrefab != null)
                {
                    var figure = Object.Instantiate(memberPrefab, root.transform);
                    figure.transform.localPosition = offset;
                    MapView.EnsureClickable(figure);
                    continue;
                }
                var t = Root("Skeleton", root.transform).transform;
                t.localPosition = offset;
                Part(t, PrimitiveType.Capsule, bone, new Vector3(0, 0.45f, 0), new Vector3(0.28f, 0.35f, 0.2f));
                Part(t, PrimitiveType.Sphere, bone, new Vector3(0, 0.95f, 0), Vector3.one * 0.3f);
                Part(t, PrimitiveType.Cube, Color.black, new Vector3(-0.06f, 0.98f, 0.13f), Vector3.one * 0.06f);
                Part(t, PrimitiveType.Cube, Color.black, new Vector3(0.06f, 0.98f, 0.13f), Vector3.one * 0.06f);
                Part(t, PrimitiveType.Cube, new Color(0.5f, 0.45f, 0.4f), new Vector3(0.22f, 0.55f, 0.05f), new Vector3(0.05f, 0.45f, 0.05f), new Vector3(0, 0, -20));
            }
            return root;
        }

        public static GameObject Hero(Transform parent, Color tunic)
        {
            var root = Root("Hero", parent);
            var t = root.transform;
            Part(t, PrimitiveType.Capsule, tunic, new Vector3(0, 0.45f, 0), new Vector3(0.32f, 0.35f, 0.25f));
            Part(t, PrimitiveType.Sphere, new Color(0.96f, 0.8f, 0.65f), new Vector3(0, 0.95f, 0), Vector3.one * 0.3f);
            Part(t, PrimitiveType.Cube, new Color(0.75f, 0.75f, 0.8f), new Vector3(0.25f, 0.55f, 0.1f), new Vector3(0.05f, 0.5f, 0.05f), new Vector3(20, 0, 0));
            return root;
        }

        /// <summary>Low-poly mist puffs that sit on fogged tiles.</summary>
        public static GameObject Mist(Transform parent, int seed)
        {
            var root = Root("Mist", parent);
            var rand = new System.Random(seed);
            var color = new Color(0.86f, 0.88f, 0.92f);
            for (int i = 0; i < 3; i++)
            {
                var pos = new Vector3((float)rand.NextDouble() - 0.5f, 0.15f, (float)rand.NextDouble() - 0.5f) * 1.1f;
                float s = 0.5f + (float)rand.NextDouble() * 0.4f;
                var puff = Part(root.transform, PrimitiveType.Sphere, color, pos, new Vector3(s, s * 0.45f, s));
                Object.Destroy(puff.GetComponent<Collider>());
            }
            return root;
        }

        /// <summary>A floating diamond, used to point at things.</summary>
        public static GameObject Marker(Transform parent, Color color)
        {
            var root = Root("Marker", parent);
            var d = Part(root.transform, PrimitiveType.Cube, color, Vector3.zero, Vector3.one * 0.22f, new Vector3(45, 0, 45));
            Object.Destroy(d.GetComponent<Collider>());
            d.AddComponent<Bob>(); // animate the child so the root can be positioned freely
            return root;
        }
    }

    /// <summary>Gentle up/down bob and spin.</summary>
    public sealed class Bob : MonoBehaviour
    {
        public float Height = 0.15f;
        public float Speed = 3f;
        Vector3 basePos;

        void Start() => basePos = transform.localPosition;

        void Update()
        {
            transform.localPosition = basePos + Vector3.up * (Mathf.Sin(Time.time * Speed) * Height);
            transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
        }
    }

    /// <summary>Quick scale punch for click feedback.</summary>
    public sealed class Punch : MonoBehaviour
    {
        float t = 1f;
        Vector3 baseScale;

        void Awake() => baseScale = transform.localScale;

        public static void On(GameObject go)
        {
            var p = go.GetComponent<Punch>();
            if (p == null) p = go.AddComponent<Punch>();
            p.t = 0f;
        }

        void Update()
        {
            if (t >= 1f) return;
            t = Mathf.Min(1f, t + Time.deltaTime * 4f);
            float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.18f;
            transform.localScale = baseScale * s;
        }
    }
}

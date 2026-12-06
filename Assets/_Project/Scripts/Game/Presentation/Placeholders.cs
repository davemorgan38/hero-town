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
        public static readonly Color Fertile = new Color(0.45f, 0.36f, 0.2f);
        public static readonly Color PathColor = new Color(0.8f, 0.7f, 0.5f);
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

        static Material blueprintOk, blueprintBad;

        /// <summary>See-through blue (or red, where it can't go) for buildings still being placed.</summary>
        public static Material BlueprintMat(bool ok)
        {
            ref Material mat = ref ok ? ref blueprintOk : ref blueprintBad;
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var color = ok ? new Color(0.3f, 0.6f, 1f, 0.38f) : new Color(1f, 0.3f, 0.25f, 0.42f);
            mat = new Material(shader) { name = ok ? "Blueprint" : "Blueprint (blocked)", color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Surface"))
            {
                // URP Lit, switched to transparent.
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            return mat;
        }

        /// <summary>Gives every part of a model the blueprint look.</summary>
        public static void MakeBlueprint(GameObject go, bool ok)
        {
            var mat = BlueprintMat(ok);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Town tiles are paved grey so it's obvious you're in town; the road is a darker grey.</summary>
        public static Color TownTileColor(Terrain terrain) =>
            terrain == Terrain.Dirt ? new Color(0.5f, 0.49f, 0.47f) : new Color(0.68f, 0.68f, 0.66f);

        public static Color TerrainColor(Terrain terrain)
        {
            switch (terrain)
            {
                case Terrain.Dirt: return Dirt;
                case Terrain.Stone: return Stone;
                case Terrain.Water: return Water;
                case Terrain.Fertile: return Fertile;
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
                case Ids.HerbPatch:
                    var herb = new Color(0.35f, 0.65f, 0.4f);
                    foreach (var p in new[] { new Vector3(-0.2f, 0, 0.1f), new Vector3(0.2f, 0, -0.1f), new Vector3(0f, 0, 0.3f), new Vector3(0.1f, 0, -0.35f) })
                        Part(t, PrimitiveType.Cube, herb, p + new Vector3(0, 0.15f, 0), new Vector3(0.12f, 0.3f, 0.12f), new Vector3(0, 30, 15));
                    Part(t, PrimitiveType.Sphere, new Color(0.85f, 0.75f, 0.95f), new Vector3(0f, 0.33f, 0.3f), Vector3.one * 0.1f);
                    break;
                case Ids.SilverVein:
                    Part(t, PrimitiveType.Cube, Stone * 0.85f, new Vector3(0, 0.25f, 0), new Vector3(0.7f, 0.5f, 0.55f), new Vector3(0, 15, 6));
                    var shine = new Color(0.88f, 0.9f, 0.95f);
                    Part(t, PrimitiveType.Cube, shine, new Vector3(0.1f, 0.4f, -0.28f), new Vector3(0.3f, 0.06f, 0.04f), new Vector3(0, 15, 20));
                    Part(t, PrimitiveType.Cube, shine, new Vector3(-0.15f, 0.3f, -0.26f), new Vector3(0.2f, 0.05f, 0.04f), new Vector3(0, 15, -10));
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
                case Ids.ShantyCamp:
                    // Patched tents around a smoky campfire, with crates and a washing line.
                    var canvas = new[] { new Color(0.72f, 0.66f, 0.52f), new Color(0.6f, 0.55f, 0.45f), new Color(0.55f, 0.4f, 0.32f) };
                    var tents = new[] { new Vector3(-0.45f, 0, 0.25f), new Vector3(0.4f, 0, 0.35f), new Vector3(0.05f, 0, -0.45f) };
                    for (int i = 0; i < tents.Length; i++)
                    {
                        var tent = Part(t, PrimitiveType.Cube, canvas[i], tents[i] + new Vector3(0, 0.18f, 0), new Vector3(0.36f, 0.36f, 0.5f), new Vector3(0, i * 50f, 45));
                        tent.transform.localScale = new Vector3(0.36f, 0.36f, 0.5f);
                    }
                    Part(t, PrimitiveType.Cylinder, new Color(0.35f, 0.3f, 0.28f), new Vector3(0, 0.03f, 0.02f), new Vector3(0.25f, 0.03f, 0.25f));
                    Part(t, PrimitiveType.Sphere, new Color(1f, 0.55f, 0.15f), new Vector3(0, 0.1f, 0.02f), new Vector3(0.14f, 0.16f, 0.14f));
                    Part(t, PrimitiveType.Cube, new Color(0.6f, 0.45f, 0.28f), new Vector3(0.45f, 0.1f, -0.25f), Vector3.one * 0.2f, new Vector3(0, 20, 0));
                    break;
                case Ids.TownGate:
                    // Two squat stone towers either side of the road, a timber arch and a banner.
                    var gateStone = new Color(0.72f, 0.7f, 0.65f);
                    foreach (var x in new[] { -0.42f, 0.42f })
                    {
                        Part(t, PrimitiveType.Cylinder, gateStone, new Vector3(x, 0.45f, 0), new Vector3(0.3f, 0.45f, 0.3f));
                        Part(t, PrimitiveType.Cube, new Color(0.72f, 0.28f, 0.2f), new Vector3(x, 1.0f, 0), new Vector3(0.28f, 0.22f, 0.28f), new Vector3(0, 45, 0));
                    }
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0, 0.95f, 0), new Vector3(0.9f, 0.12f, 0.16f));
                    Part(t, PrimitiveType.Cube, new Color(0.25f, 0.45f, 0.85f), new Vector3(0, 0.75f, 0.02f), new Vector3(0.3f, 0.3f, 0.02f));
                    break;
                case Ids.TownLandmark:
                    // Cracked plinth, a pair of stone legs still standing, the rest toppled in the square.
                    var stone = new Color(0.78f, 0.77f, 0.72f);
                    var mossy = new Color(0.6f, 0.65f, 0.55f);
                    Part(t, PrimitiveType.Cylinder, mossy, new Vector3(0, 0.15f, 0), new Vector3(1.1f, 0.15f, 1.1f));
                    Part(t, PrimitiveType.Cube, stone, new Vector3(0, 0.45f, 0), new Vector3(0.6f, 0.4f, 0.6f), new Vector3(0, 8, 0));
                    Part(t, PrimitiveType.Cube, stone, new Vector3(-0.1f, 0.85f, 0), new Vector3(0.12f, 0.45f, 0.14f));
                    Part(t, PrimitiveType.Cube, stone, new Vector3(0.12f, 0.8f, 0.02f), new Vector3(0.12f, 0.35f, 0.14f), new Vector3(0, 0, -6));
                    Part(t, PrimitiveType.Cube, stone, new Vector3(0.45f, 0.42f, -0.35f), new Vector3(0.28f, 0.5f, 0.2f), new Vector3(80, 30, 0));
                    Part(t, PrimitiveType.Sphere, stone, new Vector3(-0.42f, 0.42f, -0.38f), Vector3.one * 0.24f);
                    Part(t, PrimitiveType.Cube, stone, new Vector3(-0.35f, 0.33f, 0.4f), new Vector3(0.35f, 0.08f, 0.1f), new Vector3(0, 40, 10));
                    break;
                case Ids.FruitStall:
                    var stallWood = new Color(0.62f, 0.45f, 0.3f);
                    Part(t, PrimitiveType.Cube, stallWood, new Vector3(0, 0.3f, 0), new Vector3(1.0f, 0.6f, 0.5f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(-0.45f, 0.85f, -0.2f), new Vector3(0.08f, 0.6f, 0.08f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0.45f, 0.85f, -0.2f), new Vector3(0.08f, 0.6f, 0.08f));
                    Part(t, PrimitiveType.Cube, new Color(0.8f, 0.2f, 0.3f), new Vector3(-0.25f, 1.2f, 0), new Vector3(0.5f, 0.1f, 0.75f), new Vector3(15, 0, 0));
                    Part(t, PrimitiveType.Cube, Color.white, new Vector3(0.25f, 1.2f, 0), new Vector3(0.5f, 0.1f, 0.75f), new Vector3(15, 0, 0));
                    foreach (var x in new[] { -0.25f, 0.05f, 0.32f })
                    {
                        Part(t, PrimitiveType.Cylinder, new Color(0.85f, 0.8f, 0.7f), new Vector3(x, 0.63f, 0.05f), new Vector3(0.2f, 0.03f, 0.2f));
                        Part(t, PrimitiveType.Sphere, new Color(0.75f, 0.12f, 0.3f), new Vector3(x, 0.68f, 0.05f), new Vector3(0.14f, 0.08f, 0.14f));
                    }
                    break;
                case Ids.Herbalist:
                    Hut(t, new Color(0.35f, 0.65f, 0.4f));
                    break;
                case Ids.SilverMine:
                    Part(t, PrimitiveType.Cube, Stone, new Vector3(0, 0.3f, 0.1f), new Vector3(0.9f, 0.6f, 0.6f));
                    Part(t, PrimitiveType.Cube, new Color(0.12f, 0.1f, 0.1f), new Vector3(0, 0.25f, -0.21f), new Vector3(0.35f, 0.4f, 0.02f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(-0.2f, 0.3f, -0.22f), new Vector3(0.06f, 0.5f, 0.06f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0.2f, 0.3f, -0.22f), new Vector3(0.06f, 0.5f, 0.06f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0, 0.55f, -0.22f), new Vector3(0.5f, 0.06f, 0.06f));
                    break;
                case Ids.Apothecary:
                    Part(t, PrimitiveType.Cube, new Color(0.8f, 0.78f, 0.7f), new Vector3(0, 0.35f, 0), new Vector3(0.8f, 0.7f, 0.7f));
                    Part(t, PrimitiveType.Cube, new Color(0.3f, 0.5f, 0.35f), new Vector3(0, 0.85f, 0), new Vector3(0.6f, 0.6f, 0.75f), new Vector3(0, 0, 45));
                    Part(t, PrimitiveType.Sphere, new Color(0.85f, 0.2f, 0.25f), new Vector3(0.25f, 0.2f, -0.42f), new Vector3(0.18f, 0.22f, 0.18f));
                    Part(t, PrimitiveType.Cylinder, new Color(0.85f, 0.2f, 0.25f), new Vector3(0.25f, 0.35f, -0.42f), new Vector3(0.06f, 0.06f, 0.06f));
                    break;
                case Ids.TradingPost:
                    Part(t, PrimitiveType.Cube, new Color(0.6f, 0.42f, 0.25f), new Vector3(0, 0.35f, 0), new Vector3(0.95f, 0.7f, 0.7f));
                    Part(t, PrimitiveType.Cube, new Color(0.3f, 0.35f, 0.6f), new Vector3(0, 0.78f, 0), new Vector3(1.05f, 0.15f, 0.85f));
                    Part(t, PrimitiveType.Cube, new Color(0.7f, 0.55f, 0.3f), new Vector3(-0.3f, 0.12f, -0.48f), Vector3.one * 0.22f);
                    Part(t, PrimitiveType.Cylinder, new Color(0.5f, 0.35f, 0.2f), new Vector3(0.3f, 0.15f, -0.48f), new Vector3(0.22f, 0.15f, 0.22f));
                    Part(t, PrimitiveType.Sphere, new Color(0.95f, 0.8f, 0.3f), new Vector3(0.3f, 0.33f, -0.48f), Vector3.one * 0.1f);
                    break;
                case Ids.LemonPicker:
                    Hut(t, new Color(1f, 0.88f, 0.25f));
                    break;
                case Ids.Forager:
                    Hut(t, new Color(0.8f, 0.2f, 0.35f));
                    break;
                case Ids.Woodcutter:
                    Hut(t, new Color(0.45f, 0.3f, 0.18f));
                    Part(t, PrimitiveType.Cylinder, Wood, new Vector3(0.45f, 0.12f, 0.35f), new Vector3(0.2f, 0.12f, 0.2f), new Vector3(0, 0, 90));
                    break;
                case Ids.SugarCaneFarm:
                    Part(t, PrimitiveType.Cube, new Color(0.4f, 0.28f, 0.16f), new Vector3(0, 0.03f, 0), new Vector3(1.3f, 0.06f, 1.1f));
                    var cane = new Color(0.55f, 0.8f, 0.35f);
                    for (int x = -2; x <= 2; x++)
                        for (int z = -1; z <= 1; z++)
                            Part(t, PrimitiveType.Cylinder, cane, new Vector3(x * 0.25f, 0.3f, z * 0.3f), new Vector3(0.06f, 0.28f, 0.06f));
                    break;
                case Ids.Town:
                    // A little cluster of houses, a tower and a flag: the town seen from out in its area.
                    var wall = new Color(0.9f, 0.85f, 0.72f);
                    var roofRed = new Color(0.72f, 0.28f, 0.2f);
                    foreach (var (x, z, s) in new[] { (-0.35f, 0.2f, 0.5f), (0.35f, 0.25f, 0.45f), (0f, -0.3f, 0.55f) })
                    {
                        Part(t, PrimitiveType.Cube, wall, new Vector3(x, s * 0.5f, z), new Vector3(s, s, s * 0.9f));
                        Part(t, PrimitiveType.Cube, roofRed, new Vector3(x, s + 0.12f, z), new Vector3(s * 0.75f, s * 0.75f, s * 0.95f), new Vector3(0, 0, 45));
                    }
                    Part(t, PrimitiveType.Cylinder, new Color(0.7f, 0.68f, 0.62f), new Vector3(0.1f, 0.6f, 0.45f), new Vector3(0.3f, 0.6f, 0.3f));
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0.1f, 1.5f, 0.45f), new Vector3(0.04f, 0.6f, 0.04f));
                    Part(t, PrimitiveType.Cube, new Color(0.25f, 0.45f, 0.85f), new Vector3(0.28f, 1.65f, 0.45f), new Vector3(0.32f, 0.2f, 0.02f));
                    break;
                case Ids.WorkerHome:
                    Part(t, PrimitiveType.Cube, new Color(0.9f, 0.85f, 0.72f), new Vector3(0, 0.35f, 0), new Vector3(0.9f, 0.7f, 0.75f));
                    Part(t, PrimitiveType.Cube, new Color(0.55f, 0.3f, 0.2f), new Vector3(0, 0.85f, 0), new Vector3(0.65f, 0.65f, 0.8f), new Vector3(0, 0, 45));
                    Part(t, PrimitiveType.Cube, new Color(0.35f, 0.22f, 0.14f), new Vector3(0, 0.25f, -0.38f), new Vector3(0.22f, 0.4f, 0.02f));
                    break;
                default:
                    Part(t, PrimitiveType.Cube, Color.magenta, new Vector3(0, 0.4f, 0), Vector3.one * 0.8f);
                    break;
            }
            return root;
        }

        /// <summary>A small gatherer's hut with a coloured roof to tell them apart.</summary>
        static void Hut(Transform t, Color roof)
        {
            Part(t, PrimitiveType.Cube, new Color(0.72f, 0.55f, 0.36f), new Vector3(0, 0.25f, 0), new Vector3(0.7f, 0.5f, 0.6f));
            Part(t, PrimitiveType.Cube, roof, new Vector3(0, 0.6f, 0), new Vector3(0.5f, 0.5f, 0.68f), new Vector3(0, 0, 45));
            Part(t, PrimitiveType.Cube, new Color(0.3f, 0.2f, 0.12f), new Vector3(0, 0.2f, -0.31f), new Vector3(0.18f, 0.32f, 0.02f));
        }

        /// <summary>Furrows on fertile land.</summary>
        public static GameObject Furrows(Transform parent)
        {
            var root = Root("Furrows", parent);
            var color = new Color(0.33f, 0.24f, 0.14f);
            for (int i = -2; i <= 2; i++)
            {
                var f = Part(root.transform, PrimitiveType.Cube, color, new Vector3(i * 0.28f, 0.02f, 0), new Vector3(0.1f, 0.04f, 1.2f - Mathf.Abs(i) * 0.25f));
                Object.Destroy(f.GetComponent<Collider>());
            }
            return root;
        }

        /// <summary>Flat stepping stones on a path tile.</summary>
        public static GameObject PathStones(Transform parent, int seed)
        {
            var root = Root("Path", parent);
            var rand = new System.Random(seed);
            var color = new Color(0.78f, 0.72f, 0.6f);
            for (int i = 0; i < 5; i++)
            {
                var pos = new Vector3((float)rand.NextDouble() - 0.5f, 0.02f, (float)rand.NextDouble() - 0.5f);
                var s = Part(root.transform, PrimitiveType.Cylinder, color, pos, new Vector3(0.3f, 0.02f, 0.3f));
                Object.Destroy(s.GetComponent<Collider>());
            }
            return root;
        }

        /// <summary>A carrier: a free worker fetching and carrying goods.</summary>
        public static GameObject Carter(Transform parent)
        {
            var root = Root("Carter", parent);
            var body = Part(root.transform, PrimitiveType.Capsule, new Color(0.85f, 0.5f, 0.2f), new Vector3(0, 0.3f, 0), new Vector3(0.22f, 0.25f, 0.18f));
            var head = Part(root.transform, PrimitiveType.Sphere, new Color(0.96f, 0.8f, 0.65f), new Vector3(0, 0.65f, 0), Vector3.one * 0.2f);
            var crate = Part(root.transform, PrimitiveType.Cube, new Color(0.7f, 0.5f, 0.3f), new Vector3(0, 0.4f, 0.18f), Vector3.one * 0.2f);
            crate.name = "Crate";
            foreach (var c in new[] { body, head, crate }) Object.Destroy(c.GetComponent<Collider>());
            return root;
        }

        /// <summary>Up to four figures for an enemy group; uses <paramref name="memberPrefab"/> when one is set.</summary>
        /// <summary>Up to four figures for an enemy group; uses <paramref name="memberPrefab"/> when one is set.</summary>
        /// <summary>Where each of up to four figures stands on its tile, spread out so they can be counted.</summary>
        static Vector3 Formation(int count, int i)
        {
            if (count <= 1) return Vector3.zero;
            float radius = count == 2 ? 0.27f : count == 3 ? 0.34f : 0.42f;
            float angle = (i / (float)count) * 360f + (count == 4 ? 45f : 90f);
            return Quaternion.Euler(0f, angle, 0f) * new Vector3(radius, 0f, 0f);
        }

        public static GameObject Enemy(Transform parent, int memberCount, GameObject memberPrefab = null, string enemyId = Ids.Skeleton)
        {
            var root = Root("EnemyGroup", parent);
            Color body = enemyId == Ids.Zombie ? new Color(0.45f, 0.58f, 0.4f)
                : enemyId == Ids.Wraith ? new Color(0.35f, 0.33f, 0.45f)
                : enemyId == Ids.Necromancer ? new Color(0.15f, 0.1f, 0.18f)
                : new Color(0.93f, 0.92f, 0.86f);
            Color head = enemyId == Ids.Necromancer ? new Color(0.9f, 0.88f, 0.8f) : body;
            for (int i = 0; i < Mathf.Min(memberCount, 4); i++)
            {
                var offset = Formation(Mathf.Min(memberCount, 4), i);
                if (memberPrefab != null)
                {
                    var figure = Object.Instantiate(memberPrefab, root.transform);
                    figure.transform.localPosition = offset;
                    MapView.EnsureClickable(figure);
                    continue;
                }
                var t = Root("Undead", root.transform).transform;
                t.localPosition = offset;
                bool leader = i == 0 && enemyId == Ids.Necromancer;
                float s = leader ? 1.4f : 1f;
                t.localScale = Vector3.one * s;
                Part(t, PrimitiveType.Capsule, leader ? body : i == 0 ? body : new Color(0.93f, 0.92f, 0.86f), new Vector3(0, 0.45f, 0), new Vector3(0.28f, 0.35f, 0.2f));
                Part(t, PrimitiveType.Sphere, leader ? head : i == 0 ? head : new Color(0.93f, 0.92f, 0.86f), new Vector3(0, 0.95f, 0), Vector3.one * 0.3f);
                Part(t, PrimitiveType.Cube, enemyId == Ids.Wraith ? new Color(0.6f, 0.9f, 1f) : Color.black, new Vector3(-0.06f, 0.98f, 0.13f), Vector3.one * 0.06f);
                Part(t, PrimitiveType.Cube, enemyId == Ids.Wraith ? new Color(0.6f, 0.9f, 1f) : Color.black, new Vector3(0.06f, 0.98f, 0.13f), Vector3.one * 0.06f);
                if (leader)
                {
                    Part(t, PrimitiveType.Cube, Wood, new Vector3(0.25f, 0.6f, 0.05f), new Vector3(0.05f, 1.0f, 0.05f));
                    Part(t, PrimitiveType.Sphere, new Color(0.6f, 0.2f, 0.8f), new Vector3(0.25f, 1.15f, 0.05f), Vector3.one * 0.14f);
                }
                else
                {
                    Part(t, PrimitiveType.Cube, new Color(0.5f, 0.45f, 0.4f), new Vector3(0.22f, 0.55f, 0.05f), new Vector3(0.05f, 0.45f, 0.05f), new Vector3(0, 0, -20));
                }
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
        /// <summary>Mist colour: ordinary white mist, or black over the Dark Forest (too dark to go in without a lantern).</summary>
        public static Color MistColour(Biome biome) => biome == Biome.DarkForest ? new Color(0.1f, 0.1f, 0.12f) : new Color(0.86f, 0.88f, 0.92f);

        public static GameObject Mist(Transform parent, int seed, Biome biome = Biome.Meadows)
        {
            var root = Root("Mist", parent);
            var rand = new System.Random(seed);
            var color = MistColour(biome);
            for (int i = 0; i < 3; i++)
            {
                var pos = new Vector3((float)rand.NextDouble() - 0.5f, 0.15f, (float)rand.NextDouble() - 0.5f) * 1.1f;
                float s = 0.5f + (float)rand.NextDouble() * 0.4f;
                var puff = Part(root.transform, PrimitiveType.Sphere, color, pos, new Vector3(s, s * 0.45f, s));
                Object.Destroy(puff.GetComponent<Collider>());
            }
            return root;
        }

        /// <summary>A burst of little gold stars rising from a point (celebrating a new path link).</summary>
        public static void Sparkles(Transform parent, Vector3 at, int count = 10)
        {
            var rand = new System.Random(Time.frameCount + (int)(at.x * 100));
            for (int i = 0; i < count; i++)
            {
                var star = Part(parent, PrimitiveType.Cube, i % 2 == 0 ? new Color(1f, 0.9f, 0.3f) : Color.white,
                    Vector3.zero, Vector3.one * 0.12f, new Vector3(45, 0, 45));
                Object.Destroy(star.GetComponent<Collider>());
                star.transform.position = at + new Vector3((float)rand.NextDouble() - 0.5f, 0f, (float)rand.NextDouble() - 0.5f) * 0.5f;
                star.AddComponent<Sparkle>().Launch(rand);
            }
        }

        /// <summary>A chunky yellow "?" that bobs and spins: something here is worth a look.</summary>
        public static GameObject QuestionMark(Transform parent)
        {
            var root = Root("QuestionMark", parent);
            var glyph = Root("Glyph", root.transform);
            var yellow = new Color(1f, 0.85f, 0.2f);
            var blocks = new[]
            {
                new Vector3(-0.12f, 0.3f, 0), new Vector3(0f, 0.36f, 0), new Vector3(0.12f, 0.3f, 0),
                new Vector3(0.14f, 0.18f, 0), new Vector3(0.05f, 0.08f, 0), new Vector3(0f, -0.04f, 0),
            };
            foreach (var b in blocks)
            {
                var block = Part(glyph.transform, PrimitiveType.Cube, yellow, b, Vector3.one * 0.12f);
                Object.Destroy(block.GetComponent<Collider>());
            }
            var dot = Part(glyph.transform, PrimitiveType.Cube, yellow, new Vector3(0f, -0.22f, 0), Vector3.one * 0.12f);
            Object.Destroy(dot.GetComponent<Collider>());
            glyph.AddComponent<Bob>();
            return root;
        }

        /// <summary>
        /// A chunky flat arrow that bounces along its forward (+Z) direction: shown at the town gate to say
        /// "this way out". Position and turn the root; the arrow inside does the bouncing.
        /// </summary>
        public static GameObject ExitArrow(Transform parent, Color color)
        {
            var root = Root("ExitArrow", parent);
            var arrow = new GameObject("Arrow");
            arrow.transform.SetParent(root.transform, false);
            arrow.AddComponent<MeshFilter>().sharedMesh = ArrowMesh();
            arrow.AddComponent<MeshRenderer>().sharedMaterial = Mat(color);
            arrow.AddComponent<BounceForward>();
            return root;
        }

        static Mesh arrowMesh;

        /// <summary>An arrow outline (shaft and head, pointing +Z) extruded into a slab.</summary>
        static Mesh ArrowMesh()
        {
            if (arrowMesh != null) return arrowMesh;
            var outline = new[]
            {
                new Vector2(-0.13f, -0.55f), new Vector2(0.13f, -0.55f), new Vector2(0.13f, 0.05f), new Vector2(0.32f, 0.05f),
                new Vector2(0f, 0.55f), new Vector2(-0.32f, 0.05f), new Vector2(-0.13f, 0.05f),
            };
            const float half = 0.06f;
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            // Top and bottom: the shaft is a quad, the head a triangle (outline indices 0-1-2-6 and 3-4-5).
            foreach (float y in new[] { half, -half })
            {
                int b = verts.Count;
                foreach (var p in outline) verts.Add(new Vector3(p.x, y, p.y));
                int[] faces = { 0, 6, 2, 0, 2, 1, 3, 5, 4 };
                if (y < 0) for (int i = 0; i < faces.Length; i += 3) (faces[i + 1], faces[i + 2]) = (faces[i + 2], faces[i + 1]);
                foreach (int f in faces) tris.Add(b + f);
            }
            // Sides, with their own vertices for flat shading.
            for (int i = 0; i < outline.Length; i++)
            {
                var a = outline[i];
                var c = outline[(i + 1) % outline.Length];
                int b = verts.Count;
                verts.Add(new Vector3(a.x, half, a.y));
                verts.Add(new Vector3(c.x, half, c.y));
                verts.Add(new Vector3(a.x, -half, a.y));
                verts.Add(new Vector3(c.x, -half, c.y));
                tris.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
            }
            arrowMesh = new Mesh { name = "ExitArrow" };
            arrowMesh.SetVertices(verts);
            arrowMesh.SetTriangles(tris, 0);
            arrowMesh.RecalculateNormals();
            arrowMesh.RecalculateBounds();
            return arrowMesh;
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

    /// <summary>A little star that floats up, spins and shrinks away.</summary>
    public sealed class Sparkle : MonoBehaviour
    {
        Vector3 velocity;
        float age;
        const float Life = 1.2f;
        Vector3 startScale;

        public void Launch(System.Random rand)
        {
            velocity = new Vector3((float)rand.NextDouble() - 0.5f, 1.2f + (float)rand.NextDouble(), (float)rand.NextDouble() - 0.5f);
            startScale = transform.localScale;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Life)
            {
                Destroy(gameObject);
                return;
            }
            transform.position += velocity * Time.deltaTime;
            transform.Rotate(180f * Time.deltaTime, 240f * Time.deltaTime, 0f);
            transform.localScale = startScale * (1f - age / Life);
        }
    }

    /// <summary>Bounces forward and back along local +Z, snappy on the way out like a ball off the floor.</summary>
    public sealed class BounceForward : MonoBehaviour
    {
        public float Distance = 0.4f;
        public float Speed = 4.5f;

        void Update()
        {
            // Straight along the ground: any lift reads as climbing over the gate from the town camera.
            float t = Mathf.Abs(Mathf.Sin(Time.time * Speed));
            transform.localPosition = new Vector3(0f, 0f, t * Distance);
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
            if (go == null) return;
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

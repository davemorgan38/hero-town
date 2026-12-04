using System;
using System.Collections.Generic;
using System.Linq;
using HeroTown.Simulation;
using Sirenix.OdinInspector;
using UnityEngine;
using Terrain = HeroTown.Simulation.Terrain;

namespace HeroTown.Content
{
    /// <summary>The kinds of ground a hex tile can be drawn as.</summary>
    public enum TileKind { Grass, Dirt, Stone, Fertile, Water, Path, TownPaving, TownRoad, Mist }

    /// <summary>The model and palette for each kind of ground. Without one, tiles are drawn as plain coloured prisms.</summary>
    [CreateAssetMenu(menuName = "Hero Town/Tile Art", order = 20)]
    public sealed class TileArtAsset : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public TileKind Kind;
            [Required] public Mesh Mesh;
            [Required] public Material Material;
        }

        [Tooltip("Fits the model to our hexes. KayKit's are 2 wide and ours 1.732; Y only sets how thick the land looks.")]
        public Vector3 Scale = new Vector3(0.866f, 0.45f, 0.866f);
        [TableList] public List<Entry> Entries = new List<Entry>();

        [Serializable]
        public sealed class Road
        {
            [Tooltip("Which edges the piece joins, unrotated: bit 0 is +X, then each 60 degrees towards +Z (the order of HexCoord.Neighbor).")]
            public int Edges;
            [Required] public Mesh Mesh;
        }

        [TableList, Tooltip("Road pieces. Any layout is made by turning one of these; they use the material of the ground underneath.")]
        public List<Road> Roads = new List<Road>();

        /// <summary>The road piece joining these edges, and how far to turn it. False if there isn't one (including no edges at all).</summary>
        public bool TryGetRoad(int edges, out Mesh mesh, out float yaw)
        {
            for (int turn = 0; turn < 6; turn++)
                foreach (var road in Roads)
                {
                    if (road.Mesh == null || road.Edges == 0 || Turn(road.Edges, turn) != edges) continue;
                    mesh = road.Mesh;
                    yaw = -60f * turn;
                    return true;
                }
            mesh = null;
            yaw = 0f;
            return false;
        }

        static int Turn(int edges, int steps) => ((edges << steps) | (edges >> (6 - steps))) & 63;

        [Serializable]
        public sealed class BiomeMaterial
        {
            public Biome Biome;
            public TileKind Kind;
            [Required] public Material Material;
        }

        [TableList, Tooltip("Biomes that recolour a kind of ground. Anything not listed here looks the same everywhere.")]
        public List<BiomeMaterial> Biomes = new List<BiomeMaterial>();

        /// <summary>The art for a kind of ground, or null if it has none.</summary>
        public Entry For(TileKind kind) => Entries.FirstOrDefault(e => e.Kind == kind && e.Mesh != null && e.Material != null);

        /// <summary>The model and palette for a kind of ground in a biome (the biome's own colours if it has them).</summary>
        public bool TryGetGround(TileKind kind, Biome biome, out Mesh mesh, out Material material)
        {
            var entry = For(kind);
            mesh = entry?.Mesh;
            material = Biomes.FirstOrDefault(b => b.Biome == biome && b.Kind == kind && b.Material != null)?.Material ?? entry?.Material;
            return entry != null;
        }

        /// <param name="asRoad">The ground beside a road, for tiles drawn with a road piece on top.</param>
        public static TileKind KindOf(HexTile tile, MapKind map, bool asRoad = false)
        {
            if (tile.Fogged) return TileKind.Mist;
            if (tile.HasPath && !asRoad) return TileKind.Path;
            if (map == MapKind.Town) return tile.Terrain == Terrain.Dirt && !asRoad ? TileKind.TownRoad : TileKind.TownPaving;
            switch (tile.Terrain)
            {
                case Terrain.Dirt: return TileKind.Dirt;
                case Terrain.Stone: return TileKind.Stone;
                case Terrain.Water: return TileKind.Water;
                case Terrain.Fertile: return TileKind.Fertile;
                default: return TileKind.Grass;
            }
        }
    }
}

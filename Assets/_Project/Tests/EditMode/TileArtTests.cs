using System;
using HeroTown.Content;
using HeroTown.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace HeroTown.Tests
{
    /// <summary>The ground models: every kind of ground has art, and roads can join up any way round.</summary>
    public class TileArtTests
    {
        [Test]
        public void EveryKindOfGround_HasArt()
        {
            var art = TestContent.Load().TileArt;
            foreach (TileKind kind in Enum.GetValues(typeof(TileKind)))
                Assert.That(art.For(kind), Is.Not.Null, kind.ToString());
        }

        [Test]
        public void EveryRoadLayout_HasAPiece_ThatReachesExactlyThoseEdges()
        {
            var art = TestContent.Load().TileArt;
            for (int edges = 1; edges < 64; edges++)
            {
                Assert.That(art.TryGetRoad(edges, out var mesh, out float yaw), Is.True, $"edges {edges}");
                Assert.That(EdgesOf(mesh, yaw), Is.EqualTo(edges), $"{mesh.name} turned {yaw}");
            }
            Assert.That(art.TryGetRoad(0, out _, out _), Is.False, "a lone path tile isn't a road");
        }

        [Test]
        public void Biomes_LookDifferent_AndFallBackToTheSharedGround()
        {
            var art = TestContent.Load().TileArt;
            Material Grass(Biome biome) => art.TryGetGround(TileKind.Grass, biome, out _, out var m) ? m : null;
            var biomes = new[] { Biome.Grassland, Biome.Forest, Biome.Hills, Biome.Marsh, Biome.Mountains, Biome.Necropolis };
            Assert.That(Array.ConvertAll(biomes, Grass), Is.Unique.And.No.Null);
            Assert.That(Grass(Biome.Town), Is.EqualTo(Grass(Biome.Grassland)), "the fields round the town are ordinary grass");
            Assert.That(art.TryGetGround(TileKind.Fertile, Biome.Marsh, out _, out var fertile), Is.True);
            Assert.That(fertile, Is.EqualTo(art.For(TileKind.Fertile).Material), "farmland looks the same everywhere, so it's easy to spot");
        }

        /// <summary>Reads the edges off the model itself: where its road-coloured vertices reach the rim.</summary>
        static int EdgesOf(Mesh mesh, float yaw)
        {
            var turn = Quaternion.Euler(0f, yaw, 0f);
            var verts = mesh.vertices;
            var uv = mesh.uv;
            int edges = 0;
            for (int i = 0; i < 6; i++)
            {
                // The way to the neighbour, from the same layout the game draws with.
                var dir = HeroTown.Game.HexLayout.ToWorld(HexCoord.Zero.Neighbor(i), Vector3.zero).normalized;
                for (int v = 0; v < verts.Length; v++)
                {
                    if ((int)(uv[v].x * 8) != 3) continue;
                    var p = turn * verts[v];
                    float along = Vector3.Dot(p, dir);
                    if (along > 0.9f && (p - dir * along - Vector3.up * p.y).magnitude < 0.5f) edges |= 1 << i;
                }
            }
            return edges;
        }
    }
}

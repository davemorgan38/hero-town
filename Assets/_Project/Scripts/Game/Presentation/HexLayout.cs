using HeroTown.Simulation;
using UnityEngine;

namespace HeroTown.Game
{
    /// <summary>Converts between hex coordinates and world space (pointy-top, XZ plane).</summary>
    public static class HexLayout
    {
        public const float Size = 1f;
        public const float TileHeight = 0.3f;
        static readonly float Sqrt3 = Mathf.Sqrt(3f);

        public static Vector3 ToWorld(HexCoord c, Vector3 origin) =>
            origin + new Vector3(Size * Sqrt3 * (c.Q + c.R / 2f), 0f, -Size * 1.5f * c.R);

        /// <summary>The hex a world point is over (rounded to the nearest).</summary>
        public static HexCoord FromWorld(Vector3 point, Vector3 origin)
        {
            var p = point - origin;
            float r = -p.z / (1.5f * Size);
            float q = p.x / (Sqrt3 * Size) - r / 2f;
            float s = -q - r;
            int rq = Mathf.RoundToInt(q), rr = Mathf.RoundToInt(r), rs = Mathf.RoundToInt(s);
            float dq = Mathf.Abs(rq - q), dr = Mathf.Abs(rr - r), ds = Mathf.Abs(rs - s);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new HexCoord(rq, rr);
        }

        /// <summary>Outlines of a set of tiles as one flat mesh, for a grid overlay.</summary>
        public static Mesh CreateGrid(System.Collections.Generic.IEnumerable<HexCoord> coords, float width, float y)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            foreach (var coord in coords)
            {
                var centre = ToWorld(coord, new Vector3(0f, y, 0f));
                Vector3 Corner(int i, float radius)
                {
                    float angle = Mathf.Deg2Rad * (60f * i - 30f);
                    return centre + new Vector3(radius * Mathf.Cos(angle), 0f, radius * Mathf.Sin(angle));
                }
                for (int i = 0; i < 6; i++)
                {
                    int s = verts.Count;
                    verts.Add(Corner(i, Size));
                    verts.Add(Corner(i + 1, Size));
                    verts.Add(Corner(i, Size - width));
                    verts.Add(Corner(i + 1, Size - width));
                    tris.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
                }
            }
            var mesh = new Mesh { name = "HexGrid" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A hexagonal prism whose top face sits at y = 0.</summary>
        public static Mesh CreatePrism(float radius, float height)
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();

            Vector3 Corner(int i, float y)
            {
                float angle = Mathf.Deg2Rad * (60f * i - 30f);
                return new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
            }

            // Top face (fan).
            verts.Add(Vector3.zero);
            for (int i = 0; i < 6; i++) verts.Add(Corner(i, 0f));
            for (int i = 0; i < 6; i++)
            {
                tris.Add(0);
                tris.Add(1 + (i + 1) % 6);
                tris.Add(1 + i);
            }

            // Sides: separate verts per face for flat shading.
            for (int i = 0; i < 6; i++)
            {
                int start = verts.Count;
                verts.Add(Corner(i, 0f));
                verts.Add(Corner((i + 1) % 6, 0f));
                verts.Add(Corner(i, -height));
                verts.Add(Corner((i + 1) % 6, -height));
                tris.AddRange(new[] { start, start + 1, start + 2, start + 1, start + 3, start + 2 });
            }

            var mesh = new Mesh { name = "HexPrism" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

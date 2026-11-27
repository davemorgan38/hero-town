using System;
using System.Collections.Generic;

namespace HeroTown.Simulation
{
    /// <summary>Axial hex coordinate (pointy-top). See redblobgames.com/grids/hexagons.</summary>
    public readonly struct HexCoord : IEquatable<HexCoord>
    {
        public readonly int Q;
        public readonly int R;
        public int S => -Q - R;

        public HexCoord(int q, int r)
        {
            Q = q;
            R = r;
        }

        public static readonly HexCoord Zero = new HexCoord(0, 0);

        static readonly HexCoord[] Directions =
        {
            new HexCoord(1, 0), new HexCoord(1, -1), new HexCoord(0, -1),
            new HexCoord(-1, 0), new HexCoord(-1, 1), new HexCoord(0, 1),
        };

        public HexCoord Neighbor(int direction) => this + Directions[((direction % 6) + 6) % 6];

        public IEnumerable<HexCoord> Neighbors()
        {
            for (int i = 0; i < 6; i++) yield return this + Directions[i];
        }

        public int DistanceTo(HexCoord other)
        {
            int dq = Math.Abs(Q - other.Q);
            int dr = Math.Abs(R - other.R);
            int ds = Math.Abs(S - other.S);
            return Math.Max(dq, Math.Max(dr, ds));
        }

        /// <summary>All coordinates within <paramref name="radius"/> of <paramref name="center"/>, inclusive.</summary>
        public static IEnumerable<HexCoord> Range(HexCoord center, int radius)
        {
            for (int q = -radius; q <= radius; q++)
            {
                int rMin = Math.Max(-radius, -q - radius);
                int rMax = Math.Min(radius, -q + radius);
                for (int r = rMin; r <= rMax; r++)
                    yield return new HexCoord(center.Q + q, center.R + r);
            }
        }

        public static HexCoord operator +(HexCoord a, HexCoord b) => new HexCoord(a.Q + b.Q, a.R + b.R);
        public static HexCoord operator -(HexCoord a, HexCoord b) => new HexCoord(a.Q - b.Q, a.R - b.R);
        public static bool operator ==(HexCoord a, HexCoord b) => a.Q == b.Q && a.R == b.R;
        public static bool operator !=(HexCoord a, HexCoord b) => !(a == b);

        public bool Equals(HexCoord other) => this == other;
        public override bool Equals(object obj) => obj is HexCoord other && this == other;
        public override int GetHashCode() => (Q * 397) ^ R;
        public override string ToString() => $"({Q},{R})";
    }
}

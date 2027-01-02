using System;
using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// A cell of a colony's hex grid, in axial coordinates (q, r). Flat-top hexagons; the grid lies in the plane of
    /// the colony's KK group (x right, z forward), with cell (0, 0) at the group center.
    /// Buildings cover a disk of cells: radius 0 = 1 cell, 1 = 7 cells, 2 = 19, 3 = 37.
    /// </summary>
    public struct HexCoord : IEquatable<HexCoord>
    {
        public readonly int q;
        public readonly int r;

        public HexCoord(int q, int r)
        {
            this.q = q;
            this.r = r;
        }

        public int s => -q - r;

        private static readonly HexCoord[] directions =
        {
            new HexCoord(1, 0), new HexCoord(1, -1), new HexCoord(0, -1),
            new HexCoord(-1, 0), new HexCoord(-1, 1), new HexCoord(0, 1)
        };

        /// <summary>This offset turned clockwise by steps × 60°, like a static's heading: direction i becomes direction i + steps</summary>
        public HexCoord Turned(int steps)
        {
            HexCoord cell = this;
            for (int i = ((steps % 6) + 6) % 6; i > 0; i--)
            {
                cell = new HexCoord(cell.q + cell.r, -cell.q);
            }
            return cell;
        }

        /// <summary>The neighbor direction with this index (0..5)</summary>
        public static HexCoord Direction(int index) => directions[((index % 6) + 6) % 6];

        /// <summary>The angle of a neighbor direction in the group's plane, degrees from +x towards +z</summary>
        public static float DirectionAngle(int index) => 30f - 60f * (((index % 6) + 6) % 6);

        /// <summary>The direction index from a cell to its neighbor, or -1 if they aren't neighbors</summary>
        public static int DirectionTo(HexCoord from, HexCoord to)
        {
            HexCoord d = to - from;
            for (int i = 0; i < 6; i++)
            {
                if (directions[i] == d)
                {
                    return i;
                }
            }
            return -1;
        }

        public static HexCoord operator +(HexCoord a, HexCoord b) => new HexCoord(a.q + b.q, a.r + b.r);
        public static HexCoord operator -(HexCoord a, HexCoord b) => new HexCoord(a.q - b.q, a.r - b.r);
        public static bool operator ==(HexCoord a, HexCoord b) => a.q == b.q && a.r == b.r;
        public static bool operator !=(HexCoord a, HexCoord b) => !(a == b);

        public bool Equals(HexCoord other) => this == other;
        public override bool Equals(object obj) => obj is HexCoord other && this == other;
        public override int GetHashCode() => (q * 397) ^ r;
        public override string ToString() => q + "," + r;

        /// <summary>
        /// "q,r" back to a cell (save files)
        /// </summary>
        public static bool TryParse(string text, out HexCoord coord)
        {
            coord = new HexCoord(0, 0);
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string[] parts = text.Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0].Trim(), out int q) || !int.TryParse(parts[1].Trim(), out int r))
            {
                return false;
            }
            coord = new HexCoord(q, r);
            return true;
        }

        /// <summary>
        /// Number of steps between two cells
        /// </summary>
        public static int Distance(HexCoord a, HexCoord b)
        {
            HexCoord d = a - b;
            return (Math.Abs(d.q) + Math.Abs(d.r) + Math.Abs(d.s)) / 2;
        }

        public IEnumerable<HexCoord> Neighbors()
        {
            foreach (HexCoord direction in directions)
            {
                yield return this + direction;
            }
        }

        /// <summary>
        /// All cells within radius steps of this one (radius 0: only this cell)
        /// </summary>
        public IEnumerable<HexCoord> Disk(int radius)
        {
            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Math.Max(-radius, -dq - radius);
                int rMax = Math.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                {
                    yield return new HexCoord(q + dq, r + dr);
                }
            }
        }

        /// <summary>
        /// Cells covered by a disk of the given radius: 1, 7, 19, 37, ...
        /// </summary>
        public static int DiskSize(int radius) => 3 * radius * (radius + 1) + 1;


        /// <summary>
        /// The cell under a point in the group's plane (x right, z forward, meters). cellEdge: edge length of a cell.
        /// </summary>
        public static HexCoord FromLocal(Vector3 local, float cellEdge)
        {
            double x = local.x / cellEdge;
            double z = local.z / cellEdge;
            double fq = 2d / 3d * x;
            double fr = -1d / 3d * x + Math.Sqrt(3d) / 3d * z;
            return Round(fq, fr);
        }

        /// <summary>
        /// The center of a cell in the group's plane (y = 0)
        /// </summary>
        public Vector3 ToLocal(float cellEdge)
        {
            float x = cellEdge * 1.5f * q;
            float z = cellEdge * Mathf.Sqrt(3f) * (r + q / 2f);
            return new Vector3(x, 0f, z);
        }

        private static HexCoord Round(double fq, double fr)
        {
            double fs = -fq - fr;
            double rq = Math.Round(fq);
            double rr = Math.Round(fr);
            double rs = Math.Round(fs);
            double dq = Math.Abs(rq - fq);
            double dr = Math.Abs(rr - fr);
            double ds = Math.Abs(rs - fs);
            if (dq > dr && dq > ds)
            {
                rq = -rr - rs;
            }
            else if (dr > ds)
            {
                rr = -rq - rs;
            }
            return new HexCoord((int)rq, (int)rr);
        }
    }
}

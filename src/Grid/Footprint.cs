using System;
using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// A cell of a footprint, whole or half. A half cell is the cell cut through two opposite corners: a trapezoid
    /// with three normal edges and one straight edge of twice the length. side: -1 for a whole cell, else the
    /// direction (index into HexCoord's directions) its middle normal edge faces; it has the normal edges side - 1,
    /// side and side + 1, and its straight edge faces side + 3.
    /// </summary>
    public struct CellPart : IEquatable<CellPart>
    {
        public readonly HexCoord cell;
        public readonly int side;

        public CellPart(HexCoord cell, int side = -1)
        {
            this.cell = cell;
            this.side = side < 0 ? -1 : side % 6;
        }

        public bool IsHalf => side >= 0;

        /// <summary>Has a normal (10 m) edge towards the neighbor in this direction</summary>
        public bool HasEdge(int direction)
        {
            if (side < 0)
            {
                return true;
            }
            int d = ((direction - side) % 6 + 6) % 6;
            return d == 0 || d == 1 || d == 5;
        }

        /// <summary>Share any ground (same cell, and not the two halves of it)</summary>
        public static bool Overlap(CellPart a, CellPart b)
        {
            if (a.cell != b.cell)
            {
                return false;
            }
            return !(a.IsHalf && b.IsHalf && (a.side + 3) % 6 == b.side);
        }

        /// <summary>
        /// Share an edge: normal edges meet normal edges (whole or half cells), a half's straight edge only meets
        /// the straight edge of the other half of its cell.
        /// </summary>
        public static bool Touch(CellPart a, CellPart b)
        {
            if (a.cell == b.cell)
            {
                return a.IsHalf && b.IsHalf && (a.side + 3) % 6 == b.side;
            }
            int direction = HexCoord.DirectionTo(a.cell, b.cell);
            return direction >= 0 && a.HasEdge(direction) && b.HasEdge((direction + 3) % 6);
        }

        public bool Equals(CellPart other) => cell == other.cell && side == other.side;
        public override bool Equals(object obj) => obj is CellPart other && Equals(other);
        public override int GetHashCode() => cell.GetHashCode() * 7 + side;
        public override string ToString() => side < 0 ? cell.ToString() : cell + "/" + side;

        /// <summary>The corners on the group's plane (y = 0): 6 for a whole cell, 4 for a half</summary>
        public Vector3[] Corners(float cellEdge, float scale = 1f)
        {
            Vector3 middle = cell.ToLocal(cellEdge);
            if (side < 0)
            {
                Vector3[] all = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    all[i] = middle + Corner(60f * i, cellEdge * scale);
                }
                return all;
            }
            // the straight edge runs through the corners at 90° on either side of the direction it faces
            float facing = HexCoord.DirectionAngle(side);
            Vector3[] half = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                half[i] = middle + Corner(facing - 90f + 60f * i, cellEdge * scale);
            }
            if (scale < 1f)
            {
                // inset the straight edge too, so the outline doesn't touch the other half's
                Vector3 inward = Corner(facing, cellEdge * (1f - scale) * 0.5f);
                half[0] += inward;
                half[3] += inward;
            }
            return half;
        }

        private static Vector3 Corner(float degrees, float length)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * length, 0f, Mathf.Sin(a) * length);
        }
    }


    /// <summary>
    /// The cells a building covers: a disk of whole cells, or, for a half building (half = true), the half of the
    /// disk in front of the line through its center: whole cells in front, the cells on the line cut in half, so
    /// the building has one straight edge. Which half depends on the building's heading (60° steps): at heading 0
    /// it is the half towards +z (the group's forward).
    /// </summary>
    public static class Footprint
    {
        public static List<CellPart> Of(BuildingDefinition definition, HexCoord center, float heading)
        {
            int radius = definition != null ? definition.radius : 0;
            List<CellPart> parts = new List<CellPart>();
            if (definition == null || !definition.half)
            {
                foreach (HexCoord cell in center.Disk(radius))
                {
                    parts.Add(new CellPart(cell));
                }
                return parts;
            }
            int side = HalfSide(heading);
            HexCoord facing = HexCoord.Direction(side);
            foreach (HexCoord cell in center.Disk(radius))
            {
                // in front of the line through the center, on it (cut in half), or behind it
                double front = Front(cell - center, facing);
                if (front > 0.01d)
                {
                    parts.Add(new CellPart(cell));
                }
                else if (front > -0.01d)
                {
                    parts.Add(new CellPart(cell, side));
                }
            }
            return parts;
        }

        /// <summary>How far a cell offset lies in the facing direction (cell steps)</summary>
        private static double Front(HexCoord offset, HexCoord facing)
        {
            Vector3 a = offset.ToLocal(1f);
            Vector3 b = facing.ToLocal(1f);
            return (a.x * b.x + a.z * b.z) / b.magnitude;
        }

        /// <summary>The side a half building's half faces at this heading (degrees, the static's local y rotation)</summary>
        public static int HalfSide(float heading)
        {
            // Unity turns +z by heading clockwise (seen from above): the half faces 90° - heading
            int steps = Mathf.RoundToInt(heading / 60f);
            return ((steps - 1) % 6 + 6) % 6;
        }

        /// <summary>Cells covered (a half counts one half)</summary>
        public static double Cells(BuildingDefinition definition)
        {
            if (definition == null)
            {
                return 1d;
            }
            int whole = HexCoord.DiskSize(definition.radius);
            return definition.half ? whole / 2d : whole;
        }

        public static string CellsText(BuildingDefinition definition)
        {
            double cells = Cells(definition);
            return cells == 0.5d ? "half a cell" : cells.ToString("0.#") + (cells == 1d ? " cell" : " cells");
        }

        public static bool AnyOverlap(IEnumerable<CellPart> a, ICollection<CellPart> b)
        {
            foreach (CellPart x in a)
            {
                foreach (CellPart y in b)
                {
                    if (CellPart.Overlap(x, y))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static bool AnyTouch(IEnumerable<CellPart> a, ICollection<CellPart> b)
        {
            foreach (CellPart x in a)
            {
                foreach (CellPart y in b)
                {
                    if (CellPart.Touch(x, y))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}

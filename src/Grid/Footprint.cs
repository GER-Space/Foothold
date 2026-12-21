using System;
using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// A cell of a footprint, whole or half. A half cell is the cell cut through two opposite corners: a trapezoid
    /// with three normal edges and one straight edge of twice the length (the edge of a six-sided base). side: -1 for a whole cell, else the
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
    /// The cells a building covers: a six-sided base around its center cell, a regular flat-top hexagon with this
    /// many cells on each side (1, 2, 4, 5, 7, ...; 3 or 6 would cut the corner cells in thirds). Its edges are
    /// straight: they run along the lines through cell centers and corners, so the cells inside are whole and the
    /// cells an edge runs through are cut in half (the inner half, facing the center). Two bases side by side meet
    /// whole cell to whole cell and half to half (the two halves of a cell). It looks the same at every heading.
    /// </summary>
    public static class Footprint
    {
        /// <summary>The sizes in Buildings.cfg (S, M, L, XL): cells on a side</summary>
        public static readonly int[] Sizes = { 1, 4, 5, 7 };

        public static List<CellPart> Of(BuildingDefinition definition, HexCoord center, float heading = 0f)
        {
            int side = definition != null ? definition.side : 1;
            List<CellPart> parts = new List<CellPart>();
            double apothem = side * Math.Sqrt(3d) / 2d;      // in cell edges
            foreach (HexCoord cell in center.Disk(Reach(side)))
            {
                Vector3 offset = (cell - center).ToLocal(1f);
                double far = double.MinValue;
                int farSide = -1;
                int hits = 0;
                for (int i = 0; i < 6; i++)
                {
                    float angle = HexCoord.DirectionAngle(i) * Mathf.Deg2Rad;
                    double reach = offset.x * Math.Cos(angle) + offset.z * Math.Sin(angle);
                    if (Math.Abs(reach - apothem) < 0.01d)
                    {
                        hits++;
                    }
                    if (reach > far)
                    {
                        far = reach;
                        farSide = i;
                    }
                }
                if (far < apothem - 0.01d)
                {
                    parts.Add(new CellPart(cell));
                }
                else if (far < apothem + 0.01d && hits == 1)
                {
                    // the edge in direction farSide cuts the cell: the inner half faces back to the center
                    parts.Add(new CellPart(cell, (farSide + 3) % 6));
                }
            }
            return parts;
        }

        /// <summary>The farthest cell steps from the center a base of this size covers</summary>
        public static int Reach(int side) => Math.Max(0, 2 * side / 3);

        public static int Reach(BuildingDefinition definition) => Reach(definition != null ? definition.side : 1);

        /// <summary>A valid size: at least 1, not a multiple of 3 (one less then)</summary>
        public static int ValidSide(int side)
        {
            side = Math.Max(1, side);
            return side % 3 == 0 ? side - 1 : side;
        }

        /// <summary>Cells covered (side², the halves count one half)</summary>
        public static double Cells(BuildingDefinition definition)
        {
            int side = definition != null ? definition.side : 1;
            return side * side;
        }

        public static string CellsText(BuildingDefinition definition)
        {
            double cells = Cells(definition);
            return cells.ToString("0") + (cells == 1d ? " cell" : " cells");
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

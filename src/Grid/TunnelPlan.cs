using System;
using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// Finds the shapes and headings with which a colony's tunnel pieces meet the airlocks and each other. Unlike
    /// roads, a piece doesn't lead to everything around it: it is changed only when it can reach more that way, keeps
    /// the ends that lead somewhere already, and keeps the shape the player chose if that is enough. So two tunnels
    /// side by side stay two tunnels, and a junction with a free end stays a junction.
    /// Directions are HexCoord's (0..5).
    /// </summary>
    public class TunnelPlan
    {
        public class Piece
        {
            public HexCoord cell;
            /// <summary>Index into the shapes</summary>
            public int shape;
            /// <summary>Heading in 60° steps</summary>
            public int steps;
            /// <summary>Not to be changed (its surroundings aren't known now); others still lead to it</summary>
            public bool locked;
            public bool changed;
        }

        private readonly List<HashSet<int>> shapes;
        private readonly Dictionary<HexCoord, Piece> pieces = new Dictionary<HexCoord, Piece>();
        private readonly HashSet<KeyValuePair<HexCoord, int>> airlocks;

        /// <param name="shapes">The cell edges of each shape at heading 0 (LayoutDefinition.edges)</param>
        /// <param name="airlocks">A cell in front of an airlock and the direction from there to the airlock</param>
        public TunnelPlan(IEnumerable<HashSet<int>> shapes, IEnumerable<Piece> tunnels, IEnumerable<KeyValuePair<HexCoord, int>> airlocks)
        {
            this.shapes = shapes.ToList();
            this.airlocks = new HashSet<KeyValuePair<HexCoord, int>>(airlocks);
            foreach (Piece piece in tunnels)
            {
                pieces[piece.cell] = piece;
            }
        }

        /// <summary>The directions a shape's ends point to. Edges count counter-clockwise, directions and headings clockwise.</summary>
        private HashSet<int> Ends(int shape, int steps) => new HashSet<int>(shapes[shape].Select(e => ((steps - e) % 6 + 6) % 6));

        public HashSet<int> Ends(Piece piece) => Ends(piece.shape, piece.steps);

        /// <summary>Something meets an end of the piece in this direction: an airlock, or another tunnel's end</summary>
        private bool Meets(Piece piece, int direction)
        {
            return airlocks.Contains(new KeyValuePair<HexCoord, int>(piece.cell, direction)) ||
                pieces.TryGetValue(piece.cell + HexCoord.Direction(direction), out Piece next) && Ends(next).Contains((direction + 3) % 6);
        }

        private bool HasFreeEnd(Piece piece) => Ends(piece).Any(d => !Meets(piece, d));

        public void Solve()
        {
            // a changed piece can give its neighbors something to lead to; a few rounds settle it
            for (int round = 0; round < 6; round++)
            {
                bool any = false;
                foreach (Piece piece in pieces.Values)
                {
                    any |= !piece.locked && Improve(piece);
                }
                if (!any)
                {
                    return;
                }
            }
        }

        private bool Improve(Piece piece)
        {
            HashSet<int> sure = new HashSet<int>(Enumerable.Range(0, 6).Where(d => Meets(piece, d)));
            // a neighbor with a free end can still turn to this piece
            HashSet<int> wanted = new HashSet<int>(Enumerable.Range(0, 6).Where(d => sure.Contains(d) ||
                pieces.TryGetValue(piece.cell + HexCoord.Direction(d), out Piece next) && !next.locked && HasFreeEnd(next)));
            HashSet<int> now = Ends(piece);
            List<int> keep = now.Where(sure.Contains).ToList();
            int reached = now.Count(wanted.Contains);

            var best = Enumerable.Range(0, shapes.Count)
                .SelectMany(shape => Enumerable.Range(0, 6).Select(steps => new { shape, steps, ends = Ends(shape, steps) }))
                .Where(c => keep.All(c.ends.Contains))
                .OrderByDescending(c => c.ends.Count(wanted.Contains))
                .ThenByDescending(c => c.ends.Count(sure.Contains))
                .ThenBy(c => c.shape == piece.shape ? 0 : 1)
                .ThenBy(c => c.ends.Count)
                .ThenBy(c => Math.Min((c.steps - piece.steps + 6) % 6, (piece.steps - c.steps + 6) % 6))
                .FirstOrDefault();
            if (best == null)
            {
                return false;
            }
            int more = best.ends.Count(wanted.Contains) - reached;
            if (more < 0 || more == 0 && best.ends.Count(sure.Contains) <= keep.Count)
            {
                return false;
            }
            piece.shape = best.shape;
            piece.steps = best.steps;
            piece.changed = true;
            return true;
        }
    }
}

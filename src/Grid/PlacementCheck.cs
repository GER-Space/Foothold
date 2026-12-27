using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    public enum CellUse
    {
        /// <summary>Free, and connected there (or it needs no connection)</summary>
        Good,
        /// <summary>Free, but not next to the colony's network yet: it can stand there, and is built once it's connected</summary>
        Unconnected,
        /// <summary>Another building stands there, in the whole cell or in half of it</summary>
        Blocked
    }


    /// <summary>
    /// Where a building can go among the others of a colony. Reads their cells once, for asking about many cells.
    /// </summary>
    public class PlacementCheck
    {
        /// <summary>A building that stands there already</summary>
        public class Taken
        {
            public string title;
            public List<CellPart> parts;
            /// <summary>Passes the connection on: finished and connected to a core</summary>
            public bool network;
        }

        private readonly BuildingDefinition definition;
        private readonly bool free;
        private readonly Dictionary<HexCoord, List<KeyValuePair<CellPart, Taken>>> cells = new Dictionary<HexCoord, List<KeyValuePair<CellPart, Taken>>>();

        /// <summary>others: the colony's other buildings. Without any (a new colony's core) it can go anywhere</summary>
        public PlacementCheck(BuildingDefinition definition, ICollection<Taken> others)
        {
            this.definition = definition;
            free = others.Count == 0 || definition != null && (!definition.requiresColony || definition.isCore);
            foreach (Taken other in others)
            {
                foreach (CellPart part in other.parts)
                {
                    if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Taken>> list))
                    {
                        cells[part.cell] = list = new List<KeyValuePair<CellPart, Taken>>();
                    }
                    list.Add(new KeyValuePair<CellPart, Taken>(part, other));
                }
            }
        }

        /// <summary>Can it stand with its center in this cell? why: in a few words for the player, null when it's good</summary>
        public CellUse At(HexCoord center, float heading, out string why)
        {
            List<CellPart> footprint = Footprint.Of(definition, center, heading);
            foreach (CellPart part in footprint)
            {
                if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Taken>> list) || !list.Any(o => CellPart.Overlap(part, o.Key)))
                {
                    continue;
                }
                why = footprint.Count == 1 && list.Count == 1 && list[0].Key.IsHalf
                    ? "Only half of this cell is free, the other half belongs to: " + list[0].Value.title
                    : list.First(o => CellPart.Overlap(part, o.Key)).Value.title + " stands there";
                return CellUse.Blocked;
            }
            if (free || footprint.Any(TouchesNetwork))
            {
                why = null;
                return CellUse.Good;
            }
            why = "Not next to the colony yet: it's built once finished roads, tunnels or buildings connect it";
            return CellUse.Unconnected;
        }

        private bool TouchesNetwork(CellPart part)
        {
            return part.cell.Neighbors().Concat(new[] { part.cell }).Any(near =>
                cells.TryGetValue(near, out List<KeyValuePair<CellPart, Taken>> list) && list.Any(o => o.Value.network && CellPart.Touch(part, o.Key)));
        }
    }
}

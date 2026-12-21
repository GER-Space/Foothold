using System.Collections.Generic;

namespace Foothold
{
    /// <summary>
    /// Which buildings of a colony are connected to a core. Two buildings are connected when their footprints share
    /// an edge (see CellPart.Touch: normal edges meet normal edges, a half cell's straight edge only the other half
    /// of its cell); roads and tunnels are one-cell buildings, so they connect buildings the same way, and count
    /// the same.
    /// The network grows from the colony's core buildings through finished buildings only. A building under
    /// construction that touches the network counts as connected (it can be built), but doesn't pass the
    /// connection on until it's finished.
    /// </summary>
    public static class Connectivity
    {
        public static void Update(Colony colony)
        {
            // the parts of every building, by cell (a cell can hold two halves of different buildings)
            Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells = new Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>>();
            Dictionary<Building, List<CellPart>> parts = new Dictionary<Building, List<CellPart>>();
            foreach (Building building in colony.buildings)
            {
                building.connected = false;
                List<CellPart> own = building.Parts;
                parts[building] = own;
                foreach (CellPart part in own)
                {
                    if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Building>> list))
                    {
                        cells[part.cell] = list = new List<KeyValuePair<CellPart, Building>>();
                    }
                    list.Add(new KeyValuePair<CellPart, Building>(part, building));
                }
            }

            Queue<Building> open = new Queue<Building>();
            foreach (Building building in colony.buildings)
            {
                BuildingDefinition definition = building.Definition;
                if (definition != null && definition.isCore)
                {
                    building.connected = true;
                    if (building.state == BuildingState.Active)
                    {
                        open.Enqueue(building);
                    }
                }
            }

            while (open.Count > 0)
            {
                Building current = open.Dequeue();
                foreach (CellPart part in parts[current])
                {
                    foreach (HexCoord near in Around(part.cell))
                    {
                        if (!cells.TryGetValue(near, out List<KeyValuePair<CellPart, Building>> list))
                        {
                            continue;
                        }
                        foreach (KeyValuePair<CellPart, Building> other in list)
                        {
                            Building next = other.Value;
                            if (next == current || next.connected || !CellPart.Touch(part, other.Key))
                            {
                                continue;
                            }
                            next.connected = true;
                            if (next.state == BuildingState.Active)
                            {
                                open.Enqueue(next);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>The cell and its neighbors</summary>
        private static IEnumerable<HexCoord> Around(HexCoord cell)
        {
            yield return cell;
            foreach (HexCoord neighbor in cell.Neighbors())
            {
                yield return neighbor;
            }
        }


        /// <summary>
        /// Would a building of this definition at this cell and heading overlap another building, and would it touch
        /// the network (a connected, finished building)? For the placement check.
        /// </summary>
        public static void CheckPlacement(Colony colony, BuildingDefinition definition, HexCoord center, float heading, string ignoreUuid,
            out bool overlaps, out bool touchesNetwork)
        {
            overlaps = false;
            touchesNetwork = false;
            List<CellPart> footprint = Footprint.Of(definition, center, heading);
            foreach (Building other in colony.buildings)
            {
                if (other.uuid == ignoreUuid)
                {
                    continue;
                }
                List<CellPart> theirs = other.Parts;
                if (Footprint.AnyOverlap(footprint, theirs))
                {
                    overlaps = true;
                }
                else if (!touchesNetwork && other.connected && other.state == BuildingState.Active && Footprint.AnyTouch(footprint, theirs))
                {
                    touchesNetwork = true;
                }
            }
        }
    }
}

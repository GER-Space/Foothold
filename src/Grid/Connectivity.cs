using System.Collections.Generic;

namespace Foothold
{
    /// <summary>
    /// Which buildings of a colony are connected to a core. Two buildings are connected when their footprints touch
    /// (a cell of one is next to a cell of the other); roads and tunnels are one-cell buildings, so they connect
    /// buildings the same way, and count the same.
    /// The network grows from the colony's core buildings through finished buildings only. A building under
    /// construction that touches the network counts as connected (it can be built), but doesn't pass the
    /// connection on until it's finished.
    /// </summary>
    public static class Connectivity
    {
        public static void Update(Colony colony)
        {
            Dictionary<HexCoord, Building> cells = new Dictionary<HexCoord, Building>();
            foreach (Building building in colony.buildings)
            {
                building.connected = false;
                foreach (HexCoord cell in building.Cells)
                {
                    // overlapping buildings: the first one keeps the cell (placement checks prevent overlaps)
                    if (!cells.ContainsKey(cell))
                    {
                        cells.Add(cell, building);
                    }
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
                foreach (HexCoord cell in current.Cells)
                {
                    foreach (HexCoord neighbor in cell.Neighbors())
                    {
                        if (!cells.TryGetValue(neighbor, out Building next) || next.connected)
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


        /// <summary>
        /// Would a building of this definition at this cell overlap another building, and would it touch the network
        /// (a connected, finished building)? For the placement check (phase 5).
        /// </summary>
        public static void CheckPlacement(Colony colony, BuildingDefinition definition, HexCoord center, string ignoreUuid,
            out bool overlaps, out bool touchesNetwork)
        {
            overlaps = false;
            touchesNetwork = false;
            HashSet<HexCoord> footprint = new HashSet<HexCoord>(center.Disk(definition.radius));
            foreach (Building other in colony.buildings)
            {
                if (other.uuid == ignoreUuid)
                {
                    continue;
                }
                bool passesConnection = other.connected && other.state == BuildingState.Active;
                foreach (HexCoord cell in other.Cells)
                {
                    if (footprint.Contains(cell))
                    {
                        overlaps = true;
                    }
                    else if (passesConnection && !touchesNetwork)
                    {
                        foreach (HexCoord neighbor in cell.Neighbors())
                        {
                            if (footprint.Contains(neighbor))
                            {
                                touchesNetwork = true;
                                break;
                            }
                        }
                    }
                }
            }
        }
    }
}

using System.Collections.Generic;

namespace Foothold
{
    /// <summary>
    /// Who can walk and what can drive to a colony's buildings. Connectivity decides whether a building works at all (any
    /// contact will do); this decides how well: workers come through tunnels, goods over roads, both from a core.
    /// Tunnels: pieces lead to each other, and to a building where it has an airlock (a building's "airlock" values, or
    /// every side it can be docked at). Two buildings whose airlocks meet need no tunnel between them. People walk on
    /// through the buildings that have a tunnel.
    /// Roads: road pieces and platforms lead to each other and to the buildings at them, on any side. Two buildings
    /// side by side still need a road. Goods go on through the buildings that have one.
    /// Like the connection, both pass through finished buildings only; one under construction gets them, but doesn't
    /// pass them on.
    /// </summary>
    public static class Access
    {
        public static void Update(Colony colony)
        {
            Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells = new Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>>();
            foreach (Building building in colony.buildings)
            {
                building.hasTunnel = building.hasRoad = building.Definition?.isCore == true;
                if (building.Definition == null || !building.Definition.requiresColony)
                {
                    continue;
                }
                foreach (CellPart part in building.Parts)
                {
                    if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Building>> list))
                    {
                        cells[part.cell] = list = new List<KeyValuePair<CellPart, Building>>();
                    }
                    list.Add(new KeyValuePair<CellPart, Building>(part, building));
                }
            }
            Spread(colony, cells, true);
            Spread(colony, cells, false);
        }

        /// <summary>From the finished cores on to everything a tunnel (or a road) leads to</summary>
        private static void Spread(Colony colony, Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells, bool tunnels)
        {
            Queue<Building> open = new Queue<Building>();
            HashSet<Building> reached = new HashSet<Building>();
            foreach (Building core in colony.buildings)
            {
                if (core.Definition?.isCore == true)
                {
                    reached.Add(core);
                    if (core.state == BuildingState.Active)
                    {
                        open.Enqueue(core);
                    }
                }
            }
            while (open.Count > 0)
            {
                Building current = open.Dequeue();
                foreach (CellPart part in current.Parts)
                {
                    // the neighbors, and (direction -1) the other half of a half cell
                    for (int direction = -1; direction < 6; direction++)
                    {
                        HexCoord near = direction < 0 ? part.cell : part.cell + HexCoord.Direction(direction);
                        if (!cells.TryGetValue(near, out List<KeyValuePair<CellPart, Building>> list))
                        {
                            continue;
                        }
                        foreach (KeyValuePair<CellPart, Building> other in list)
                        {
                            Building next = other.Value;
                            if (next == current || reached.Contains(next) || !CellPart.Touch(part, other.Key) ||
                                !(tunnels ? TunnelLeads(current, part, next, other.Key, direction) : RoadLeads(current, next)))
                            {
                                continue;
                            }
                            reached.Add(next);
                            if (tunnels)
                            {
                                next.hasTunnel = true;
                            }
                            else
                            {
                                next.hasRoad = true;
                            }
                            if (next.state == BuildingState.Active)
                            {
                                open.Enqueue(next);
                            }
                        }
                    }
                }
            }
        }

        private static bool TunnelLeads(Building from, CellPart part, Building to, CellPart other, int direction) =>
            direction >= 0 && HasDoor(from, part, direction) && HasDoor(to, other, (direction + 3) % 6);

        /// <summary>A tunnel piece, or a building's airlock, at this edge of one of its cells</summary>
        private static bool HasDoor(Building building, CellPart part, int direction)
        {
            BuildingDefinition definition = building.Definition;
            if (definition.IsTunnel)
            {
                return true;
            }
            if (part.IsHalf || !definition.isCore && !definition.needsTunnel)
            {
                return false;
            }
            return definition.airlocks.Count == 0 || definition.airlocks.Exists(a => a.At(building.cell, building.heading, out int facing) == part.cell && facing == direction);
        }

        private static bool RoadLeads(Building a, Building b) => (IsWay(a) || IsWay(b)) && TakesGoods(a) && TakesGoods(b);

        /// <summary>A road piece or a platform</summary>
        private static bool IsWay(Building building) => building.Definition.isConnector && !building.Definition.IsTunnel;

        private static bool TakesGoods(Building building) => IsWay(building) || building.Definition.isCore || building.Definition.needsRoad;
    }

}

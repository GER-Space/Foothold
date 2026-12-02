using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// A colony: the buildings of one KK group, with one resource stock and its colonists.
    /// The group center is cell (0, 0) of the colony's grid.
    /// </summary>
    public class Colony
    {
        /// <summary>The KK group</summary>
        public string groupName;
        /// <summary>The body of the KK group</summary>
        public string bodyName;

        public List<Building> buildings = new List<Building>();
        public ResourceLedger resources = new ResourceLedger();
        /// <summary>Names of the colonists living here (phase 3: assigned to habitats)</summary>
        public List<string> colonists = new List<string>();
        /// <summary>Universal time the colony was simulated up to</summary>
        public double lastUpdate = -1d;

        public string Key => MakeKey(bodyName, groupName);

        public static string MakeKey(string bodyName, string groupName) => bodyName + "_" + groupName;

        public Building GetBuilding(string uuid) => buildings.FirstOrDefault(b => b.uuid == uuid);

        public IEnumerable<Building> WorkingBuildings => buildings.Where(b => b.Works);

        public int ColonistCapacity => WorkingBuildings.Sum(b => b.Definition.colonistCapacity);


        /// <summary>
        /// The building covering a cell, or null
        /// </summary>
        public Building BuildingAt(HexCoord cell)
        {
            foreach (Building building in buildings)
            {
                if (building.Cells.Contains(cell))
                {
                    return building;
                }
            }
            return null;
        }


        /// <summary>
        /// Recalculates which buildings are connected and the storage capacities. Call after buildings were added,
        /// removed or finished.
        /// </summary>
        public void Refresh()
        {
            Connectivity.Update(this);

            Dictionary<string, double> capacities = new Dictionary<string, double>();
            foreach (Building building in WorkingBuildings)
            {
                foreach (ResourceAmount storage in building.Definition.storage)
                {
                    capacities.TryGetValue(storage.resource, out double capacity);
                    capacities[storage.resource] = capacity + storage.amount;
                }
            }
            resources.SetCapacities(capacities);
        }


        internal void Save(ConfigNode node)
        {
            node.AddValue("group", groupName);
            node.AddValue("body", bodyName);
            node.AddValue("lastUpdate", lastUpdate.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            foreach (Building building in buildings)
            {
                building.Save(node.AddNode("BUILDING"));
            }
            foreach (string colonist in colonists)
            {
                node.AddValue("colonist", colonist);
            }
            resources.Save(node.AddNode("RESOURCES"));
        }

        internal static Colony Load(ConfigNode node)
        {
            Colony colony = new Colony
            {
                groupName = node.GetValue("group"),
                bodyName = node.GetValue("body")
            };
            if (string.IsNullOrEmpty(colony.groupName) || string.IsNullOrEmpty(colony.bodyName))
            {
                return null;
            }
            node.TryGetValue("lastUpdate", ref colony.lastUpdate);
            foreach (ConfigNode buildingNode in node.GetNodes("BUILDING"))
            {
                Building building = Building.Load(buildingNode);
                if (building != null)
                {
                    colony.buildings.Add(building);
                }
            }
            colony.colonists.AddRange(node.GetValues("colonist"));
            ConfigNode resourcesNode = node.GetNode("RESOURCES");
            if (resourcesNode != null)
            {
                colony.resources.Load(resourcesNode);
            }
            colony.Refresh();
            return colony;
        }
    }
}

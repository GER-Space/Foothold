using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// An outpost: a KK group with terrain work and decorative statics, but no colony: no core, no resource stock,
    /// no colonists, no simulation. For example a dirt runway with lights next to the pyramid: decoration only,
    /// not a launch site.
    /// Statics whose building definition doesn't need a colony (requiresColony = false) go to the outpost of their
    /// group, unless the group is a colony.
    /// </summary>
    public class Outpost
    {
        public string groupName;
        public string bodyName;

        /// <summary>Decorative statics (lights, markings, flags); state for construction (phase 5)</summary>
        public List<Building> buildings = new List<Building>();
        public List<TerrainWork> terrainWorks = new List<TerrainWork>();

        public string Key => Colony.MakeKey(bodyName, groupName);

        public bool IsEmpty => buildings.Count == 0 && terrainWorks.Count == 0;

        public Building GetBuilding(string uuid) => buildings.FirstOrDefault(b => b.uuid == uuid);

        internal void Save(ConfigNode node)
        {
            node.AddValue("group", groupName);
            node.AddValue("body", bodyName);
            foreach (Building building in buildings)
            {
                building.Save(node.AddNode("BUILDING"));
            }
            foreach (TerrainWork work in terrainWorks)
            {
                work.Save(node.AddNode("TERRAIN_WORK"));
            }
        }

        internal static Outpost Load(ConfigNode node)
        {
            Outpost outpost = new Outpost
            {
                groupName = node.GetValue("group"),
                bodyName = node.GetValue("body")
            };
            if (string.IsNullOrEmpty(outpost.groupName) || string.IsNullOrEmpty(outpost.bodyName))
            {
                return null;
            }
            foreach (ConfigNode buildingNode in node.GetNodes("BUILDING"))
            {
                Building building = Building.Load(buildingNode);
                if (building != null)
                {
                    outpost.buildings.Add(building);
                }
            }
            foreach (ConfigNode workNode in node.GetNodes("TERRAIN_WORK"))
            {
                TerrainWork work = TerrainWork.Load(workNode);
                if (work != null)
                {
                    outpost.terrainWorks.Add(work);
                }
            }
            return outpost;
        }
    }
}

using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    public enum BuildingState
    {
        /// <summary>A construction site: waiting for its materials and engineer hours</summary>
        UnderConstruction,
        /// <summary>Built: works when it's connected to the colony's core</summary>
        Active
    }


    /// <summary>
    /// A building of a colony: a KK static (by UUID) with a building definition and a place on the grid.
    /// </summary>
    public class Building
    {
        /// <summary>UUID of the KK static</summary>
        public string uuid;
        public string definitionName;
        /// <summary>The grid cell of the static's center</summary>
        public HexCoord cell;
        /// <summary>
        /// Production switched off by the player (Production tab): recipe names, and "MINE:resource" for mines
        /// </summary>
        public HashSet<string> stopped = new HashSet<string>();

        public static string MineKey(Mine mine) => "MINE:" + mine.resource;

        public bool Runs(Recipe recipe) => !stopped.Contains(recipe.name);
        public bool Runs(Mine mine) => !stopped.Contains(MineKey(mine));

        /// <summary>The shape of a road or tunnel piece (title of its definition's LAYOUT), or null</summary>
        public string layout;
        /// <summary>The static's heading in the group (degrees)</summary>
        public float heading = 0f;
        public BuildingState state = BuildingState.Active;

        /// <summary>Mines: the abundance (0..1) of each mined resource at the building's spot, read when it was placed</summary>
        public Dictionary<string, double> abundance = new Dictionary<string, double>();

        /// <summary>Connected to a core (recalculated, not saved)</summary>
        public bool connected = false;

        /// <summary>Construction site: materials delivered so far</summary>
        public Dictionary<string, double> delivered = new Dictionary<string, double>();
        /// <summary>Construction site: engineer hours done so far</summary>
        public double workDone = 0d;
        /// <summary>The name of the building's KK launch site (a pad), or null</summary>
        public string launchSiteName;


        public BuildingDefinition Definition => BuildingDatabase.GetByName(definitionName);

        /// <summary>How much of a material the construction site still needs</summary>
        public double StillNeeded(ResourceAmount cost)
        {
            delivered.TryGetValue(cost.resource, out double have);
            return System.Math.Max(0d, cost.amount - have);
        }

        /// <summary>Share of the materials delivered, 0..1 (the work can't get ahead of it)</summary>
        public double MaterialShare
        {
            get
            {
                BuildingDefinition definition = Definition;
                if (definition == null || definition.buildCost.Count == 0)
                {
                    return 1d;
                }
                double needed = definition.buildCost.Sum(c => c.amount);
                double have = definition.buildCost.Sum(c => c.amount - StillNeeded(c));
                return needed > 0d ? have / needed : 1d;
            }
        }

        /// <summary>Engineer hours that can be done now: up to the share of materials delivered</summary>
        public double WorkPossible
        {
            get
            {
                BuildingDefinition definition = Definition;
                return definition == null ? 0d : definition.buildHours * MaterialShare - workDone;
            }
        }

        public bool ConstructionDone
        {
            get
            {
                BuildingDefinition definition = Definition;
                return definition != null && MaterialShare >= 0.9999d && workDone >= definition.buildHours - 1e-6;
            }
        }

        /// <summary>
        /// The building's cell (and, for mines, the abundance at its spot) from where its static is now. KK fires
        /// OnStaticPlaced when a static is spawned, before it is moved into place, so this is read again whenever
        /// the colony refreshes. Returns true when the cell changed.
        /// </summary>
        public bool UpdatePlace(KerbalKonstructs.Core.StaticInstance instance)
        {
            // a static whose model belongs to another definition now (a layout of it, or an old save's tunnel pieces)
            BuildingDefinition byModel = BuildingDatabase.GetByModel(instance.model?.name);
            if (byModel != null && byModel.name != definitionName)
            {
                definitionName = byModel.name;
            }
            Layouts.Sync(this, instance);
            HexCoord newCell = HexCoord.FromLocal(instance.RelativePosition, FootholdSettings.cellEdge);
            heading = HeadingOf(instance);
            bool changed = !newCell.Equals(cell) || abundance.Count == 0;
            cell = newCell;
            BuildingDefinition definition = Definition;
            if (changed && definition != null && definition.mines.Count > 0 && instance.CelestialBody != null)
            {
                // the ground never runs out: the abundance is read once per spot
                abundance.Clear();
                CelestialBody body = instance.CelestialBody;
                UnityEngine.Vector3 position = instance.position;
                double latitude = body.GetLatitude(position);
                double longitude = body.GetLongitude(position);
                foreach (Mine mine in definition.mines)
                {
                    abundance[mine.resource] = ResourceScan.Abundance(body, latitude, longitude, mine.resource);
                }
            }
            return changed;
        }

        public bool Works => connected && state == BuildingState.Active && Definition != null;

        /// <summary>The static's heading in its group (degrees, 0..360)</summary>
        public static float HeadingOf(KerbalKonstructs.Core.StaticInstance instance)
        {
            float y = instance.gameObject != null ? instance.gameObject.transform.localEulerAngles.y : instance.Orientation.y;
            return (y % 360f + 360f) % 360f;
        }

        /// <summary>The whole and half cells the building covers</summary>
        public List<CellPart> Parts => Footprint.Of(Definition, cell, heading);

        /// <summary>The cells the building covers (wholly or half)</summary>
        public IEnumerable<HexCoord> Cells => Parts.Select(p => p.cell).Distinct();

        internal void Save(ConfigNode node)
        {
            node.AddValue("uuid", uuid);
            node.AddValue("definition", definitionName);
            node.AddValue("cell", cell.ToString());
            node.AddValue("heading", heading.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            node.AddValue("state", state.ToString());
            if (!string.IsNullOrEmpty(launchSiteName))
            {
                node.AddValue("launchSite", launchSiteName);
            }
            if (!string.IsNullOrEmpty(layout))
            {
                node.AddValue("layout", layout);
            }
            foreach (string off in stopped)
            {
                node.AddValue("stopped", off);
            }

            if (state == BuildingState.UnderConstruction)
            {
                node.AddValue("workDone", workDone.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                foreach (KeyValuePair<string, double> pair in delivered)
                {
                    ConfigNode deliveredNode = node.AddNode("DELIVERED");
                    deliveredNode.AddValue("resource", pair.Key);
                    deliveredNode.AddValue("amount", pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            foreach (KeyValuePair<string, double> pair in abundance)
            {
                ConfigNode abundanceNode = node.AddNode("ABUNDANCE");
                abundanceNode.AddValue("resource", pair.Key);
                abundanceNode.AddValue("value", pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        internal static Building Load(ConfigNode node)
        {
            Building building = new Building
            {
                uuid = node.GetValue("uuid"),
                definitionName = node.GetValue("definition")
            };
            if (string.IsNullOrEmpty(building.uuid) || string.IsNullOrEmpty(building.definitionName))
            {
                return null;
            }
            HexCoord.TryParse(node.GetValue("cell"), out building.cell);
            node.TryGetValue("heading", ref building.heading);
            node.TryGetEnum("state", ref building.state, BuildingState.Active);
            node.TryGetValue("workDone", ref building.workDone);
            building.launchSiteName = node.GetValue("launchSite");
            building.layout = node.GetValue("layout");
            foreach (string off in node.GetValues("stopped"))
            {
                building.stopped.Add(off);
            }

            foreach (ConfigNode deliveredNode in node.GetNodes("DELIVERED"))
            {
                string resource = deliveredNode.GetValue("resource");
                double amount = 0d;
                if (!string.IsNullOrEmpty(resource) && deliveredNode.TryGetValue("amount", ref amount))
                {
                    building.delivered[resource] = amount;
                }
            }
            foreach (ConfigNode abundanceNode in node.GetNodes("ABUNDANCE"))
            {
                string resource = abundanceNode.GetValue("resource");
                double value = 0d;
                if (!string.IsNullOrEmpty(resource) && abundanceNode.TryGetValue("value", ref value))
                {
                    building.abundance[resource] = value;
                }
            }
            return building;
        }
    }
}

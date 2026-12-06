using System.Collections.Generic;

namespace Foothold
{
    public enum BuildingState
    {
        /// <summary>Placed, waiting for engineers and materials (construction comes in phase 5)</summary>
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
        public BuildingState state = BuildingState.Active;

        /// <summary>Mines: the abundance (0..1) of each mined resource at the building's spot, read when it was placed</summary>
        public Dictionary<string, double> abundance = new Dictionary<string, double>();

        /// <summary>Connected to a core (recalculated, not saved)</summary>
        public bool connected = false;

        public BuildingDefinition Definition => BuildingDatabase.GetByName(definitionName);

        /// <summary>Built and connected: produces, stores and houses colonists</summary>
        /// <summary>
        /// The building's cell (and, for mines, the abundance at its spot) from where its static is now. KK fires
        /// OnStaticPlaced when a static is spawned, before it is moved into place, so this is read again whenever
        /// the colony refreshes. Returns true when the cell changed.
        /// </summary>
        public bool UpdatePlace(KerbalKonstructs.Core.StaticInstance instance)
        {
            HexCoord newCell = HexCoord.FromLocal(instance.RelativePosition, FootholdSettings.cellEdge);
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

        /// <summary>The cells the building covers</summary>
        public IEnumerable<HexCoord> Cells
        {
            get
            {
                BuildingDefinition definition = Definition;
                return cell.Disk(definition != null ? definition.radius : 0);
            }
        }

        internal void Save(ConfigNode node)
        {
            node.AddValue("uuid", uuid);
            node.AddValue("definition", definitionName);
            node.AddValue("cell", cell.ToString());
            node.AddValue("state", state.ToString());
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
            node.TryGetEnum("state", ref building.state, BuildingState.Active);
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

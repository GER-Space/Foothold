using System.Linq;

namespace Foothold
{
    /// <summary>
    /// Changing the shape of a road or tunnel piece (its building definition's LAYOUT nodes): a layout with its own
    /// model swaps the static's model in place (KK's API.ChangeModel: same UUID, position and heading), one with a
    /// blend mask sets the mask of the ground (API.SetBlendMask). The piece is pointed with its heading (60° steps,
    /// KK's placement editor).
    /// </summary>
    public static class Layouts
    {
        private const string groundMesh = "ground";

        /// <summary>The building's layout now (from its static), or null for a building without layouts</summary>
        public static LayoutDefinition Current(Building building)
        {
            BuildingDefinition definition = building.Definition;
            if (definition == null || definition.layouts.Count == 0)
            {
                return null;
            }
            return definition.layouts.FirstOrDefault(l => l.title == building.layout) ?? definition.layouts[0];
        }

        /// <summary>The layout after the building's current one</summary>
        public static LayoutDefinition Next(Building building)
        {
            BuildingDefinition definition = building.Definition;
            LayoutDefinition current = Current(building);
            if (current == null)
            {
                return null;
            }
            int index = definition.layouts.IndexOf(current);
            return definition.layouts[(index + 1) % definition.layouts.Count];
        }

        /// <summary>
        /// Gives a static of this definition the layout; updates its building, if it has one yet. False if KK
        /// couldn't change it.
        /// </summary>
        public static bool Apply(string uuid, BuildingDefinition definition, LayoutDefinition layout)
        {
            KerbalKonstructs.Core.StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(uuid);
            if (instance == null || definition == null || layout == null)
            {
                return false;
            }
            if (instance.model?.name != layout.model && !KerbalKonstructs.API.ChangeModel(uuid, layout.model))
            {
                Log.Screen("Can't change " + definition.title + " to " + layout.title);
                return false;
            }
            // a new model starts with its own blend mask; layouts of one model set theirs
            if (layout.blendMask != null)
            {
                KerbalKonstructs.API.SetBlendMask(uuid, layout.blendMask, groundMesh);
            }
            Building building = FootholdScenario.Instance?.FindBuilding(uuid);
            if (building != null)
            {
                building.layout = layout.title;
            }
            return true;
        }

        /// <summary>
        /// Reads the layout of a building from its static (model, then blend mask); keeps the saved one if none fits
        /// </summary>
        public static void Sync(Building building, KerbalKonstructs.Core.StaticInstance instance)
        {
            BuildingDefinition definition = building.Definition;
            if (definition == null || definition.layouts.Count == 0 || instance?.model == null)
            {
                return;
            }
            string mask = KerbalKonstructs.API.GetBlendMask(building.uuid, groundMesh);
            LayoutDefinition match = definition.layouts.FirstOrDefault(l => l.model == instance.model.name && l.blendMask != null && l.blendMask == mask)
                ?? definition.layouts.FirstOrDefault(l => l.model == instance.model.name && (l.title == building.layout || definition.layouts.Count(o => o.model == l.model) == 1));
            if (match != null)
            {
                building.layout = match.title;
            }
        }
    }
}

using System.Linq;

namespace Foothold
{
    /// <summary>
    /// Changing the shape of a road or tunnel piece (its building definition's LAYOUT nodes): a layout switches the
    /// static to a variant of its model (KK's API.SetVariant, as KK's variant selector) and / or sets the blend mask of
    /// its ground (API.SetBlendMask). The piece is pointed with its heading (60° steps,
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
            if (instance.model?.name != definition.model)
            {
                // a piece placed with an older version: its own model, without the variants
                Log.Screen("This " + definition.title + " was placed with an older Foothold: remove it and place a new one to change its layout");
                return false;
            }
            if (layout.variant != null && !KerbalKonstructs.API.SetVariant(uuid, layout.variant))
            {
                Log.Screen("Can't change " + definition.title + " to " + layout.title);
                return false;
            }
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
        /// Reads the layout of a building from its static (variant, else blend mask; an old piece by its model); keeps
        /// the saved one if none fits
        /// </summary>
        public static void Sync(Building building, KerbalKonstructs.Core.StaticInstance instance)
        {
            BuildingDefinition definition = building.Definition;
            if (definition == null || definition.layouts.Count == 0 || instance?.model == null)
            {
                return;
            }
            LayoutDefinition match;
            if (instance.model.name != definition.model)
            {
                match = definition.layouts.FirstOrDefault(l => l.legacyModel == instance.model.name);
            }
            else if (definition.layouts.Any(l => l.variant != null))
            {
                string variant = KerbalKonstructs.API.GetVariant(building.uuid);
                match = definition.layouts.FirstOrDefault(l => l.variant == variant);
            }
            else
            {
                string mask = KerbalKonstructs.API.GetBlendMask(building.uuid, groundMesh);
                match = definition.layouts.FirstOrDefault(l => l.blendMask != null && l.blendMask == mask);
            }
            if (match != null)
            {
                building.layout = match.title;
            }
        }
    }
}

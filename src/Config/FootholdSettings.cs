namespace Foothold
{
    /// <summary>
    /// Global settings from the FOOTHOLD_SETTINGS node (GameData/Foothold/Settings.cfg). Loaded once with the game
    /// database; missing values keep the defaults below.
    /// </summary>
    public static class FootholdSettings
    {
        /// <summary>Edge length of a grid cell in meters (a cell is about 1.73 × this across).</summary>
        public static float cellEdge = 10f;

        /// <summary>Longest time step of the simulation in seconds; longer catch-ups are split into steps of this size.</summary>
        public static double maxStep = 6d * 3600d;

        /// <summary>How often the colonies are simulated while the game runs (real seconds).</summary>
        public static float updateInterval = 1f;

        /// <summary>Food a colonist eats per day (units of foodResource) before the ration factor.</summary>
        public static double foodPerColonistPerDay = 1d;

        /// <summary>Colonists eat this share of a normal ration.</summary>
        public static double rationFactor = 0.5d;

        /// <summary>The resource colonists eat when no life support mod is installed.</summary>
        public static string foodResource = "Food";

        /// <summary>
        /// Smallest map decal radius (meters) that still shows on the terrain: terrain work smaller than this is a white
        /// shape inside a decal of this size (cull black leaves the rest of the decal alone).
        /// </summary>
        public static double minDecalRadius = 100d;

        /// <summary>The resource off-world launches use up, one unit per ton of dry mass.</summary>
        public static string shipPartsResource = "RocketParts";

        private static bool loaded = false;

        internal static void Load()
        {
            if (loaded)
            {
                return;
            }
            loaded = true;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FOOTHOLD_SETTINGS"))
            {
                node.TryGetValue("cellEdge", ref cellEdge);
                node.TryGetValue("maxStep", ref maxStep);
                node.TryGetValue("updateInterval", ref updateInterval);
                node.TryGetValue("foodPerColonistPerDay", ref foodPerColonistPerDay);
                node.TryGetValue("rationFactor", ref rationFactor);
                node.TryGetValue("foodResource", ref foodResource);
                node.TryGetValue("shipPartsResource", ref shipPartsResource);
                node.TryGetValue("minDecalRadius", ref minDecalRadius);
            }
            Log.Normal("Settings: cell edge " + cellEdge + " m, food " + foodResource + ", ship parts " + shipPartsResource);
        }
    }
}

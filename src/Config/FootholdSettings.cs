using System.Linq;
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

        /// <summary>Colonists eat this share of a normal ration (what they eat: LifeSupport).</summary>
        public static double rationFactor = 0.5d;

        /// <summary>Days without enough food before the workers strike.</summary>
        public static double strikeAfterDays = 3d;

        /// <summary>Only kerbals with this trait can move into a colony.</summary>
        public static string colonistTrait = "Colonist";

        /// <summary>Vessels within this distance (m) of a colony's center can drop colonists off and pick them up.</summary>
        public static double moveInRange = 300d;

        /// <summary>
        /// A new colony's center has to be this far (m) from the other colonies' centers. 0: twice moveInRange, so no
        /// spot belongs to two colonies (and no building of one reaches into the other)
        /// </summary>
        public static double minColonyDistance = 0d;
        public static double MinColonyDistance => minColonyDistance > 0d ? minColonyDistance : 2d * moveInRange;

        /// <summary>The default construction material (when a building config has no COST)</summary>
        public static string constructionResource = "MaterialKits";

        /// <summary>The inventory parts an engineer on EVA must carry to build</summary>
        public static string[] buildTools = { "Foothold_Hammer", "Foothold_Drill" };

        /// <summary>The inventory parts an engineer on EVA must carry for terrain work</summary>
        public static string[] terrainTools = { "Foothold_Pickaxe", "Foothold_Shovel" };

        /// <summary>Square meters of ground an engineer levels per hour (at work rate 1)</summary>
        public static double terrainSquareMetersPerHour = 60d;

        /// <summary>Work per hour of an engineer: 1 + this × experience level</summary>
        public static double engineerLevelBonus = 0.5d;

        /// <summary>Funds to hire a colonist (0: free). Colonists don't count toward the crew limit.</summary>
        public static float colonistHireCost = 5000f;

        /// <summary>How many colonist applicants the Astronaut Complex offers.</summary>
        public static int colonistApplicants = 8;

        /// <summary>Where colonists can be hired; empty: the home world.</summary>
        public static string colonistHireBody = "";

        /// <summary>
        /// Smallest map decal radius (meters): terrain work smaller than this is a white shape inside a decal of this
        /// size (cull black leaves the rest of the decal alone). 0: worked out per planet (TerrainWork.MinDecalRadius).
        /// </summary>
        public static double minDecalRadius = 0d;

        /// <summary>
        /// Terrain work: the map decal levels the terrain this much further than the work on each side (m). 0: worked out
        /// where the work is (TerrainWork.DecalMargin): as far as a triangle of the terrain reaches there, so every one in the
        /// work has all its corners levelled.
        /// </summary>
        public static double decalMargin = 0d;

        /// <summary>The resource off-world launches use up, shipPartsPerTon per ton of dry mass.</summary>
        public static string shipPartsResource = "RocketParts";

        /// <summary>Ship parts per ton of dry mass for a launch from a colony (400 = mass for mass with the Community Resource Pack RocketParts, 2.5 kg, like EL)</summary>
        public static double shipPartsPerTon = 400d;
        /// <summary>
        /// Speed of mines and industry recipes (not food and water): 1 = Extraplanetary Launchpads' speed (a workshop
        /// makes RocketParts as fast as EL's workshop part); lower is slower
        /// </summary>
        public static double industrySpeed = 1d;

        /// <summary>
        /// How fast a building works without the tunnel it needs for its workers, or the road for its goods (without both:
        /// this times this). 1: they don't matter
        /// </summary>
        public static double missingAccessSpeed = 0.5d;

        /// <summary>Resources a vessel launched from a colony doesn't take from the stock (made on board)</summary>
        public static string freeLaunchResources = "ElectricCharge, IntakeAir";

        /// <summary>Recycling a vessel at a colony gives back this share of the ship parts its dry mass is worth</summary>
        public static double recycleFactor = 0.5d;

        /// <summary>The old IMGUI test window instead of the new windows (debugging)</summary>
        public static bool legacyWindow = false;

        /// <summary>
        /// Recycling in a hangar with room for the vessel: this much more of the ship parts (added to recycleFactor),
        /// taken apart over time: recycleHoursPerTon hours per ton of dry mass at full staff
        /// </summary>
        public static double hangarRecycleBonus = 0.25d;
        public static double recycleHoursPerTon = 2d;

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
                node.TryGetValue("rationFactor", ref rationFactor);
                node.TryGetValue("strikeAfterDays", ref strikeAfterDays);
                node.TryGetValue("missingAccessSpeed", ref missingAccessSpeed);
                missingAccessSpeed = System.Math.Max(0d, System.Math.Min(1d, missingAccessSpeed));
                node.TryGetValue("colonistTrait", ref colonistTrait);
                node.TryGetValue("moveInRange", ref moveInRange);
                node.TryGetValue("minColonyDistance", ref minColonyDistance);
                node.TryGetValue("colonistHireCost", ref colonistHireCost);
                node.TryGetValue("constructionResource", ref constructionResource);
                node.TryGetValue("engineerLevelBonus", ref engineerLevelBonus);
                string tools = node.GetValue("buildTools");
                if (!string.IsNullOrEmpty(tools))
                {
                    buildTools = tools.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToArray();
                }
                tools = node.GetValue("terrainTools");
                if (!string.IsNullOrEmpty(tools))
                {
                    terrainTools = tools.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToArray();
                }
                node.TryGetValue("terrainSquareMetersPerHour", ref terrainSquareMetersPerHour);
                node.TryGetValue("colonistApplicants", ref colonistApplicants);
                node.TryGetValue("colonistHireBody", ref colonistHireBody);
                node.TryGetValue("shipPartsResource", ref shipPartsResource);
                node.TryGetValue("shipPartsPerTon", ref shipPartsPerTon);
                node.TryGetValue("industrySpeed", ref industrySpeed);
                node.TryGetValue("freeLaunchResources", ref freeLaunchResources);
                node.TryGetValue("recycleFactor", ref recycleFactor);
                node.TryGetValue("legacyWindow", ref legacyWindow);
                node.TryGetValue("hangarRecycleBonus", ref hangarRecycleBonus);
                node.TryGetValue("recycleHoursPerTon", ref recycleHoursPerTon);
                node.TryGetValue("minDecalRadius", ref minDecalRadius);
                node.TryGetValue("decalMargin", ref decalMargin);
            }
            Log.Normal("Settings: cell edge " + cellEdge + " m, ship parts " + shipPartsResource + ", colonist trait " + colonistTrait);
        }
    }
}

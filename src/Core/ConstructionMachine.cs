namespace Foothold
{
    /// <summary>
    /// A construction machine on a vessel (excavator, crane, rig): works on construction sites and terrain work like
    /// engineers do, at workRate hours of work per hour, while the vessel is landed within range. It needs an
    /// engineer aboard to run (needsEngineer). Works on both kinds of job; the engineers' hand tools don't matter
    /// for it.
    /// </summary>
    public class FootholdConstructionMachine : PartModule
    {
        /// <summary>Hours of work per hour (an engineer of level 0 does 1)</summary>
        [KSPField]
        public double workRate = 4d;

        /// <summary>An engineer must be aboard the vessel to run it</summary>
        [KSPField]
        public bool needsEngineer = true;

        [KSPField(guiActive = true, guiName = "Construction")]
        public string status = "idle";

        /// <summary>Why it can't work now, or null</summary>
        public string CannotWork()
        {
            if (vessel == null || (!vessel.LandedOrSplashed && vessel.situation != Vessel.Situations.PRELAUNCH))
            {
                return "not landed";
            }
            if (needsEngineer && !vessel.GetVesselCrew().Exists(k => k.experienceTrait?.TypeName == "Engineer"))
            {
                return "no engineer aboard";
            }
            return null;
        }

        public override string GetInfo()
        {
            return "Builds colony buildings and levels ground: " + workRate.ToString("0.#") + " hours of work per hour" +
                (needsEngineer ? " (needs an engineer aboard)" : "") + ".";
        }
    }
}

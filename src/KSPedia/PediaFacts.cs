using System;
using System.Collections.Generic;

namespace Foothold.KSPedia
{
    /// <summary>What the pages need to know from the game besides Foothold's configs</summary>
    public static class PediaFacts
    {
        /// <summary>How many config days (Days.Seconds) a day of the player's calendar has</summary>
        public static Func<double> DayLength = () => 1d;
        /// <summary>Tons per unit of a resource (0: unknown)</summary>
        public static Func<string, double> Density = r => 0d;
        /// <summary>Units of a resource in Foothold's crate for it (0: none)</summary>
        public static Func<string, double> Crate = r => 0d;
        /// <summary>A part's title by its config name</summary>
        public static Func<string, string> PartTitle = name => name;
        /// <summary>A resource's title</summary>
        public static Func<string, string> ResourceTitle = name => name;
        /// <summary>The R&amp;D node's title of a building ("": always available)</summary>
        public static Func<BuildingDefinition, string> TechTitle = d => d.techRequired ?? "";
        /// <summary>Work per hour of the construction rig (0: none)</summary>
        public static Func<double> RigRate = () => 0d;
        /// <summary>Units a day of a life support resource for one colonist, as eaten in a colony</summary>
        public static Func<IEnumerable<ResourceAmount>> ColonistNeeds = () => new ResourceAmount[0];
    }
}

namespace Foothold
{
    /// <summary>
    /// The planet's resource map: mines need a scanned planet and produce by the abundance at their spot.
    /// KSP's map never runs out, and neither do the mines.
    /// </summary>
    public static class ResourceScan
    {
        /// <summary>
        /// Has an orbital survey scanned the body (or are resources shown without one, by the difficulty settings)?
        /// </summary>
        public static bool IsScanned(CelestialBody body)
        {
            if (body == null || ResourceMap.Instance == null)
            {
                return false;
            }
            return ResourceMap.Instance.IsPlanetScanned(body.flightGlobalsIndex);
        }

        /// <summary>
        /// The abundance (0..1) of a resource in the ground at a spot; 0 when there's none or the body isn't scanned.
        /// </summary>
        public static double Abundance(CelestialBody body, double latitude, double longitude, string resource)
        {
            if (!IsScanned(body) || string.IsNullOrEmpty(resource))
            {
                return 0d;
            }
            AbundanceRequest request = new AbundanceRequest
            {
                Latitude = latitude,
                Longitude = longitude,
                Altitude = 0d,
                BodyId = body.flightGlobalsIndex,
                ResourceName = resource,
                ResourceType = HarvestTypes.Planetary,
                CheckForLock = false,
                ExcludeVariance = false
            };
            return ResourceMap.Instance.GetAbundance(request);
        }
    }
}

namespace Foothold
{
    /// <summary>
    /// The day that all amounts per day in Foothold's configs are for: a Kerbin day of 6 hours, whatever KSP shows
    /// (Kerbin or Earth time in KSP's settings, or another calendar). The windows and KSPedia show amounts for a day of
    /// the player's calendar.
    /// </summary>
    public static class Days
    {
        /// <summary>Seconds of a config day</summary>
        public const double Seconds = 21600d;

        /// <summary>How many config days a day of the player's calendar has (1 with Kerbin time, 4 with Earth time)</summary>
        public static double Shown => KSPUtil.dateTimeFormatter.Day / Seconds;
    }
}

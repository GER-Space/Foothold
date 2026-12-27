using System.Collections.Generic;
using HarmonyLib;
using PreFlightTests;

namespace Foothold
{
    /// <summary>
    /// A launch from a colony's pad costs no funds: the colony builds the vessel from its own ship parts. So KSP doesn't
    /// check whether the player can afford it ...
    /// </summary>
    [HarmonyPatch(typeof(EditorLogic), "GetStockPreFlightCheck")]
    internal static class ColonyLaunchAffordablePatch
    {
        private static void Postfix(string __0, PreFlightCheck __result)
        {
            if (__result != null && ColonyLaunches.ColonyOf(__0, out Building _) != null)
            {
                Traverse.Create(__result).Field("tests").GetValue<List<IPreFlightTest>>()?.RemoveAll(test => test is CanAffordLaunchTest);
            }
        }
    }


    /// <summary>
    /// ... and doesn't charge it. (Paying it back afterwards isn't the same: KSP stops at 0 funds when it charges more
    /// than there is.)
    /// </summary>
    [HarmonyPatch(typeof(Funding), "onVesselRollout")]
    internal static class ColonyLaunchFreePatch
    {
        private static bool Prefix() => ColonyLaunches.ColonyOf(FlightDriver.LaunchSiteName, out Building _) == null;
    }
}

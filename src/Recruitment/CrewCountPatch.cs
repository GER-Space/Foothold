using HarmonyLib;

namespace Foothold
{
    /// <summary>
    /// Colonists don't count as active crew: KSP's crew limit (Astronaut Complex level) ignores them, and they don't
    /// raise the hiring price of astronauts (both use KerbalRoster.GetActiveCrewCount).
    /// </summary>
    [HarmonyPatch(typeof(KerbalRoster), nameof(KerbalRoster.GetActiveCrewCount))]
    internal static class CrewCountPatch
    {
        private static void Postfix(KerbalRoster __instance, ref int __result)
        {
            foreach (ProtoCrewMember kerbal in __instance.Crew)
            {
                // the same kerbals KSP counts: Available, Assigned or Missing
                if (kerbal.trait == FootholdSettings.colonistTrait && kerbal.rosterStatus != ProtoCrewMember.RosterStatus.Dead)
                {
                    __result--;
                }
            }
        }
    }


    /// <summary>Applies Foothold's Harmony patches and takes the Colonist trait out of the random pick, once</summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    internal class FootholdStartup : UnityEngine.MonoBehaviour
    {
        private void Start()
        {
            FootholdSettings.Load();
            new Harmony("Foothold").PatchAll(typeof(FootholdStartup).Assembly);
            ColonistRecruitment.RemoveTraitFromRandomPick();
            // launches from a colony's pads: workshop, crew, ship parts and fuel in stock
            KerbalKonstructs.API.RegisterPreLaunchCheck(ColonyLaunches.CheckFor);
            KerbalKonstructs.API.RegisterPreLaunchCheck(ColonyLaunches.FillCheckFor);
            // the KSPedia chapter, made from the configs each time KSPedia sets up its contents
            KerbalKonstructs.API.AddKSPediaChapter("Foothold", () =>
            {
                FootholdSettings.Load();
                BuildingDatabase.Load();
                KSPedia.GameFacts.Connect();
                return KSPedia.PediaPage.All();
            });
        }
    }
}

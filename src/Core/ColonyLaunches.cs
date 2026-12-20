using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using PreFlightTests;

namespace Foothold
{
    /// <summary>
    /// Off-world launches: a colony's pads (buildings with a LAUNCH_SITE) are real KK launch sites, picked in the VAB
    /// or SPH (or at an off-world Space Center) like any other. A launch there:
    ///  - needs a working, staffed building that builds vessels (buildsVessels: the Construction Workshop),
    ///  - takes ship parts (shipPartsResource) from the colony's stock by the vessel's dry mass (shipPartsPerTon),
    ///  - takes every resource the vessel carries from the stock (fuel, food, ...), except the free ones
    ///    (freeLaunchResources: ElectricCharge, IntakeAir: made on board),
    ///  - is launched without crew: the colony's residents board it in flight (Move out in the Foothold window),
    ///  - costs no funds: KSP's charge for the vessel is paid back.
    /// The pad's size and mass limits are KK's own launch site limits (KK's pre-launch checks).
    /// </summary>
    public static class ColonyLaunches
    {
        /// <summary>
        /// Gives a colony's finished buildings their KK parts (once): launch sites for pads (remembering the site
        /// names), facilities (FACILITY: a Hangar, ...)
        /// </summary>
        public static void UpdateLaunchSites(Colony colony)
        {
            foreach (Building building in colony.buildings)
            {
                ConfigNode facility = building.Definition?.facility;
                if (facility != null && building.state == BuildingState.Active && KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid) != null &&
                    KerbalKonstructs.API.GetFacilityType(building.uuid) == null)
                {
                    if (KerbalKonstructs.API.AddFacility(building.uuid, facility.GetValue("FacilityType"), facility))
                    {
                        Log.UserInfo(colony.groupName + ": " + building.Definition.title + " is a KK " + facility.GetValue("FacilityType") + " now");
                    }
                }

                LaunchSiteDefinition definition = building.Definition?.launchSite;
                if (definition == null || building.state != BuildingState.Active || KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid) == null)
                {
                    continue;
                }
                KKLaunchSite site = KerbalKonstructs.API.GetLaunchSite(building.uuid);
                if (site == null)
                {
                    ConfigNode settings = new ConfigNode("LaunchSite");
                    settings.AddValue("LaunchSiteType", definition.type);
                    settings.AddValue("Category", definition.type == "SPH" ? "Runway" : "RocketPad");
                    settings.AddValue("LaunchSiteDescription", "A launch pad of the colony " + colony.groupName + " (Foothold): vessels are built from the colony's ship parts and fuel.");
                    site = KerbalKonstructs.API.AddLaunchSite(building.uuid, colony.groupName + " " + building.Definition.title, settings);
                    if (site == null)
                    {
                        continue;
                    }
                    KerbalKonstructs.API.SetLaunchSiteLimits(building.uuid, definition.maxMass, definition.maxParts, definition.maxLength, definition.maxWidth, definition.maxHeight);
                    Log.UserInfo(colony.groupName + ": launch site " + site.LaunchSiteName + " added");
                }
                building.launchSiteName = site.LaunchSiteName;
            }
        }

        /// <summary>The colony a launch site belongs to (and its pad), or null</summary>
        public static Colony ColonyOf(string launchSiteName, out Building pad)
        {
            pad = null;
            if (string.IsNullOrEmpty(launchSiteName) || FootholdScenario.Instance == null)
            {
                return null;
            }
            foreach (Colony colony in FootholdScenario.Instance.Colonies)
            {
                pad = colony.buildings.FirstOrDefault(b => b.launchSiteName == launchSiteName);
                if (pad != null)
                {
                    return colony;
                }
            }
            return null;
        }

        private static HashSet<string> FreeResources =>
            new HashSet<string>(FootholdSettings.freeLaunchResources.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim()));

        /// <summary>What a vessel takes from the colony's stock: ship parts by dry mass, and what it carries</summary>
        public static Dictionary<string, double> Needs(ShipConstruct ship)
        {
            Dictionary<string, double> needs = new Dictionary<string, double>();
            ship.GetShipMass(out float dryMass, out float _);
            needs[FootholdSettings.shipPartsResource] = Math.Ceiling(dryMass * FootholdSettings.shipPartsPerTon);
            HashSet<string> free = FreeResources;
            foreach (Part part in ship.parts)
            {
                foreach (PartResource resource in part.Resources)
                {
                    if (resource.amount <= 0d || free.Contains(resource.resourceName))
                    {
                        continue;
                    }
                    needs.TryGetValue(resource.resourceName, out double amount);
                    needs[resource.resourceName] = amount + resource.amount;
                }
            }
            return needs;
        }

        /// <summary>Why a vessel can't be launched from the colony's pad (empty: it can)</summary>
        public static List<string> Problems(Colony colony, ShipConstruct ship, VesselCrewManifest manifest)
        {
            List<string> problems = new List<string>();
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            if (!colony.buildings.Any(b => b.Works && b.Definition.buildsVessels && (b.Definition.jobs <= 0 || colony.Workers(b) > 0)))
            {
                problems.Add("no working Construction Workshop with workers");
            }
            if (colony.OnStrike)
            {
                problems.Add("the colonists are on strike (no food)");
            }
            int crew = manifest?.GetAllCrew(false).Count(k => k != null) ?? 0;
            if (crew > 0)
            {
                problems.Add("the crew comes from the colony: remove the " + crew + " kerbal(s) in the Crew tab; residents board in flight (Move out)");
            }
            if (ship != null)
            {
                foreach (KeyValuePair<string, double> need in Needs(ship).Where(n => n.Value > 0d))
                {
                    double stock = colony.resources.Amount(need.Key);
                    if (stock + 1e-6 < need.Value)
                    {
                        problems.Add(need.Key + ": needs " + need.Value.ToString("0.#") + ", the colony has " + stock.ToString("0.#"));
                    }
                }
            }
            return problems;
        }

        /// <summary>
        /// A vessel rolled out: from a colony's pad it takes what it needs from the stock, and KSP's charge for it is
        /// paid back
        /// </summary>
        public static void OnRollout(ShipConstruct ship)
        {
            Colony colony = ColonyOf(FlightDriver.LaunchSiteName, out Building _);
            if (colony == null || ship == null)
            {
                return;
            }
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            Dictionary<string, double> needs = Needs(ship);
            foreach (KeyValuePair<string, double> need in needs)
            {
                colony.resources.Take(need.Key, need.Value);
            }
            if (Funding.Instance != null)
            {
                float cost = ship.GetShipCosts(out float _, out float _, ShipConstruction.ShipManifest);
                Funding.Instance.AddFunds(cost, TransactionReasons.VesselRollout);
            }
            Log.Screen(ship.shipName + " built at " + colony.groupName + ": " +
                string.Join(", ", needs.Where(n => n.Value > 0d).Select(n => n.Value.ToString("0.#") + " " + n.Key)));
        }

        /// <summary>The KK pre-launch check (registered once): only for a colony's launch sites</summary>
        public static IPreFlightTest CheckFor(string launchSiteName)
        {
            Colony colony = ColonyOf(launchSiteName, out Building _);
            return colony != null ? new ColonyLaunchCheck(colony) : null;
        }
    }

    /// <summary>KSP's pre-launch test for a launch from a colony: workshop, crew, ship parts and fuel in stock</summary>
    public class ColonyLaunchCheck : IPreFlightTest
    {
        private readonly Colony colony;
        private List<string> problems = new List<string>();

        public ColonyLaunchCheck(Colony colony)
        {
            this.colony = colony;
        }

        public bool Test()
        {
            ShipConstruct ship = EditorLogic.fetch != null ? EditorLogic.fetch.ship : null;
            VesselCrewManifest manifest = ShipConstruction.ShipManifest;
            if (manifest == null && KSP.UI.CrewAssignmentDialog.Instance != null)
            {
                manifest = KSP.UI.CrewAssignmentDialog.Instance.GetManifest();
            }
            problems = ColonyLaunches.Problems(colony, ship, manifest);
            return problems.Count == 0;
        }

        public string GetWarningTitle() => "Launch from " + colony.groupName;

        public string GetWarningDescription() => "The colony can't build this vessel:\n- " + string.Join("\n- ", problems);

        public string GetProceedOption() => null;

        public string GetAbortOption() => "Back to the editor";
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Construction sites: a building placed from the build list waits for its materials (from the colony's stock,
    /// or unloaded from vessels) and engineer hours. Engineers on EVA within range of the colony, carrying the build
    /// tools, work while they are there (also in time warp); the work can't get ahead of the materials. A site that
    /// isn't connected to the colony's network can't be built (cores always can).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Construction : MonoBehaviour
    {
        private double lastUpdate = -1d;
        private float nextCheck = 0f;

        /// <summary>The engineers at a colony now: each with the hours of work they do per hour</summary>
        public static List<KeyValuePair<ProtoCrewMember, double>> EngineersAt(Colony colony, out int withoutTools)
        {
            List<KeyValuePair<ProtoCrewMember, double>> engineers = new List<KeyValuePair<ProtoCrewMember, double>>();
            withoutTools = 0;
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return engineers;
            }
            Vector3d middle = center.gameObject.transform.position;
            foreach (Vessel vessel in FlightGlobals.VesselsLoaded)
            {
                if (!vessel.isEVA || vessel.mainBody.name != colony.bodyName ||
                    (!vessel.LandedOrSplashed && vessel.situation != Vessel.Situations.PRELAUNCH) ||
                    Vector3d.Distance(vessel.GetWorldPos3D(), middle) > FootholdSettings.moveInRange)
                {
                    continue;
                }
                ProtoCrewMember kerbal = vessel.GetVesselCrew().FirstOrDefault();
                if (kerbal == null || kerbal.experienceTrait?.TypeName != "Engineer")
                {
                    continue;
                }
                if (!HasTools(vessel))
                {
                    withoutTools++;
                    continue;
                }
                engineers.Add(new KeyValuePair<ProtoCrewMember, double>(kerbal, 1d + FootholdSettings.engineerLevelBonus * kerbal.experienceLevel));
            }
            return engineers;
        }

        /// <summary>The EVA kerbal carries all build tools in its inventory</summary>
        private static bool HasTools(Vessel eva)
        {
            ModuleInventoryPart inventory = eva.rootPart?.FindModuleImplementing<ModuleInventoryPart>();
            return inventory != null && FootholdSettings.buildTools.All(tool => inventory.ContainsPart(tool));
        }

        /// <summary>What a building costs to build, as text</summary>
        public static string Describe(BuildingDefinition definition)
        {
            List<string> parts = definition.buildCost.Select(c => c.amount.ToString("0") + " " + c.resource).ToList();
            if (definition.buildHours > 0d)
            {
                parts.Add(definition.buildHours.ToString("0.#") + " engineer hours");
            }
            return string.Join(", ", parts);
        }


        /// <summary>Moves materials a site still needs from the colony's stock into the site</summary>
        public static void SupplyFromStock(Colony colony, Building site)
        {
            foreach (ResourceAmount cost in site.Definition.buildCost)
            {
                double take = colony.resources.Take(cost.resource, site.StillNeeded(cost));
                if (take > 0d)
                {
                    site.delivered.TryGetValue(cost.resource, out double have);
                    site.delivered[cost.resource] = have + take;
                }
            }
        }

        /// <summary>Moves materials a site still needs from loaded, landed vessels within range into the site</summary>
        public static double SupplyFromVessels(Colony colony, Building site)
        {
            double moved = 0d;
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return 0d;
            }
            Vector3d middle = center.gameObject.transform.position;
            foreach (Vessel vessel in FlightGlobals.VesselsLoaded.Where(v => v.mainBody.name == colony.bodyName &&
                Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange))
            {
                foreach (ResourceAmount cost in site.Definition.buildCost)
                {
                    foreach (Part part in vessel.parts)
                    {
                        double needed = site.StillNeeded(cost);
                        PartResource stored = part.Resources.Get(cost.resource);
                        if (needed <= 0d || stored == null || !stored.flowState || stored.amount <= 0d)
                        {
                            continue;
                        }
                        double take = Math.Min(needed, stored.amount);
                        stored.amount -= take;
                        site.delivered.TryGetValue(cost.resource, out double have);
                        site.delivered[cost.resource] = have + take;
                        moved += take;
                    }
                }
            }
            return moved;
        }


        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null || !FlightGlobals.ready)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 1f;
            double now = Planetarium.GetUniversalTime();
            if (lastUpdate < 0d)
            {
                lastUpdate = now;
                return;
            }
            double hours = (now - lastUpdate) / 3600d;
            lastUpdate = now;
            if (hours <= 0d)
            {
                return;
            }
            foreach (Colony colony in FootholdScenario.Instance.Colonies.Where(c => c.bodyName == FlightGlobals.currentMainBody?.name))
            {
                Work(colony, hours);
            }
        }

        private static void Work(Colony colony, double hours)
        {
            List<Building> sites = colony.buildings.Where(b => b.state == BuildingState.UnderConstruction && b.Definition != null).ToList();
            if (sites.Count == 0)
            {
                return;
            }
            List<KeyValuePair<ProtoCrewMember, double>> engineers = EngineersAt(colony, out int _);
            double work = engineers.Sum(e => e.Value) * hours;
            bool finished = false;
            foreach (Building site in sites)
            {
                SupplyFromStock(colony, site);
                if (work > 0d && site.connected)
                {
                    double done = Math.Min(work, Math.Max(0d, site.WorkPossible));
                    site.workDone += done;
                    work -= done;
                }
                if (site.ConstructionDone)
                {
                    ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
                    site.state = BuildingState.Active;
                    site.delivered.Clear();
                    finished = true;
                    Log.Screen(colony.groupName + ": " + site.Definition.title + " is finished");
                }
            }
            if (finished)
            {
                colony.Refresh();
            }
        }
    }
}

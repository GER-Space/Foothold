using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Construction sites and terrain work. A building placed from the build list waits for its materials (from the
    /// colony's stock, or unloaded from vessels) and engineer hours; planned terrain work (levelled ground, strips)
    /// waits for engineer hours. Engineers on EVA within range carrying the tools (hammer and drill for buildings,
    /// pickaxe and shovel for terrain) and construction machines on landed vessels work while they are there (also in
    /// time warp). Building work can't get ahead of the materials, and a site that isn't connected to the colony's
    /// network can't be built (cores always can).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Construction : MonoBehaviour
    {
        private double lastUpdate = -1d;
        private float nextCheck = 0f;

        /// <summary>One who works on a job: an engineer on EVA or a construction machine, with its hours of work per hour</summary>
        public struct Worker
        {
            public string name;
            public double rate;
            /// <summary>The engineer on EVA, or null for a machine</summary>
            public Vessel eva;
        }

        /// <summary>The engineers show their work: the job's tools in their hands</summary>
        private static void ShowWork(List<Worker> workers, string[] tools)
        {
            foreach (Worker worker in workers.Where(w => w.eva != null))
            {
                FootholdToolHand.Works(worker.eva, tools);
            }
        }

        /// <summary>The engineers and machines at a colony's construction sites now</summary>
        public static List<Worker> EngineersAt(Colony colony, out int withoutTools)
        {
            withoutTools = 0;
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return new List<Worker>();
            }
            return WorkersAt(colony.bodyName, center.gameObject.transform.position, FootholdSettings.moveInRange, FootholdSettings.buildTools, out withoutTools);
        }

        /// <summary>
        /// How far from a terrain work's middle engineers work on it: from anywhere around the ground it changes
        /// (they have to stand outside it when the work is finished)
        /// </summary>
        public static double WorkRange(TerrainWork work, CelestialBody body)
        {
            return FootholdSettings.moveInRange + (work.AffectedArea(body, out double halfLength, out double halfWidth)
                ? Math.Sqrt(halfLength * halfLength + halfWidth * halfWidth) : 0.5d * Math.Sqrt(work.length * work.length + work.width * work.width));
        }

        /// <summary>
        /// Why engineers nearby don't work at a colony's sites: aboard a vessel (they work on EVA), or too far away
        /// </summary>
        public static List<string> IdleEngineers(Colony colony)
        {
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return new List<string>();
            }
            return IdleEngineers(colony.bodyName, center.gameObject.transform.position, FootholdSettings.moveInRange);
        }

        public static List<string> IdleEngineers(string bodyName, Vector3d middle, double range)
        {
            List<string> idle = new List<string>();
            foreach (Vessel vessel in FlightGlobals.VesselsLoaded)
            {
                if (vessel.mainBody.name != bodyName)
                {
                    continue;
                }
                double distance = Vector3d.Distance(vessel.GetWorldPos3D(), middle);
                foreach (ProtoCrewMember kerbal in vessel.GetVesselCrew().Where(k => k.experienceTrait?.TypeName == "Engineer"))
                {
                    if (!vessel.isEVA)
                    {
                        if (!vessel.FindPartModulesImplementing<FootholdConstructionMachine>().Any())
                        {
                            idle.Add(kerbal.name + " is aboard " + vessel.vesselName + " (engineers work on EVA)");
                        }
                    }
                    else if (distance > range)
                    {
                        idle.Add(kerbal.name + " is " + distance.ToString("0") + " m away (within " + range.ToString("0") + " m)");
                    }
                    else if (!ColonistTransfer.OnGround(vessel))
                    {
                        idle.Add(kerbal.name + " isn't standing on the ground");
                    }
                }
            }
            return idle;
        }

        /// <summary>The engineers and machines at a terrain work now</summary>
        public static List<Worker> WorkersAt(TerrainWork work, out int withoutTools)
        {
            withoutTools = 0;
            CelestialBody body = FlightGlobals.GetBodyByName(work.bodyName);
            if (body == null)
            {
                return new List<Worker>();
            }
            Vector3d middle = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
            double range = WorkRange(work, body);
            return WorkersAt(work.bodyName, middle, range, FootholdSettings.terrainTools, out withoutTools);
        }

        /// <summary>
        /// Engineers on EVA within range carrying all the tools, and construction machines on landed vessels within
        /// range (with an engineer aboard where they need one)
        /// </summary>
        public static List<Worker> WorkersAt(string bodyName, Vector3d middle, double range, string[] tools, out int withoutTools)
        {
            List<Worker> workers = new List<Worker>();
            withoutTools = 0;
            foreach (Vessel vessel in FlightGlobals.VesselsLoaded)
            {
                if (vessel.mainBody.name != bodyName || (!ColonistTransfer.OnGround(vessel)) ||
                    Vector3d.Distance(vessel.GetWorldPos3D(), middle) > range)
                {
                    continue;
                }
                if (vessel.isEVA)
                {
                    ProtoCrewMember kerbal = vessel.GetVesselCrew().FirstOrDefault();
                    if (kerbal == null || kerbal.experienceTrait?.TypeName != "Engineer")
                    {
                        continue;
                    }
                    if (!HasTools(vessel, tools))
                    {
                        withoutTools++;
                        continue;
                    }
                    workers.Add(new Worker { name = kerbal.name, rate = 1d + FootholdSettings.engineerLevelBonus * kerbal.experienceLevel, eva = vessel });
                    continue;
                }
                foreach (FootholdConstructionMachine machine in vessel.FindPartModulesImplementing<FootholdConstructionMachine>())
                {
                    string reason = machine.CannotWork();
                    machine.status = reason ?? "working";
                    if (reason == null)
                    {
                        workers.Add(new Worker { name = machine.part.partInfo.title, rate = machine.workRate });
                    }
                }
            }
            return workers;
        }

        /// <summary>The EVA kerbal carries all the tools in its inventory</summary>
        private static bool HasTools(Vessel eva, string[] tools)
        {
            ModuleInventoryPart inventory = eva.rootPart?.FindModuleImplementing<ModuleInventoryPart>();
            // KSP turns '_' into '.' in part names (PartLoader): Foothold_Pickaxe is the part Foothold.Pickaxe
            return inventory != null && tools.All(tool => inventory.ContainsPart(tool) || inventory.ContainsPart(tool.Replace('_', '.')));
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
            string bodyName = FlightGlobals.currentMainBody?.name;
            foreach (Colony colony in FootholdScenario.Instance.Colonies.Where(c => c.bodyName == bodyName))
            {
                Work(colony, hours);
            }
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == bodyName))
            {
                foreach (TerrainWork work in outpost.terrainWorks.Where(w => w.state == TerrainWorkState.Planned))
                {
                    LevelGround(work, hours);
                }
            }
        }

        private static void Work(Colony colony, double hours)
        {
            List<Building> sites = colony.buildings.Where(b => b.state == BuildingState.UnderConstruction && b.Definition != null).ToList();
            if (sites.Count == 0)
            {
                return;
            }
            List<Worker> workers = EngineersAt(colony, out int _);
            double work = workers.Sum(w => w.rate) * hours;
            bool finished = false;
            bool worked = false;
            foreach (Building site in sites)
            {
                SupplyFromStock(colony, site);
                if (work > 0d && site.connected)
                {
                    double done = Math.Min(work, Math.Max(0d, site.WorkPossible));
                    site.workDone += done;
                    work -= done;
                    worked |= done > 0d;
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
            if (worked)
            {
                ShowWork(workers, FootholdSettings.buildTools);
            }
            if (finished)
            {
                colony.Refresh();
            }
        }

        private static void LevelGround(TerrainWork work, double hours)
        {
            if (work.workDone < work.HoursNeeded - 1e-6)
            {
                List<Worker> workers = WorkersAt(work, out int _);
                work.workDone = Math.Min(work.HoursNeeded, work.workDone + workers.Sum(w => w.rate) * hours);
                ShowWork(workers, FootholdSettings.terrainTools);
            }
            if (work.workDone < work.HoursNeeded - 1e-6)
            {
                return;
            }
            CelestialBody body = FlightGlobals.GetBodyByName(work.bodyName);
            List<Vessel> inArea = work.VesselsInArea(body);
            if (inArea.Count > 0)
            {
                // the terrain would throw them: the work waits
                if (Time.unscaledTime >= nextWaitMessage)
                {
                    nextWaitMessage = Time.unscaledTime + 15f;
                    Log.Screen(work.Title + " is ready: move " + string.Join(", ", inArea.Select(v => v.vesselName)) + " out of the marked area to finish it");
                }
                return;
            }
            if (work.Apply())
            {
                Log.Screen(work.groupName + ": " + work.Title + " is levelled");
            }
        }

        private static float nextWaitMessage = 0f;
    }
}

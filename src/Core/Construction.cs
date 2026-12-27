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
    /// time warp); one with several jobs in range splits its time between them. Building work can't get ahead of the materials, and a site that isn't connected to the colony's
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
            /// <summary>The same for the same engineer or machine at every job</summary>
            public uint id;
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
                    workers.Add(new Worker { name = kerbal.name, rate = 1d + FootholdSettings.engineerLevelBonus * kerbal.experienceLevel, eva = vessel, id = vessel.rootPart.flightID });
                    continue;
                }
                foreach (FootholdConstructionMachine machine in vessel.FindPartModulesImplementing<FootholdConstructionMachine>())
                {
                    string reason = machine.CannotWork();
                    machine.status = reason ?? "working";
                    if (reason == null)
                    {
                        workers.Add(new Worker { name = machine.part.partInfo.title, rate = machine.workRate, id = machine.part.flightID });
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
            List<Job> jobs = new List<Job>();
            foreach (Colony colony in FootholdScenario.Instance.Colonies.Where(c => c.bodyName == bodyName))
            {
                Job job = Sites(colony);
                if (job != null)
                {
                    jobs.Add(job);
                }
            }
            List<TerrainWork> ready = new List<TerrainWork>();
            foreach (TerrainWork work in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == bodyName).SelectMany(o => o.terrainWorks)
                .Where(w => w.state == TerrainWorkState.Planned && w.id != TerrainPlanner.EditingId).ToList())
            {
                if (work.workDone < work.HoursNeeded - 1e-6)
                {
                    jobs.Add(new Job { workers = WorkersAt(work, out int _), tools = FootholdSettings.terrainTools, left = work.HoursNeeded - work.workDone, terrain = work });
                }
                else
                {
                    ready.Add(work);
                }
            }

            Share(jobs, hours);
            foreach (Job job in jobs.Where(j => j.done > 0d))
            {
                ShowWork(job.workers, job.tools);
            }
            foreach (Job job in jobs)
            {
                if (job.colony != null)
                {
                    Work(job.colony, job.done);
                }
                else
                {
                    job.terrain.workDone = Math.Min(job.terrain.HoursNeeded, job.terrain.workDone + job.done);
                    if (job.terrain.workDone >= job.terrain.HoursNeeded - 1e-6)
                    {
                        ready.Add(job.terrain);
                    }
                }
            }
            foreach (TerrainWork work in ready)
            {
                Finish(work);
            }
        }


        /// <summary>Work that engineers and machines can do now: a colony's sites, or a terrain work</summary>
        internal class Job
        {
            public List<Worker> workers;
            public string[] tools;
            /// <summary>Hours that can be done now</summary>
            public double left;
            /// <summary>Hours done in this step</summary>
            public double done;
            public Colony colony;
            public TerrainWork terrain;
        }

        // how many jobs a worker had in the last step
        private static readonly Dictionary<uint, int> jobsOf = new Dictionary<uint, int>();

        /// <summary>The share of a worker's time that each of its jobs gets (1: it has one, or none)</summary>
        public static double Share(Worker worker) => jobsOf.TryGetValue(worker.id, out int count) && count > 1 ? 1d / count : 1d;

        /// <summary>
        /// Shares out the workers' time: nobody is at two jobs at once. Each worker's hours are split evenly between the
        /// jobs within its range; what a job has no use for any more goes to the others.
        /// </summary>
        internal static void Share(List<Job> jobs, double hours)
        {
            jobsOf.Clear();
            foreach (IGrouping<uint, KeyValuePair<Worker, Job>> own in jobs.Where(j => j.left > 0d)
                .SelectMany(j => j.workers.Select(w => new KeyValuePair<Worker, Job>(w, j))).GroupBy(p => p.Key.id).ToList())
            {
                List<Job> open = own.Select(p => p.Value).ToList();
                jobsOf[own.Key] = open.Count;
                double time = own.First().Key.rate * hours;
                while (time > 1e-9 && (open = open.Where(j => j.left > 1e-9).ToList()).Count > 0)
                {
                    double share = time / open.Count;
                    foreach (Job job in open)
                    {
                        double done = Math.Min(share, job.left);
                        job.left -= done;
                        job.done += done;
                        time -= done;
                    }
                }
            }
        }

        private static IEnumerable<Building> SitesOf(Colony colony) => colony.buildings.Where(b => b.state == BuildingState.UnderConstruction && b.Definition != null);

        /// <summary>A colony's construction sites, with what the stock has for them: the work that can be done on them, or null without sites</summary>
        private static Job Sites(Colony colony)
        {
            List<Building> sites = SitesOf(colony).ToList();
            if (sites.Count == 0)
            {
                return null;
            }
            foreach (Building site in sites)
            {
                SupplyFromStock(colony, site);
            }
            return new Job
            {
                workers = EngineersAt(colony, out int _),
                tools = FootholdSettings.buildTools,
                left = sites.Where(s => s.connected).Sum(s => Math.Max(0d, s.WorkPossible)),
                colony = colony
            };
        }

        /// <summary>Hours of work on a colony's sites, one after the other</summary>
        private static void Work(Colony colony, double work)
        {
            bool finished = false;
            foreach (Building site in SitesOf(colony).ToList())
            {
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

        /// <summary>A terrain work with all its hours done: the ground is levelled when nobody stands there</summary>
        private static void Finish(TerrainWork work)
        {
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

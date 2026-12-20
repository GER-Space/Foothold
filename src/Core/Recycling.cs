using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;

namespace Foothold
{
    /// <summary>
    /// Recycling a vessel at a colony (the reverse of a launch from its pad): what it carries goes into the stock at
    /// once (fuel, food, ...; as far as there is room, the rest is lost; the free resources are lost), and the vessel
    /// joins the colony's line of vessels to take apart: the Construction Workshop's workers take them apart one after
    /// the other (recycleHoursPerTon hours per ton of dry mass at full staff), making nothing else meanwhile. The dry
    /// mass becomes ship parts at a loss: recycleFactor in the open, recycleFactor + hangarRecycleBonus in a hangar
    /// with room for it (recycleMassCapacity; the vessel stays there until it's taken apart). The vessel must stand on
    /// the ground within range of the colony, without crew (they move in or out first).
    /// </summary>
    public static class Recycling
    {
        /// <summary>Vessels a colony could recycle: on the ground within range, not kerbals</summary>
        public static List<Vessel> Candidates(Colony colony)
        {
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return new List<Vessel>();
            }
            Vector3d middle = center.gameObject.transform.position;
            return FlightGlobals.VesselsLoaded.Where(v => !v.isEVA && v.mainBody.name == colony.bodyName && v.vesselType != VesselType.SpaceObject &&
                ColonistTransfer.OnGround(v) && Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange).ToList();
        }

        /// <summary>What recycling a vessel gives: ship parts and the resources it carries (before the room in stock)</summary>
        public static Dictionary<string, double> Yield(Vessel vessel)
        {
            Dictionary<string, double> yield = new Dictionary<string, double>();
            double dryMass = DryMass(vessel);
            yield[FootholdSettings.shipPartsResource] = Math.Floor(dryMass * FootholdSettings.shipPartsPerTon * FootholdSettings.recycleFactor);
            HashSet<string> free = new HashSet<string>(FootholdSettings.freeLaunchResources.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Trim()));
            foreach (Part part in vessel.parts)
            {
                foreach (PartResource resource in part.Resources)
                {
                    if (resource.amount <= 0d || free.Contains(resource.resourceName))
                    {
                        continue;
                    }
                    yield.TryGetValue(resource.resourceName, out double amount);
                    yield[resource.resourceName] = amount + resource.amount;
                }
            }
            return yield;
        }

        public static double DryMass(Vessel vessel) => vessel.parts.Sum(p => (double)p.mass);

        /// <summary>Why a vessel can't be recycled now, either way, or null</summary>
        public static string CannotMove(Vessel vessel)
        {
            if (vessel.GetCrewCount() > 0)
            {
                return "crew aboard: move them into the colony or another vessel";
            }
            if (vessel == FlightGlobals.ActiveVessel && OtherVessel(vessel) == null)
            {
                return "no other vessel nearby to switch to";
            }
            return null;
        }

        private static bool HasWorkshop(Colony colony) => colony.buildings.Any(b => b.Works && b.Definition.buildsVessels);

        /// <summary>Why a vessel can't be recycled in the open, or null</summary>
        public static string CannotRecycle(Colony colony, Vessel vessel)
        {
            return CannotMove(vessel) ?? (HasWorkshop(colony) ? null : "needs a Construction Workshop");
        }

        /// <summary>A working hangar with room for the vessel and no other vessel in it, or null</summary>
        public static Building HangarFor(Colony colony, Vessel vessel)
        {
            double dryMass = DryMass(vessel);
            return colony.buildings.FirstOrDefault(b => b.Works && b.Definition.recycleMassCapacity >= dryMass && !colony.disassemblies.Any(j => j.hangar == b.uuid));
        }

        /// <summary>Why no hangar can take a vessel, or null</summary>
        public static string CannotRecycleInHangar(Colony colony, Vessel vessel)
        {
            string reason = CannotRecycle(colony, vessel);
            if (reason != null)
            {
                return reason;
            }
            List<Building> hangars = colony.buildings.Where(b => b.Works && b.Definition.recycleMassCapacity > 0d).ToList();
            if (hangars.Count == 0)
            {
                return "no hangar";
            }
            if (HangarFor(colony, vessel) == null)
            {
                return hangars.Any(b => !colony.disassemblies.Any(j => j.hangar == b.uuid)) ? "too heavy for the hangar (" + DryMass(vessel).ToString("0.#") + " t)" : "the hangar is full";
            }
            return null;
        }

        /// <summary>Recycles a vessel: in a hangar with room for it (more ship parts), or in the open</summary>
        public static bool Recycle(Colony colony, Vessel vessel, bool inHangar)
        {
            string reason = inHangar ? CannotRecycleInHangar(colony, vessel) : CannotRecycle(colony, vessel);
            if (reason != null)
            {
                Log.Screen(vessel.vesselName + " can't be recycled: " + reason);
                return false;
            }
            Building hangar = inHangar ? HangarFor(colony, vessel) : null;
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            Dictionary<string, double> yield = Yield(vessel);
            yield.Remove(FootholdSettings.shipPartsResource);
            foreach (KeyValuePair<string, double> item in yield)
            {
                colony.resources.Add(item.Key, item.Value);
            }
            double dryMass = DryMass(vessel);
            double factor = FootholdSettings.recycleFactor + (hangar != null ? FootholdSettings.hangarRecycleBonus : 0d);
            Disassembly job = new Disassembly
            {
                vesselName = vessel.vesselName,
                hangar = hangar?.uuid,
                dryMass = dryMass,
                partsTotal = Math.Floor(dryMass * FootholdSettings.shipPartsPerTon * factor),
                hoursNeeded = Math.Max(0.1d, dryMass * FootholdSettings.recycleHoursPerTon)
            };
            colony.disassemblies.Add(job);
            Remove(vessel);
            Log.Screen(job.vesselName + (hangar != null ? " moved into the hangar" : " parked") + " at " + colony.groupName + " to be taken apart" +
                (colony.disassemblies.Count > 1 ? " (" + (colony.disassemblies.Count - 1) + " before it)" : ""));
            return true;
        }

        /// <summary>Moves a vessel waiting to be taken apart to the front of the line (the one in work waits)</summary>
        public static void MoveToFront(Colony colony, Disassembly job)
        {
            if (colony.disassemblies.Remove(job))
            {
                colony.disassemblies.Insert(0, job);
            }
        }

        private static void Remove(Vessel vessel)
        {
            if (vessel == FlightGlobals.ActiveVessel)
            {
                Vessel next = OtherVessel(vessel);
                FlightGlobals.ForceSetActiveVessel(next);
                FlightInputHandler.ResumeVesselCtrlState(next);
            }
            vessel.Die();
        }

        private static Vessel OtherVessel(Vessel vessel)
        {
            return FlightGlobals.VesselsLoaded.Where(v => v != vessel && v.vesselType != VesselType.SpaceObject)
                .OrderBy(v => v.isEVA ? 1 : 0).ThenBy(v => Vector3d.Distance(v.GetWorldPos3D(), vessel.GetWorldPos3D())).FirstOrDefault();
        }

    }
}

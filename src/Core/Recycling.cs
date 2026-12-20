using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;

namespace Foothold
{
    /// <summary>
    /// Recycling a vessel at a colony (the reverse of a launch from its pad): what it carries goes into the stock
    /// (fuel, food, ...; as far as there is room, the rest is lost; the free resources are lost), and its dry mass
    /// becomes ship parts at a loss (shipPartsPerTon × recycleFactor per ton). The vessel must stand on the ground
    /// within range of the colony, without crew (they move in or out first), and a building that builds vessels must
    /// work (the Construction Workshop).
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
            double dryMass = vessel.parts.Sum(p => (double)p.mass);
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

        /// <summary>Why a vessel can't be recycled now, or null</summary>
        public static string CannotRecycle(Colony colony, Vessel vessel)
        {
            if (vessel.GetCrewCount() > 0)
            {
                return "crew aboard: move them into the colony or another vessel";
            }
            if (!colony.buildings.Any(b => b.Works && b.Definition.buildsVessels && (b.Definition.jobs <= 0 || colony.Workers(b) > 0)))
            {
                return "needs a working Construction Workshop with workers";
            }
            if (vessel == FlightGlobals.ActiveVessel && OtherVessel(vessel) == null)
            {
                return "no other vessel nearby to switch to";
            }
            return null;
        }

        private static Vessel OtherVessel(Vessel vessel)
        {
            return FlightGlobals.VesselsLoaded.Where(v => v != vessel && v.vesselType != VesselType.SpaceObject)
                .OrderBy(v => v.isEVA ? 1 : 0).ThenBy(v => Vector3d.Distance(v.GetWorldPos3D(), vessel.GetWorldPos3D())).FirstOrDefault();
        }

        public static bool Recycle(Colony colony, Vessel vessel)
        {
            string reason = CannotRecycle(colony, vessel);
            if (reason != null)
            {
                Log.Screen(vessel.vesselName + " can't be recycled: " + reason);
                return false;
            }
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            List<string> gained = new List<string>();
            foreach (KeyValuePair<string, double> item in Yield(vessel))
            {
                double added = colony.resources.Add(item.Key, item.Value);
                if (added > 0d)
                {
                    gained.Add(added.ToString("0.#") + " " + item.Key);
                }
            }
            if (vessel == FlightGlobals.ActiveVessel)
            {
                Vessel next = OtherVessel(vessel);
                FlightGlobals.ForceSetActiveVessel(next);
                FlightInputHandler.ResumeVesselCtrlState(next);
            }
            string name = vessel.vesselName;
            vessel.Die();
            Log.Screen(name + " recycled at " + colony.groupName + (gained.Count > 0 ? ": " + string.Join(", ", gained) : ""));
            return true;
        }
    }
}

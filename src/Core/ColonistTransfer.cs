using System.Collections;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Kerbals moving into and out of colonies, and resources between vessels and a colony's stock. A vessel must be
    /// landed within FootholdSettings.moveInRange of the colony's center (its KK group center).
    /// </summary>
    public static class ColonistTransfer
    {
        /// <summary>
        /// On the ground: landed, splashed, standing on a launch site (PRELAUNCH: hasn't moved since it was put there),
        /// or a kerbal on the ladder of a vessel that is (KSP counts a kerbal on a ladder as flying)
        /// </summary>
        public static bool OnGround(Vessel vessel)
        {
            if (vessel == null)
            {
                return false;
            }
            if (vessel.LandedOrSplashed || vessel.situation == Vessel.Situations.PRELAUNCH)
            {
                return true;
            }
            KerbalEVA eva = vessel.isEVA ? vessel.evaController : null;
            Vessel ladder = eva != null && eva.OnALadder ? eva.LadderPart?.vessel : null;
            return ladder != null && ladder != vessel && (ladder.LandedOrSplashed || ladder.situation == Vessel.Situations.PRELAUNCH);
        }

        /// <summary>The colony within range of a landed vessel, or null</summary>
        public static Colony ColonyInRange(Vessel vessel)
        {
            // landed, splashed, or standing on a launch site (PRELAUNCH: a vessel or kerbal that hasn't moved since it
            // was put there)
            if (vessel == null || FootholdScenario.Instance == null ||
                !OnGround(vessel))
            {
                return null;
            }
            Colony nearest = null;
            double best = FootholdSettings.moveInRange;
            foreach (Colony colony in FootholdScenario.Instance.Colonies)
            {
                if (colony.bodyName != vessel.mainBody.name)
                {
                    continue;
                }
                GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
                if (center?.gameObject == null)
                {
                    continue;
                }
                double distance = Vector3d.Distance(vessel.GetWorldPos3D(), center.gameObject.transform.position);
                if (distance < best)
                {
                    best = distance;
                    nearest = colony;
                }
            }
            return nearest;
        }


        /// <summary>Why a kerbal can't move into the colony, or null when they can</summary>
        public static string CannotMoveIn(Colony colony, ProtoCrewMember kerbal)
        {
            if (kerbal.type == ProtoCrewMember.KerbalType.Tourist)
            {
                return "tourists only visit";
            }
            if (colony.FreeBeds <= 0)
            {
                return "no free bed: build a habitat";
            }
            Vessel own = FlightGlobals.VesselsLoaded.FirstOrDefault(v => v.GetVesselCrew().Contains(kerbal));
            if (own != null && own.isEVA && own == FlightGlobals.ActiveVessel && VesselToSwitchTo(own) == null)
            {
                return "no vessel nearby to switch to";
            }
            return null;
        }

        /// <summary>
        /// The vessel the game switches to when the active EVA kerbal moves in (its vessel goes away, like when a
        /// kerbal boards): the nearest loaded vessel that isn't a kerbal, or another kerbal
        /// </summary>
        private static Vessel VesselToSwitchTo(Vessel eva)
        {
            return FlightGlobals.VesselsLoaded.Where(v => v != eva && v.vesselType != VesselType.SpaceObject)
                .OrderBy(v => v.isEVA ? 1 : 0).ThenBy(v => Vector3d.Distance(v.GetWorldPos3D(), eva.GetWorldPos3D())).FirstOrDefault();
        }


        /// <summary>
        /// Takes a kerbal out of their vessel (an EVA kerbal's vessel goes away) and out of the crew roster, into the
        /// colony
        /// </summary>
        public static bool MoveIn(Colony colony, Vessel vessel, ProtoCrewMember kerbal)
        {
            string reason = CannotMoveIn(colony, kerbal);
            if (reason != null)
            {
                Log.Screen(kerbal.name + " can't move in: " + reason);
                return false;
            }
            Part part = vessel.parts.FirstOrDefault(p => p.protoModuleCrew.Contains(kerbal));
            if (part == null)
            {
                return false;
            }

            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            ConfigNode crew = new ConfigNode("CREW");
            kerbal.Save(crew);

            bool eva = vessel.isEVA;
            vessel.DespawnCrew();
            part.RemoveCrewmember(kerbal);
            HighLogic.CurrentGame.CrewRoster.Remove(kerbal);

            colony.colonists.Add(new Colonist { name = kerbal.name, crew = crew });
            colony.AssignHomesAndJobs();

            if (eva)
            {
                // like boarding (KerbalEVA.BoardPart): another vessel becomes the active one first; an active vessel
                // that dies stays behind broken, and the next save loses vessels (kerbals in them go missing)
                if (vessel == FlightGlobals.ActiveVessel)
                {
                    Vessel next = VesselToSwitchTo(vessel);
                    if (next != null)
                    {
                        FlightGlobals.ForceSetActiveVessel(next);
                        FlightInputHandler.ResumeVesselCtrlState(next);
                    }
                }
                vessel.Die();
            }
            else
            {
                RespawnCrew(vessel);
            }
            Log.Screen(kerbal.name + " moved into " + colony.groupName);
            return true;
        }


        /// <summary>A part of the vessel with a free seat, or null</summary>
        public static Part FreeSeat(Vessel vessel)
        {
            if (vessel == null || vessel.isEVA)
            {
                return null;
            }
            return vessel.parts.FirstOrDefault(p => p.CrewCapacity > p.protoModuleCrew.Count);
        }

        /// <summary>
        /// A free seat for a kerbal moving out: in the given vessel if it has one, else in the nearest vessel on the
        /// ground within range of the colony (moveInRange); null if there's none
        /// </summary>
        public static Part SeatNear(Colony colony, Vessel preferred)
        {
            if (OnGround(preferred) && FreeSeat(preferred) is Part own)
            {
                return own;
            }
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return null;
            }
            Vector3d middle = center.gameObject.transform.position;
            Vector3d from = preferred != null ? preferred.GetWorldPos3D() : middle;
            return FlightGlobals.VesselsLoaded
                .Where(v => !v.isEVA && v.mainBody.name == colony.bodyName && OnGround(v) && Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange)
                .OrderBy(v => Vector3d.Distance(v.GetWorldPos3D(), from))
                .Select(FreeSeat).FirstOrDefault(p => p != null);
        }


        /// <summary>
        /// Puts a colonist back into the crew roster and into a free seat: of the given vessel, or of the nearest
        /// vessel on the ground at the colony (SeatNear)
        /// </summary>
        public static bool MoveOut(Colony colony, Colonist colonist, Vessel preferred)
        {
            Part part = SeatNear(colony, preferred);
            if (part == null)
            {
                Log.Screen("No vessel with a free seat at " + colony.groupName);
                return false;
            }
            Vessel vessel = part.vessel;
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());

            ProtoCrewMember kerbal = BackToRoster(colonist);
            vessel.DespawnCrew();
            part.AddCrewmember(kerbal);
            kerbal.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;

            colony.colonists.Remove(colonist);
            colony.AssignHomesAndJobs();
            RespawnCrew(vessel);
            if (vessel.protoVessel != null)
            {
                // the vessel's snapshot as well: the game checks its crew against the roster
                vessel.BackupVessel();
            }
            Log.Screen(kerbal.name + " moved out of " + colony.groupName + " into " + vessel.vesselName);
            return true;
        }


        /// <summary>
        /// Puts a colonist's kerbal back into the crew roster (renamed if the game hired one with the same name
        /// meanwhile) and returns it; the caller seats it or leaves it available
        /// </summary>
        private static ProtoCrewMember BackToRoster(Colonist colonist)
        {
            ProtoCrewMember kerbal = new ProtoCrewMember(HighLogic.CurrentGame.Mode, colonist.crew);
            KerbalRoster roster = HighLogic.CurrentGame.CrewRoster;
            if (roster.Exists(kerbal.name))
            {
                string name = kerbal.name;
                for (int i = 2; roster.Exists(name); i++)
                {
                    name = kerbal.name + " " + i;
                }
                kerbal.ChangeName(name);
            }
            roster.AddCrewMember(kerbal);
            return kerbal;
        }

        /// <summary>
        /// When a colony is gone (its last building removed), its colonists go back to the astronaut complex as
        /// available kerbals, so nobody is lost
        /// </summary>
        public static void SendHome(Colony colony)
        {
            foreach (Colonist colonist in colony.colonists)
            {
                ProtoCrewMember kerbal = BackToRoster(colonist);
                kerbal.rosterStatus = ProtoCrewMember.RosterStatus.Available;
                Log.Screen(kerbal.name + " returned to the astronaut complex: " + colony.groupName + " is gone");
            }
            colony.colonists.Clear();
        }

        private static void RespawnCrew(Vessel vessel)
        {
            vessel.CrewListSetDirty();
            FootholdScenario.Instance.StartCoroutine(Respawn(vessel));
        }

        private static IEnumerator Respawn(Vessel vessel)
        {
            // the portraits and IVA follow a frame later, as after a stock crew transfer
            yield return null;
            if (vessel != null)
            {
                vessel.SpawnCrew();
                GameEvents.onVesselCrewWasModified.Fire(vessel);
            }
        }


        /// <summary>Moves up to amount of a resource from the vessel into the colony's stock (as far as it has room)</summary>
        public static double Unload(Colony colony, Vessel vessel, string resource, double amount = double.MaxValue)
        {
            double moved = 0d;
            foreach (Part part in vessel.parts)
            {
                PartResource stored = part.Resources.Get(resource);
                if (stored == null || !stored.flowState || stored.amount <= 0d)
                {
                    continue;
                }
                double take = System.Math.Min(System.Math.Min(stored.amount, amount - moved), colony.resources.Space(resource));
                if (take <= 0d)
                {
                    break;
                }
                stored.amount -= colony.resources.Add(resource, take);
                moved += take;
            }
            return moved;
        }

        /// <summary>
        /// When a colony is gone (its founding cancelled, its last building removed), its stock goes into the vessels on
        /// the ground within range, as far as they have room for it. Tells the player what went where and what is lost.
        /// </summary>
        public static void StockToVessels(Colony colony)
        {
            GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            System.Collections.Generic.List<Vessel> vessels = new System.Collections.Generic.List<Vessel>();
            if (center?.gameObject != null && HighLogic.LoadedSceneIsFlight)
            {
                Vector3d middle = center.gameObject.transform.position;
                vessels = FlightGlobals.VesselsLoaded.Where(v => v.mainBody.name == colony.bodyName && OnGround(v) &&
                    Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange).ToList();
            }
            foreach (string resource in colony.resources.Resources.Where(r => colony.resources.Amount(r) > 0d).ToList())
            {
                double loaded = vessels.Sum(v => Load(colony, v, resource));
                double lost = colony.resources.Amount(resource);
                Log.Screen(colony.groupName + " is gone: " + (loaded > 0d ? loaded.ToString("0.#") + " " + resource + " back in the vessels" : "") +
                    (lost > 0.05d ? (loaded > 0d ? ", " : "") + lost.ToString("0.#") + " " + resource + " lost (no room)" : ""));
            }
        }

        /// <summary>Moves up to amount of a resource from the colony's stock into the vessel's tanks</summary>
        public static double Load(Colony colony, Vessel vessel, string resource, double amount = double.MaxValue)
        {
            double moved = 0d;
            foreach (Part part in vessel.parts)
            {
                PartResource stored = part.Resources.Get(resource);
                if (stored == null || !stored.flowState)
                {
                    continue;
                }
                double room = stored.maxAmount - stored.amount;
                double give = System.Math.Min(System.Math.Min(room, amount - moved), colony.resources.Amount(resource));
                if (give <= 0d)
                {
                    continue;
                }
                stored.amount += colony.resources.Take(resource, give);
                moved += give;
            }
            return moved;
        }
    }
}

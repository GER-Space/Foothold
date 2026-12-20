using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Kerbals without an experience trait object (ProtoCrewMember.experienceTrait null) make KSP throw every frame
    /// on EVA (kerbalExpressionSystem → GetEffect). That happens when a kerbal's trait name isn't a loaded
    /// EXPERIENCE_TRAIT (a removed mod's trait), or its trait wasn't set up. This finds such kerbals on loaded vessels,
    /// sets the trait up again and logs who it was (a trait that isn't loaded can't be set up: only logged).
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TraitCheck : MonoBehaviour
    {
        private readonly HashSet<string> reported = new HashSet<string>();
        private float nextCheck = 0f;

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || !FlightGlobals.ready)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 2f;
            foreach (Vessel vessel in FlightGlobals.VesselsLoaded)
            {
                foreach (ProtoCrewMember kerbal in vessel.GetVesselCrew())
                {
                    if (kerbal.experienceTrait != null && kerbal.experienceTrait.Effects != null)
                    {
                        continue;
                    }
                    string trait = kerbal.trait;
                    KerbalRoster.SetExperienceTrait(kerbal);
                    if (reported.Add(kerbal.name))
                    {
                        Log.UserWarning(kerbal.name + " (" + vessel.vesselName + ") had no experience trait set up (trait '" + trait + "'); now: " +
                            (kerbal.experienceTrait != null ? "set up again" : "still none: no EXPERIENCE_TRAIT of that name is loaded"));
                    }
                }
            }
        }
    }
}

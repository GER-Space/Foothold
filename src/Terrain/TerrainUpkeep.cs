using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Looks after the finished terrain works on the current body, once per flight scene: one whose map decal is gone or
    /// isn't what it would be now gets it again, and the ground slab of older versions goes (TerrainWork.Restore). A
    /// work that somebody stands on waits until they have left.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TerrainUpkeep : MonoBehaviour
    {
        private readonly HashSet<string> done = new HashSet<string>(), told = new HashSet<string>();
        private float nextCheck = 0f;

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null || !FlightGlobals.ready || FlightGlobals.currentMainBody == null)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 1f;
            string body = FlightGlobals.currentMainBody.name;
            foreach (TerrainWork work in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == body).SelectMany(o => o.terrainWorks)
                .Where(w => w.state == TerrainWorkState.Done && !done.Contains(w.id)).ToList())
            {
                if (work.Restore(out List<Vessel> inTheWay))
                {
                    done.Add(work.id);
                }
                else if (told.Add(work.id))
                {
                    Log.Screen(work.groupName + ": " + work.Title + " is levelled anew once " + string.Join(", ", inTheWay.Select(v => v.vesselName)) + " left it");
                }
            }
        }
    }
}

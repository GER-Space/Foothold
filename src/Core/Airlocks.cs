using System.Collections.Generic;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// The airlocks of the domed buildings, the mine, the refineries and the workshop: they show only where something stands next to them. In the models every
    /// airlock is a transform "airlock_NN" at its port (the middle of the edge of the cell it leads out of); the two
    /// airlocks at a corner share an entrance pod, "airlocks_NN", their parent. An airlock shows (and has its
    /// colliders) when a building, road or tunnel, finished or still a construction site, touches its cell at that
    /// edge; the pod shows when one of its airlocks does. Decoration (lights, flags) doesn't count. Statics outside
    /// a colony keep all their airlocks.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.FlightAndKSC, false)]
    public class Airlocks : MonoBehaviour
    {
        private const string airlockPrefix = "airlock_";
        private const string podPrefix = "airlocks_";
        private const float interval = 0.5f;

        private class Port
        {
            public Transform airlock;
            /// <summary>The pod it shares with its neighbor, or null</summary>
            public Transform pod;
            /// <summary>The port in the static's frame</summary>
            public Vector3 position;
        }

        private struct Place
        {
            public Building building;
            public StaticInstance instance;
        }

        private class Model
        {
            public List<Port> ports = new List<Port>();
            /// <summary>Children of the static when it was searched: KK adds the model when the static first shows</summary>
            public int children;
        }

        // by the static's game object
        private readonly Dictionary<GameObject, Model> models = new Dictionary<GameObject, Model>();
        private readonly Dictionary<string, int> shownFor = new Dictionary<string, int>();
        private float nextCheck = 0f;

        private static Airlocks running;

        private void Awake() => running = this;

        private void OnDestroy()
        {
            if (running == this)
            {
                running = null;
            }
        }

        /// <summary>
        /// The cells in front of a static's airlocks, each with the direction from there back to the airlock (empty
        /// for a building without airlocks); null when they aren't known now (its model isn't loaded)
        /// </summary>
        internal static List<KeyValuePair<HexCoord, int>> InFrontOf(StaticInstance instance)
        {
            if (running == null || instance?.gameObject == null || !instance.gameObject.activeInHierarchy)
            {
                return null;
            }
            List<KeyValuePair<HexCoord, int>> result = new List<KeyValuePair<HexCoord, int>>();
            foreach (Port port in running.PortsOf(instance.gameObject))
            {
                CellsAt(instance, port, out HexCoord inside, out HexCoord outside);
                int back = HexCoord.DirectionTo(outside, inside);
                if (back >= 0)
                {
                    result.Add(new KeyValuePair<HexCoord, int>(outside, back));
                }
            }
            return result;
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null)
            {
                return;
            }
            nextCheck = Time.unscaledTime + interval;
            foreach (Colony colony in FootholdScenario.Instance.Colonies)
            {
                UpdateColony(colony);
            }
        }

        private void UpdateColony(Colony colony)
        {
            // where every building is now: only when something moved, came or went there is anything to do
            int state = 17;
            bool anyAirlocks = false;
            List<Place> places = new List<Place>();
            foreach (Building building in colony.buildings)
            {
                BuildingDefinition definition = building.Definition;
                StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid);
                if (definition == null || !definition.requiresColony || instance?.gameObject == null)
                {
                    continue;
                }
                HexCoord cell = HexCoord.FromLocal(instance.RelativePosition, FootholdSettings.cellEdge);
                List<Port> own = instance.gameObject.activeInHierarchy ? PortsOf(instance.gameObject) : null;
                bool hasPorts = own != null && own.Count > 0;
                anyAirlocks |= hasPorts;
                unchecked
                {
                    state = state * 31 + building.uuid.GetHashCode();
                    state = state * 31 + cell.GetHashCode();
                    state = state * 31 + Mathf.RoundToInt(Building.HeadingOf(instance));
                    state = state * 31 + (hasPorts ? own[0].airlock.GetInstanceID() : 0);
                }
                places.Add(new Place { building = building, instance = instance });
            }
            if (!anyAirlocks || shownFor.TryGetValue(colony.Key, out int before) && before == state)
            {
                return;
            }
            shownFor[colony.Key] = state;

            // the parts of every building, by cell
            Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells = new Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>>();
            foreach (Place place in places)
            {
                HexCoord cell = HexCoord.FromLocal(place.instance.RelativePosition, FootholdSettings.cellEdge);
                foreach (CellPart part in Footprint.Of(place.building.Definition, cell, Building.HeadingOf(place.instance)))
                {
                    if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Building>> list))
                    {
                        cells[part.cell] = list = new List<KeyValuePair<CellPart, Building>>();
                    }
                    list.Add(new KeyValuePair<CellPart, Building>(part, place.building));
                }
            }

            foreach (Place place in places)
            {
                if (!place.instance.gameObject.activeInHierarchy)
                {
                    continue;
                }
                List<Port> own = PortsOf(place.instance.gameObject);
                HashSet<Transform> usedPods = new HashSet<Transform>();
                foreach (Port port in own)
                {
                    bool used = InUse(place, port, cells);
                    port.airlock.gameObject.SetActive(used);
                    if (used && port.pod != null)
                    {
                        usedPods.Add(port.pod);
                    }
                }
                foreach (Port port in own)
                {
                    if (port.pod != null)
                    {
                        port.pod.gameObject.SetActive(usedPods.Contains(port.pod));
                    }
                }
            }
        }

        /// <summary>The cells on both sides of the edge a port is on</summary>
        private static void CellsAt(StaticInstance instance, Port port, out HexCoord inside, out HexCoord outside)
        {
            // a bit inside and a bit outside of the edge
            Vector3 out_ = new Vector3(port.position.x, 0f, port.position.z).normalized * (FootholdSettings.cellEdge * 0.2f);
            Quaternion rotation = instance.gameObject.transform.localRotation;
            Vector3 center = instance.RelativePosition;
            inside = HexCoord.FromLocal(center + rotation * (port.position - out_), FootholdSettings.cellEdge);
            outside = HexCoord.FromLocal(center + rotation * (port.position + out_), FootholdSettings.cellEdge);
        }

        /// <summary>Does another building touch the port's cell at the port's edge?</summary>
        private static bool InUse(Place place, Port port, Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells)
        {
            CellsAt(place.instance, port, out HexCoord inside, out HexCoord outside);
            if (inside == outside || !cells.TryGetValue(outside, out List<KeyValuePair<CellPart, Building>> there))
            {
                return false;
            }
            CellPart mine = new CellPart(inside);
            foreach (KeyValuePair<CellPart, Building> other in there)
            {
                if (other.Value != place.building && CellPart.Touch(mine, other.Key))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The airlocks of a static; searched again when KK made its model anew (respawn, other variant)</summary>
        private List<Port> PortsOf(GameObject building)
        {
            Transform root = building.transform;
            if (models.TryGetValue(building, out Model known) && known.children == root.childCount && known.ports.TrueForAll(p => p.airlock != null))
            {
                return known.ports;
            }
            Model model = new Model { children = root.childCount };
            foreach (Transform t in building.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith(airlockPrefix))
                {
                    model.ports.Add(new Port
                    {
                        airlock = t,
                        pod = t.parent != null && t.parent.name.StartsWith(podPrefix) ? t.parent : null,
                        position = Vector3.Scale(root.InverseTransformPoint(t.position), root.localScale)
                    });
                }
            }
            models[building] = model;
            return model.ports;
        }
    }
}

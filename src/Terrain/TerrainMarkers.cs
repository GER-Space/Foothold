using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Yellow outlines lying on the ground around planned terrain work (within a few kilometers, on the current
    /// body), so engineers see where to dig. Drawn in the body's frame, so they follow the floating origin.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TerrainMarkers : MonoBehaviour
    {
        private const double showWithin = 5000d;
        private const float lift = 0.4f;
        private readonly Dictionary<string, LineRenderer> markers = new Dictionary<string, LineRenderer>();
        private Material material;
        private float nextCheck = 0f;

        private void Start()
        {
            material = new Material(Shader.Find("KSP/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default"));
        }

        private void OnDestroy()
        {
            foreach (LineRenderer line in markers.Values)
            {
                if (line != null)
                {
                    Destroy(line.gameObject);
                }
            }
            if (material != null)
            {
                Destroy(material);
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 2f;
            CelestialBody body = FlightGlobals.currentMainBody;
            Vector3d here = FlightGlobals.ActiveVessel.GetWorldPos3D();
            HashSet<string> wanted = new HashSet<string>();
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts)
            {
                if (outpost.bodyName != body.name)
                {
                    continue;
                }
                foreach (TerrainWork work in outpost.terrainWorks)
                {
                    if (work.state != TerrainWorkState.Planned || work.id == TerrainPlanner.EditingId ||
                        Vector3d.Distance(body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude), here) > showWithin)
                    {
                        continue;
                    }
                    // keyed by the geometry too, so a changed work gets a new outline
                    string key = Key(work);
                    wanted.Add(key);
                    if (!markers.ContainsKey(key) || markers[key] == null)
                    {
                        markers[key] = Outline(body, work);
                    }
                }
            }
            foreach (string id in new List<string>(markers.Keys))
            {
                if (!wanted.Contains(id))
                {
                    if (markers[id] != null)
                    {
                        Destroy(markers[id].gameObject);
                    }
                    markers.Remove(id);
                }
            }
        }

        private static string Key(TerrainWork work)
        {
            return work.id + "|" + work.latitude.ToString("R") + "|" + work.longitude.ToString("R") + "|" + work.heading.ToString("R") + "|" +
                work.length.ToString("R") + "|" + work.width.ToString("R");
        }

        /// <summary>The work's rectangle, a point every few meters on the terrain</summary>
        private LineRenderer Outline(CelestialBody body, TerrainWork work)
        {
            GameObject go = new GameObject("Foothold terrain work " + work.id);
            go.transform.SetParent(body.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = 0.35f;
            line.material = material;
            Color color = new Color(1f, 0.8f, 0.1f, 0.9f);
            line.startColor = color;
            line.endColor = color;

            Vector3d center = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
            Vector3d up = (center - body.position).normalized;
            Vector3d north = Vector3d.Exclude(up, body.transform.up).normalized;
            Vector3d east = Vector3d.Cross(up, north).normalized;
            double h = work.heading * Mathf.Deg2Rad;
            Vector3d along = north * System.Math.Cos(h) + east * System.Math.Sin(h);
            Vector3d across = Vector3d.Cross(up, along).normalized;
            double l = work.length / 2d, w = work.width / 2d;
            Vector2d[] corners = { new Vector2d(-l, -w), new Vector2d(l, -w), new Vector2d(l, w), new Vector2d(-l, w) };
            List<Vector3> points = new List<Vector3>();
            for (int c = 0; c < 4; c++)
            {
                Vector2d a = corners[c], b = corners[(c + 1) % 4];
                int steps = Mathf.Max(1, (int)((b - a).magnitude / 4d));
                for (int k = 0; k < steps; k++)
                {
                    Vector2d p = a + (b - a) * ((double)k / steps);
                    Vector3d flat = center + along * p.x + across * p.y;
                    double latitude = body.GetLatitude(flat);
                    double longitude = body.GetLongitude(flat);
                    double ground = TerrainPlanner.GroundHeight(body, latitude, longitude);
                    points.Add(body.transform.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, ground + lift)));
                }
            }
            line.positionCount = points.Count;
            line.SetPositions(points.ToArray());

            // the ground the work will change (no vessels there when it's finished)
            if (work.AffectedArea(body, out double halfLength, out double halfWidth))
            {
                GameObject areaObject = new GameObject("Foothold terrain work area " + work.id);
                areaObject.transform.SetParent(go.transform, false);
                LineRenderer area = areaObject.AddComponent<LineRenderer>();
                area.useWorldSpace = false;
                area.loop = true;
                area.widthMultiplier = 0.25f;
                area.material = material;
                area.startColor = area.endColor = TerrainPlanner.AreaColor;
                Vector3[] areaPoints = TerrainPlanner.GroundRectangle(body, center, along, across, halfLength, halfWidth, lift);
                area.positionCount = areaPoints.Length;
                area.SetPositions(areaPoints);
            }
            return line;
        }
    }
}

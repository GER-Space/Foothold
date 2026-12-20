using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// How a construction site looks: the building's own meshes and colliders are switched off (its platform, the
    /// "ground" mesh and its "collider", stays), and a scaffold of poles and planks stands in the building's outline.
    /// The scaffold grows with the work done, from a third of the building's height to its full height. When the
    /// building is finished, the scaffold goes and the building shows again.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class ConstructionVisuals : MonoBehaviour
    {
        private class Site
        {
            public GameObject scaffold;
            public float height;
            public List<Renderer> renderers = new List<Renderer>();
            public List<Collider> colliders = new List<Collider>();
            public Bounds bounds;
        }

        private const float pole = 0.15f;
        private const float lift = 2.0f;                       // one scaffold level
        private static readonly Color poleColor = new Color(0.55f, 0.56f, 0.58f);
        private static readonly Color plankColor = new Color(0.62f, 0.48f, 0.3f);
        private static readonly Color netColor = new Color(0.95f, 0.6f, 0.15f);

        private readonly Dictionary<string, Site> sites = new Dictionary<string, Site>();
        private float nextCheck = 0f;
        private Material poleMaterial, plankMaterial, netMaterial;

        private void Start()
        {
            Shader shader = Shader.Find("KSP/Diffuse");
            poleMaterial = new Material(shader) { color = poleColor };
            plankMaterial = new Material(shader) { color = plankColor };
            netMaterial = new Material(shader) { color = netColor };
        }

        private void OnDestroy()
        {
            foreach (string uuid in sites.Keys.ToList())
            {
                Finish(uuid);
            }
            Destroy(poleMaterial);
            Destroy(plankMaterial);
            Destroy(netMaterial);
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null || !FlightGlobals.ready)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 1f;
            string bodyName = FlightGlobals.currentMainBody?.name;
            HashSet<string> underConstruction = new HashSet<string>();
            foreach (Colony colony in FootholdScenario.Instance.Colonies.Where(c => c.bodyName == bodyName))
            {
                foreach (Building building in colony.buildings.Where(b => b.state == BuildingState.UnderConstruction))
                {
                    StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid);
                    if (instance?.gameObject == null || !instance.gameObject.activeInHierarchy)
                    {
                        continue;
                    }
                    underConstruction.Add(building.uuid);
                    BuildingDefinition definition = building.Definition;
                    float progress = definition == null || definition.buildHours <= 0d ? 0f : (float)(building.workDone / definition.buildHours);
                    Show(building.uuid, instance, Mathf.Clamp01(progress));
                }
            }
            foreach (string uuid in sites.Keys.ToList())
            {
                if (!underConstruction.Contains(uuid))
                {
                    Finish(uuid);
                }
            }
        }

        private static bool KeepVisible(Transform t)
        {
            // the platform of the static and its collider
            return t.name == "ground" || t.name == "collider";
        }

        private void Show(string uuid, StaticInstance instance, float progress)
        {
            if (!sites.TryGetValue(uuid, out Site site) || site.scaffold == null)
            {
                site = new Site();
                Transform root = instance.gameObject.transform;
                bool any = false;
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (KeepVisible(renderer.transform))
                    {
                        continue;
                    }
                    // the outline in the static's frame
                    Bounds local = LocalBounds(root, renderer);
                    if (!any)
                    {
                        site.bounds = local;
                        any = true;
                    }
                    else
                    {
                        site.bounds.Encapsulate(local);
                    }
                    if (renderer.enabled)
                    {
                        renderer.enabled = false;
                        site.renderers.Add(renderer);
                    }
                }
                foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (!KeepVisible(collider.transform) && collider.enabled)
                    {
                        collider.enabled = false;
                        site.colliders.Add(collider);
                    }
                }
                if (!any)
                {
                    return;
                }
                sites[uuid] = site;
                site.height = -1f;
            }
            float full = Mathf.Max(lift, site.bounds.max.y);
            float height = Mathf.Max(lift, Mathf.Ceil(full * (0.33f + 0.67f * progress) / lift) * lift);
            if (Mathf.Abs(height - site.height) < 0.01f && site.scaffold != null)
            {
                return;
            }
            if (site.scaffold != null)
            {
                Destroy(site.scaffold);
            }
            site.height = height;
            site.scaffold = BuildScaffold(instance.gameObject.transform, site.bounds, height);
        }

        private static Bounds LocalBounds(Transform root, Renderer renderer)
        {
            Bounds world = renderer.bounds;
            Bounds local = new Bounds(root.InverseTransformPoint(world.center), Vector3.zero);
            Vector3 e = world.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = world.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                local.Encapsulate(root.InverseTransformPoint(corner));
            }
            return local;
        }

        /// <summary>Poles at the corners and along the sides, planks on every level, a safety net on top</summary>
        private GameObject BuildScaffold(Transform parent, Bounds bounds, float height)
        {
            GameObject scaffold = new GameObject("Foothold scaffold");
            scaffold.transform.SetParent(parent, false);
            float floor = Mathf.Max(0f, bounds.min.y);
            float x0 = bounds.min.x - 1f, x1 = bounds.max.x + 1f, z0 = bounds.min.z - 1f, z1 = bounds.max.z + 1f;
            int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 3f));
            int nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / 3f));
            List<Vector2> posts = new List<Vector2>();
            for (int i = 0; i <= nx; i++)
            {
                float x = Mathf.Lerp(x0, x1, (float)i / nx);
                posts.Add(new Vector2(x, z0));
                posts.Add(new Vector2(x, z1));
            }
            for (int i = 1; i < nz; i++)
            {
                float z = Mathf.Lerp(z0, z1, (float)i / nz);
                posts.Add(new Vector2(x0, z));
                posts.Add(new Vector2(x1, z));
            }
            foreach (Vector2 p in posts)
            {
                Box(scaffold.transform, new Vector3(p.x, floor + height / 2f, p.y), new Vector3(pole, height, pole), poleMaterial);
            }
            for (float y = floor + lift; y <= floor + height + 0.01f; y += lift)
            {
                // planks along the four sides
                Box(scaffold.transform, new Vector3((x0 + x1) / 2f, y, z0), new Vector3(x1 - x0, 0.06f, 0.6f), plankMaterial);
                Box(scaffold.transform, new Vector3((x0 + x1) / 2f, y, z1), new Vector3(x1 - x0, 0.06f, 0.6f), plankMaterial);
                Box(scaffold.transform, new Vector3(x0, y, (z0 + z1) / 2f), new Vector3(0.6f, 0.06f, z1 - z0), plankMaterial);
                Box(scaffold.transform, new Vector3(x1, y, (z0 + z1) / 2f), new Vector3(0.6f, 0.06f, z1 - z0), plankMaterial);
                // railings
                Box(scaffold.transform, new Vector3((x0 + x1) / 2f, y + 1f, z0), new Vector3(x1 - x0, 0.06f, 0.06f), poleMaterial);
                Box(scaffold.transform, new Vector3((x0 + x1) / 2f, y + 1f, z1), new Vector3(x1 - x0, 0.06f, 0.06f), poleMaterial);
                Box(scaffold.transform, new Vector3(x0, y + 1f, (z0 + z1) / 2f), new Vector3(0.06f, 0.06f, z1 - z0), poleMaterial);
                Box(scaffold.transform, new Vector3(x1, y + 1f, (z0 + z1) / 2f), new Vector3(0.06f, 0.06f, z1 - z0), poleMaterial);
            }
            // a net over the top level, the inside of the outline
            Box(scaffold.transform, new Vector3((x0 + x1) / 2f, floor + height + 0.05f, (z0 + z1) / 2f), new Vector3(x1 - x0 - 1.2f, 0.04f, z1 - z0 - 1.2f), netMaterial);
            return scaffold;
        }

        private static void Box(Transform parent, Vector3 center, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>The scaffold goes, the building shows again</summary>
        private void Finish(string uuid)
        {
            if (!sites.TryGetValue(uuid, out Site site))
            {
                return;
            }
            foreach (Renderer renderer in site.renderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }
            foreach (Collider collider in site.colliders)
            {
                if (collider != null)
                {
                    collider.enabled = true;
                }
            }
            if (site.scaffold != null)
            {
                Destroy(site.scaffold);
            }
            sites.Remove(uuid);
        }
    }
}

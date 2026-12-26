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
        private const float minHeight = 3.0f;                  // even a flat building's scaffold is this high
        private static readonly Color poleColor = new Color(0.55f, 0.56f, 0.58f);
        private static readonly Color plankColor = new Color(0.62f, 0.48f, 0.3f);
        private static readonly Color netColor = new Color(0.95f, 0.6f, 0.15f, 1f);
        private const float netMesh = 0.5f;                    // the net's mesh width (m)

        private readonly Dictionary<string, Site> sites = new Dictionary<string, Site>();
        private float nextCheck = 0f;
        private Material poleMaterial, plankMaterial, netMaterial;
        private Texture2D netTexture;

        private void Start()
        {
            Shader shader = Shader.Find("KSP/Diffuse");
            poleMaterial = new Material(shader) { color = poleColor };
            plankMaterial = new Material(shader) { color = plankColor };
            // the net: ropes in a square mesh (a texture with see-through holes), unlit, so it's no dark lid from inside
            netTexture = NetTexture();
            netMaterial = new Material(Shader.Find("KSP/Alpha/Unlit Transparent") ?? shader) { color = netColor, mainTexture = netTexture };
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
            Destroy(netTexture);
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
                    if (sites.TryGetValue(building.uuid, out Site old) && old.renderers.Any(r => r == null))
                    {
                        // KK made the model anew (another variant): hide that one, and a scaffold to fit it
                        Finish(building.uuid);
                    }
                    BuildingDefinition definition = building.Definition;
                    float progress = definition == null || definition.buildHours <= 0d ? 0f : (float)(building.workDone / definition.buildHours);
                    Show(building.uuid, instance, Mathf.Clamp01(progress), Outline(definition, instance));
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

        /// <summary>The platform of the static, which stays</summary>
        private static bool IsPlatform(Renderer renderer) => renderer.name == "ground";

        /// <summary>
        /// The platform's collider, which stays too: an object of its own next to the ground mesh, or, in a model with
        /// no other colliders (roads, platforms, the landing pad), on the object the ground mesh hangs on
        /// </summary>
        private static bool IsPlatform(Collider collider) => collider.name == "collider" || collider.transform.Find("ground") != null;

        /// <summary>
        /// The base's six corners in the static's frame (x, z), a meter inside its edges: the scaffold stands on the
        /// building's own cells and leaves the neighbors' alone. Null without a definition.
        /// </summary>
        private static List<Vector2> Outline(BuildingDefinition definition, StaticInstance instance)
        {
            if (definition == null)
            {
                return null;
            }
            // a flat-top hexagon: corners at 0°, 60°, ... in the group's plane, circumradius side × cell edge; turning
            // the static by its heading moves a direction at angle a (group) to a + heading in its own frame
            float apothem = definition.side * FootholdSettings.cellEdge * Mathf.Sqrt(3f) / 2f - 1f;
            float radius = apothem / Mathf.Cos(30f * Mathf.Deg2Rad);
            float heading = Building.HeadingOf(instance);
            List<Vector2> corners = new List<Vector2>();
            for (int i = 0; i < 6; i++)
            {
                float a = (60f * i + heading) * Mathf.Deg2Rad;
                corners.Add(new Vector2(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius));
            }
            return corners;
        }

        private void Show(string uuid, StaticInstance instance, float progress, List<Vector2> outline)
        {
            if (!sites.TryGetValue(uuid, out Site site) || site.scaffold == null)
            {
                site = new Site();
                Transform root = instance.gameObject.transform;
                bool any = false;
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (IsPlatform(renderer))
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
                // only a platform: nothing to hide, no scaffold (and nothing may be switched off that no site remembers)
                if (!any)
                {
                    return;
                }
                foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (!IsPlatform(collider) && collider.enabled)
                    {
                        collider.enabled = false;
                        site.colliders.Add(collider);
                    }
                }
                sites[uuid] = site;
                site.height = -1f;
            }
            float full = Mathf.Max(minHeight, site.bounds.max.y);
            float height = Mathf.Max(minHeight, Mathf.Ceil(full * (0.33f + 0.67f * progress) / lift) * lift);
            if (Mathf.Abs(height - site.height) < 0.01f && site.scaffold != null)
            {
                return;
            }
            if (site.scaffold != null)
            {
                DestroyScaffold(site.scaffold);
            }
            site.height = height;
            site.scaffold = outline != null
                ? BuildScaffold(instance.gameObject.transform, outline, Mathf.Max(0f, site.bounds.min.y), height)
                : BuildScaffold(instance.gameObject.transform, site.bounds, height);
        }

        /// <summary>
        /// The renderer's outline in the static's frame, from its mesh's own bounds. (renderer.bounds is a box along
        /// the world axes: on a planet those are tilted against the static, and the box grew far beyond the building.)
        /// </summary>
        private static Bounds LocalBounds(Transform root, Renderer renderer)
        {
            Bounds mesh;
            Transform frame = renderer.transform;
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                mesh = filter.sharedMesh.bounds;
            }
            else if (renderer is SkinnedMeshRenderer skinned)
            {
                mesh = skinned.localBounds;
            }
            else
            {
                // no mesh bounds: the world box, the best there is
                mesh = renderer.bounds;
                frame = null;
            }
            Vector3 c = mesh.center, e = mesh.extents;
            Bounds local = new Bounds();
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 inRoot = root.InverseTransformPoint(frame != null ? frame.TransformPoint(corner) : corner);
                if (i == 0)
                {
                    local = new Bounds(inRoot, Vector3.zero);
                }
                else
                {
                    local.Encapsulate(inRoot);
                }
            }
            return local;
        }

        /// <summary>Poles along the base's six edges, planks and a railing on every level, a safety net on top</summary>
        private GameObject BuildScaffold(Transform parent, List<Vector2> outline, float floor, float height)
        {
            GameObject scaffold = new GameObject("Foothold scaffold");
            scaffold.transform.SetParent(parent, false);
            for (int k = 0; k < outline.Count; k++)
            {
                Vector2 a = outline[k], b = outline[(k + 1) % outline.Count];
                int n = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / 3f));
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (float)i / n);
                    Box(scaffold.transform, new Vector3(p.x, floor + height / 2f, p.y), new Vector3(pole, height, pole), poleMaterial);
                }
                for (float y = floor + lift; y <= floor + height + 0.01f; y += lift)
                {
                    Segment(scaffold.transform, a, b, y, 0.6f, 0.06f, plankMaterial);
                    Segment(scaffold.transform, a, b, y + 1f, 0.06f, 0.06f, poleMaterial);
                }
            }
            // the net: a flat hexagon over the top level
            GameObject net = new GameObject("net");
            net.transform.SetParent(scaffold.transform, false);
            // the top and the bottom face each with their own vertices (shared ones get normals that cancel out)
            int count = outline.Count;
            Vector3[] vertices = new Vector3[(count + 1) * 2];
            int[] triangles = new int[count * 6];
            for (int f = 0; f < 2; f++)
            {
                int o = f * (count + 1);
                vertices[o] = new Vector3(0f, floor + height + 0.05f, 0f);
                for (int k = 0; k < count; k++)
                {
                    vertices[o + k + 1] = new Vector3(outline[k].x * 0.98f, floor + height + 0.05f, outline[k].y * 0.98f);
                    int next = o + (k + 1) % count + 1;
                    int t = (f * count + k) * 3;
                    triangles[t] = o;
                    triangles[t + 1] = f == 0 ? next : o + k + 1;
                    triangles[t + 2] = f == 0 ? o + k + 1 : next;
                }
            }
            Vector2[] uvs = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                uvs[i] = new Vector2(vertices[i].x / netMesh, vertices[i].z / netMesh);
            }
            Mesh mesh = new Mesh { vertices = vertices, triangles = triangles, uv = uvs };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            net.AddComponent<MeshFilter>().sharedMesh = mesh;
            net.AddComponent<MeshRenderer>().sharedMaterial = netMaterial;
            return scaffold;
        }

        /// <summary>
        /// One mesh of the net: a rope along two edges (they meet the neighbors' ropes), the rest see-through. With
        /// mip maps the net fades to a light haze in the distance instead of flickering.
        /// </summary>
        private static Texture2D NetTexture()
        {
            const int size = 32, rope = 3;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                name = "Foothold scaffold net"
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool onRope = x < rope || y < rope;
                    pixels[y * size + x] = onRope ? Color.white : new Color(1f, 1f, 1f, 0f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        /// <summary>The scaffold and its net's mesh (a mesh made in code isn't destroyed with its object)</summary>
        private static void DestroyScaffold(GameObject scaffold)
        {
            foreach (MeshFilter filter in scaffold.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name == "net" && filter.sharedMesh != null)
                {
                    Destroy(filter.sharedMesh);
                }
            }
            Destroy(scaffold);
        }

        /// <summary>A plank or rail from a to b (x, z) at height y</summary>
        private static void Segment(Transform parent, Vector2 a, Vector2 b, float y, float width, float thickness, Material material)
        {
            Vector3 from = new Vector3(a.x, y, a.y), to = new Vector3(b.x, y, b.y);
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(parent, false);
            box.transform.localPosition = (from + to) / 2f;
            box.transform.localRotation = Quaternion.LookRotation(to - from, Vector3.up);
            box.transform.localScale = new Vector3(width, thickness, Vector3.Distance(from, to));
            box.GetComponent<Renderer>().sharedMaterial = material;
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
                DestroyScaffold(site.scaffold);
            }
            sites.Remove(uuid);
        }
    }
}

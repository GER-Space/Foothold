using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Foothold
{
    /// <summary>
    /// How a construction site looks: the building's own meshes and colliders are switched off (its platform, the
    /// "ground" mesh and its "collider", stays), and a scaffold with a tent roof stands in the building's outline
    /// (ScaffoldModel), a bit higher than the finished building. It is that high from the start; the safety net around
    /// it climbs up with the work done. When the building is finished, the scaffold goes and the building shows again.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class ConstructionVisuals : MonoBehaviour
    {
        private class Site
        {
            public GameObject scaffold;
            public ScaffoldModel model;
            public GameObject net;
            public float netHeight;
            public List<Renderer> renderers = new List<Renderer>();
            public List<Collider> colliders = new List<Collider>();
        }

        private static readonly Color steelColor = new Color(0.62f, 0.64f, 0.66f);
        private static readonly Color accentColor = new Color(0.90f, 0.33f, 0.05f);         // boards, ladders, net, the roof's skirt
        private static readonly Color roofColor = new Color(0.86f, 0.87f, 0.88f);
        private static readonly Color liningColor = new Color(0.5f, 0.5f, 0.49f);           // the roof from below: some light comes through
        private static readonly Color lampColor = new Color(1f, 0.55f, 0.1f);

        private readonly Dictionary<string, Site> sites = new Dictionary<string, Site>();
        private float nextCheck = 0f;
        private Material steel, deck, boards, roof, lining, skirt, skirtInside, lamps, netMaterial;
        private Texture2D netTexture, tarpTexture;

        private void Start()
        {
            netTexture = MakeTexture("Foothold scaffold net", ScaffoldModel.NetSize, ScaffoldModel.NetPixels());
            tarpTexture = MakeTexture("Foothold scaffold tarpaulin", ScaffoldModel.TarpSize, ScaffoldModel.TarpPixels());
            const string solid = "KK/PBR/Metallic";
            steel = MakeMaterial(solid, steelColor, 0.5f, 0.5f);
            deck = MakeMaterial(solid, new Color(0.8f, 0.8f, 0.8f), 0.3f, 0.4f, GameDatabase.Instance.GetTexture("Foothold/Statics/Foothold_Mat_Grating", false));
            boards = MakeMaterial(solid, accentColor, 0f, 0.35f);
            roof = MakeMaterial(solid, roofColor, 0f, 0.3f, tarpTexture);
            lining = MakeMaterial(solid, liningColor, 0f, 0.15f, tarpTexture);
            skirt = MakeMaterial(solid, accentColor, 0f, 0.3f, tarpTexture);
            Color inside = accentColor * 0.6f;
            inside.a = 1f;
            skirtInside = MakeMaterial(solid, inside, 0f, 0.15f, tarpTexture);
            lamps = MakeMaterial(solid, Color.black, 0f, 0.5f);
            lamps.SetColor("_EmissionColor", lampColor);
            netMaterial = MakeMaterial("KK/PBR/Transparent", accentColor, 0f, 0.1f, netTexture);
        }

        private static Material MakeMaterial(string shader, Color color, float metal, float smoothness, Texture texture = null)
        {
            Material material = new Material(KerbalKonstructs.KKShaders.FindShader(shader)) { color = color };
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", smoothness);
            if (texture != null)
            {
                material.mainTexture = texture;
            }
            return material;
        }

        /// <summary>With mip maps, so the net fades to a light haze in the distance instead of flickering</summary>
        private static Texture2D MakeTexture(string name, int size, Color32[] pixels)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                name = name
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private void OnDestroy()
        {
            foreach (string uuid in sites.Keys.ToList())
            {
                Finish(uuid);
            }
            foreach (Material material in new[] { steel, deck, boards, roof, lining, skirt, skirtInside, lamps, netMaterial })
            {
                Destroy(material);
            }
            Destroy(netTexture);
            Destroy(tarpTexture);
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

        /// <summary>
        /// Around something small without a platform (a light, a flag): a hexagon around its bounds, an arm's length away
        /// </summary>
        private static List<Vector2> Around(Bounds bounds)
        {
            float half = Mathf.Max(bounds.extents.x, bounds.extents.z) + 1.6f, radius = half / Mathf.Cos(30f * Mathf.Deg2Rad);
            List<Vector2> corners = new List<Vector2>();
            for (int i = 0; i < 6; i++)
            {
                float a = 60f * i * Mathf.Deg2Rad;
                corners.Add(new Vector2(bounds.center.x + Mathf.Cos(a) * radius, bounds.center.z + Mathf.Sin(a) * radius));
            }
            return corners;
        }

        /// <summary>
        /// Switches the hidden building's colliders off, or it would be an invisible wall. Checked again and again:
        /// KK switches all colliders of a static on when it was moved in its placement editor
        /// </summary>
        private static void HideColliders(Site site, Transform root)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (IsPlatform(collider) || !collider.enabled)
                {
                    continue;
                }
                collider.enabled = false;
                if (!site.colliders.Contains(collider))
                {
                    site.colliders.Add(collider);
                }
            }
        }

        private void Show(string uuid, StaticInstance instance, float progress, List<Vector2> outline)
        {
            if (sites.TryGetValue(uuid, out Site site) && site.scaffold == null)
            {
                Finish(uuid);
                site = null;
            }
            if (site == null)
            {
                site = new Site();
                Transform root = instance.gameObject.transform;
                bool any = false;
                Bounds bounds = new Bounds();       // of the building in the static's frame
                float? platform = null;             // the height of its platform
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    Bounds local = LocalBounds(root, renderer);
                    if (IsPlatform(renderer))
                    {
                        platform = local.max.y;
                        continue;
                    }
                    if (!any)
                    {
                        bounds = local;
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(local);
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
                sites[uuid] = site;
                site.model = new ScaffoldModel(platform.HasValue && outline != null ? outline : Around(bounds), platform ?? Mathf.Max(0f, bounds.min.y), bounds.max.y);
                site.scaffold = BuildScaffold(root, site.model);
            }
            HideColliders(site, instance.gameObject.transform);
            float height = site.model.NetHeight(progress);
            if (Mathf.Abs(height - site.netHeight) > 0.01f)
            {
                site.netHeight = height;
                if (site.net != null)
                {
                    DestroyParts(site.net);
                }
                site.net = height > 0f ? NewPart(site.scaffold.transform, "net", site.model.Net(height), netMaterial, false) : null;
            }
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

        /// <summary>The scaffold without its net. The cloth throws no shadow: light comes through it, only the frame shows on the ground</summary>
        private GameObject BuildScaffold(Transform parent, ScaffoldModel model)
        {
            GameObject scaffold = new GameObject("Foothold scaffold") { layer = parent.gameObject.layer };
            scaffold.transform.SetParent(parent, false);
            NewPart(scaffold.transform, "steel", model.steel, steel, true);
            NewPart(scaffold.transform, "deck", model.deck, deck, true);
            NewPart(scaffold.transform, "boards", model.boards, boards, true);
            NewPart(scaffold.transform, "roof", model.roof, roof, false);
            NewPart(scaffold.transform, "lining", model.lining, lining, false);
            NewPart(scaffold.transform, "skirt", model.skirt, skirt, false);
            NewPart(scaffold.transform, "skirt inside", model.skirtInside, skirtInside, false);
            NewPart(scaffold.transform, "lamps", model.lamps, lamps, false);
            return scaffold;
        }

        private static GameObject NewPart(Transform parent, string name, ScaffoldModel.Part part, Material material, bool shadow)
        {
            Mesh mesh = new Mesh { name = "Foothold scaffold " + name };
            if (part.vertices.Count > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            mesh.SetVertices(part.vertices);
            mesh.SetNormals(part.normals);
            mesh.SetUVs(0, part.uvs);
            mesh.SetTriangles(part.triangles, 0);
            mesh.RecalculateTangents();             // the shaders have a normal map, even if it's flat
            GameObject go = new GameObject(name) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>
        /// An object with its meshes (a mesh made in code isn't destroyed with its object). Taken off the static at once:
        /// Destroy waits for the end of the frame, and the building may be measured before
        /// </summary>
        private static void DestroyParts(GameObject parts)
        {
            foreach (MeshFilter filter in parts.GetComponentsInChildren<MeshFilter>(true))
            {
                Destroy(filter.sharedMesh);
            }
            parts.SetActive(false);
            parts.transform.SetParent(null, false);
            Destroy(parts);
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
                DestroyParts(site.scaffold);
            }
            sites.Remove(uuid);
        }
    }
}

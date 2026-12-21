using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// The ground slabs of finished terrain works: the exact level ground. The terrain can only be levelled at its
    /// vertices (tens of meters apart), so a finished work gets a KK static (Foothold_GroundSlab, KK's terrain shader
    /// with an all-black blend mask: it looks like the terrain around it) whose ground and collider meshes are built
    /// here to the work's size: a flat top at the work's height, a skirt sloping 10 m out and 2.5 m down, like the
    /// Foothold platforms. The map decal levels the terrain a little lower and wider
    /// (slabDecalSink, slabDecalMargin), so it stays under the slab.
    /// The meshes are built from the work's own position in the planet's frame, so they don't depend on where KK put
    /// the static; they are built again when the static moved (KK places it on the terrain, which the decal lowers).
    /// A finished work whose decal or slab is gone gets them again (TerrainWork.Restore), once per flight scene.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.FlightAndKSC, false)]
    public class GroundSlabs : MonoBehaviour
    {
        private const double topCell = 10d;          // the top is divided into cells of at most this size (m)
        // the skirt: 10 m out, 2.5 m down (about 14°): flatter than the platforms' skirts, it's ground to drive over
        internal const double skirtOut = 10d;
        private const double skirtDown = 2.5d;
        private const double foundation = 0d;       // no wall below the skirt (it looked odd where it showed)

        private class Built
        {
            public string key;
            public Mesh ground;
            public Mesh collider;
        }

        private readonly Dictionary<string, Built> built = new Dictionary<string, Built>();
        private readonly HashSet<string> restored = new HashSet<string>();
        private float nextCheck = 0f;

        private void OnDestroy()
        {
            foreach (Built b in built.Values)
            {
                DestroyMeshes(b);
            }
            built.Clear();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || FootholdScenario.Instance == null)
            {
                return;
            }
            nextCheck = Time.unscaledTime + 1f;
            CelestialBody body = HighLogic.LoadedSceneIsFlight ? FlightGlobals.currentMainBody : FlightGlobals.GetHomeBody();
            if (body == null)
            {
                return;
            }
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == body.name))
            {
                foreach (TerrainWork work in outpost.terrainWorks.Where(w => w.state == TerrainWorkState.Done))
                {
                    // once per scene: decal and slab that aren't there any more are placed again
                    if (HighLogic.LoadedSceneIsFlight && !restored.Contains(work.id) && work.Restore())
                    {
                        restored.Add(work.id);
                    }
                    if (string.IsNullOrEmpty(work.slabUuid))
                    {
                        continue;
                    }
                    StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(work.slabUuid);
                    if (instance?.gameObject != null && instance.gameObject.activeInHierarchy)
                    {
                        Fit(body, work, instance.gameObject);
                    }
                }
            }
        }

        private static void DestroyMeshes(Built b)
        {
            if (b.ground != null)
            {
                Destroy(b.ground);
            }
            if (b.collider != null)
            {
                Destroy(b.collider);
            }
        }

        /// <summary>Gives the static's ground and collider meshes the work's size, unless they have it already</summary>
        private void Fit(CelestialBody body, TerrainWork work, GameObject slab)
        {
            // not spawned (no mesh yet): next time
            MeshFilter groundFilter = slab.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == "ground");
            if (groundFilter == null)
            {
                return;
            }
            MeshCollider meshCollider = OwnCollider(slab, groundFilter.transform);
            Vector3 local = body.transform.InverseTransformPoint(groundFilter.transform.position);
            string key = string.Join("|", work.latitude.ToString("R"), work.longitude.ToString("R"), work.altitude.ToString("R"),
                work.heading.ToString("R"), work.length.ToString("R"), work.width.ToString("R"),
                local.x.ToString("0.00"), local.y.ToString("0.00"), local.z.ToString("0.00"));
            if (built.TryGetValue(work.slabUuid, out Built b) && b.key == key && groundFilter.sharedMesh == b.ground && b.ground != null)
            {
                return;
            }
            if (b != null)
            {
                DestroyMeshes(b);
            }
            b = new Built { key = key };
            b.ground = Build(body, work, groundFilter.transform, true);
            groundFilter.sharedMesh = b.ground;
            if (meshCollider != null)
            {
                b.collider = Build(body, work, meshCollider.transform, false);
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = b.collider;
            }
            built[work.slabUuid] = b;
            RefreshTerrainShader(slab);
        }

        /// <summary>
        /// The slab's own collider (a child next to the ground mesh, on the local scenery layer like the terrain, so
        /// vessels land and drive on it); the model's placeholder collider is switched off
        /// </summary>
        private static MeshCollider OwnCollider(GameObject slab, Transform ground)
        {
            const string name = "Foothold slab collider";
            Transform existing = ground.parent != null ? ground.parent.Find(name) : null;
            if (existing != null)
            {
                return existing.GetComponent<MeshCollider>();
            }
            Collider model = slab.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c.name == "collider");
            if (model != null)
            {
                model.enabled = false;
            }
            GameObject go = new GameObject(name) { layer = 15 };
            if (model != null)
            {
                go.tag = model.gameObject.tag;
            }
            go.transform.SetParent(ground.parent != null ? ground.parent : slab.transform, false);
            go.transform.position = ground.position;
            go.transform.rotation = ground.rotation;
            MeshCollider collider = go.AddComponent<MeshCollider>();
            collider.convex = false;
            return collider;
        }

        private static readonly System.Reflection.MethodInfo applySettings =
            typeof(KerbalKonstructs.GrassColor2).GetMethod("ApplySettings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        /// <summary>
        /// KK's terrain shader takes the terrain color and texture layers per vertex from the mesh (colors, uv3), which
        /// KK samples when it sets the static up: the new mesh needs them again (KKTerrain.ApplySettings samples anew
        /// because the vertex count changed)
        /// </summary>
        private static void RefreshTerrainShader(GameObject slab)
        {
            if (applySettings == null)
            {
                return;
            }
            foreach (KerbalKonstructs.GrassColor2 module in slab.GetComponentsInChildren<KerbalKonstructs.GrassColor2>(true))
            {
                try
                {
                    applySettings.Invoke(module, null);
                }
                catch (Exception e)
                {
                    Log.UserWarning("Ground slab: KK's terrain shader could not be set up again: " + (e.InnerException ?? e).Message);
                }
            }
        }

        /// <summary>
        /// The slab in a transform's space: the top (cells of at most topCell), the skirt and, for the ground, the
        /// foundation. Each part has its own vertices (sharp edges); triangles face outwards.
        /// </summary>
        private static Mesh Build(CelestialBody body, TerrainWork work, Transform space, bool withFoundation)
        {
            Vector3d middle = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
            TerrainPlanner.Frame(body, middle, work.heading, out Vector3d up, out Vector3d along, out Vector3d across);
            double l = work.length / 2d, w = work.width / 2d;

            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();

            // a point of the slab: x along, y across (m from the middle), at height h relative to the top
            Vector3 Point(double x, double y, double h)
            {
                Vector3d flat = middle + along * x + across * y;
                Vector3d p = body.GetWorldSurfacePosition(body.GetLatitude(flat), body.GetLongitude(flat), work.altitude + h);
                return space.InverseTransformPoint(p);
            }
            Vector2 UV(double x, double y) => new Vector2((float)(0.5d + x / (2d * l + 2d * skirtOut)), (float)(0.5d + y / (2d * w + 2d * skirtOut)));

            void Quad(int a, int b, int c, int d, Vector3d outward)
            {
                // a b c d around the quad; the winding is chosen so the face points outwards
                Vector3 expected = space.InverseTransformDirection(outward);
                Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (Vector3.Dot(normal, expected) >= 0f)
                {
                    triangles.AddRange(new[] { a, b, c, a, c, d });
                }
                else
                {
                    triangles.AddRange(new[] { a, c, b, a, d, c });
                }
            }

            // the top
            int nl = Math.Max(1, (int)Math.Ceiling(2d * l / topCell)), nw = Math.Max(1, (int)Math.Ceiling(2d * w / topCell));
            int start = vertices.Count;
            for (int i = 0; i <= nl; i++)
            {
                for (int j = 0; j <= nw; j++)
                {
                    double x = -l + 2d * l * i / nl, y = -w + 2d * w * j / nw;
                    vertices.Add(Point(x, y, 0d));
                    uvs.Add(UV(x, y));
                }
            }
            for (int i = 0; i < nl; i++)
            {
                for (int j = 0; j < nw; j++)
                {
                    int a = start + i * (nw + 1) + j;
                    Quad(a, a + nw + 1, a + nw + 2, a + 1, up);
                }
            }

            // the edge of the top, counter-clockwise from above, a point every cell; with the outward direction (mitred
            // at the corners: the skirt meets itself)
            List<double[]> edge = new List<double[]>();       // x, y, out x, out y
            for (int i = 0; i < nl; i++)
            {
                edge.Add(new[] { -l + 2d * l * i / nl, -w, 0d, -1d });
            }
            for (int j = 0; j < nw; j++)
            {
                edge.Add(new[] { l, -w + 2d * w * j / nw, 1d, 0d });
            }
            for (int i = nl; i > 0; i--)
            {
                edge.Add(new[] { -l + 2d * l * i / nl, w, 0d, 1d });
            }
            for (int j = nw; j > 0; j--)
            {
                edge.Add(new[] { -l, -w + 2d * w * j / nw, -1d, 0d });
            }
            foreach (double[] e in edge)
            {
                // corners: diagonal outwards, as far as both sides
                if (Math.Abs(Math.Abs(e[0]) - l) < 1e-6 && Math.Abs(Math.Abs(e[1]) - w) < 1e-6)
                {
                    e[2] = Math.Sign(e[0]);
                    e[3] = Math.Sign(e[1]);
                }
            }

            void Band(double out0, double h0, double out1, double h1)
            {
                int n = edge.Count;
                int first = vertices.Count;
                foreach (double[] e in edge)
                {
                    vertices.Add(Point(e[0] + e[2] * out0, e[1] + e[3] * out0, h0));
                    uvs.Add(UV(e[0] + e[2] * out0, e[1] + e[3] * out0));
                    vertices.Add(Point(e[0] + e[2] * out1, e[1] + e[3] * out1, h1));
                    uvs.Add(UV(e[0] + e[2] * out1, e[1] + e[3] * out1));
                }
                for (int k = 0; k < n; k++)
                {
                    int m = (k + 1) % n;
                    double[] e = edge[k], f = edge[m];
                    // outwards: the side's own direction (the middle of the two points' directions)
                    Vector3d outward = along * (e[2] + f[2]) + across * (e[3] + f[3]);
                    if (outward.sqrMagnitude < 1e-9)
                    {
                        outward = along * e[2] + across * e[3];
                    }
                    Quad(first + 2 * k, first + 2 * m, first + 2 * m + 1, first + 2 * k + 1, outward);
                }
            }
            Band(0d, 0d, skirtOut, -skirtDown);
            if (withFoundation && foundation > 0d)
            {
                Band(skirtOut, -skirtDown, skirtOut, -skirtDown - foundation);
            }

            Mesh mesh = new Mesh { name = "Foothold slab " + work.id };
            if (vertices.Count > 65000)
            {
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

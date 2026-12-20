using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace Foothold
{
    /// <summary>
    /// Plans a terrain work with a preview before the engineers start: the future level surface lies over the
    /// ground, coloured by what happens there (red: ground is cut away, blue: ground is filled up, green: already
    /// level), with the outline on the terrain and the cut and fill in the window. KSP's move gizmo (as in the
    /// VAB) moves the work, its up arrow sets the height; the rotate gizmo turns it. The window sets kind, size,
    /// heading and height in steps. Plan adds the work (or changes the planned work that was edited), Cancel
    /// forgets the preview.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TerrainPlanner : MonoBehaviour
    {
        public static TerrainPlanner Instance { get; private set; }

        /// <summary>The planned work being edited (its marker isn't drawn meanwhile), or null</summary>
        public static string EditingId => Instance != null && Instance.work != null ? Instance.original?.id : null;
        public static bool IsOpen => Instance != null && Instance.work != null;

        private const int gizmoLayer = 11;      // KK's vector layer: drawn over the terrain by an own camera
        private const float drapeLift = 0.15f;
        private const float lineLift = 0.4f;

        private TerrainWork work;               // the edited copy
        private TerrainWork original;           // a planned work being changed, or null for a new one
        private string colonyGroup;             // the colony the work belongs to, or null (an outpost)
        private CelestialBody body;

        private GameObject pivot;
        private EditorGizmos.GizmoOffset moveGizmo;
        private EditorGizmos.GizmoRotate rotateGizmo;
        private bool rotateTool = false;
        private bool dragging = false;
        private Vector3 dragStart;
        private float dragHeading;

        private LineRenderer outline;
        private LineRenderer areaOutline;           // the ground the work changes: no vessels there when it's done
        private List<Vessel> vesselsInArea = new List<Vessel>();
        private double areaHalfLength, areaHalfWidth;
        private GameObject drape;
        private Mesh drapeMesh;
        private Material material, xray, lineMaterial;
        private bool dirty = true;
        private float nextRebuild = 0f;
        private float nextVesselCheck = 0f;

        private double cutMax, fillMax, cutVolume, fillVolume, groundAtCenter;

        private Rect window = new Rect(Screen.width * 0.5f + 230f, 120f, 330f, 10f);
        private readonly int windowId = "Foothold.TerrainPlanner".GetHashCode();

        private static readonly FieldInfo handlesField = typeof(EditorGizmos.GizmoRotate).GetField("handles", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo axisField = typeof(EditorGizmos.GizmoRotateHandle).GetField("axis", BindingFlags.Instance | BindingFlags.NonPublic);


        // ------------------------------------------------------------------------------------------- opening

        /// <summary>
        /// Opens the planner for a new work (original null) or a planned one (work is then ignored: the planner edits a
        /// copy of original). colonyGroup: the colony it belongs to, or null for an outpost (its group is chosen when
        /// the work is planned: the outpost nearby, or a new one).
        /// </summary>
        public static void Open(TerrainWork newWork, TerrainWork original, string colonyGroup)
        {
            if (Instance == null)
            {
                return;
            }
            Instance.Begin(original != null ? original.Copy() : newWork, original, colonyGroup);
        }

        /// <summary>The spot distance meters ahead of a vessel, along its heading</summary>
        public static void Ahead(Vessel vessel, double distance, out double latitude, out double longitude)
        {
            CelestialBody body = vessel.mainBody;
            Vector3d position = vessel.GetWorldPos3D();
            Frame(body, position, FlightGlobals.ship_heading, out Vector3d _, out Vector3d along, out Vector3d _);
            Vector3d target = position + along * distance;
            latitude = body.GetLatitude(target);
            longitude = body.GetLongitude(target);
        }

        private void Begin(TerrainWork edited, TerrainWork originalWork, string colony)
        {
            Close();
            work = edited;
            original = originalWork;
            colonyGroup = colony;
            body = FlightGlobals.GetBodyByName(work.bodyName);
            if (body == null)
            {
                work = null;
                return;
            }
            // the preview: drawn normally where it's in front of the ground, and faintly where the ground hides it;
            // the outline always on top
            material = PreviewMaterial(CompareFunction.LessEqual, 1f);
            xray = PreviewMaterial(CompareFunction.Greater, 0.35f);
            lineMaterial = PreviewMaterial(CompareFunction.Always, 1f);

            pivot = new GameObject("Foothold terrain planner");
            pivot.transform.SetParent(body.transform, true);
            PlacePivot();

            GameObject lineObject = new GameObject("Foothold terrain planner outline");
            lineObject.transform.SetParent(body.transform, false);
            outline = lineObject.AddComponent<LineRenderer>();
            outline.useWorldSpace = false;
            outline.loop = true;
            outline.widthMultiplier = 0.4f;
            outline.material = lineMaterial;
            outline.startColor = outline.endColor = new Color(1f, 0.85f, 0.1f, 1f);

            areaOutline = NewLine("Foothold terrain planner area", lineMaterial, AreaColor, 0.3f);

            drape = new GameObject("Foothold terrain planner preview");
            drape.transform.SetParent(body.transform, false);
            drapeMesh = new Mesh { name = "Foothold terrain preview" };
            drapeMesh.MarkDynamic();
            drape.AddComponent<MeshFilter>().sharedMesh = drapeMesh;
            drape.AddComponent<MeshRenderer>().sharedMaterials = new[] { material, xray };

            SetupCamera();
            AttachGizmo();
            dirty = true;
        }

        /// <summary>Removes the preview and the gizmos (nothing is planned)</summary>
        public void Close()
        {
            DetachGizmos();
            foreach (GameObject go in new[] { pivot, outline != null ? outline.gameObject : null, areaOutline != null ? areaOutline.gameObject : null, drape })
            {
                if (go != null)
                {
                    Destroy(go);
                }
            }
            if (drapeMesh != null)
            {
                Destroy(drapeMesh);
            }
            foreach (Material m in new[] { material, xray, lineMaterial })
            {
                if (m != null)
                {
                    Destroy(m);
                }
            }
            pivot = drape = null;
            outline = areaOutline = null;
            vesselsInArea.Clear();
            drapeMesh = null;
            material = xray = lineMaterial = null;
            work = null;
            original = null;
            dragging = false;
        }


        // ------------------------------------------------------------------------------------------- unity

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            Close();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (work == null)
            {
                return;
            }
            if (FlightGlobals.currentMainBody != body || FootholdScenario.Instance == null)
            {
                Close();
                return;
            }
            if (Time.unscaledTime >= nextVesselCheck)
            {
                nextVesselCheck = Time.unscaledTime + 1f;
                vesselsInArea = work.VesselsInArea(body);
            }
            if (dirty && Time.unscaledTime >= nextRebuild)
            {
                dirty = false;
                nextRebuild = Time.unscaledTime + 0.1f;
                Rebuild();
            }
        }

        private void OnGUI()
        {
            if (work == null || !HighLogic.LoadedSceneIsFlight)
            {
                return;
            }
            window = GUILayout.Window(windowId, window, DrawWindow, original != null ? "Change terrain work" : "Plan terrain work", GUILayout.Width(330));
        }


        // ------------------------------------------------------------------------------------------- window

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(work.kind == TerrainWorkKind.Area, "Area", "Button") && work.kind != TerrainWorkKind.Area)
            {
                work.kind = TerrainWorkKind.Area;
                Changed();
            }
            if (GUILayout.Toggle(work.kind == TerrainWorkKind.Strip, "Strip", "Button") && work.kind != TerrainWorkKind.Strip)
            {
                work.kind = TerrainWorkKind.Strip;
                work.length = Math.Max(work.length, 4d * work.width);
                Changed();
            }
            GUILayout.EndHorizontal();

            double lengthStep = work.kind == TerrainWorkKind.Strip ? 50d : 10d;
            Stepper("Length", work.length.ToString("0") + " m", () => work.length = Math.Max(10d, work.length - lengthStep),
                () => work.length = Math.Min(2000d, work.length + lengthStep));
            Stepper("Width", work.width.ToString("0") + " m", () => work.width = Math.Max(5d, work.width - 5d),
                () => work.width = Math.Min(Math.Max(work.length, 10d), work.width + 5d));
            work.width = Math.Min(work.width, work.length);
            Stepper("Heading", work.heading.ToString("000") + "°", () => SetHeading(work.heading - 15f), () => SetHeading(work.heading + 15f));

            GUILayout.BeginHorizontal();
            GUILayout.Label("Height", GUILayout.Width(70));
            foreach (double step in new[] { -1d, -0.1d })
            {
                if (GUILayout.Button(step.ToString("+0.#;-0.#"), GUILayout.Width(36)))
                {
                    SetAltitude(work.altitude + step);
                }
            }
            GUILayout.Label((work.altitude - groundAtCenter).ToString("+0.0;-0.0") + " m", GUILayout.Width(60));
            foreach (double step in new[] { 0.1d, 1d })
            {
                if (GUILayout.Button(step.ToString("+0.#;-0.#"), GUILayout.Width(36)))
                {
                    SetAltitude(work.altitude + step);
                }
            }
            if (GUILayout.Button(new GUIContent("Ground", "The height of the ground at the center"), GUILayout.Width(55)))
            {
                SetAltitude(groundAtCenter);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Gizmo", GUILayout.Width(70));
            if (GUILayout.Toggle(!rotateTool, "Move", "Button") && rotateTool)
            {
                rotateTool = false;
                AttachGizmo();
            }
            if (GUILayout.Toggle(rotateTool, "Rotate", "Button") && !rotateTool)
            {
                rotateTool = true;
                AttachGizmo();
            }
            Vessel vessel = FlightGlobals.ActiveVessel;
            if (vessel != null && GUILayout.Button(new GUIContent("To vessel", "Put it in front of the active vessel, along its heading")))
            {
                Ahead(vessel, 15d + work.length / 2d, out work.latitude, out work.longitude);
                work.heading = FlightGlobals.ship_heading;
                work.altitude = GroundHeight(body, work.latitude, work.longitude);
                PlacePivot();
                AttachGizmo();
                Changed();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("<color=#ff6050>Cut</color>: up to " + cutMax.ToString("0.0") + " m, " + cutVolume.ToString("N0") + " m³" +
                "     <color=#5090ff>Fill</color>: up to " + fillMax.ToString("0.0") + " m, " + fillVolume.ToString("N0") + " m³");
            GUILayout.Label("<color=#ff8040>Changed ground</color>: " + (2d * areaHalfLength).ToString("0") + " × " + (2d * areaHalfWidth).ToString("0") +
                " m (the terrain is levelled beyond the slab to its next vertices). No vessels may stand there when the work is finished.");
            if (vesselsInArea.Count > 0)
            {
                GUILayout.Label("<color=#ff8040>In it now: " + string.Join(", ", vesselsInArea.Select(v => v.vesselName)) + "</color>");
            }
            GUILayout.Label("Work: " + work.HoursNeeded.ToString("0.#") + " engineer hours" +
                (original != null && original.workDone > 0d ? " (" + Math.Min(original.workDone, work.HoursNeeded).ToString("0.#") + " done)" : ""));
            GUILayout.Label("<size=11>Terrain detail level " + (body.pqsController?.maxLevel ?? 0) + ": map decals at least " +
                TerrainWork.MinDecalRadius(body).ToString("0") + " m radius</size>");
            GUILayout.Label("<size=11>Drag the gizmo's arrows to move it (the up arrow sets the height), or its ring to turn it. " +
                "When it's done, a ground slab with a sloped edge gives the exact level ground.</size>");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(original != null ? "Change" : "Plan"))
            {
                Commit();
            }
            if (GUILayout.Button("Cancel"))
            {
                Close();
            }
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        private void Stepper(string label, string value, Action down, Action up)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(70));
            if (GUILayout.Button("–", GUILayout.Width(30)))
            {
                down();
                Changed();
            }
            GUILayout.Label(value, GUILayout.Width(70));
            if (GUILayout.Button("+", GUILayout.Width(30)))
            {
                up();
                Changed();
            }
            GUILayout.EndHorizontal();
        }

        private void SetHeading(float heading)
        {
            work.heading = (heading % 360f + 360f) % 360f;
            PlacePivot();
            AttachGizmo();
            Changed();
        }

        private void SetAltitude(double altitude)
        {
            work.altitude = altitude;
            PlacePivot();
            Changed();
        }

        private void Changed()
        {
            dirty = true;
        }

        private void Commit()
        {
            FootholdScenario scenario = FootholdScenario.Instance;
            if (original != null)
            {
                original.kind = work.kind;
                original.latitude = work.latitude;
                original.longitude = work.longitude;
                original.heading = work.heading;
                original.length = work.length;
                original.width = work.width;
                original.altitude = work.altitude;
                original.workDone = Math.Min(original.workDone, original.HoursNeeded);
                Log.Screen(original.Title + " changed");
            }
            else
            {
                Vector3d middle = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
                work.groupName = colonyGroup ?? NearestOutpostGroup(body, middle) ?? NewOutpostName(body);
                if (scenario.AddTerrainWork(work) != null)
                {
                    Log.Screen(work.Title + " planned: " + work.HoursNeeded.ToString("0.#") + " hours of work");
                }
            }
            work = null;        // planned: Close mustn't treat it as the preview any more
            Close();
        }

        /// <summary>The outpost with terrain work within a kilometer, or null</summary>
        public static string NearestOutpostGroup(CelestialBody body, Vector3d here)
        {
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == body.name))
            {
                if (FootholdScenario.Instance.Colonies.Any(c => c.bodyName == body.name && c.groupName == outpost.groupName))
                {
                    continue;
                }
                foreach (TerrainWork other in outpost.terrainWorks)
                {
                    if (Vector3d.Distance(body.GetWorldSurfacePosition(other.latitude, other.longitude, other.altitude), here) < 1000d)
                    {
                        return outpost.groupName;
                    }
                }
            }
            return null;
        }

        public static string NewOutpostName(CelestialBody body)
        {
            string name = body.displayName.Replace("^N", "") + " Outpost";
            string unique = name;
            for (int i = 2; FootholdScenario.Instance.GetOutpost(body.name, unique) != null || KerbalKonstructs.API.GetGroupCenter(unique, body.name) != null; i++)
            {
                unique = name + " " + i;
            }
            return unique;
        }


        // ------------------------------------------------------------------------------------------- gizmos

        /// <summary>The pivot at the work's center, at its height, turned to its heading (forward: along the work)</summary>
        private void PlacePivot()
        {
            Vector3d middle = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
            Frame(body, middle, work.heading, out Vector3d up, out Vector3d along, out Vector3d _);
            pivot.transform.position = middle;
            pivot.transform.rotation = Quaternion.LookRotation(along, up);
        }

        private void AttachGizmo()
        {
            DetachGizmos();
            if (pivot == null)
            {
                return;
            }
            Camera camera = FlightCamera.fetch.mainCamera;
            if (rotateTool)
            {
                rotateGizmo = EditorGizmos.GizmoRotate.Attach(pivot.transform, pivot.transform.position, Quaternion.identity, OnRotate, OnRotated, camera);
                rotateGizmo.SetCoordSystem(Space.Self);
                rotateGizmo.useAngleSnap = false;
                // only the ring around the up axis
                if (handlesField?.GetValue(rotateGizmo) is EditorGizmos.GizmoRotateHandle[] handles && axisField != null)
                {
                    foreach (EditorGizmos.GizmoRotateHandle handle in handles)
                    {
                        Vector3 axis = (Vector3)axisField.GetValue(handle);
                        if (Mathf.Abs(Vector3.Dot(axis.normalized, Vector3.up)) < 0.9f)
                        {
                            handle.gameObject.SetActive(false);
                        }
                    }
                }
                SetLayer(rotateGizmo.gameObject);
            }
            else
            {
                moveGizmo = EditorGizmos.GizmoOffset.Attach(pivot.transform, Quaternion.identity, OnMove, OnMoved, camera);
                moveGizmo.SetCoordSystem(Space.Self);
                SetLayer(moveGizmo.gameObject);
            }
        }

        private void DetachGizmos()
        {
            if (moveGizmo != null)
            {
                moveGizmo.Detach();
                moveGizmo = null;
            }
            if (rotateGizmo != null)
            {
                rotateGizmo.Detach();
                rotateGizmo = null;
            }
        }

        private static void SetLayer(GameObject gizmo)
        {
            foreach (Transform t in gizmo.GetComponentsInChildren<Transform>(true))
            {
                Collider collider = t.GetComponent<Collider>();
                if (collider != null && collider.isTrigger)
                {
                    continue;
                }
                t.gameObject.layer = gizmoLayer;
            }
        }

        /// <summary>A camera that draws the gizmo layer over everything (KK's, if it made one)</summary>
        private static void SetupCamera()
        {
            FlightCamera flightCamera = FlightCamera.fetch;
            if (flightCamera == null || flightCamera.cameras.Any(c => c != null && c.cullingMask == 1 << gizmoLayer))
            {
                return;
            }
            GameObject go = new GameObject("Foothold gizmo camera");
            Camera camera = go.AddComponent<Camera>();
            camera.CopyFrom(flightCamera.mainCamera);
            camera.cullingMask = 1 << gizmoLayer;
            camera.depth = 1;
            camera.farClipPlane = 250000;
            camera.depthTextureMode = DepthTextureMode.None;
            go.transform.position = flightCamera.transform.position;
            go.transform.rotation = flightCamera.transform.rotation;
            go.transform.parent = flightCamera.transform;
            List<Camera> cameras = flightCamera.cameras.ToList();
            cameras.Add(camera);
            flightCamera.cameras = cameras.ToArray();
        }

        private void OnMove(Vector3 offset)
        {
            if (!dragging)
            {
                dragging = true;
                dragStart = pivot.transform.position;
            }
            pivot.transform.position = dragStart + offset;
            ReadPivot();
        }

        private void OnMoved(Vector3 offset)
        {
            OnMove(offset);
            dragging = false;
            PlacePivot();
            AttachGizmo();
        }

        private void OnRotate(Quaternion rotation)
        {
            if (!dragging)
            {
                dragging = true;
                dragHeading = work.heading;
            }
            work.heading = (dragHeading + AngleAround(rotation, pivot.transform.up) + 360f) % 360f;
            Changed();
        }

        private void OnRotated(Quaternion rotation)
        {
            OnRotate(rotation);
            dragging = false;
            PlacePivot();
            AttachGizmo();
        }

        private void ReadPivot()
        {
            Vector3d position = pivot.transform.position;
            work.latitude = body.GetLatitude(position);
            work.longitude = body.GetLongitude(position);
            work.altitude = body.GetAltitude(position);
            Changed();
        }

        private static float AngleAround(Quaternion rotation, Vector3 axis)
        {
            rotation.ToAngleAxis(out float angle, out Vector3 rotationAxis);
            if (float.IsNaN(angle) || float.IsInfinity(rotationAxis.x))
            {
                return 0f;
            }
            if (angle > 180f)
            {
                angle -= 360f;
            }
            return Vector3.Dot(rotationAxis, axis) >= 0f ? angle : -angle;
        }


        // ------------------------------------------------------------------------------------------- preview

        /// <summary>Up, along the heading and across (to the right) at a spot</summary>
        internal static void Frame(CelestialBody body, Vector3d position, double heading, out Vector3d up, out Vector3d along, out Vector3d across)
        {
            up = (position - body.position).normalized;
            Vector3d north = Vector3d.Exclude(up, body.transform.up).normalized;
            Vector3d east = Vector3d.Cross(up, north).normalized;
            double h = heading * Math.PI / 180d;
            along = (north * Math.Cos(h) + east * Math.Sin(h)).normalized;
            across = Vector3d.Cross(up, along).normalized;
        }

        /// <summary>
        /// The drape: a grid over the work that lies on the future level surface where the ground is filled up (blue)
        /// and on the ground where it's cut away (red), green where it's level already; the outline on the terrain;
        /// cut and fill
        /// </summary>
        private void Rebuild()
        {
            Transform frame = body.transform;
            Vector3d middle = body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude);
            Frame(body, middle, work.heading, out Vector3d _, out Vector3d along, out Vector3d across);
            groundAtCenter = GroundHeight(body, work.latitude, work.longitude);

            double l = work.length, w = work.width;
            double step = Math.Max(1d, Math.Max(l, w) / 48d);
            int nl = Math.Max(2, (int)Math.Ceiling(l / step)), nw = Math.Max(2, (int)Math.Ceiling(w / step));
            double cellArea = (l / nl) * (w / nw);
            Vector3[] vertices = new Vector3[(nl + 1) * (nw + 1)];
            Color[] colors = new Color[vertices.Length];
            double[] diffs = new double[vertices.Length];
            cutMax = fillMax = cutVolume = fillVolume = 0d;
            for (int i = 0; i <= nl; i++)
            {
                for (int j = 0; j <= nw; j++)
                {
                    Vector3d flat = middle + along * (l * ((double)i / nl - 0.5d)) + across * (w * ((double)j / nw - 0.5d));
                    double latitude = body.GetLatitude(flat), longitude = body.GetLongitude(flat);
                    double ground = GroundHeight(body, latitude, longitude);
                    double diff = work.altitude - ground;     // > 0: fill, < 0: cut
                    int k = i * (nw + 1) + j;
                    diffs[k] = diff;
                    vertices[k] = frame.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, Math.Max(ground, work.altitude) + drapeLift));
                    colors[k] = Shade(diff);
                }
            }
            for (int i = 0; i < nl; i++)
            {
                for (int j = 0; j < nw; j++)
                {
                    double d = (diffs[i * (nw + 1) + j] + diffs[i * (nw + 1) + j + 1] + diffs[(i + 1) * (nw + 1) + j] + diffs[(i + 1) * (nw + 1) + j + 1]) / 4d;
                    if (d > 0d)
                    {
                        fillVolume += d * cellArea;
                    }
                    else
                    {
                        cutVolume -= d * cellArea;
                    }
                }
            }
            foreach (double d in diffs)
            {
                fillMax = Math.Max(fillMax, d);
                cutMax = Math.Max(cutMax, -d);
            }

            int[] triangles = new int[nl * nw * 6];
            int t = 0;
            for (int i = 0; i < nl; i++)
            {
                for (int j = 0; j < nw; j++)
                {
                    int a = i * (nw + 1) + j, b = a + 1, c = a + nw + 1, d = c + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                    triangles[t++] = b; triangles[t++] = d; triangles[t++] = c;
                }
            }
            drapeMesh.Clear();
            drapeMesh.vertices = vertices;
            drapeMesh.colors = colors;
            drapeMesh.triangles = triangles;
            drapeMesh.RecalculateBounds();

            // the outline: a point every few meters, on top of whichever is higher
            List<Vector3> points = new List<Vector3>();
            Vector2d[] corners = { new Vector2d(-l / 2, -w / 2), new Vector2d(l / 2, -w / 2), new Vector2d(l / 2, w / 2), new Vector2d(-l / 2, w / 2) };
            for (int c = 0; c < 4; c++)
            {
                Vector2d a = corners[c], b = corners[(c + 1) % 4];
                int steps = Math.Max(1, (int)((b - a).magnitude / 3d));
                for (int k = 0; k < steps; k++)
                {
                    Vector2d p = a + (b - a) * ((double)k / steps);
                    Vector3d flat = middle + along * p.x + across * p.y;
                    double latitude = body.GetLatitude(flat), longitude = body.GetLongitude(flat);
                    double ground = GroundHeight(body, latitude, longitude);
                    points.Add(frame.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, Math.Max(ground, work.altitude) + lineLift)));
                }
            }
            outline.positionCount = points.Count;
            outline.SetPositions(points.ToArray());

            // the changed ground
            if (work.AffectedArea(body, out areaHalfLength, out areaHalfWidth))
            {
                Vector3[] area = GroundRectangle(body, middle, along, across, areaHalfLength, areaHalfWidth, lineLift);
                areaOutline.positionCount = area.Length;
                areaOutline.SetPositions(area);
            }
            vesselsInArea = work.VesselsInArea(body);
        }

        internal static readonly Color AreaColor = new Color(1f, 0.45f, 0.2f, 0.9f);

        internal static LineRenderer NewLine(string name, Material material, Color color, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(FlightGlobals.currentMainBody.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.material = material;
            line.startColor = line.endColor = color;
            return line;
        }

        /// <summary>A rectangle lying on the ground (a point every few meters), in the body's frame</summary>
        internal static Vector3[] GroundRectangle(CelestialBody body, Vector3d middle, Vector3d along, Vector3d across, double halfLength, double halfWidth, float lift)
        {
            List<Vector3> points = new List<Vector3>();
            Vector2d[] corners = { new Vector2d(-halfLength, -halfWidth), new Vector2d(halfLength, -halfWidth), new Vector2d(halfLength, halfWidth), new Vector2d(-halfLength, halfWidth) };
            for (int c = 0; c < 4; c++)
            {
                Vector2d a = corners[c], b = corners[(c + 1) % 4];
                int steps = Math.Max(1, (int)((b - a).magnitude / 4d));
                for (int k = 0; k < steps; k++)
                {
                    Vector2d p = a + (b - a) * ((double)k / steps);
                    Vector3d flat = middle + along * p.x + across * p.y;
                    double latitude = body.GetLatitude(flat), longitude = body.GetLongitude(flat);
                    points.Add(body.transform.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, GroundHeight(body, latitude, longitude) + lift)));
                }
            }
            return points.ToArray();
        }

        /// <summary>
        /// The height of the ground as it's drawn and driven on: the terrain collider (a raycast down), which is flat
        /// between the terrain's vertices, where the PQS height (TerrainWork.TerrainHeight) is curved; the PQS height
        /// where there's no collider (far away)
        /// </summary>
        internal static double GroundHeight(CelestialBody body, double latitude, double longitude)
        {
            double pqs = TerrainWork.TerrainHeight(body, latitude, longitude);
            Vector3d top = body.GetWorldSurfacePosition(latitude, longitude, pqs + 100d);
            Vector3 down = -(Vector3)(top - body.position).normalized;
            if (Physics.Raycast(top, down, out RaycastHit hit, 300f, 1 << 15, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<PQ>() != null)
            {
                return body.GetAltitude(hit.point);
            }
            return pqs;
        }

        /// <summary>Vertex colours with alpha, no lighting, both sides, the given depth test and opacity</summary>
        private static Material PreviewMaterial(CompareFunction zTest, float opacity)
        {
            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                Material fallback = new Material(Shader.Find("KSP/Particles/Alpha Blended"));
                fallback.mainTexture = Texture2D.whiteTexture;
                return fallback;
            }
            Material m = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_Cull", (int)CullMode.Off);
            m.SetInt("_ZWrite", 0);
            m.SetInt("_ZTest", (int)zTest);
            m.color = new Color(1f, 1f, 1f, opacity);
            m.renderQueue = 3100;
            return m;
        }

        private static Color Shade(double diff)
        {
            const double level = 0.3d;
            if (Math.Abs(diff) <= level)
            {
                return new Color(0.3f, 0.9f, 0.35f, 0.4f);
            }
            float strength = Mathf.Clamp01((float)((Math.Abs(diff) - level) / 4d));
            return diff > 0d
                ? new Color(0.2f, 0.45f + 0.15f * (1f - strength), 1f, 0.35f + 0.3f * strength)      // fill
                : new Color(1f, 0.35f * (1f - strength), 0.2f, 0.35f + 0.3f * strength);             // cut
        }
    }
}

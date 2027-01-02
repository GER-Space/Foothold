using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs;
using KerbalKonstructs.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

namespace Foothold
{
    /// <summary>
    /// The hex grid while a building is placed or moved: cells lying on the ground, in the group's frame (so they
    /// follow the floating origin), around the colony's buildings, whose whole and half cells are outlined in grey.
    /// For a building of one cell (roads, tunnels, lights) every cell is coloured by whether it can go there: green
    /// yes, yellow yes, but it isn't next to the colony yet, red no (taken, also when only half of the cell is, or too
    /// far away). Blue arrows show the airlocks of buildings that don't have one on every side, while a tunnel or a building
    /// that needs one is placed: a tunnel has to start there. The building's own cells and those under the mouse are coloured the same way for every size.
    /// A click on a cell puts the building there; a click on the cell it is in places it ("Place here" in KK's editor).
    /// </summary>
    public class HexGridOverlay : MonoBehaviour
    {
        private const int margin = 3;
        private const int searchRings = 16;                 // for a free cell: about the reach of KK's editor (250 m)
        private const float lift = 0.35f;
        private const float width = 0.18f;
        private const float platformTop = 0.6f;             // of every building with a base, above its origin (tools/models)
        private const float dragPixels = 6f;                // the mouse may move this far during a click
        private const float maxDistance = 5000f;            // from the camera to the cell under the mouse
        private const int sceneryLayer = 15;                // terrain and statics
        private static readonly Color gridColor = new Color(1f, 1f, 1f, 0.25f);
        private static readonly Color usedColor = new Color(0.7f, 0.7f, 0.7f, 0.7f);
        private static readonly Color airlockColor = new Color(0.3f, 0.75f, 1f, 0.95f);

        private GroupCenter center;
        private Colony colony;
        private BuildingDefinition definition;
        private string uuid;
        private Material lineMaterial, fillMaterial, fillBehind;

        private class Cell
        {
            public LineRenderer line;
            /// <summary>The middle, then points along the edge: the coloured area</summary>
            public Vector3[] area;
            public CellUse use;
        }

        private readonly Dictionary<HexCoord, Cell> cells = new Dictionary<HexCoord, Cell>();
        // the top of the buildings' bases, in the group's frame: there the grid lies on them
        private readonly Dictionary<HexCoord, float> covered = new Dictionary<HexCoord, float>();
        // the outlines of the buildings' cells; those of the building being placed and of its place under the mouse
        private readonly List<LineRenderer> used = new List<LineRenderer>(), marks = new List<LineRenderer>();
        private Mesh cellArea, markArea;

        private PlacementCheck check;

        /// <summary>A building of another colony close by, whose grid is a different one: a circle around it</summary>
        private struct Foreign
        {
            public string title;
            public Vector2 middle;
            public float radius;
        }

        private readonly List<Foreign> foreign = new List<Foreign>();
        private int colonyState;
        private float nextCheck;
        private HexCoord? standing, pointed;
        private float heading, markedHeading;
        private bool pressed;
        private Vector3 pressedAt;
        private readonly RaycastHit[] hits = new RaycastHit[32];

        private bool OneCell => definition == null || definition.side == 1;


        // ------------------------------------------------------------------------------------------- the grid

        internal void Setup(GroupCenter groupCenter, Colony target, BuildingDefinition placing, string placingUuid)
        {
            center = groupCenter;
            colony = target;
            definition = placing;
            uuid = placingUuid;
            transform.SetParent(center.gameObject.transform, false);
            lineMaterial = new Material(Shader.Find("KSP/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default"));
            // the areas: weaker where something is in front of them
            fillMaterial = TerrainPlanner.PreviewMaterial(CompareFunction.LessEqual, 1f);
            fillBehind = TerrainPlanner.PreviewMaterial(CompareFunction.Greater, 0.3f);
            cellArea = NewArea("cells");
            markArea = NewArea("marks");
            ReadColony();

            HashSet<HexCoord> area = new HashSet<HexCoord>();
            if (colony != null && colony.buildings.Count > 0)
            {
                foreach (HexCoord cell in colony.buildings.SelectMany(b => b.cell.Disk(Footprint.Reach(b.Definition) + margin)))
                {
                    area.Add(cell);
                }
            }
            else
            {
                // around the spot the static is at (an outpost's group center can be far away)
                foreach (HexCoord cell in HexCoord.FromLocal(Spot(new HexCoord(0, 0), true), FootholdSettings.cellEdge).Disk(margin + Footprint.Reach(definition)))
                {
                    area.Add(cell);
                }
            }
            foreach (HexCoord cell in area)
            {
                AddCell(cell);
            }
            ColorCells();
        }

        /// <summary>The colony's other buildings: their cells, their height, who passes the connection on</summary>
        private void ReadColony()
        {
            foreach (LineRenderer line in used)
            {
                Destroy(line.gameObject);
            }
            used.Clear();
            covered.Clear();
            List<PlacementCheck.Taken> taken = new List<PlacementCheck.Taken>();
            foreach (Building building in Others())
            {
                List<CellPart> parts = building.Parts;
                taken.Add(new PlacementCheck.Taken
                {
                    title = building.Definition?.title ?? building.definitionName,
                    parts = parts,
                    network = building.connected && building.state == BuildingState.Active && building.Definition?.requiresColony != false
                });
                StaticInstance instance = API.getStaticInstanceByUUID(building.uuid);
                if (instance?.gameObject == null)
                {
                    continue;
                }
                float top = instance.gameObject.transform.localPosition.y + platformTop + 0.15f;
                foreach (CellPart part in parts)
                {
                    covered[part.cell] = covered.TryGetValue(part.cell, out float other) ? Mathf.Max(top, other) : top;
                }
            }
            if (definition?.IsTunnel == true || definition?.needsTunnel == true || definition?.isCore == true)
            {
                foreach (Building building in Others().Where(b => b.Definition != null))
                {
                    used.AddRange(AirlockMarks(building.Definition, building.cell, building.heading, building.Cells.Select(c => CoveredAt(c)).DefaultIfEmpty(float.MinValue).Max()));
                }
            }
            check = new PlacementCheck(definition, taken);
            foreach (CellPart part in taken.SelectMany(t => t.parts))
            {
                used.Add(NewLine("used " + part, OnGround(part.Corners(FootholdSettings.cellEdge, 0.92f), CoveredAt(part.cell)), usedColor, width));
            }
            colonyState = ColonyState();

            foreign.Clear();
            foreach (Colony other in FootholdScenario.Instance.Colonies.Where(c => c != colony && c.bodyName == center.CelestialBody.name))
            {
                foreach (Building building in other.buildings.Where(b => b.uuid != uuid && b.Definition != null))
                {
                    GameObject standing = API.getStaticInstanceByUUID(building.uuid)?.gameObject;
                    Vector3 local = standing != null ? center.gameObject.transform.InverseTransformPoint(standing.transform.position) : Vector3.zero;
                    if (standing != null && local.magnitude < 2000f)
                    {
                        foreign.Add(new Foreign { title = building.Definition.title + " of " + other.groupName, middle = new Vector2(local.x, local.z), radius = Radius(building.Definition) });
                    }
                }
            }
        }

        /// <summary>An arrow out of each of a building's airlocks (none for one that has them on every side)</summary>
        private IEnumerable<LineRenderer> AirlockMarks(BuildingDefinition d, HexCoord at, float turned, float top)
        {
            foreach (AirlockPlace airlock in d.airlocks)
            {
                float edge = FootholdSettings.cellEdge;
                HexCoord cell = airlock.At(at, turned, out int facing);
                float angle = HexCoord.DirectionAngle(facing) * Mathf.Deg2Rad;
                Vector3 ahead = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), aside = new Vector3(-ahead.z, 0f, ahead.x);
                Vector3 port = cell.ToLocal(edge) + ahead * (edge * Mathf.Sqrt(3f) / 2f);
                yield return NewLine("airlock " + cell, OnGround(new[]
                {
                    port - ahead * (0.35f * edge) + aside * (0.22f * edge), port + ahead * (0.25f * edge) + aside * (0.22f * edge), port + ahead * (0.25f * edge) + aside * (0.45f * edge),
                    port + ahead * (0.75f * edge),
                    port + ahead * (0.25f * edge) - aside * (0.45f * edge), port + ahead * (0.25f * edge) - aside * (0.22f * edge), port - ahead * (0.35f * edge) - aside * (0.22f * edge)
                }, top), airlockColor, width * 1.6f);
            }
        }

        /// <summary>From the middle of a six-sided base to its corners</summary>
        private static float Radius(BuildingDefinition d) => (d != null ? d.side : 1) * FootholdSettings.cellEdge;

        /// <summary>The other buildings of the colony, or of the outpost</summary>
        private IEnumerable<Building> Others() =>
            (colony?.buildings ?? FootholdScenario.Instance.GetOutpost(center.CelestialBody.name, center.Group)?.buildings ?? Enumerable.Empty<Building>()).Where(b => b.uuid != uuid);

        /// <summary>Changes when a building came, went, was finished or connected (time goes on while placing)</summary>
        private int ColonyState()
        {
            int state = 17;
            foreach (Building building in Others())
            {
                unchecked
                {
                    state = state * 31 + building.uuid.GetHashCode();
                    state = state * 31 + building.cell.GetHashCode();
                    state = state * 31 + (building.connected ? 2 : 0) + (building.state == BuildingState.Active ? 1 : 0);
                }
            }
            return state;
        }

        private float CoveredAt(HexCoord cell) => covered.TryGetValue(cell, out float top) ? top : float.MinValue;

        private bool AddCell(HexCoord cell)
        {
            if (cells.ContainsKey(cell))
            {
                return false;
            }
            CellPart whole = new CellPart(cell);
            float top = CoveredAt(cell);
            cells[cell] = new Cell
            {
                line = NewLine("cell " + cell, OnGround(whole.Corners(FootholdSettings.cellEdge, 0.97f), top), gridColor, width),
                area = OneCell ? OnGround(Area(whole, 0.95f), top) : null
            };
            return true;
        }

        private static Color ColorOf(CellUse use, float alpha)
        {
            switch (use)
            {
                case CellUse.Good: return new Color(0.2f, 0.95f, 0.3f, alpha);
                case CellUse.Unconnected: return new Color(1f, 0.8f, 0.15f, alpha);
                default: return new Color(1f, 0.15f, 0.1f, alpha);
            }
        }

        /// <summary>Whether the building can go to a cell: free (PlacementCheck) and within the reach of KK's editor</summary>
        private CellUse UseOf(HexCoord cell, out string why)
        {
            CellUse use = check.At(cell, heading, out why);
            if (use != CellUse.Blocked && !API.IsPlacementInRange(uuid, Spot(cell)))
            {
                why = "Too far away from where it was put first";
                return CellUse.Blocked;
            }
            if (use != CellUse.Blocked && foreign.Count > 0)
            {
                Vector3 local = cell.ToLocal(FootholdSettings.cellEdge);
                Vector2 middle = new Vector2(local.x, local.z);
                Foreign near = foreign.FirstOrDefault(f => (f.middle - middle).magnitude < f.radius + Radius(definition));
                if (near.title != null)
                {
                    why = near.title + " is in the way";
                    return CellUse.Blocked;
                }
            }
            return use;
        }

        /// <summary>The cell's middle in the group's frame, at the height the building has now; own: where the building is</summary>
        private Vector3 Spot(HexCoord cell, bool own = false)
        {
            Vector3 spot = cell.ToLocal(FootholdSettings.cellEdge);
            GameObject placing = API.getStaticInstanceByUUID(uuid)?.gameObject;
            if (own && placing != null)
            {
                return placing.transform.localPosition;
            }
            spot.y = placing != null ? placing.transform.localPosition.y : 0f;
            return spot;
        }

        private void ColorCells()
        {
            if (!OneCell)
            {
                return;
            }
            List<KeyValuePair<Vector3[], Color>> areas = new List<KeyValuePair<Vector3[], Color>>();
            foreach (KeyValuePair<HexCoord, Cell> pair in cells)
            {
                Cell cell = pair.Value;
                cell.use = UseOf(pair.Key, out string _);
                cell.line.startColor = cell.line.endColor = ColorOf(cell.use, 0.5f);
                areas.Add(new KeyValuePair<Vector3[], Color>(cell.area, ColorOf(cell.use, cell.use == CellUse.Good ? 0.28f : 0.22f)));
            }
            Fill(cellArea, areas);
        }


        // ------------------------------------------------------------------------------------------- the mouse

        private void Update()
        {
            StaticInstance instance = API.getStaticInstanceByUUID(uuid);
            if (instance?.gameObject == null || center?.gameObject == null)
            {
                return;
            }
            if (findFreeCellIn > 0 && --findFreeCellIn == 0)
            {
                MoveToFree();
            }
            bool changed = false;
            if (Time.unscaledTime >= nextCheck)
            {
                nextCheck = Time.unscaledTime + 1f;
                if (ColonyState() != colonyState)
                {
                    ReadColony();
                    ColorCells();
                    changed = true;
                }
            }
            HexCoord now = HexCoord.FromLocal(instance.gameObject.transform.localPosition, FootholdSettings.cellEdge);
            heading = Building.HeadingOf(instance);
            HexCoord? mouse = CellUnderMouse(out Ray ray);
            if (changed || standing != now || pointed != mouse || Mathf.Abs(Mathf.DeltaAngle(heading, markedHeading)) > 1f)
            {
                markedHeading = heading;
                standing = now;
                pointed = mouse;
                Mark(instance);
            }

            if (Input.GetMouseButtonDown(0))
            {
                pressed = mouse.HasValue && !OnGizmo(ray);
                pressedAt = Input.mousePosition;
            }
            if (Input.GetMouseButtonUp(0) && pressed)
            {
                pressed = false;
                if (mouse.HasValue && (Input.mousePosition - pressedAt).magnitude <= dragPixels)
                {
                    Click(mouse.Value);
                }
            }
        }

        /// <summary>Why the building can't be placed where it is now, or null (for "Place here" in KK's editor)</summary>
        internal string Problem(StaticInstance instance)
        {
            if (instance?.gameObject == null || check == null)
            {
                return null;
            }
            heading = Building.HeadingOf(instance);
            HexCoord cell = HexCoord.FromLocal(instance.gameObject.transform.localPosition, FootholdSettings.cellEdge);
            return UseOf(cell, out string why) == CellUse.Blocked ? why : null;
        }

        // a new building looks for a free cell a few frames later, when KK's editor is set up for it (0: doesn't)
        private int findFreeCellIn = 0;

        internal void FindFreeCell() => findFreeCellIn = 3;

        /// <summary>
        /// Moves the building from a cell that's taken to the nearest one where it can go, best next to the colony's
        /// network
        /// </summary>
        private void MoveToFree()
        {
            HexCoord start = HexCoord.FromLocal(Spot(new HexCoord(0, 0), true), FootholdSettings.cellEdge);
            if (UseOf(start, out string _) != CellUse.Blocked)
            {
                return;
            }
            HexCoord? unconnected = null;
            for (int ring = 1; ring <= searchRings; ring++)
            {
                foreach (HexCoord cell in start.Disk(ring).Where(c => HexCoord.Distance(c, start) == ring))
                {
                    CellUse use = UseOf(cell, out string _);
                    if (use == CellUse.Good)
                    {
                        API.MovePlacedStatic(uuid, Spot(cell));
                        return;
                    }
                    if (use == CellUse.Unconnected && unconnected == null)
                    {
                        unconnected = cell;
                    }
                }
            }
            if (unconnected.HasValue)
            {
                API.MovePlacedStatic(uuid, Spot(unconnected.Value));
            }
        }

        private void Click(HexCoord cell)
        {
            if (UseOf(cell, out string why) == CellUse.Blocked)
            {
                Log.Screen(why);
                return;
            }
            if (cell != standing)
            {
                API.MovePlacedStatic(uuid, Spot(cell));
                return;
            }
            // closes the editor and with it this grid
            API.ConfirmPlacement(uuid);
        }

        /// <summary>The cell of the ground under the mouse; null over a window, in the map or above the horizon</summary>
        private HexCoord? CellUnderMouse(out Ray ray)
        {
            ray = new Ray();
            Camera camera = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            if (camera == null || MapView.MapIsEnabled || EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return null;
            }
            ray = camera.ScreenPointToRay(Input.mousePosition);
            Transform frame = center.gameObject.transform;

            // the terrain, also behind and under buildings: their cells are meant, not their roofs
            int count = Physics.RaycastNonAlloc(ray, hits, maxDistance, 1 << sceneryLayer, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 point = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance < nearest && hits[i].collider.GetComponentInParent<PQ>() != null)
                {
                    nearest = hits[i].distance;
                    point = hits[i].point;
                }
            }
            if (nearest < float.MaxValue)
            {
                return HexCoord.FromLocal(frame.InverseTransformPoint(point), FootholdSettings.cellEdge);
            }

            // no terrain collider there: the ray down to the ground's height, which is looked up again where it lands
            Vector3 from = frame.InverseTransformPoint(ray.origin), along = frame.InverseTransformDirection(ray.direction);
            if (along.y > -0.02f)
            {
                return null;
            }
            float height = Spot(new HexCoord(0, 0)).y;
            Vector3 local = Vector3.zero;
            for (int i = 0; i < 6; i++)
            {
                float t = (height - from.y) / along.y;
                if (t < 0f || t > maxDistance)
                {
                    return null;
                }
                local = from + along * t;
                height = BuildingPlacement.GroundHeight(center.CelestialBody, frame, local);
            }
            return HexCoord.FromLocal(local, FootholdSettings.cellEdge);
        }

        /// <summary>The mouse is on an arrow or ring of the editor's gizmo: that's a drag, not a click on the ground</summary>
        private bool OnGizmo(Ray ray)
        {
            return Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide).Any(hit =>
                hit.collider.GetComponentInParent<EditorGizmos.GizmoOffset>() != null || hit.collider.GetComponentInParent<EditorGizmos.GizmoRotate>() != null);
        }

        /// <summary>The cells of the building where it is, and where a click would put it</summary>
        private void Mark(StaticInstance instance)
        {
            foreach (LineRenderer line in marks)
            {
                Destroy(line.gameObject);
            }
            marks.Clear();
            List<KeyValuePair<Vector3[], Color>> areas = new List<KeyValuePair<Vector3[], Color>>();
            bool added = false;
            foreach (HexCoord at in new[] { standing, pointed }.Where(c => c.HasValue).Select(c => c.Value).Distinct())
            {
                CellUse use = UseOf(at, out string _);
                bool here = at == standing;
                float own = here ? instance.gameObject.transform.localPosition.y + platformTop + 0.2f : float.MinValue;
                foreach (CellPart part in Footprint.Of(definition, at, heading))
                {
                    if (here)
                    {
                        added |= AddCell(part.cell);
                    }
                    float top = Mathf.Max(own, CoveredAt(part.cell) + 0.05f);
                    marks.Add(NewLine("mark " + part, OnGround(part.Corners(FootholdSettings.cellEdge, 0.92f), top), ColorOf(use, 0.95f), width * (here ? 1.6f : 2f)));
                    areas.Add(new KeyValuePair<Vector3[], Color>(OnGround(Area(part, 0.92f), top), ColorOf(use, here ? 0.2f : 0.4f)));
                }
                if (definition != null)
                {
                    marks.AddRange(AirlockMarks(definition, at, heading, own));
                }
            }
            Fill(markArea, areas);
            if (added)
            {
                ColorCells();
            }
        }


        // ------------------------------------------------------------------------------------------- drawing

        /// <summary>The middle of a whole or half cell, then its corners and the middles of its edges (the ground isn't flat)</summary>
        private static Vector3[] Area(CellPart part, float scale)
        {
            Vector3[] corners = part.Corners(FootholdSettings.cellEdge, scale);
            Vector3[] area = new Vector3[corners.Length * 2 + 1];
            for (int i = 0; i < corners.Length; i++)
            {
                area[0] += corners[i] / corners.Length;
                area[2 * i + 1] = corners[i];
                area[2 * i + 2] = (corners[i] + corners[(i + 1) % corners.Length]) / 2f;
            }
            return area;
        }

        /// <summary>Points of the grid plane moved onto the ground (a bit above it), or up to top where something covers it</summary>
        private Vector3[] OnGround(Vector3[] points, float top)
        {
            Transform frame = center.gameObject.transform;
            Vector3[] result = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float ground = BuildingPlacement.GroundHeight(center.CelestialBody, frame, points[i]) + lift;
                result[i] = new Vector3(points[i].x, Mathf.Max(ground, top), points[i].z);
            }
            return result;
        }

        private LineRenderer NewLine(string name, Vector3[] points, Color color, float lineWidth)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = lineWidth;
            line.sharedMaterial = lineMaterial;
            line.positionCount = points.Length;
            line.SetPositions(points);
            line.startColor = line.endColor = color;
            return line;
        }

        private Mesh NewArea(string name)
        {
            Mesh mesh = new Mesh { name = "Foothold grid " + name, indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { fillMaterial, fillBehind };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }

        /// <summary>Areas (their middle first, then around) in their colours</summary>
        private static void Fill(Mesh mesh, List<KeyValuePair<Vector3[], Color>> areas)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> triangles = new List<int>();
            foreach (KeyValuePair<Vector3[], Color> area in areas)
            {
                int first = vertices.Count, around = area.Key.Length - 1;
                vertices.AddRange(area.Key);
                colors.AddRange(Enumerable.Repeat(area.Value, area.Key.Length));
                for (int i = 0; i < around; i++)
                {
                    triangles.Add(first);
                    triangles.Add(first + 1 + (i + 1) % around);
                    triangles.Add(first + 1 + i);
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            foreach (Object made in new Object[] { lineMaterial, fillMaterial, fillBehind, cellArea, markArea })
            {
                if (made != null)
                {
                    Destroy(made);
                }
            }
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs;
using KerbalKonstructs.Core;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Placing a building with KK's career placement editor (API.SpawnObject with PlacementOptions): the static goes
    /// into the colony's group (a new group for a new colony's core), snaps to the centre of a hex cell, turns in
    /// 60° steps and moves one cell per key press. Meanwhile a hex grid lies on the ground around the colony: the
    /// cells of the buildings in grey, the new building's cells in green where it can go (free, and next to the
    /// colony's network), red where it can't.
    /// </summary>
    public static class BuildingPlacement
    {
        public static bool Active => grid != null;

        private static HexGridOverlay grid;
        private static BuildingDefinition placing;
        private static string placingUuid;

        /// <summary>The building being placed or moved now, or null</summary>
        public static BuildingDefinition Placing => Active ? placing : null;
        /// <summary>The UUID of its static, or null</summary>
        public static string PlacingUuid => Active ? placingUuid : null;
        private static Colony colony;
        // moving a building that stands already (its static stays when the editor closes without placing)
        private static bool moving;
        // height above the ground the building keeps from cell to cell (NaN: take it from where it is first)
        private static double heightAboveGround = double.NaN;
        private static HexCoord? lastSnapCell;

        /// <summary>Distance between the centres of neighbouring cells: one move step</summary>
        private static float CellStep => FootholdSettings.cellEdge * Mathf.Sqrt(3f);


        /// <summary>Why the building can't be placed from this vessel, or null</summary>
        public static string CannotPlace(BuildingDefinition definition, Colony target, Vessel vessel)
        {
            if (Active)
            {
                return "already placing a building";
            }
            if (vessel == null || !ColonistTransfer.OnGround(vessel))
            {
                return "land first";
            }
            if (target == null && !definition.isCore && definition.requiresColony)
            {
                return "found a colony with a core building first";
            }
            if (target != null && definition.isCore && target.buildings.Any(b => b.Definition?.isCore == true))
            {
                return "the colony has a core building";
            }
            return null;
        }


        /// <summary>Spawns the building's static at the vessel and opens KK's placement editor for it</summary>
        public static void Start(BuildingDefinition definition, Colony target, Vessel vessel, LayoutDefinition layout = null)
        {
            string reason = CannotPlace(definition, target, vessel);
            if (reason != null)
            {
                Log.Screen("Can't place " + definition.title + ": " + reason);
                return;
            }
            placing = definition;
            colony = target;
            moving = false;
            lastSnapCell = null;
            // more buildings: at the colony's center, as high above the ground as its core (or first building)
            heightAboveGround = target != null ? ReferenceHeight(target) : double.NaN;
            string groupName = target != null ? target.groupName : NewColonyName(vessel.mainBody);
            PlacementOptions options = Options(groupName);
            options.spawnAtGroupCenter = target != null;
            string uuid = API.SpawnObject(definition.model, options);
            if (uuid == null)
            {
                placing = null;
                colony = null;
                return;
            }
            FootholdScenario.Instance.pendingConstruction.Add(uuid);
            placingUuid = uuid;
            if (layout != null && layout != definition.layouts.FirstOrDefault())
            {
                Layouts.Apply(uuid, definition, layout);
            }
            ShowGrid(groupName, vessel.mainBody.name, uuid);
        }


        /// <summary>Opens KK's placement editor for a building of the colony, to move or turn it on the grid</summary>
        public static void Move(Colony target, Building building)
        {
            if (Active)
            {
                Log.Screen("Already placing a building");
                return;
            }
            placing = building.Definition;
            colony = target;
            moving = true;
            lastSnapCell = null;
            heightAboveGround = double.NaN;
            if (placing == null || !API.EditStatic(building.uuid, Options(target.groupName)))
            {
                Log.Screen("This building can't be moved here (only buildings placed in this game, not in KK's static editor)");
                placing = null;
                colony = null;
                moving = false;
                return;
            }
            placingUuid = building.uuid;
            ShowGrid(target.groupName, target.bodyName, building.uuid);
        }

        private static PlacementOptions Options(string groupName)
        {
            return new PlacementOptions
            {
                groupName = groupName,
                headingStep = 60f,
                moveStep = CellStep,
                snapPosition = Snap,
                onClosed = OnClosed
            };
        }

        private static void ShowGrid(string groupName, string bodyName, string uuid)
        {
            GroupCenter center = API.GetGroupCenter(groupName, bodyName);
            if (center?.gameObject == null)
            {
                Log.UserWarning("No group center for " + groupName);
                return;
            }
            grid = new GameObject("Foothold hex grid").AddComponent<HexGridOverlay>();
            grid.Setup(center, colony, placing, uuid);
        }


        /// <summary>
        /// The centre of the cell under the position (group-local), the same height above the ground in every cell.
        /// Raised or lowered in KK's editor (same cell), the new height is kept from then on.
        /// </summary>
        private static Vector3 Snap(StaticInstance instance, Vector3 local)
        {
            HexCoord cell = HexCoord.FromLocal(local, FootholdSettings.cellEdge);
            Vector3 center = cell.ToLocal(FootholdSettings.cellEdge);
            Transform frame = instance.gameObject.transform.parent;
            if (frame == null)
            {
                return new Vector3(center.x, local.y, center.z);
            }
            float ground = GroundHeight(instance.CelestialBody, frame, center);
            if (double.IsNaN(heightAboveGround) || lastSnapCell == cell)
            {
                heightAboveGround = local.y - ground;
            }
            lastSnapCell = cell;
            return new Vector3(center.x, ground + (float)heightAboveGround, center.z);
        }

        /// <summary>The terrain's height under a group-local point, in the group's frame</summary>
        private static float GroundHeight(CelestialBody body, Transform frame, Vector3 local)
        {
            Vector3d world = frame.TransformPoint(new Vector3(local.x, 0f, local.z));
            double latitude = body.GetLatitude(world);
            double longitude = body.GetLongitude(world);
            double terrain = body.TerrainAltitude(latitude, longitude, true);
            return frame.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, terrain)).y;
        }

        /// <summary>How high above the ground the colony's core (or first building) stands</summary>
        private static double ReferenceHeight(Colony target)
        {
            Building reference = target.buildings.FirstOrDefault(b => b.Definition?.isCore == true) ?? target.buildings.FirstOrDefault();
            StaticInstance instance = reference != null ? API.getStaticInstanceByUUID(reference.uuid) : null;
            if (instance?.gameObject == null || instance.CelestialBody == null)
            {
                return double.NaN;
            }
            CelestialBody body = instance.CelestialBody;
            Vector3d world = instance.gameObject.transform.position;
            double latitude = body.GetLatitude(world);
            double longitude = body.GetLongitude(world);
            return body.GetAltitude(world) - body.TerrainAltitude(latitude, longitude, true);
        }


        private static void OnClosed(StaticInstance instance, bool placed)
        {
            if (grid != null)
            {
                Object.Destroy(grid.gameObject);
                grid = null;
            }
            if (!placed && instance != null && !moving)
            {
                // a new building closed without placing: the static goes away again (a moved one is back in place)
                API.RemoveStatic(instance.UUID);
            }
            placing = null;
            placingUuid = null;
            colony = null;
            moving = false;
        }


        private static string NewColonyName(CelestialBody body)
        {
            string name = body.displayName.Replace("^N", "") + " Colony";
            string unique = name;
            for (int i = 2; API.GetGroupCenter(unique, body.name) != null; i++)
            {
                unique = name + " " + i;
            }
            return unique;
        }
    }


    /// <summary>
    /// Hex cell outlines lying on the ground, in the group's frame (so they follow the floating origin): the grid
    /// around the colony's buildings, the buildings' whole and half cells in grey, and the footprint of the building
    /// being placed in green or red.
    /// </summary>
    public class HexGridOverlay : MonoBehaviour
    {
        private const int margin = 3;
        private const float lift = 0.35f;
        private const float width = 0.18f;
        private static readonly Color gridColor = new Color(1f, 1f, 1f, 0.25f);
        private static readonly Color usedColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        private static readonly Color goodColor = new Color(0.2f, 1f, 0.3f, 0.9f);
        private static readonly Color badColor = new Color(1f, 0.25f, 0.2f, 0.9f);

        private GroupCenter center;
        private Colony colony;
        private BuildingDefinition definition;
        private string uuid;
        private Material material;
        private readonly Dictionary<HexCoord, LineRenderer> cells = new Dictionary<HexCoord, LineRenderer>();
        // outlines of the buildings' and the new building's whole and half cells, drawn over the grid
        private readonly List<LineRenderer> parts = new List<LineRenderer>();
        private HexCoord lastCell = new HexCoord(int.MinValue, 0);

        internal void Setup(GroupCenter groupCenter, Colony target, BuildingDefinition placing, string placingUuid)
        {
            center = groupCenter;
            colony = target;
            definition = placing;
            uuid = placingUuid;
            transform.SetParent(center.gameObject.transform, false);
            Shader shader = Shader.Find("KSP/Particles/Alpha Blended") ?? Shader.Find("Sprites/Default");
            material = new Material(shader);

            HashSet<HexCoord> area = new HashSet<HexCoord>();
            HexCoord origin = new HexCoord(0, 0);
            if (colony != null && colony.buildings.Count > 0)
            {
                foreach (HexCoord cell in colony.buildings.SelectMany(b => b.cell.Disk(Footprint.Reach(b.Definition) + margin)))
                {
                    area.Add(cell);
                }
            }
            else
            {
                foreach (HexCoord cell in origin.Disk(margin + Footprint.Reach(definition)))
                {
                    area.Add(cell);
                }
            }
            foreach (HexCoord cell in area)
            {
                AddCell(cell);
            }
            Recolor(null, 0f);
        }

        private LineRenderer NewLine(string name, Vector3[] points)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.material = material;
            line.positionCount = points.Length;
            line.SetPositions(points);
            return line;
        }

        private LineRenderer AddCell(HexCoord cell)
        {
            if (cells.TryGetValue(cell, out LineRenderer existing))
            {
                return existing;
            }
            LineRenderer line = NewLine("cell " + cell, OnGround(new CellPart(cell).Corners(FootholdSettings.cellEdge, 0.97f)));
            line.startColor = line.endColor = gridColor;
            cells[cell] = line;
            return line;
        }

        /// <summary>Group-local points of the grid plane moved onto the ground (a bit above it)</summary>
        private Vector3[] OnGround(Vector3[] points)
        {
            Transform frame = center.gameObject.transform;
            CelestialBody body = center.CelestialBody;
            Vector3[] result = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 world = frame.TransformPoint(points[i]);
                double latitude = body.GetLatitude(world);
                double longitude = body.GetLongitude(world);
                double ground = body.TerrainAltitude(latitude, longitude, true);
                result[i] = frame.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, ground + lift));
            }
            return result;
        }

        private void Update()
        {
            StaticInstance instance = API.getStaticInstanceByUUID(uuid);
            if (instance == null || center?.gameObject == null)
            {
                return;
            }
            HexCoord cell = HexCoord.FromLocal(instance.gameObject.transform.localPosition, FootholdSettings.cellEdge);
            float heading = Building.HeadingOf(instance);
            if (cell != lastCell)
            {
                lastCell = cell;
                Recolor(cell, heading);
            }
        }

        private void Recolor(HexCoord? placingCell, float heading)
        {
            foreach (LineRenderer line in parts)
            {
                Destroy(line.gameObject);
            }
            parts.Clear();
            if (colony != null)
            {
                foreach (Building building in colony.buildings.Where(b => b.uuid != uuid))
                {
                    foreach (CellPart part in building.Parts)
                    {
                        AddPart(part, usedColor, width);
                    }
                }
            }
            if (placingCell.HasValue)
            {
                bool overlaps = false;
                bool touches = false;
                if (colony != null)
                {
                    Connectivity.CheckPlacement(colony, definition, placingCell.Value, heading, uuid, out overlaps, out touches);
                }
                // the first building of a new colony (its core) can go anywhere
                bool first = colony == null || colony.buildings.All(b => b.uuid == uuid);
                bool good = !overlaps && (touches || first);
                foreach (CellPart part in Footprint.Of(definition, placingCell.Value, heading))
                {
                    AddCell(part.cell);
                    AddPart(part, good ? goodColor : badColor, width * 1.6f);
                }
            }
        }

        private void AddPart(CellPart part, Color color, float lineWidth)
        {
            LineRenderer line = NewLine("part " + part, OnGround(part.Corners(FootholdSettings.cellEdge, 0.92f)));
            line.startColor = line.endColor = color;
            line.widthMultiplier = lineWidth;
            parts.Add(line);
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                Destroy(material);
            }
        }
    }
}

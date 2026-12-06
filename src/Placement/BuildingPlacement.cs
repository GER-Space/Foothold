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
            if (vessel == null || (!vessel.LandedOrSplashed && vessel.situation != Vessel.Situations.PRELAUNCH))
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
        public static void Start(BuildingDefinition definition, Colony target, Vessel vessel)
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
    /// Hex cell outlines lying on the ground, in the group's frame (so they follow the floating origin): the colony's
    /// buildings and a margin around them, and the footprint of the building being placed.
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
                foreach (HexCoord cell in colony.buildings.SelectMany(b => b.cell.Disk((b.Definition?.radius ?? 0) + margin)))
                {
                    area.Add(cell);
                }
            }
            else
            {
                foreach (HexCoord cell in origin.Disk(margin + definition.radius))
                {
                    area.Add(cell);
                }
            }
            foreach (HexCoord cell in area)
            {
                AddCell(cell);
            }
            Recolor(null);
        }

        private LineRenderer AddCell(HexCoord cell)
        {
            if (cells.TryGetValue(cell, out LineRenderer existing))
            {
                return existing;
            }
            GameObject go = new GameObject("cell " + cell);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.material = material;
            line.positionCount = 6;
            line.SetPositions(Corners(cell));
            cells[cell] = line;
            return line;
        }

        /// <summary>The cell's corners on the ground (a bit above it), group-local</summary>
        private Vector3[] Corners(HexCoord cell)
        {
            float edge = FootholdSettings.cellEdge * 0.97f;
            Vector3 middle = cell.ToLocal(FootholdSettings.cellEdge);
            Transform frame = center.gameObject.transform;
            CelestialBody body = center.CelestialBody;
            Vector3[] corners = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float angle = Mathf.Deg2Rad * 60f * i;
                Vector3 local = middle + new Vector3(Mathf.Cos(angle) * edge, 0f, Mathf.Sin(angle) * edge);
                Vector3 world = frame.TransformPoint(local);
                double latitude = body.GetLatitude(world);
                double longitude = body.GetLongitude(world);
                double ground = body.TerrainAltitude(latitude, longitude, true);
                corners[i] = frame.InverseTransformPoint(body.GetWorldSurfacePosition(latitude, longitude, ground + lift));
            }
            return corners;
        }

        private void Update()
        {
            StaticInstance instance = API.getStaticInstanceByUUID(uuid);
            if (instance == null || center?.gameObject == null)
            {
                return;
            }
            HexCoord cell = HexCoord.FromLocal(instance.gameObject.transform.localPosition, FootholdSettings.cellEdge);
            if (cell != lastCell)
            {
                lastCell = cell;
                Recolor(cell);
            }
        }

        private void Recolor(HexCoord? placingCell)
        {
            HashSet<HexCoord> used = new HashSet<HexCoord>();
            if (colony != null)
            {
                foreach (Building building in colony.buildings.Where(b => b.uuid != uuid))
                {
                    used.UnionWith(building.Cells);
                }
            }
            HashSet<HexCoord> footprint = new HashSet<HexCoord>();
            bool good = false;
            if (placingCell.HasValue)
            {
                footprint.UnionWith(placingCell.Value.Disk(definition.radius));
                bool overlaps = false;
                bool touches = false;
                if (colony != null)
                {
                    Connectivity.CheckPlacement(colony, definition, placingCell.Value, uuid, out overlaps, out touches);
                }
                // the first building of a new colony (its core) can go anywhere
                bool first = colony == null || colony.buildings.All(b => b.uuid == uuid);
                good = !overlaps && (touches || first);
                foreach (HexCoord cell in footprint)
                {
                    AddCell(cell);
                }
            }
            foreach (KeyValuePair<HexCoord, LineRenderer> pair in cells)
            {
                Color color = footprint.Contains(pair.Key) ? (good ? goodColor : badColor) : used.Contains(pair.Key) ? usedColor : gridColor;
                pair.Value.startColor = color;
                pair.Value.endColor = color;
                pair.Value.widthMultiplier = footprint.Contains(pair.Key) ? width * 1.6f : width;
            }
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

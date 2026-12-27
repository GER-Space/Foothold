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
    /// 60° steps and moves one cell per key press. Meanwhile a hex grid lies on the ground around the colony
    /// (HexGridOverlay), coloured by where the building can go; a click on a cell puts the building there, a click on
    /// the cell it is in places it.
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
            if (!definition.Unlocked)
            {
                return "needs " + definition.TechTitle + " (research)";
            }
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
            return target == null && definition.isCore ? TooClose(vessel) : null;
        }

        /// <summary>
        /// Why a new colony with its center at the vessel would be too close to another one, or null. Its buildings stay
        /// within reach of that center (KK's editor), so the colonies can't grow into each other.
        /// </summary>
        private static string TooClose(Vessel vessel)
        {
            foreach (Colony other in FootholdScenario.Instance.Colonies.Where(c => c.bodyName == vessel.mainBody.name))
            {
                GroupCenter center = API.GetGroupCenter(other.groupName, other.bodyName);
                double distance = center?.gameObject != null ? Vector3d.Distance(vessel.GetWorldPos3D(), center.gameObject.transform.position) : double.MaxValue;
                if (distance < FootholdSettings.MinColonyDistance)
                {
                    return "too close to " + other.groupName + ": " + distance.ToString("0") + " m, a new colony needs " + FootholdSettings.MinColonyDistance.ToString("0") + " m";
                }
            }
            return null;
        }


        /// <summary>
        /// Spawns the building's static at the vessel and opens KK's placement editor for it. colonyName: the name of a
        /// new colony (its core without a target), null for a default one.
        /// </summary>
        public static void Start(BuildingDefinition definition, Colony target, Vessel vessel, string colonyName = null)
        {
            string reason = CannotPlace(definition, target, vessel);
            if (reason != null)
            {
                Log.Screen("Can't place " + definition.title + ": " + reason);
                return;
            }
            string group = target?.groupName;
            if (target == null && definition.isCore)
            {
                group = Groups.Clean(colonyName);
                if (group == "")
                {
                    group = Groups.NewColonyName(vessel.mainBody);
                }
                reason = Groups.Problem(group, vessel.mainBody);
                if (reason != null)
                {
                    Log.Screen("Can't found the colony: " + reason);
                    return;
                }
            }
            else if (target == null)
            {
                // decoration without a colony: to the outpost close by, or a new one
                group = TerrainPlanner.NearestOutpostGroup(vessel.mainBody, vessel.GetWorldPos3D()) ?? Groups.NewOutpostName(vessel.mainBody);
            }
            placing = definition;
            colony = target;
            moving = false;
            lastSnapCell = null;
            // more buildings: at the colony's center, as high above the ground as its core (or first building)
            heightAboveGround = target != null ? ReferenceHeight(target) : double.NaN;
            PlacementOptions options = Options(group);
            options.spawnAtGroupCenter = target != null;
            string uuid = API.SpawnObject(definition.model, options);
            if (uuid == null)
            {
                placing = null;
                colony = null;
                Groups.MayBeEmpty(vessel.mainBody.name, group);
                return;
            }
            FootholdScenario.Instance.pendingConstruction.Add(uuid);
            placingUuid = uuid;
            ShowGrid(group, vessel.mainBody.name, uuid);
            // it starts in the middle of the colony, where the core stands: to the nearest cell where it can go
            grid?.FindFreeCell();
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
                placementProblem = instance => grid != null ? grid.Problem(instance) : null,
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
            Log.Screen("Click a cell to put the building there, click it again to place it");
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
        internal static float GroundHeight(CelestialBody body, Transform frame, Vector3 local)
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
            if (!placed && instance != null && !moving && API.getStaticInstanceByUUID(instance.UUID) != null)
            {
                // a new building closed without placing: the static goes away again (a moved one is back in place), and
                // the group made for a new colony or outpost with it
                Groups.MayBeEmpty(instance.CelestialBody?.name, instance.Group);
                API.RemoveStatic(instance.UUID);
            }
            Colony moved = moving && !placed ? colony : null;
            placing = null;
            placingUuid = null;
            colony = null;
            moving = false;
            // back where it was
            moved?.Refresh();
        }
    }
}

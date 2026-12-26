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
            placingUuid = uuid;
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

}

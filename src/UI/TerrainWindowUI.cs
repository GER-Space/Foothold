using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.UIKit;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Terrain work (flight): the planned and levelled ground of the colony within range (or of outposts near the
    /// active vessel) with progress, Edit, Cancel and Undo; and buttons to plan more with the terrain planner.
    /// </summary>
    public class TerrainWindowUI : Window
    {
        protected override string Name => "Foothold.Terrain";
        protected override float Width => 620f;
        protected override Vector2 DefaultPosition => new Vector2(330f, 260f);
        protected override string Title => "Terrain work";

        private IEnumerable<TerrainWork> Works()
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            if (vessel == null || FootholdScenario.Instance == null)
            {
                return Enumerable.Empty<TerrainWork>();
            }
            Colony colony = ColonyWindowUI.CurrentColony();
            CelestialBody body = vessel.mainBody;
            Vector3d here = vessel.GetWorldPos3D();
            return FootholdScenario.Instance.Outposts.Where(o => o.bodyName == body.name).SelectMany(o => o.terrainWorks.Select(w => new { o, w }))
                .Where(x => colony != null ? x.o.groupName == colony.groupName :
                    Vector3d.Distance(body.GetWorldSurfacePosition(x.w.latitude, x.w.longitude, x.w.altitude), here) < FootholdSettings.moveInRange + x.w.length)
                .Select(x => x.w).ToList();
        }

        protected override void Build(RectTransform content)
        {
            Kit.Label(content, "Engineers on EVA with a pickaxe and a shovel, or construction machines, level the ground; a ground slab gives the exact level.", 12f, Kit.Colors.Muted);
            RectTransform list = Kit.Scroll(content, 300f, 6f, bindings, 40f);
            new ListView<TerrainWork>(list, bindings, Works, w => w.id + w.state, (row, work, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, work.Title, 13f, bold: true, width: 170f);
                Kit.Label(r, rb, () => ColonyTexts.TerrainState(work, FlightGlobals.GetBodyByName(work.bodyName)), 12f, flex: true);
                if (work.state == TerrainWorkState.Planned)
                {
                    Kit.Button(r, "Edit", () => TerrainPlanner.Open(null, work, ColonyWindowUI.CurrentColony()?.groupName), rb, () => !TerrainPlanner.IsOpen);
                }
                Kit.Button(r, work.state == TerrainWorkState.Done ? "Undo" : "Cancel", () => FootholdScenario.Instance.RemoveTerrainWork(work.id));
            }, "No terrain work here.");

            RectTransform buttons = Kit.Row(content, 8f);
            Kit.Label(buttons, bindings, () => TerrainPlanner.IsOpen ? "Planning: see the planner window" :
                !ColonistTransfer.OnGround(FlightGlobals.ActiveVessel) ? "Land to plan terrain work" : "", 12f, Kit.Colors.Muted, flex: true);
            Kit.Button(buttons, "Plan level area…", () => PlanArea(), bindings, CanPlan);
            Kit.Button(buttons, "Plan strip…", () => PlanStrip(), bindings, () => CanPlan() && ColonyWindowUI.CurrentColony() == null);
        }

        private static bool CanPlan() => !TerrainPlanner.IsOpen && ColonistTransfer.OnGround(FlightGlobals.ActiveVessel);

        private static void PlanArea()
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            CelestialBody body = vessel.mainBody;
            Colony colony = ColonyWindowUI.CurrentColony();
            KerbalKonstructs.Core.GroupCenter center = colony != null ? KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName) : null;
            if (center?.gameObject != null)
            {
                Vector3d middle = center.gameObject.transform.position;
                double latitude = body.GetLatitude(middle), longitude = body.GetLongitude(middle);
                TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Area, body, colony.groupName, latitude, longitude, 0f, 100d, 100d,
                    TerrainWork.TerrainHeight(body, latitude, longitude)), null, colony.groupName);
                return;
            }
            TerrainPlanner.Ahead(vessel, 15d + 20d, out double lat, out double lon);
            TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Area, body, null, lat, lon, FlightGlobals.ship_heading, 40d, 40d), null, null);
        }

        private static void PlanStrip()
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            TerrainPlanner.Ahead(vessel, 15d + 100d, out double lat, out double lon);
            TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Strip, vessel.mainBody, null, lat, lon, FlightGlobals.ship_heading, 200d, 15d), null, null);
        }
    }
}

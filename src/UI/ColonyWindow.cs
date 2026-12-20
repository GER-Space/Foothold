using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// A simple colony window in flight (toolbar button), to test colonies before the real UI (phase 8): the colony
    /// within range of the active vessel, its housing, jobs, food and stock; colonists move in and out, resources go
    /// between the vessel and the colony.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class ColonyWindow : MonoBehaviour
    {
        private ApplicationLauncherButton button;
        private bool visible = false;
        private Rect window = new Rect(320, 120, 420, 200);
        private Vector2 scroll;
        private float nextRefresh = 0f;
        private readonly int windowId = "Foothold.ColonyWindow".GetHashCode();

        private void Start()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            if (ApplicationLauncher.Ready)
            {
                AddButton();
            }
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            if (button != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }
        }

        private void AddButton()
        {
            if (button != null)
            {
                return;
            }
            Texture2D icon = GameDatabase.Instance.GetTexture("Foothold/Icons/Foothold", false) ?? Texture2D.whiteTexture;
            button = ApplicationLauncher.Instance.AddModApplication(() => visible = true, () => visible = false,
                null, null, null, null, ApplicationLauncher.AppScenes.FLIGHT, icon);
        }

        private void OnGUI()
        {
            if (!visible)
            {
                return;
            }
            GUI.skin = HighLogic.Skin;
            window = GUILayout.Window(windowId, window, DrawWindow, "Foothold", GUILayout.Width(420));
        }

        private void DrawWindow(int id)
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            Colony colony = ColonistTransfer.ColonyInRange(vessel);
            if (colony == null)
            {
                GUILayout.Label("No colony within " + FootholdSettings.moveInRange.ToString("0") + " m of a landed vessel.");
                GUILayout.Label("Life support: " + LifeSupport.ProfileName);
                DrawBuildList(null, vessel);
                DrawTerrainWork(null, vessel);
                GUI.DragWindow();
                return;
            }
            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            if (Time.unscaledTime > nextRefresh)
            {
                // statics moved in KK's editor, buildings finished or removed
                nextRefresh = Time.unscaledTime + 2f;
                colony.Refresh();
            }

            GUILayout.Label("<b>" + colony.groupName + "</b> on " + colony.bodyName + (colony.OnStrike ? "  <color=#ff6040>ON STRIKE</color>" : ""));
            GUILayout.Label("Beds: " + colony.colonists.Count(c => c.home != null) + " / " + colony.ColonistCapacity +
                "    Jobs: " + colony.colonists.Count(c => c.work != null) + " / " + colony.Jobs +
                "    Residents: " + colony.colonists.Count + " (" + colony.colonists.Count(c => c.CanWork) + " " + FootholdSettings.colonistTrait.ToLower() + "s)");
            GUILayout.Label("Food (" + LifeSupport.ProfileName + "): " + string.Join(", ", LifeSupport.Needs.Select(n =>
                n.resource + " " + DaysLeft(colony, n))) + (colony.hungryDays > 0d ? "   hungry for " + colony.hungryDays.ToString("0.0") + " days" : ""));

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(360));

            GUILayout.Label("<b>Buildings</b>");
            if (colony.buildings.Any(b => b.state == BuildingState.UnderConstruction))
            {
                List<Construction.Worker> engineers = Construction.EngineersAt(colony, out int withoutTools);
                GUILayout.Label("  At work: " + (engineers.Count == 0 ? "nobody" : string.Join(", ", engineers.Select(e => e.name + " (" + e.rate.ToString("0.#") + " h/h)"))) +
                    (withoutTools > 0 ? "   <color=#ff9040>" + withoutTools + " without hammer and drill</color>" : ""));
            }
            foreach (Building building in colony.buildings)
            {
                BuildingDefinition definition = building.Definition;
                if (definition == null)
                {
                    continue;
                }
                string state = building.state == BuildingState.UnderConstruction ? SiteState(building) :
                    definition.isConnector ? (building.connected ? "connected" : "not connected") :
                    !building.Works ? "not connected" :
                    definition.jobs > 0 ? colony.Workers(building) + "/" + definition.jobs + " workers, " + (colony.Efficiency(building) * 100d).ToString("0") + "%" :
                    definition.colonistCapacity > 0 ? colony.Residents(building) + "/" + definition.colonistCapacity + " residents" : "works";
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + definition.title + ": " + state, GUILayout.Width(320));
                if (building.state == BuildingState.UnderConstruction)
                {
                    GUI.enabled = building.MaterialShare < 0.9999d;
                    if (GUILayout.Button(new GUIContent("Deliver", "Unload the materials it still needs from vessels within range"), GUILayout.Width(70)))
                    {
                        Construction.SupplyFromStock(colony, building);
                        if (Construction.SupplyFromVessels(colony, building) <= 0d)
                        {
                            Log.Screen("No vessel within range carries what the site needs");
                        }
                    }
                }
                GUI.enabled = !BuildingPlacement.Active;
                if (GUILayout.Button(new GUIContent("Move", "Open KK's placement editor to move or turn it on the grid"), GUILayout.Width(70)))
                {
                    BuildingPlacement.Move(colony, building);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            GUILayout.Label("<b>Stock</b>");
            Part seat = ColonistTransfer.FreeSeat(vessel);
            foreach (string resource in colony.resources.Resources.Union(LifeSupport.Resources).Distinct().OrderBy(r => r))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + resource + ": " + colony.resources.Amount(resource).ToString("0.#") + " / " + colony.resources.Capacity(resource).ToString("0"), GUILayout.Width(250));
                if (GUILayout.Button("Unload", GUILayout.Width(70)))
                {
                    ColonistTransfer.Unload(colony, vessel, resource);
                }
                if (GUILayout.Button("Load", GUILayout.Width(60)))
                {
                    ColonistTransfer.Load(colony, vessel, resource);
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Label("<b>Colonists</b>");
            foreach (Colonist colonist in colony.colonists.ToList())
            {
                GUILayout.BeginHorizontal();
                string home = colonist.home != null ? colony.GetBuilding(colonist.home)?.Definition?.title : "no bed";
                string work = !colonist.CanWork ? colonist.Trait + ", doesn't work" :
                    colonist.work != null ? colony.GetBuilding(colonist.work)?.Definition?.title : "no work";
                GUILayout.Label("  " + colonist.name + " – " + home + ", " + work, GUILayout.Width(320));
                GUI.enabled = seat != null;
                if (GUILayout.Button("Move out", GUILayout.Width(80)))
                {
                    ColonistTransfer.MoveOut(colony, colonist, vessel);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            DrawBuildList(colony, vessel);
            DrawTerrainWork(colony, vessel);

            List<ProtoCrewMember> aboard = vessel.GetVesselCrew();
            if (aboard.Count > 0)
            {
                GUILayout.Label("<b>Aboard " + vessel.vesselName + "</b>");
                foreach (ProtoCrewMember kerbal in aboard.ToList())
                {
                    GUILayout.BeginHorizontal();
                    string reason = ColonistTransfer.CannotMoveIn(colony, kerbal);
                    GUILayout.Label("  " + kerbal.name + " (" + kerbal.trait + ")" + (reason != null ? " – " + reason : ""), GUILayout.Width(320));
                    GUI.enabled = reason == null;
                    if (GUILayout.Button("Move in", GUILayout.Width(80)))
                    {
                        ColonistTransfer.MoveIn(colony, vessel, kerbal);
                    }
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        /// <summary>
        /// The buildings that can be placed here: in a colony everything but a second core; without one, core
        /// buildings (a new colony) and decoration that needs no colony
        /// </summary>
        private void DrawBuildList(Colony colony, Vessel vessel)
        {
            GUILayout.Label(colony == null ? "<b>Found a colony</b>" : "<b>Build</b>");
            if (BuildingPlacement.Active)
            {
                GUILayout.Label("  Placing a building: move it with W/A/S/D or the gizmo, turn it with Q/E, then \"Place here\".");
                return;
            }
            foreach (BuildingDefinition definition in BuildingDatabase.All.OrderBy(d => !d.isCore).ThenBy(d => d.title))
            {
                if (colony == null && !definition.isCore && definition.requiresColony)
                {
                    continue;
                }
                string reason = BuildingPlacement.CannotPlace(definition, colony, vessel);
                if (colony != null && definition.isCore && reason != null)
                {
                    continue;
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + definition.title + " (" + HexCoord.DiskSize(definition.radius) + (definition.radius == 0 ? " cell)" : " cells)"), GUILayout.Width(250));
                GUI.enabled = reason == null;
                if (GUILayout.Button("Place", GUILayout.Width(80)))
                {
                    BuildingPlacement.Start(definition, colony, vessel);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>
        /// Terrain work: the planned and levelled ground of the colony (or of outposts near the vessel), and buttons
        /// to plan more: levelled squares around the colony's center, or (without a colony) a square or a dirt strip
        /// where the vessel is, along its heading
        /// </summary>
        private void DrawTerrainWork(Colony colony, Vessel vessel)
        {
            GUILayout.Label("<b>Terrain work</b> (engineers with pickaxe and shovel, or construction machines)");
            FootholdScenario scenario = FootholdScenario.Instance;
            CelestialBody body = vessel.mainBody;
            Vector3d here = vessel.GetWorldPos3D();
            foreach (Outpost outpost in scenario.Outposts.Where(o => o.bodyName == body.name).ToList())
            {
                foreach (TerrainWork work in outpost.terrainWorks.ToList())
                {
                    bool near = colony != null ? outpost.groupName == colony.groupName :
                        Vector3d.Distance(body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude), here) < FootholdSettings.moveInRange + work.length;
                    if (!near)
                    {
                        continue;
                    }
                    GUILayout.BeginHorizontal();
                    string state = work.state == TerrainWorkState.Done ? "levelled" :
                        work.workDone.ToString("0.0") + "/" + work.HoursNeeded.ToString("0.#") + " h, " +
                        Construction.WorkersAt(work, out int withoutTools).Count + " at work" + (withoutTools > 0 ? ", " + withoutTools + " without pickaxe and shovel" : "");
                    GUILayout.Label("  " + work.Title + ": " + state, GUILayout.Width(320));
                    if (GUILayout.Button(work.state == TerrainWorkState.Done ? new GUIContent("Undo", "Give the ground back") : new GUIContent("Cancel", "Forget the planned work"), GUILayout.Width(70)))
                    {
                        scenario.RemoveTerrainWork(work.id);
                    }
                    GUILayout.EndHorizontal();
                }
            }

            if (!vessel.LandedOrSplashed && vessel.situation != Vessel.Situations.PRELAUNCH)
            {
                return;
            }
            GUILayout.BeginHorizontal();
            if (colony != null)
            {
                KerbalKonstructs.Core.GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
                if (center?.gameObject != null)
                {
                    Vector3d middle = center.gameObject.transform.position;
                    GUILayout.Label("  Level around the colony:", GUILayout.Width(170));
                    foreach (double size in new[] { 60d, 100d, 160d })
                    {
                        if (GUILayout.Button(size.ToString("0") + " m", GUILayout.Width(60)))
                        {
                            Plan(TerrainWork.Area(body, colony.groupName, body.GetLatitude(middle), body.GetLongitude(middle), size, 0f, body.GetAltitude(middle)));
                        }
                    }
                }
            }
            else
            {
                string group = NearestOutpostGroup(body, here) ?? NewOutpostName(body);
                GUILayout.Label("  Here:", GUILayout.Width(50));
                foreach (double size in new[] { 40d, 80d })
                {
                    if (GUILayout.Button("Level " + size.ToString("0") + " m", GUILayout.Width(85)))
                    {
                        Plan(TerrainWork.Area(body, group, vessel.latitude, vessel.longitude, size, FlightGlobals.ship_heading));
                    }
                }
                foreach (double[] strip in new[] { new[] { 200d, 15d }, new[] { 400d, 25d } })
                {
                    if (GUILayout.Button(new GUIContent("Strip " + strip[0].ToString("0"), "A dirt strip " + strip[0] + " × " + strip[1] + " m along your heading"), GUILayout.Width(80)))
                    {
                        Plan(TerrainWork.Strip(body, group, vessel.latitude, vessel.longitude, FlightGlobals.ship_heading, strip[0], strip[1]));
                    }
                }
            }
            GUILayout.EndHorizontal();
        }

        private static void Plan(TerrainWork work)
        {
            if (FootholdScenario.Instance.AddTerrainWork(work) != null)
            {
                Log.Screen(work.Title + " planned: " + work.HoursNeeded.ToString("0.#") + " hours of work");
            }
        }

        private static string NearestOutpostGroup(CelestialBody body, Vector3d here)
        {
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts.Where(o => o.bodyName == body.name))
            {
                foreach (TerrainWork work in outpost.terrainWorks)
                {
                    if (Vector3d.Distance(body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude), here) < 1000d)
                    {
                        return outpost.groupName;
                    }
                }
            }
            return null;
        }

        private static string NewOutpostName(CelestialBody body)
        {
            string name = body.displayName.Replace("^N", "") + " Outpost";
            string unique = name;
            for (int i = 2; FootholdScenario.Instance.GetOutpost(body.name, unique) != null || KerbalKonstructs.API.GetGroupCenter(unique, body.name) != null; i++)
            {
                unique = name + " " + i;
            }
            return unique;
        }

        /// <summary>A construction site's progress: materials and engineer hours</summary>
        private static string SiteState(Building site)
        {
            BuildingDefinition definition = site.Definition;
            List<string> parts = definition.buildCost.Select(c => (c.amount - site.StillNeeded(c)).ToString("0") + "/" + c.amount.ToString("0") + " " + c.resource).ToList();
            parts.Add(site.workDone.ToString("0.0") + "/" + definition.buildHours.ToString("0.#") + " h");
            return "<color=#ffd040>site</color> " + string.Join(", ", parts) + (site.connected ? "" : ", <color=#ff9040>not connected</color>");
        }

        private static string DaysLeft(Colony colony, LifeSupport.Need need)
        {
            double perDay = need.perSecond * colony.colonists.Count * FootholdSettings.rationFactor * KSPUtil.dateTimeFormatter.Day;
            double amount = colony.resources.Amount(need.resource);
            return perDay > 0d ? (amount / perDay).ToString("0.#") + " days" : amount.ToString("0.#");
        }
    }
}

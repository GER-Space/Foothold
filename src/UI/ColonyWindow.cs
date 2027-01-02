using System;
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
            // the new windows (FootholdUI) unless the old test window is wanted
            if (!FootholdSettings.legacyWindow)
            {
                return;
            }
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

        private Guid recycleConfirm = Guid.Empty;
        private float recycleConfirmUntil = 0f;

        /// <summary>Vessels at the colony that can be recycled (a second click confirms)</summary>
        private void DrawRecycling(Colony colony)
        {
            List<Vessel> candidates = Recycling.Candidates(colony);
            if (candidates.Count == 0 && colony.disassemblies.Count == 0)
            {
                return;
            }
            GUILayout.Label("<b>Recycling</b> (fuel and cargo into the stock at once; the workshop takes the vessel apart into " + FootholdSettings.shipPartsResource +
                ": " + (FootholdSettings.recycleFactor * 100d).ToString("0") + " % of its dry mass, " +
                ((FootholdSettings.recycleFactor + FootholdSettings.hangarRecycleBonus) * 100d).ToString("0") + " % in a hangar)");
            for (int i = 0; i < colony.disassemblies.Count; i++)
            {
                Disassembly job = colony.disassemblies[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + (i + 1) + ". " + job.vesselName + (job.hangar != null ? " (hangar)" : "") + ": " + (job.Progress * 100d).ToString("0") + " %, " +
                    job.partsDone.ToString("0") + "/" + job.partsTotal.ToString("0") + " " + FootholdSettings.shipPartsResource + ", " +
                    Math.Max(0d, job.hoursNeeded - job.hoursDone).ToString("0.#") + " h left at full staff", GUILayout.Width(320));
                if (i > 0 && GUILayout.Button(new GUIContent("First", "Take this one apart next (the one in work waits)"), GUILayout.Width(60)))
                {
                    Recycling.MoveToFront(colony, job);
                }
                GUILayout.EndHorizontal();
            }
            foreach (Vessel candidate in candidates)
            {
                Dictionary<string, double> yield = Recycling.Yield(candidate);
                yield.TryGetValue(FootholdSettings.shipPartsResource, out double parts);
                string reason = Recycling.CannotRecycle(colony, candidate);
                string hangarReason = Recycling.CannotRecycleInHangar(colony, candidate);
                double hangarParts = Math.Floor(Recycling.DryMass(candidate) * FootholdSettings.shipPartsPerTon * (FootholdSettings.recycleFactor + FootholdSettings.hangarRecycleBonus));
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + candidate.vesselName + ": " + parts.ToString("0") + " " + FootholdSettings.shipPartsResource + ", " +
                    hangarParts.ToString("0") + " in a hangar" + (yield.Count > 1 ? " + " + (yield.Count - 1) + " resource(s)" : "") +
                    (reason != null && hangarReason != null ? "  <color=#ff9040>" + (reason == hangarReason ? reason : reason + "; " + hangarReason) + "</color>" : ""), GUILayout.Width(300));
                RecycleButton(candidate, "Recycle", "Taken apart by the workshop, in the open", reason == null, () => Recycling.Recycle(colony, candidate, false));
                RecycleButton(candidate, "Hangar", "Into the hangar, taken apart by the workshop for more ship parts", hangarReason == null, () => Recycling.Recycle(colony, candidate, true));
                GUILayout.EndHorizontal();
            }
        }

        private string recycleConfirmKind;

        /// <summary>A recycling button: a second click within 4 s confirms</summary>
        private void RecycleButton(Vessel candidate, string label, string tooltip, bool enabled, Action recycle)
        {
            bool confirming = recycleConfirm == candidate.id && recycleConfirmKind == label && Time.unscaledTime < recycleConfirmUntil;
            GUI.enabled = enabled;
            if (GUILayout.Button(new GUIContent(confirming ? "Sure?" : label, tooltip), GUILayout.Width(70)))
            {
                if (confirming)
                {
                    recycleConfirm = Guid.Empty;
                    recycle();
                }
                else
                {
                    recycleConfirm = candidate.id;
                    recycleConfirmKind = label;
                    recycleConfirmUntil = Time.unscaledTime + 4f;
                }
            }
            GUI.enabled = true;
        }

        private int stateFrame = -1;
        private Colony stateColony;

        private void DrawWindow(int id)
        {
            // once per frame: the Layout and Repaint events must draw the same controls
            if (Time.frameCount != stateFrame)
            {
                stateFrame = Time.frameCount;
                stateColony = ColonistTransfer.ColonyInRange(FlightGlobals.ActiveVessel);
            }
            Vessel vessel = FlightGlobals.ActiveVessel;
            Colony colony = stateColony;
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
                n.resource + " " + DaysLeft(colony, n))) + (colony.hungryDays > 0d ? "   hungry for " + (colony.hungryDays / Days.Shown).ToString("0.0") + " days" : ""));

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(360));

            GUILayout.Label("<b>Buildings</b>");
            if (colony.buildings.Any(b => b.state == BuildingState.UnderConstruction))
            {
                List<Construction.Worker> engineers = Construction.EngineersAt(colony, out int withoutTools);
                GUILayout.Label("  At work: " + (engineers.Count == 0 ? "nobody" : string.Join(", ", engineers.Select(e => e.name + " (" + e.rate.ToString("0.#") + " h/h)"))) +
                    (withoutTools > 0 ? "   <color=#ff9040>" + withoutTools + " without hammer and drill</color>" : ""));
                if (engineers.Count == 0)
                {
                    foreach (string idle in Construction.IdleEngineers(colony))
                    {
                        GUILayout.Label("    <color=#ff9040>" + idle + "</color>");
                    }
                }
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
                if (building.Works && ColonyTexts.Lacking(building) is string lacking)
                {
                    state += ", " + lacking;
                }
                if (definition.buildsVessels && colony.disassemblies.Count > 0)
                {
                    state += ", taking " + colony.disassemblies[0].vesselName + " apart (nothing else meanwhile)";
                }
                Disassembly inHangar = colony.disassemblies.FirstOrDefault(j => j.hangar == building.uuid);
                if (inHangar != null)
                {
                    state += ", holds " + inHangar.vesselName;
                }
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
            Part seat = ColonistTransfer.SeatNear(colony, vessel);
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

            DrawRecycling(colony);

            GUILayout.Label("<b>Colonists</b>");
            foreach (Colonist colonist in colony.colonists.ToList())
            {
                GUILayout.BeginHorizontal();
                string home = colonist.home != null ? colony.GetBuilding(colonist.home)?.Definition?.title : "no bed";
                string work = !colonist.CanWork ? colonist.Trait + ", doesn't work" :
                    colonist.work != null ? colony.GetBuilding(colonist.work)?.Definition?.title : "no work";
                GUILayout.Label("  " + colonist.name + " – " + home + ", " + work, GUILayout.Width(320));
                GUI.enabled = seat != null;
                if (GUILayout.Button(new GUIContent("Move out", seat != null ? "Into " + seat.vessel.vesselName : "No vessel with a free seat nearby"), GUILayout.Width(80)))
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
                GUILayout.Label("  " + definition.title + " (" + Footprint.CellsText(definition) + ")", GUILayout.Width(250));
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
                    string state = "levelled";
                    if (work.state != TerrainWorkState.Done)
                    {
                        // game time: an engineer does one hour of work per hour, time warp speeds it up
                        List<Construction.Worker> workers = Construction.WorkersAt(work, out int withoutTools);
                        double rate = workers.Sum(w => w.rate * Construction.Share(w));
                        double left = Math.Max(0d, work.HoursNeeded - work.workDone);
                        state = (100d * work.workDone / Math.Max(1e-6, work.HoursNeeded)).ToString("0.0") + " % of " + work.HoursNeeded.ToString("0.#") + " h, " +
                            (rate > 0d ? workers.Count + " at work (" + rate.ToString("0.#") + " h/h), done in " + KSPUtil.PrintTime(left / rate * 3600d, 3, false)
                                       : "nobody at work" + string.Concat(Construction.IdleEngineers(work.bodyName,
                                           body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude), Construction.WorkRange(work, body))
                                           .Select(idle => "; <color=#ff9040>" + idle + "</color>"))) +
                            (withoutTools > 0 ? ", " + withoutTools + " without pickaxe and shovel" : "");
                        if (left <= 1e-6)
                        {
                            List<Vessel> inArea = work.VesselsInArea(body);
                            state = "ready" + (inArea.Count > 0 ? ": move <color=#ff8040>" + string.Join(", ", inArea.Select(v => v.vesselName)) + "</color> out of the marked area" : "");
                        }
                    }
                    GUILayout.Label("  " + work.Title + ": " + state, GUILayout.Width(280));
                    if (work.state == TerrainWorkState.Planned && !TerrainPlanner.IsOpen &&
                        GUILayout.Button(new GUIContent("Edit", "Move, turn or resize it with the preview"), GUILayout.Width(45)))
                    {
                        TerrainPlanner.Open(null, work, colony?.groupName);
                    }
                    if (GUILayout.Button(work.state == TerrainWorkState.Done ? new GUIContent("Undo", "Give the ground back") : new GUIContent("Cancel", "Forget the planned work"), GUILayout.Width(70)))
                    {
                        scenario.RemoveTerrainWork(work.id);
                    }
                    GUILayout.EndHorizontal();
                }
            }

            if (!ColonistTransfer.OnGround(vessel))
            {
                return;
            }
            if (TerrainPlanner.IsOpen)
            {
                GUILayout.Label("  Planning: see the terrain work window");
                return;
            }
            GUILayout.BeginHorizontal();
            if (colony != null)
            {
                KerbalKonstructs.Core.GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
                if (center?.gameObject != null && GUILayout.Button(new GUIContent("Plan level ground…", "Level ground at the colony's center, with a preview to move and size it")))
                {
                    Vector3d middle = center.gameObject.transform.position;
                    double latitude = body.GetLatitude(middle), longitude = body.GetLongitude(middle);
                    TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Area, body, colony.groupName, latitude, longitude, 0f, 100d, 100d,
                        TerrainWork.TerrainHeight(body, latitude, longitude)), null, colony.groupName);
                }
            }
            else
            {
                if (GUILayout.Button(new GUIContent("Plan level area…", "A level area in front of the vessel, with a preview to move and size it")))
                {
                    TerrainPlanner.Ahead(vessel, 15d + 20d, out double latitude, out double longitude);
                    TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Area, body, null, latitude, longitude, FlightGlobals.ship_heading, 40d, 40d), null, null);
                }
                if (GUILayout.Button(new GUIContent("Plan strip…", "A dirt strip in front of the vessel along its heading, with a preview to move and size it")))
                {
                    TerrainPlanner.Ahead(vessel, 15d + 100d, out double latitude, out double longitude);
                    TerrainPlanner.Open(TerrainWork.Make(TerrainWorkKind.Strip, body, null, latitude, longitude, FlightGlobals.ship_heading, 200d, 15d), null, null);
                }
            }
            GUILayout.EndHorizontal();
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

using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.UIKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Foothold
{
    /// <summary>
    /// The colony window (flight): the colony within range of the active vessel. A header with beds, jobs, food and
    /// the workshop's work, then tabs: Overview (what needs the player, what's going on), Buildings, Stock (load and
    /// unload with a vessel at the colony), People (residents, moving in and out), Production (per day) and Launches
    /// (pads, the workshop's line, recycling). Without a colony it offers to found one. Build… opens the build
    /// catalog, Terrain… the terrain work.
    /// </summary>
    public class ColonyWindowUI : Window
    {
        private Colony colony;
        private Vessel transferVessel;
        private float nextColonyRefresh = 0f;
        private readonly Tabs tabs = new Tabs();
        private Guid confirmVessel = Guid.Empty;
        private string confirmKind;
        private float confirmUntil;

        public ColonyWindowUI()
        {
            tabs.Add("Overview", BuildOverview).Add("Buildings", BuildBuildings).Add("Stock", BuildStock)
                .Add("People", BuildPeople).Add("Production", BuildProduction).Add("Launches", BuildLaunches);
        }

        protected override string Name => "Foothold.Colony";
        protected override float Width => 720f;
        protected override Vector2 DefaultPosition => new Vector2(-420f, 260f);
        protected override string Title => colony != null ? colony.groupName + "  <size=12><color=" + Kit.RichHex(Kit.Colors.Muted) + ">on " + colony.bodyName + "</color></size>" : "Foothold";

        public static Colony CurrentColony() => ColonistTransfer.ColonyInRange(FlightGlobals.ActiveVessel);

        protected override void BuildTitleButtons(RectTransform titleBar)
        {
            Kit.Button(titleBar, "Terrain…", () => FootholdUI.Terrain.Toggle());
            Kit.Button(titleBar, "Build…", () => FootholdUI.Catalog.Toggle());
        }

        protected override void OnRefresh()
        {
            Colony now = CurrentColony();
            if (now != colony)
            {
                colony = now;
                transferVessel = null;
                builtShape = now != null ? Shape(now) : null;
                Rebuild();
                return;
            }
            if (colony != null)
            {
                ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
                if (Time.unscaledTime > nextColonyRefresh)
                {
                    nextColonyRefresh = Time.unscaledTime + 2f;
                    colony.Refresh();
                }
                // buildings placed, cancelled, removed or finished, kerbals in or out: the rows change
                string shape = Shape(colony);
                if (shape != builtShape)
                {
                    bool first = builtShape == null;
                    builtShape = shape;
                    if (!first)
                    {
                        Rebuild();
                    }
                }
            }
        }

        private string builtShape;

        /// <summary>What the window's rows are made of (not their numbers)</summary>
        private static string Shape(Colony colony)
        {
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            foreach (Building building in colony.buildings)
            {
                key.Append(building.uuid).Append(':').Append((int)building.state).Append(';');
            }
            key.Append('|').Append(colony.colonists.Count).Append('|').Append(colony.disassemblies.Count);
            return key.ToString();
        }

        protected override void Build(RectTransform content)
        {
            colony = CurrentColony();
            if (colony == null)
            {
                Kit.Label(content, "No colony within " + FootholdSettings.moveInRange.ToString("0") + " m of a landed vessel.", 13f);
                Kit.Label(content, "Land near a place you like, then found a colony with a Colony Core from the build catalog. Outposts (terrain work, " +
                    "lights, flags) need no colony.", 12f, Kit.Colors.Muted);
                RectTransform row = Kit.Row(content, 8f);
                Kit.Button(row, "Found a colony…", () => FootholdUI.Catalog.Open());
                Kit.Button(row, "Terrain work…", () => FootholdUI.Terrain.Open());
                Kit.Label(content, "Life support: " + LifeSupport.ProfileName, 12f, Kit.Colors.Muted);
                return;
            }

            RectTransform cards = Kit.Row(content, 8f, 0, 0, "Cards");
            Card(cards, "Beds", () => colony.colonists.Count(c => c.home != null) + " / " + colony.ColonistCapacity);
            Card(cards, "Jobs", () => colony.colonists.Count(c => c.work != null) + " / " + colony.Jobs);
            Card(cards, "Food", () => ColonyTexts.Food(colony));
            Card(cards, "Workshop", () => colony.disassemblies.Count > 0 ? "taking " + colony.disassemblies[0].vesselName + " apart" :
                colony.buildings.Any(b => b.Works && b.Definition.buildsVessels) ? "producing" : "none");
            tabs.Build(content, bindings, 380f, tabs.Current);
        }

        private void Card(Transform parent, string title, Func<string> value)
        {
            RectTransform card = Kit.Column(parent, 0f, 8, "Card");
            Kit.Background(card, Kit.Skin?.box?.normal?.background, Kit.Colors.Row);
            Kit.Size(card, width: 0f, flexWidth: 1f);
            Kit.Label(card, title, 11f, Kit.Colors.Muted);
            Kit.Label(card, bindings, value, 16f, bold: true);
        }

        // ------------------------------------------------------------------------------------------- tabs

        private void BuildOverview(RectTransform page, Bindings b)
        {
            Kit.Heading(page, "Needs attention");
            new ListView<string>(page, b, () => ColonyTexts.Alerts(colony), a => a, (row, alert, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, "!", 14f, Kit.Colors.Warn, bold: true, width: 12f);
                Kit.Label(r, alert, 13f, flex: true);
            }, "Nothing: the colony runs.");

            Kit.Heading(page, "Going on");
            new ListView<string>(page, b, () => GoingOn().Select(g => g.Key), k => k, (row, key, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, key, 13f, width: 260f);
                Kit.Bar(r, rb, () => (float)(GoingOn().FirstOrDefault(g => g.Key == key).Value?.Item1 ?? 0d), Kit.Colors.Accent);
                Kit.Label(r, rb, () => GoingOn().FirstOrDefault(g => g.Key == key).Value?.Item2 ?? "", 12f, Kit.Colors.Muted, width: 170f);
            }, "Nothing is being built or taken apart.");
        }

        /// <summary>Construction sites, terrain work and vessels being taken apart: progress and a line on each</summary>
        private List<KeyValuePair<string, Tuple<double, string>>> GoingOn()
        {
            List<KeyValuePair<string, Tuple<double, string>>> list = new List<KeyValuePair<string, Tuple<double, string>>>();
            foreach (Building site in colony.buildings.Where(s => s.state == BuildingState.UnderConstruction && s.Definition != null))
            {
                double hours = site.Definition.buildHours;
                list.Add(new KeyValuePair<string, Tuple<double, string>>(site.Definition.title + " (site)",
                    Tuple.Create(hours > 0d ? site.workDone / hours : 1d, site.workDone.ToString("0.0") + " / " + hours.ToString("0.#") + " h")));
            }
            Outpost outpost = FootholdScenario.Instance.GetOutpost(colony.bodyName, colony.groupName);
            foreach (TerrainWork work in outpost?.terrainWorks.Where(w => w.state == TerrainWorkState.Planned) ?? Enumerable.Empty<TerrainWork>())
            {
                list.Add(new KeyValuePair<string, Tuple<double, string>>(work.Title,
                    Tuple.Create(work.workDone / Math.Max(1e-6, work.HoursNeeded), work.workDone.ToString("0.0") + " / " + work.HoursNeeded.ToString("0.#") + " h")));
            }
            foreach (Disassembly job in colony.disassemblies)
            {
                list.Add(new KeyValuePair<string, Tuple<double, string>>("Taking " + job.vesselName + " apart" + (job.hangar != null ? " (hangar)" : ""),
                    Tuple.Create(job.Progress, job.partsDone.ToString("0") + " / " + job.partsTotal.ToString("0") + " " + FootholdSettings.shipPartsResource)));
            }
            return list;
        }

        private string confirmCancel;
        private float confirmCancelUntil;

        private void BuildBuildings(RectTransform page, Bindings b)
        {
            new ListView<Building>(page, b, () => colony.buildings.Where(x => x.Definition != null), x => x.uuid + x.state, (row, building, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, building.Definition.title, 13f, bold: true, width: 170f);
                Kit.Label(r, rb, () => ColonyTexts.BuildingState(colony, building), 12f, Kit.Colors.Muted, flex: true);
                if (building.state == BuildingState.UnderConstruction)
                {
                    Kit.Button(r, "Deliver", () =>
                    {
                        Construction.SupplyFromStock(colony, building);
                        if (Construction.SupplyFromVessels(colony, building) <= 0d && building.MaterialShare < 0.9999d)
                        {
                            Log.Screen("No vessel within range carries what the site needs");
                        }
                    }, rb, () => building.MaterialShare < 0.9999d);
                }
                if (building.state == BuildingState.UnderConstruction)
                {
                    // gives the site up: the static goes, the materials delivered go back into the stock
                    Kit.Button(r, rb, () => confirmCancel == building.uuid && Time.unscaledTime < confirmCancelUntil ? "Sure?" : "Cancel", () =>
                    {
                        if (confirmCancel == building.uuid && Time.unscaledTime < confirmCancelUntil)
                        {
                            confirmCancel = null;
                            KerbalKonstructs.API.RemoveStatic(building.uuid);
                        }
                        else
                        {
                            confirmCancel = building.uuid;
                            confirmCancelUntil = Time.unscaledTime + 4f;
                        }
                    }, () => !BuildingPlacement.Active);
                }
                Kit.Button(r, "Move", () => BuildingPlacement.Move(colony, building), rb, () => !BuildingPlacement.Active);
            });
            RectTransform buttons = Kit.Row(page, 8f);
            Kit.Button(buttons, "Build…", () => FootholdUI.Catalog.Open());
        }

        /// <summary>Vessels at the colony to load and unload: on the ground within range</summary>
        private List<Vessel> TransferVessels()
        {
            KerbalKonstructs.Core.GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return new List<Vessel>();
            }
            Vector3d middle = center.gameObject.transform.position;
            return FlightGlobals.VesselsLoaded.Where(v => v.mainBody.name == colony.bodyName && ColonistTransfer.OnGround(v) && v.vesselType != VesselType.SpaceObject &&
                Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange && v.parts.Any(p => p.Resources.Count > 0))
                .OrderBy(v => v == FlightGlobals.ActiveVessel ? 0 : 1).ToList();
        }

        private Vessel TransferVessel()
        {
            List<Vessel> vessels = TransferVessels();
            if (transferVessel == null || !vessels.Contains(transferVessel))
            {
                transferVessel = vessels.FirstOrDefault();
            }
            return transferVessel;
        }

        private void BuildStock(RectTransform page, Bindings b)
        {
            RectTransform picker = Kit.Row(page, 8f);
            Kit.Label(picker, "Load and unload with:", 12f, Kit.Colors.Muted);
            Kit.Button(picker, b, () => TransferVessel() != null ? TransferVessel().vesselName + "  >" : "no vessel here", () =>
            {
                List<Vessel> vessels = TransferVessels();
                if (vessels.Count > 1)
                {
                    transferVessel = vessels[(vessels.IndexOf(TransferVessel()) + 1) % vessels.Count];
                }
            }, width: 220f);

            new ListView<string>(page, b, () => colony.resources.Resources.Union(LifeSupport.Resources).Distinct().OrderBy(r => r), r => r, (row, resource, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, resource, 13f, width: 130f);
                Kit.Bar(r, rb, () => (float)(colony.resources.Capacity(resource) > 0d ? colony.resources.Amount(resource) / colony.resources.Capacity(resource) : 0d), Kit.Colors.Accent);
                Kit.Label(r, rb, () => colony.resources.Amount(resource).ToString("0.#") + " / " + colony.resources.Capacity(resource).ToString("0"), 12f, Kit.Colors.Muted, width: 120f);
                Kit.Button(r, "Unload", () => ColonistTransfer.Unload(colony, TransferVessel(), resource), rb, () => TransferVessel() != null);
                Kit.Button(r, "Load", () => ColonistTransfer.Load(colony, TransferVessel(), resource), rb, () => TransferVessel() != null);
            });
        }

        private void BuildPeople(RectTransform page, Bindings b)
        {
            Kit.Heading(page, "Residents");
            new ListView<Colonist>(page, b, () => colony.colonists, c => c.name, (row, colonist, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, colonist.name, 13f, bold: true, width: 170f);
                Kit.Label(r, colonist.Trait, 12f, Kit.Colors.Muted, width: 90f);
                Kit.Label(r, rb, () => (colonist.home != null ? colony.GetBuilding(colonist.home)?.Definition?.title : "no bed") + " · " +
                    (!colonist.CanWork ? "doesn't work" : colonist.work != null ? colony.GetBuilding(colonist.work)?.Definition?.title : "no work"), 12f, Kit.Colors.Muted, flex: true);
                Kit.Button(r, "Move out", () => ColonistTransfer.MoveOut(colony, colonist, FlightGlobals.ActiveVessel), rb,
                    () => ColonistTransfer.SeatNear(colony, FlightGlobals.ActiveVessel) != null);
            }, "Nobody lives here yet.");

            Kit.Heading(page, "At the colony");
            new ListView<ProtoCrewMember>(page, b, CrewHere, k => k.name, (row, kerbal, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, kerbal.name, 13f, bold: true, width: 170f);
                Kit.Label(r, kerbal.trait, 12f, Kit.Colors.Muted, width: 90f);
                Kit.Label(r, rb, () => (VesselOf(kerbal)?.vesselName ?? "") + (ColonistTransfer.CannotMoveIn(colony, kerbal) is string reason ? " · " + reason : ""), 12f, Kit.Colors.Muted, flex: true);
                Kit.Button(r, "Move in", () => { Vessel v = VesselOf(kerbal); if (v != null) { ColonistTransfer.MoveIn(colony, v, kerbal); } }, rb,
                    () => ColonistTransfer.CannotMoveIn(colony, kerbal) == null);
            }, "No kerbals in vessels at the colony.");
        }

        private IEnumerable<ProtoCrewMember> CrewHere()
        {
            KerbalKonstructs.Core.GroupCenter center = KerbalKonstructs.API.GetGroupCenter(colony.groupName, colony.bodyName);
            if (center?.gameObject == null)
            {
                return Enumerable.Empty<ProtoCrewMember>();
            }
            Vector3d middle = center.gameObject.transform.position;
            return FlightGlobals.VesselsLoaded.Where(v => v.mainBody.name == colony.bodyName && ColonistTransfer.OnGround(v) &&
                Vector3d.Distance(v.GetWorldPos3D(), middle) <= FootholdSettings.moveInRange).SelectMany(v => v.GetVesselCrew()).ToList();
        }

        private static Vessel VesselOf(ProtoCrewMember kerbal) => FlightGlobals.VesselsLoaded.FirstOrDefault(v => v.GetVesselCrew().Contains(kerbal));

        private void BuildProduction(RectTransform page, Bindings b)
        {
            new ListView<Building>(page, b, () => colony.buildings.Where(x => x.Works && (x.Definition.recipes.Count > 0 || x.Definition.mines.Count > 0)), x => x.uuid, (row, building, rb) =>
            {
                RectTransform panel = Kit.Column(row, 2f, 0, "Producer");
                Kit.Background(panel, Kit.Skin?.box?.normal?.background, Kit.Colors.Row);
                RectTransform head = Kit.Row(panel, 10f, 10, 6);
                Kit.Label(head, building.Definition.title, 13f, bold: true, flex: true);
                Kit.Label(head, rb, () => ProductionNote(building), 12f, width: 300f);
                // each recipe and mine: what it makes now, and a switch (not everything is needed all the time)
                foreach (Mine mine in building.Definition.mines)
                {
                    Mine m = mine;
                    ProducerRow(panel, rb, building, Building.MineKey(m), "Mine " + m.resource, () => MineRate(building, m));
                }
                foreach (Recipe recipe in building.Definition.recipes)
                {
                    Recipe r = recipe;
                    ProducerRow(panel, rb, building, r.name, r.name, () => RecipeRate(building, r));
                }
            }, "Nothing produces yet.");
            RectTransform food = Kit.PanelRow(page);
            Kit.Label(food, "Colonists", 13f, bold: true, width: 170f);
            Kit.Label(food, b, () => string.Join(", ", LifeSupport.Needs.Select(n => "eat " + (n.perSecond * colony.colonists.Count * FootholdSettings.rationFactor *
                KSPUtil.dateTimeFormatter.Day).ToString("0.#") + " " + n.resource + " / day")), 12f, flex: true);
            Kit.Label(food, b, () => ColonyTexts.Food(colony), 12f, width: 160f);
        }

        private static void ProducerRow(RectTransform panel, Bindings rb, Building building, string key, string title, Func<string> rate)
        {
            RectTransform line = Kit.Row(panel, 10f, 10, 2);
            Kit.Label(line, rb, () => building.stopped.Contains(key) ? "<color=" + Kit.RichHex(Kit.Colors.Muted) + ">" + title + "</color>" : title, 12f, width: 150f);
            Kit.Label(line, rb, () => building.stopped.Contains(key) ? "<color=" + Kit.RichHex(Kit.Colors.Muted) + ">switched off</color>" : rate(), 12f, flex: true);
            Kit.Button(line, rb, () => building.stopped.Contains(key) ? "Off" : "On", () =>
            {
                if (!building.stopped.Remove(key))
                {
                    building.stopped.Add(key);
                }
            }, width: 60f);
        }

        private string MineRate(Building building, Mine mine)
        {
            if (building.WaitsForScan)
            {
                return "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + colony.bodyName + " isn't scanned: it needs an orbital survey</color>";
            }
            building.abundance.TryGetValue(mine.resource, out double abundance);
            double perDay = mine.perDayPerPercent * abundance * 100d * colony.Efficiency(building) * FootholdSettings.industrySpeed * Days.Shown;
            return perDay.ToString("0.#") + " " + mine.resource + " / day (" + (abundance * 100d).ToString("0.#") + " % here)";
        }

        private string RecipeRate(Building building, Recipe recipe)
        {
            bool lifeSupport = recipe.outputs.Any(o => LifeSupport.Resources.Contains(o.resource));
            double factor = colony.Efficiency(building) * (lifeSupport ? 1d : FootholdSettings.industrySpeed) * Days.Shown;
            string In(IEnumerable<ResourceAmount> list) => string.Join(" + ", list.Select(x => (x.amount * factor).ToString("0.#") + " " + x.resource));
            return (recipe.inputs.Count > 0 ? In(recipe.inputs) + " -> " : "") + In(recipe.outputs) + " / day";
        }

        private string ProductionNote(Building building)
        {
            if (building.Definition.buildsVessels && colony.disassemblies.Count > 0)
            {
                return "<color=" + Kit.RichHex(Kit.Colors.Info) + ">paused: recycling</color>";
            }
            if (colony.OnStrike && !building.Definition.MakesFood)
            {
                return "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">strike</color>";
            }
            double efficiency = colony.Efficiency(building);
            string why = string.Join(", ", new[] { colony.Staffing(building) < 0.999d ? "short of workers" : null, ColonyTexts.Lacking(building) }.Where(w => w != null));
            return efficiency >= 0.999d ? "<color=" + Kit.RichHex(Kit.Colors.Good) + ">100 %</color>" :
                "<color=" + Kit.RichHex(Kit.Colors.Caution) + ">" + (efficiency * 100d).ToString("0") + " %: " + why + "</color>";
        }

        private void BuildLaunches(RectTransform page, Bindings b)
        {
            Kit.Heading(page, "Launch pads");
            new ListView<Building>(page, b, () => colony.buildings.Where(x => !string.IsNullOrEmpty(x.launchSiteName)), x => x.uuid, (row, pad, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                LaunchSiteDefinition site = pad.Definition.launchSite;
                Kit.Label(r, pad.launchSiteName + "  <size=11><color=" + Kit.RichHex(Kit.Colors.Muted) + ">" + site.type +
                    (site.maxMass > 0f ? " · " + site.maxMass.ToString("0") + " t" : "") + "</color></size>", 13f, flex: true);
                Kit.Label(r, rb, () => ColonyLaunches.Problems(colony, null, null) is List<string> problems && problems.Count > 0
                    ? "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + problems[0] + "</color>" : "<color=" + Kit.RichHex(Kit.Colors.Good) + ">ready</color>", 12f, width: 260f);
            }, "No launch pad: build one from the catalog.");

            Kit.Heading(page, "Workshop line");
            new ListView<Disassembly>(page, b, () => colony.disassemblies.ToList(), j => j.vesselName + j.GetHashCode() + colony.disassemblies.IndexOf(j), (row, job, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                Kit.Label(r, (colony.disassemblies.IndexOf(job) + 1) + ".", 13f, width: 20f);
                Kit.Label(r, job.vesselName + (job.hangar != null ? " (hangar)" : ""), 13f, width: 200f);
                Kit.Bar(r, rb, () => (float)job.Progress, Kit.Colors.Info);
                Kit.Label(r, rb, () => job.partsDone.ToString("0") + "/" + job.partsTotal.ToString("0") + " · " + Math.Max(0d, job.hoursNeeded - job.hoursDone).ToString("0.#") + " h", 12f, Kit.Colors.Muted, width: 120f);
                if (colony.disassemblies.IndexOf(job) > 0)
                {
                    Kit.Button(r, "First", () => Recycling.MoveToFront(colony, job));
                }
            }, "Nothing to take apart.");

            Kit.Heading(page, "Recycle");
            new ListView<Vessel>(page, b, () => Recycling.Candidates(colony), v => v.id.ToString(), (row, vessel, rb) =>
            {
                RectTransform r = Kit.PanelRow(row);
                double open = Math.Floor(Recycling.DryMass(vessel) * FootholdSettings.shipPartsPerTon * FootholdSettings.recycleFactor);
                double hangar = Math.Floor(Recycling.DryMass(vessel) * FootholdSettings.shipPartsPerTon * (FootholdSettings.recycleFactor + FootholdSettings.hangarRecycleBonus));
                Kit.Label(r, vessel.vesselName + "  <size=11><color=" + Kit.RichHex(Kit.Colors.Muted) + ">" + open.ToString("0") + " / " + hangar.ToString("0") + " " +
                    FootholdSettings.shipPartsResource + " (open / hangar)</color></size>", 13f, flex: true);
                Kit.Label(r, rb, () => Recycling.CannotRecycle(colony, vessel) is string reason ? "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + reason + "</color>" : "", 11f, width: 150f);
                ConfirmButton(r, rb, vessel, "Recycle", () => Recycling.CannotRecycle(colony, vessel) == null, () => Recycling.Recycle(colony, vessel, false));
                ConfirmButton(r, rb, vessel, "Hangar", () => Recycling.CannotRecycleInHangar(colony, vessel) == null, () => Recycling.Recycle(colony, vessel, true));
            }, "No vessel without crew stands at the colony.");
        }

        /// <summary>A button that needs a second click within 4 s</summary>
        private void ConfirmButton(Transform parent, Bindings b, Vessel vessel, string label, Func<bool> enabled, Action action)
        {
            Kit.Button(parent, b, () => confirmVessel == vessel.id && confirmKind == label && Time.unscaledTime < confirmUntil ? "Sure?" : label, () =>
            {
                if (confirmVessel == vessel.id && confirmKind == label && Time.unscaledTime < confirmUntil)
                {
                    confirmVessel = Guid.Empty;
                    action();
                }
                else
                {
                    confirmVessel = vessel.id;
                    confirmKind = label;
                    confirmUntil = Time.unscaledTime + 4f;
                }
                Refresh();
            }, enabled, 72f);
        }
    }
}

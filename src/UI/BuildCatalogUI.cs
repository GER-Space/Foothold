using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.UIKit;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// The build catalog (flight): the buildings that can be placed at the colony within range (or, without one,
    /// a Colony Core and decoration), filtered by kind, as cards; the selected one's details (what it does, materials
    /// against the stock, engineer hours, what it needs) and "Place", which starts KK's placement editor.
    /// </summary>
    public class BuildCatalogUI : Window
    {
        private string filter = "All";
        private BuildingDefinition selected;

        private static readonly string[] filters = { "All", "Living", "Production", "Storage", "Launch", "Roads & tunnels", "Decoration" };

        protected override string Name => "Foothold.Catalog";
        protected override float Width => 820f;
        protected override Vector2 DefaultPosition => new Vector2(430f, 260f);
        protected override string Title
        {
            get
            {
                Colony colony = ColonyWindowUI.CurrentColony();
                return colony != null ? "Build at " + colony.groupName : "Found a colony";
            }
        }

        private Colony colonyShown;
        // the name typed for a new colony (null: the default one)
        private string colonyName;

        private static CelestialBody Body => FlightGlobals.ActiveVessel?.mainBody;

        private string NewName()
        {
            string typed = Groups.Clean(colonyName);
            return typed != "" || Body == null ? typed : Groups.NewColonyName(Body);
        }

        /// <summary>Why the selected building can't be placed now, or null (for a new colony also what is wrong with its name)</summary>
        private string WhyNot(BuildingDefinition d, Colony colony)
        {
            return BuildingPlacement.CannotPlace(d, colony, FlightGlobals.ActiveVessel) ?? (d.isCore && colony == null ? Groups.Problem(NewName(), Body) : null);
        }

        protected override void OnRefresh()
        {
            Colony now = ColonyWindowUI.CurrentColony();
            if (now != colonyShown)
            {
                // founded (or at another colony): the next new one gets a new name
                colonyName = now != null ? null : colonyName;
                Rebuild();
            }
        }

        private static string Kind(BuildingDefinition d)
        {
            if (!d.requiresColony) return "Decoration";
            if (d.isConnector) return "Roads & tunnels";
            if (d.launchSite != null || d.recycleMassCapacity > 0d) return "Launch";
            if (d.colonistCapacity > 0 || d.isCore) return "Living";
            if (d.recipes.Count > 0 || d.mines.Count > 0 || d.buildsVessels) return "Production";
            return "Storage";
        }

        private IEnumerable<BuildingDefinition> Shown(Colony colony)
        {
            Vessel vessel = FlightGlobals.ActiveVessel;
            return BuildingDatabase.All
                .Where(d => colony != null ? !(d.isCore && BuildingPlacement.CannotPlace(d, colony, vessel) != null) : d.isCore || !d.requiresColony)
                .Where(d => filter == "All" || Kind(d) == filter)
                .OrderBy(d => !d.isCore).ThenBy(d => Array.IndexOf(filters, Kind(d))).ThenBy(d => d.title);
        }

        protected override void Build(RectTransform content)
        {
            Colony colony = ColonyWindowUI.CurrentColony();
            colonyShown = colony;
            Kit.Label(content, bindings, () => StockLine(colony), 12f, Kit.Colors.Muted);

            RectTransform chips = Kit.Row(content, 6f, 0, 0, "Filters");
            foreach (string f in filters)
            {
                string name = f;
                UnityEngine.UI.Button chip = Kit.Button(chips, name, () => { filter = name; Rebuild(); }, height: 28f);
                if (name == filter)
                {
                    chip.GetComponentInChildren<TMPro.TextMeshProUGUI>().color = Kit.Colors.Accent;
                }
            }

            RectTransform body = Kit.Row(content, 10f, 0, 0, "Body");
            ((UnityEngine.UI.HorizontalLayoutGroup)body.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>()).childAlignment = TextAnchor.UpperLeft;
            RectTransform gridColumn = Kit.Column(body, 0f);
            Kit.Size(gridColumn, flexWidth: 1f);
            RectTransform grid = Kit.Scroll(gridColumn, 480f, 8f);
            List<BuildingDefinition> shown = Shown(colony).ToList();
            if (selected == null || !shown.Contains(selected))
            {
                selected = shown.FirstOrDefault();
            }
            for (int i = 0; i < shown.Count; i += 3)
            {
                RectTransform row = Kit.Row(grid, 8f);
                foreach (BuildingDefinition d in shown.Skip(i).Take(3))
                {
                    BuildingDefinition definition = d;
                    RectTransform card = Kit.Column(row, 2f, 6, "Card");
                    Kit.Background(card, Kit.Skin?.box?.normal?.background, d == selected ? Kit.Colors.Selected : Kit.Colors.Row);
                    Kit.Size(card, width: 160f, height: 150f);
                    UnityEngine.UI.RawImage picture = Kit.Picture(card, Preview(d, 128), 148f, 92f);
                    bool unlocked = d.Unlocked;
                    if (!unlocked && picture != null)
                    {
                        // not researched yet: dimmed, with the node that unlocks it
                        picture.color = new Color(1f, 1f, 1f, 0.35f);
                    }
                    Kit.Label(card, d.title, 13f, d == selected ? Kit.Colors.Accent : unlocked ? Kit.Colors.Text : Kit.Colors.Muted, true);
                    Kit.Label(card, unlocked ? Size(d) : "Needs " + d.TechTitle, 11f, unlocked ? Kit.Colors.Muted : Kit.Colors.Warn);
                    UnityEngine.UI.Button pick = card.gameObject.AddComponent<UnityEngine.UI.Button>();
                    pick.targetGraphic = card.GetComponent<UnityEngine.UI.Image>();
                    pick.onClick.AddListener(() => { selected = definition; Rebuild(); });
                }
            }
            if (shown.Count == 0)
            {
                Kit.Label(grid, "Nothing of this kind can be built here.", 12f, Kit.Colors.Muted);
            }

            RectTransform details = Kit.Column(body, 6f, 10, "Details");
            Kit.Background(details, Kit.Skin?.box?.normal?.background, Kit.Colors.Panel);
            Kit.Size(details, width: 260f);
            if (selected == null)
            {
                return;
            }
            Kit.Picture(details, Preview(selected, 256), 240f, 160f);
            Kit.Label(details, selected.title, 15f, Kit.Colors.Accent, true);
            Kit.Label(details, Size(selected), 12f, Kit.Colors.Muted);
            Kit.Label(details, Describe(selected), 12f);
            foreach (ResourceAmount cost in selected.buildCost)
            {
                RectTransform line = Kit.Row(details, 6f);
                Kit.Label(line, cost.resource, 12f, flex: true);
                ResourceAmount c = cost;
                Kit.Label(line, bindings, () => c.amount.ToString("0") + (colony != null ? " <color=" + Kit.RichHex(Kit.Colors.Muted) + ">(" +
                    colony.resources.Amount(c.resource).ToString("0") + " here)</color>" : ""), 12f);
            }
            if (selected.buildHours > 0d)
            {
                RectTransform line = Kit.Row(details, 6f);
                Kit.Label(line, "Engineer hours", 12f, flex: true);
                Kit.Label(line, selected.buildHours.ToString("0.#") + " h", 12f);
            }
            if (selected.isCore && colony == null)
            {
                RectTransform line = Kit.Row(details, 6f);
                Kit.Label(line, "Name", 12f);
                Kit.TextField(line, bindings, NewName, typed => colonyName = typed, live: true).characterLimit = Groups.MaxNameLength;
            }
            Kit.Label(details, bindings, () => WhyNot(selected, colony) is string reason
                ? "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + reason + "</color>" : "", 12f);
            BuildingDefinition place = selected;
            Kit.Button(details, BuildingPlacement.Active ? "Placing…" : selected.isCore && colony == null ? "Found the colony here" : "Place in the colony",
                () => BuildingPlacement.Start(place, colony, FlightGlobals.ActiveVessel, colonyName), bindings, () => !BuildingPlacement.Active && WhyNot(place, colony) == null, height: 34f);
            Kit.Label(details, "Click a cell of the hex grid to put it there, click it again to place it; Q / E turn it." +
                (selected.side == 1 ? " Green cells can be used, yellow ones aren't connected yet, red ones are taken." : "") +
                (selected.AutoLayout ? " The road lays itself out from its neighbors." :
                 selected.IsTunnel ? " Once placed, it turns to the airlock or tunnel next to it. For a junction, pick the shape with the Variant row of KK's placement editor." :
                 selected.layouts.Count > 0 ? " Pick its shape with the Variant row of KK's placement editor." : "") +
                (selected.airlocks.Count > 0 ? " The blue mark is its airlock, where its tunnel has to start." : ""), 11f, Kit.Colors.Muted);
        }

        /// <summary>KK's picture of the building's model (rendered once, kept by KK), or null</summary>
        private static Texture Preview(BuildingDefinition d, int size, string model = null)
        {
            model = model ?? d.model;
            try
            {
                return KerbalKonstructs.API.GetModelPreview(model, size);
            }
            catch (Exception e)
            {
                Log.UserWarning("No preview of " + model + ": " + e.Message);
                return null;
            }
        }

        private static string Size(BuildingDefinition d)
        {
            List<string> parts = new List<string> { Footprint.CellsText(d) };
            if (d.colonistCapacity > 0) parts.Add(d.colonistCapacity + " beds");
            if (d.jobs > 0) parts.Add(d.jobs + " jobs");
            if (d.launchSite != null) parts.Add("launch site");
            return string.Join(" · ", parts);
        }

        private static string Describe(BuildingDefinition d)
        {
            List<string> lines = new List<string>();
            if (!string.IsNullOrEmpty(d.description)) lines.Add(d.description);
            if (d.isCore) lines.Add("Founds a colony: buildings work when a road or tunnel connects them to it.");
            if (d.isConnector) lines.Add("Connects buildings to the core. " + (d.IsTunnel ? "Tunnels bring the workers." : "Roads and platforms carry the goods."));
            if (d.needsTunnel || d.needsRoad)
            {
                string needs = d.needsTunnel && d.needsRoad ? "a tunnel and a road" : d.needsTunnel ? "a tunnel" : "a road";
                lines.Add(d.Produces && FootholdSettings.missingAccessSpeed < 0.999d
                    ? "Full speed needs " + needs + " to the core, " + (FootholdSettings.missingAccessSpeed * 100d).ToString("0") + " % without" + (d.needsTunnel && d.needsRoad ? " one of them." : ".")
                    : "Belongs at " + needs + ".");
            }
            if (!d.requiresColony) lines.Add("Decoration: can stand anywhere, also at an outpost.");
            foreach (Recipe recipe in d.recipes)
            {
                lines.Add("Makes " + string.Join(" + ", recipe.outputs.Select(o => (o.amount * Days.Shown).ToString("0.#") + " " + o.resource)) +
                    (recipe.inputs.Count > 0 ? " from " + string.Join(" + ", recipe.inputs.Select(i => (i.amount * Days.Shown).ToString("0.#") + " " + i.resource)) : "") + " a day.");
            }
            foreach (Mine mine in d.mines)
            {
                lines.Add("Mines " + mine.resource + ": " + (mine.perDayPerPercent * Days.Shown).ToString("0.#") + " a day per percent of abundance at its spot.");
            }
            if (d.storage.Count > 0)
            {
                lines.Add("Stores " + string.Join(", ", d.storage.Select(s => s.amount.ToString("0") + " " + s.resource)) + ".");
            }
            if (d.buildsVessels) lines.Add("Lets the colony's pads launch vessels, and takes recycled vessels apart.");
            if (d.launchSite != null) lines.Add("A launch site (" + d.launchSite.type + (d.launchSite.maxMass > 0f ? ", up to " + d.launchSite.maxMass.ToString("0") + " t" : "") + ").");
            if (d.recycleMassCapacity > 0d) lines.Add("Holds a vessel up to " + d.recycleMassCapacity.ToString("0") + " t while it's recycled: more ship parts.");
            if (d.MakesFood) lines.Add("Keeps working during a strike.");
            return string.Join(" ", lines);
        }

        private static string StockLine(Colony colony)
        {
            if (colony == null)
            {
                return "No colony within range: found one with a Colony Core, or place decoration at an outpost.";
            }
            List<Construction.Worker> engineers = Construction.EngineersAt(colony, out int withoutTools);
            return "Stock: " + colony.resources.Amount(FootholdSettings.constructionResource).ToString("0") + " " + FootholdSettings.constructionResource +
                " · engineers here: " + (engineers.Count == 0 ? "none" : string.Join(", ", engineers.Select(e => e.name))) +
                (withoutTools > 0 ? " · " + withoutTools + " without hammer and drill" : "");
        }
    }
}

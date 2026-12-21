using System;
using System.Collections.Generic;
using System.Linq;
using Foothold.UIKit;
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
        private readonly Dictionary<string, string> chosenLayouts = new Dictionary<string, string>();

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

        protected override void OnRefresh()
        {
            Colony now = ColonyWindowUI.CurrentColony();
            if (now != colonyShown)
            {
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
                    Kit.Picture(card, Preview(d, 128), 148f, 92f);
                    Kit.Label(card, d.title, 13f, d == selected ? Kit.Colors.Accent : Kit.Colors.Text, true);
                    Kit.Label(card, Size(d), 11f, Kit.Colors.Muted);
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
            LayoutDefinition chosen = ChosenLayout(selected);
            Kit.Picture(details, Preview(selected, 256, chosen?.model), 240f, 160f);
            Kit.Label(details, selected.title, 15f, Kit.Colors.Accent, true);
            Kit.Label(details, Size(selected), 12f, Kit.Colors.Muted);
            if (chosen != null)
            {
                // the shape: pick it before placing, or while placing (the piece changes at once); point it with Q / E
                Kit.Label(details, "Layout", 12f, Kit.Colors.Muted);
                BuildingDefinition owner = selected;
                for (int i = 0; i < owner.layouts.Count; i += 3)
                {
                    RectTransform line = Kit.Row(details, 4f);
                    foreach (LayoutDefinition l in owner.layouts.Skip(i).Take(3))
                    {
                        LayoutDefinition layout = l;
                        UnityEngine.UI.Button button = Kit.Button(line, l.title, () => ChooseLayout(owner, layout), width: 76f, height: 26f);
                        if (l == chosen)
                        {
                            button.GetComponentInChildren<TMPro.TextMeshProUGUI>().color = Kit.Colors.Accent;
                        }
                    }
                }
            }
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
            Kit.Label(details, bindings, () => BuildingPlacement.CannotPlace(selected, colony, FlightGlobals.ActiveVessel) is string reason
                ? "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + reason + "</color>" : "", 12f);
            BuildingDefinition place = selected;
            Kit.Button(details, BuildingPlacement.Active ? "Placing…" : selected.isCore && colony == null ? "Found the colony here" : "Place in the colony",
                () => BuildingPlacement.Start(place, colony, FlightGlobals.ActiveVessel, ChosenLayout(place)), bindings,
                () => !BuildingPlacement.Active && BuildingPlacement.CannotPlace(place, colony, FlightGlobals.ActiveVessel) == null, height: 34f);
            Kit.Label(details, "Snaps to the hex grid and turns in 60° steps (KK's placement editor: Q / E)." +
                (chosen != null ? " The layout can be changed while placing, and later in the colony's Buildings tab." : ""), 11f, Kit.Colors.Muted);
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

        /// <summary>The layout chosen for a building with layouts (the first one until another is picked), or null</summary>
        private LayoutDefinition ChosenLayout(BuildingDefinition d)
        {
            if (d.layouts.Count == 0)
            {
                return null;
            }
            return chosenLayouts.TryGetValue(d.name, out string title) ? d.layouts.FirstOrDefault(l => l.title == title) ?? d.layouts[0] : d.layouts[0];
        }

        private void ChooseLayout(BuildingDefinition d, LayoutDefinition layout)
        {
            chosenLayouts[d.name] = layout.title;
            // the piece being placed takes it at once
            if (BuildingPlacement.Placing == d && BuildingPlacement.PlacingUuid != null)
            {
                Layouts.Apply(BuildingPlacement.PlacingUuid, d, layout);
            }
            Rebuild();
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
            if (d.isCore) lines.Add("Founds a colony: buildings work when a road or tunnel connects them to it.");
            if (d.isConnector) lines.Add("Connects buildings to the core.");
            if (!d.requiresColony) lines.Add("Decoration: can stand anywhere, also at an outpost.");
            foreach (Recipe recipe in d.recipes)
            {
                lines.Add("Makes " + string.Join(" + ", recipe.outputs.Select(o => o.amount.ToString("0.#") + " " + o.resource)) +
                    (recipe.inputs.Count > 0 ? " from " + string.Join(" + ", recipe.inputs.Select(i => i.amount.ToString("0.#") + " " + i.resource)) : "") + " a day.");
            }
            foreach (Mine mine in d.mines)
            {
                lines.Add("Mines " + mine.resource + ": " + mine.perDayPerPercent.ToString("0.#") + " a day per percent of abundance at its spot.");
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

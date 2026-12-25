using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.UIKit;
using KSP.UI.Screens;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Foothold
{
    /// <summary>
    /// All colonies and outposts (Space Center, Tracking Station): a table with body, residents, food, key stock,
    /// the workshop's line and what needs attention, as of now (the background simulation catches up when it's
    /// shown). Clicking a colony shows its buildings, stock and alerts below it (read-only).
    /// </summary>
    public class ColoniesOverviewUI : Window
    {
        private readonly HashSet<string> expanded = new HashSet<string>();

        protected override string Name => "Foothold.Overview";
        protected override float Width => 1000f;
        protected override Vector2 DefaultPosition => new Vector2(0f, 300f);
        protected override string Title => "Colonies and outposts  <size=12><color=" + Kit.RichHex(Kit.Colors.Muted) + ">" + Summary() + "</color></size>";

        private static IEnumerable<Colony> Colonies => FootholdScenario.Instance?.Colonies ?? Enumerable.Empty<Colony>();

        /// <summary>Outposts that aren't the terrain work of a colony</summary>
        private static IEnumerable<Outpost> Outposts => (FootholdScenario.Instance?.Outposts ?? Enumerable.Empty<Outpost>())
            .Where(o => !o.IsEmpty && !Colonies.Any(c => c.bodyName == o.bodyName && c.groupName == o.groupName));

        private static string Summary()
        {
            return Count(Colonies.Count(), "colony", "colonies") + " · " + Count(Outposts.Count(), "outpost", "outposts") + " · " +
                Count(Colonies.Sum(c => c.colonists.Count), "resident", "residents");
        }

        private static string Count(int n, string one, string many)
        {
            return n + " " + (n == 1 ? one : many);
        }

        protected override void OnRefresh()
        {
            foreach (Colony colony in Colonies)
            {
                ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            }
        }

        private static readonly float[] widths = { 170f, 70f, 110f, 90f, 230f, 140f };

        protected override void Build(RectTransform content)
        {
            RectTransform header = Kit.Row(content, 8f, 10, 0, "Header");
            string[] titles = { "Colony", "Body", "Residents", "Food", "Key stock", "Workshop line", "Attention" };
            for (int i = 0; i < titles.Length; i++)
            {
                Kit.Label(header, titles[i], 12f, Kit.Colors.Muted, true, width: i < widths.Length ? widths[i] : -1f, flex: i >= widths.Length);
            }
            RectTransform list = Kit.Scroll(content, 460f, 6f, bindings, 80f);
            new ListView<Colony>(list, bindings, () => Colonies.OrderBy(c => c.bodyName).ThenBy(c => c.groupName), c => c.Key + expanded.Contains(c.Key), BuildColony,
                "No colonies yet: land engineers somewhere and found one with a Colony Core.");
            new ListView<Outpost>(list, bindings, () => Outposts.OrderBy(o => o.bodyName).ThenBy(o => o.groupName), o => o.Key, BuildOutpost);
            Kit.Label(content, "Colonies run in the background; the numbers are as of now. Click a colony for its details.", 11f, Kit.Colors.Muted);
        }

        private void BuildColony(RectTransform parent, Colony colony, Bindings b)
        {
            RectTransform block = Kit.Column(parent, 4f, 0, "Colony");
            RectTransform row = Kit.PanelRow(block, 8f);
            Button click = row.gameObject.AddComponent<Button>();
            click.targetGraphic = row.GetComponent<Image>();
            click.onClick.AddListener(() =>
            {
                if (!expanded.Remove(colony.Key))
                {
                    expanded.Add(colony.Key);
                }
                Refresh();
            });
            Kit.Label(row, (expanded.Contains(colony.Key) ? "- " : "+ ") + colony.groupName, 13f, bold: true, width: widths[0]);
            Kit.Label(row, colony.bodyName, 12f, width: widths[1]);
            Kit.Label(row, b, () => colony.colonists.Count + " (" + colony.colonists.Count(c => c.CanWork) + " colonists)", 12f, width: widths[2]);
            Kit.Label(row, b, () => ColonyTexts.Food(colony), 12f, width: widths[3]);
            Kit.Label(row, b, () => KeyStock(colony), 11f, Kit.Colors.Muted, width: widths[4]);
            Kit.Label(row, b, () => colony.disassemblies.Count == 0 ? "empty" :
                string.Join(", ", colony.disassemblies.Select((j, i) => j.vesselName + (i == 0 ? " (" + (j.Progress * 100d).ToString("0") + " %)" : ""))), 12f, width: widths[5]);
            Kit.Label(row, b, () => Attention(colony), 12f, flex: true);

            if (!expanded.Contains(colony.Key))
            {
                return;
            }
            RectTransform details = Kit.Column(block, 4f, 0, "Details");
            ((VerticalLayoutGroup)details.GetComponent<VerticalLayoutGroup>()).padding = new RectOffset(24, 0, 0, 4);
            new ListView<string>(details, b, () => ColonyTexts.Alerts(colony), a => a, (r, alert, rb) =>
                Kit.Label(r, "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">!</color>  " + alert, 12f));
            Kit.Label(details, "Buildings", 12f, Kit.Colors.Accent, true);
            new ListView<Building>(details, b, () => colony.buildings.Where(x => x.Definition != null), x => x.uuid + x.state, (r, building, rb) =>
            {
                RectTransform line = Kit.Row(r, 8f);
                Kit.Label(line, building.Definition.title, 12f, width: 200f);
                Kit.Label(line, rb, () => ColonyTexts.BuildingState(colony, building), 12f, Kit.Colors.Muted, flex: true);
            });
            Kit.Label(details, "Stock", 12f, Kit.Colors.Accent, true);
            Kit.Label(details, b, () => string.Join("   ", colony.resources.Resources.Union(LifeSupport.Resources).Distinct().OrderBy(r => r)
                .Select(r => r + " " + colony.resources.Amount(r).ToString("0") + "/" + colony.resources.Capacity(r).ToString("0"))), 12f);
        }

        private static string KeyStock(Colony colony)
        {
            string[] keys = { FootholdSettings.shipPartsResource, FootholdSettings.constructionResource, "LiquidFuel", "Ore" };
            IEnumerable<string> parts = keys.Where(k => colony.resources.Capacity(k) > 0d).Select(k => colony.resources.Amount(k).ToString("0") + " " + k);
            string text = string.Join(" · ", parts);
            return text.Length > 0 ? text : "—";
        }

        private static string Attention(Colony colony)
        {
            List<string> alerts = ColonyTexts.Alerts(colony);
            if (alerts.Count == 0)
            {
                return "<color=" + Kit.RichHex(Kit.Colors.Good) + ">none</color>";
            }
            return "<color=" + Kit.RichHex(Kit.Colors.Warn) + ">" + alerts[0] + "</color>" + (alerts.Count > 1 ? " <color=" + Kit.RichHex(Kit.Colors.Muted) + ">+" + (alerts.Count - 1) + "</color>" : "");
        }

        private void BuildOutpost(RectTransform parent, Outpost outpost, Bindings b)
        {
            RectTransform row = Kit.PanelRow(parent, 8f);
            Kit.Label(row, "   " + outpost.groupName, 13f, bold: true, width: widths[0]);
            Kit.Label(row, outpost.bodyName, 12f, width: widths[1]);
            Kit.Label(row, "outpost", 12f, Kit.Colors.Muted, width: widths[2]);
            Kit.Label(row, b, () => string.Join(", ", outpost.terrainWorks.Select(w => w.Title + (w.state == TerrainWorkState.Done ? " (done)" :
                " (" + (100d * w.workDone / System.Math.Max(1e-6, w.HoursNeeded)).ToString("0") + " %)"))) +
                (outpost.buildings.Count > 0 ? (outpost.terrainWorks.Count > 0 ? ", " : "") + outpost.buildings.Count + " decoration(s)" : ""), 12f, flex: true);
        }
    }


    /// <summary>The colonies overview and its toolbar button at the Space Center</summary>
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class FootholdOverview : MonoBehaviour
    {
        public static readonly ColoniesOverviewUI Overview = new ColoniesOverviewUI();
        private ApplicationLauncherButton button;

        private void Start()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            if (ApplicationLauncher.Ready)
            {
                AddButton();
            }
        }

        private void AddButton()
        {
            if (button != null)
            {
                return;
            }
            Texture2D icon = GameDatabase.Instance.GetTexture("Foothold/Icons/Foothold", false) ?? Texture2D.whiteTexture;
            button = ApplicationLauncher.Instance.AddModApplication(Overview.Open, Overview.Close, null, null, null, null,
                ApplicationLauncher.AppScenes.SPACECENTER | ApplicationLauncher.AppScenes.TRACKSTATION, icon);
        }

        private void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            if (button != null)
            {
                ApplicationLauncher.Instance.RemoveModApplication(button);
            }
            Overview.Close();
        }
    }

    /// <summary>The same at the Tracking Station</summary>
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class FootholdOverviewTracking : FootholdOverview
    {
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KerbalKonstructs.UIKit;

namespace Foothold.KSPedia
{
    /// <summary>
    /// Foothold's KSPedia pages: what the mod does, and what its buildings cost, need and make. All numbers come from
    /// the loaded configs (Buildings.cfg, Settings.cfg, LifeSupport.cfg), so the pages are right after a change of the
    /// balance, with patches and with other mods' buildings.
    /// The chapter goes into KSPedia through Kerbal Konstructs (API.AddKSPediaChapter, see FootholdStartup), which draws
    /// the pages (KerbalKonstructs.UIKit.PediaCanvas).
    /// </summary>
    public class PediaPage : KerbalKonstructs.UIKit.PediaPage
    {
        private const PediaCanvas.Align Left = PediaCanvas.Align.Left, Center = PediaCanvas.Align.Center, Right = PediaCanvas.Align.Right;
        private const float Margin = 32f, Full = PediaCanvas.Width - 2f * Margin, Top = 88f;
        private const int CostRows = 21;

        /// <summary>The pages in order; the first one belongs to the category itself</summary>
        public static List<PediaPage> All()
        {
            List<PediaPage> pages = new List<PediaPage>
            {
                Page("Foothold", "Foothold", Overview),
                Page("Foothold_Founding", "Founding a Colony", Founding)
            };
            // long lists (other mods' buildings) go on on another page
            List<string[]> costs = CostTable();
            int parts = Math.Max(1, (costs.Count + CostRows - 1) / CostRows);
            for (int i = 0; i < parts; i++)
            {
                int part = i;
                pages.Add(Page("Foothold_Costs" + (i > 0 ? (i + 1).ToString() : ""), "Building Costs" + (parts > 1 ? " " + (i + 1) : ""),
                    c => Costs(c, costs.Skip(part * CostRows).Take(CostRows), part == parts - 1)));
            }
            pages.Add(Page("Foothold_Production", "Production", Production));
            if (Sorted.Any(d => d.needsTunnel || d.needsRoad))
            {
                pages.Add(Page("Foothold_Access", "Roads and Tunnels", RoadsAndTunnels));
            }
            pages.Add(Page("Foothold_Resources", "Resources", Resources));
            pages.Add(Page("Foothold_Colonists", "Colonists and Food", Colonists));
            pages.Add(Page("Foothold_Launches", "Launching and Recycling", Launches));
            pages.Add(Page("Foothold_Terrain", "Terrain and Outposts", Terrain));
            return pages;
        }

        private static PediaPage Page(string name, string title, Action<PediaCanvas> body)
        {
            return new PediaPage
            {
                name = name,
                title = title,
                draw = c =>
                {
                    c.Box(0f, 0f, PediaCanvas.Width, PediaCanvas.Height, Palette.Page);
                    c.Box(0f, 0f, PediaCanvas.Width, 64f, Palette.Header);
                    c.Box(0f, 64f, PediaCanvas.Width, 3f, Palette.Accent);
                    c.Text(Margin, 0f, 640f, 64f, title, 30f, Palette.Text, Left, true, true);
                    if (name != "Foothold")
                    {
                        c.Text(PediaCanvas.Width - Margin - 300f, 0f, 300f, 64f, "Foothold", 18f, Palette.Muted, Right, false, true);
                    }
                    body(c);
                }
            };
        }

        // ------------------------------------------------------------------------------------------------ the pages

        private static void Overview(PediaCanvas c)
        {
            c.Picture(0f, 67f, PediaCanvas.Width, 256f, "Foothold/KSPedia/Overview");
            c.Text(Margin, 340f, Full, 78f, "Found colonies on other worlds. Engineers build domes, mines and workshops from the materials you bring, colonists " +
                "live and work in them, and in the end the colony builds and launches vessels of its own.", 20f, Palette.Text);
            BuildingDefinition core = Core;
            string[][] steps =
            {
                new[] { "1  Bring", "Land engineers with their tools, " + Resource(FootholdSettings.constructionResource) + ", colonists and food." },
                new[] { "2  Build", "Found the colony with a " + (core != null ? core.title : "core") + ", then add homes and a greenhouse so it can feed itself." },
                new[] { "3  Produce", "Mines, refineries and workshops turn the ground into building materials, fuel and ship parts." },
                new[] { "4  Launch", "A launch pad and a workshop make the colony a launch site you pick in the VAB." }
            };
            float w = (Full - 3f * 16f) / 4f;
            for (int i = 0; i < steps.Length; i++)
            {
                float x = Margin + i * (w + 16f);
                c.Box(x, 432f, w, 168f, Palette.Panel);
                c.Box(x, 432f, w, 3f, Palette.Accent);
                c.Text(x + 14f, 444f, w - 28f, 30f, steps[i][0], 20f, Palette.Accent, Left, true);
                c.Text(x + 14f, 480f, w - 28f, 114f, steps[i][1], 16f, Palette.Text);
            }
            c.Text(Margin, 622f, Full, 28f, "Good to know", 18f, Palette.Accent, Left, true);
            c.Text(Margin, 650f, Full, 100f, Bullets(
                "The Foothold button in flight opens the colony window: buildings, stock, people, production and launches.",
                "Colonies run all the time, also while you fly somewhere else.",
                "Not ready for a colony? Outposts are levelled ground, lights and flags without people."), 16f, Palette.Text);
        }

        private static void Founding(PediaCanvas c)
        {
            BuildingDefinition core = Core;
            string kits = Resource(FootholdSettings.constructionResource);
            string tools = Join(FootholdSettings.buildTools.Select(PediaFacts.PartTitle), " and ");
            string range = N(FootholdSettings.moveInRange) + " m";
            List<string[]> steps = new List<string[]>
            {
                new[] { "Research", core != null && Tech(core) != "" ? Tech(core) + " unlocks the " + core.title + " and the first buildings (not in sandbox games)." : "The first buildings are available from the start." },
                new[] { "Hire colonists", "They have their own tab in the Astronaut Complex" + (FootholdSettings.colonistHireCost > 0f ? ", " + N(FootholdSettings.colonistHireCost) + " funds each" : "") + ", and don't count toward the crew limit." },
                new[] { "Land on flat ground", "Everything within " + range + " of the colony's center can help: engineers, machines, and vessels carrying supplies." },
                new[] { "Place the core", "Press \"Found a colony…\" and give it a name. Click a cell of the hex grid to put it there, Q and E turn it, a second click places it." },
                new[] { "Deliver and build", "\"Deliver\" in the Buildings tab unloads the " + kits + " from vessels. Engineers with both tools then build it on EVA, also in time warp." },
                new[] { "Add homes and food", "Buildings work when they touch the core, or are joined to it by roads, tunnels or other buildings. Some need both for full speed." },
                new[] { "Move the colonists in", "In the People tab, while their vessel stands within " + range + "." }
            };
            float y = Top;
            for (int i = 0; i < steps.Count; i++)
            {
                c.Box(Margin, y, 40f, 76f, Palette.Head);
                c.Text(Margin, y, 40f, 76f, (i + 1).ToString(), 22f, Palette.Accent, Center, true, true);
                c.Box(Margin + 40f, y, 536f, 76f, Palette.Panel);
                c.Text(Margin + 54f, y + 7f, 510f, 24f, steps[i][0], 17f, Palette.Text, Left, true);
                c.Text(Margin + 54f, y + 30f, 510f, 44f, steps[i][1], 15f, Palette.Muted);
                y += 84f;
            }

            // what to take along
            float x = 632f, w = PediaCanvas.Width - Margin - 632f;
            c.Text(x, Top, w, 26f, "What to bring", 18f, Palette.Accent, Left, true);
            float rowY = Top + 32f;
            List<string[]> bring = new List<string[]>();
            List<BuildingDefinition> first = FirstBase;
            foreach (BuildingDefinition d in first)
            {
                bring.Add(new[] { d.title, Materials(d), N(Tons(d.buildCost), "0.##") + " t" });
            }
            List<ResourceAmount> all = Sum(first);
            bring.Add(new[] { "<b>First base</b>", "<b>" + Materials(all) + "</b>", "<b>" + N(Tons(all), "0.##") + " t</b>" });
            rowY = c.Table(x, rowY, new[] { new PediaCanvas.Column("Building", 112f), new PediaCanvas.Column("Materials", 172f, Right), new PediaCanvas.Column("Mass", 76f, Right) }, bring, 15f, 24f);
            double crate = PediaFacts.Crate(FootholdSettings.constructionResource);
            double needed = all.Where(a => a.resource == FootholdSettings.constructionResource).Sum(a => a.amount);
            if (crate > 0d)
            {
                rowY += 10f;
                c.Text(x, rowY, w, 44f, "That is " + N(Math.Ceiling(needed / crate - 1e-6)) + " Material Kit Crates of " + N(crate) + ".", 15f, Palette.Muted);
                rowY += 26f;
            }
            rowY += 14f;
            c.Text(x, rowY, w, 26f, "Engineers", 18f, Palette.Accent, Left, true);
            double hours = first.Sum(d => d.buildHours);
            rowY += 30f;
            List<string[]> speeds = new List<string[]>();
            foreach (int level in new[] { 0, 1, 3, 5 })
            {
                double rate = 1d + FootholdSettings.engineerLevelBonus * level;
                speeds.Add(new[] { "Engineer, level " + level, "× " + N(rate, "0.#"), N(hours / rate, "0") + " h" });
            }
            double rig = PediaFacts.RigRate();
            if (rig > 0d)
            {
                speeds.Add(new[] { PediaFacts.PartTitle("Foothold_ConstructionRig"), "× " + N(rig, "0.#"), N(hours / rig, "0") + " h" });
            }
            rowY = c.Table(x, rowY, new[] { new PediaCanvas.Column("Builder", 170f), new PediaCanvas.Column("Speed", 80f, Right), new PediaCanvas.Column("First base", 110f, Right) }, speeds, 15f, 24f);
            c.Text(x, rowY + 10f, w, 130f, Bullets(
                "Every engineer on EVA needs a " + tools + " in the inventory.",
                "Several builders add up.",
                rig > 0d ? "The rig is a vessel part and needs an engineer aboard." : null), 15f, Palette.Muted);
        }

        private static void Costs(PediaCanvas c, IEnumerable<string[]> rows, bool last)
        {
            float y = c.Table(Margin, Top, new[]
            {
                new PediaCanvas.Column("Building", 226f), new PediaCanvas.Column("Size", 90f, Right), new PediaCanvas.Column("Materials", 230f, Right),
                new PediaCanvas.Column("Mass", 84f, Right), new PediaCanvas.Column("Engineer hours", 130f, Right), new PediaCanvas.Column("Research", 200f)
            }, rows, 16f, 22f);
            if (!last)
            {
                return;
            }
            double crate = PediaFacts.Crate(FootholdSettings.constructionResource);
            string kits = Resource(FootholdSettings.constructionResource);
            c.Text(Margin, y + 10f, Full, PediaCanvas.Height - y - 16f, Bullets(
                "Engineer hours are for one engineer of level 0; each level adds " + N(FootholdSettings.engineerLevelBonus * 100d) + " %." +
                    (crate > 0d ? " A Material Kit Crate holds " + N(crate) + " " + kits + "." : ""),
                "Work can't get ahead of the materials delivered. A site you cancel gives them back (a cancelled core: to vessels nearby). Lights and flags cost nothing."), 15f, Palette.Muted);
        }

        private static void Production(PediaCanvas c)
        {
            // the chain, with the buildings that do it
            string ore = "Ore", metals = "Metals";
            BuildingDefinition mine = BuildingDatabase.All.FirstOrDefault(d => d.mines.Any(m => m.resource == ore)),
                refinery = Maker(metals), workshop = Maker(FootholdSettings.shipPartsResource), fuel = Maker("LiquidFuel");
            float y = Top + 4f;
            if (mine != null && refinery != null && workshop != null)
            {
                Station(c, 32f, y + 32f, 150f, mine.title, "digs " + Resource(ore));
                // fuel has a refinery of its own, unless a patch lets one building make both
                bool own = fuel != null && fuel != refinery;
                Station(c, 262f, y, 170f, refinery.title, fuel == refinery ? "smelts and refines" : "smelts");
                if (own)
                {
                    Station(c, 262f, y + 78f, 170f, fuel.title, "makes fuel");
                    c.Arrow(182f, y + 64f, 260f, y + 104f, Palette.Accent);
                }
                Station(c, 512f, y, 230f, workshop.title, "builds");
                Goods(c, 812f, y - 4f, 180f, Resource(FootholdSettings.shipPartsResource), "for launches");
                Goods(c, 812f, y + 46f, 180f, Resource(FootholdSettings.constructionResource), "for new buildings");
                c.Arrow(182f, y + 58f, 260f, y + 32f, Palette.Accent);
                c.Text(182f, y + 14f, 70f, 22f, Resource(ore), 14f, Palette.Muted, Center);
                c.Arrow(432f, y + 29f, 510f, y + 29f, Palette.Accent);
                c.Text(432f, y + 3f, 76f, 22f, Resource(metals), 14f, Palette.Muted, Center);
                if (fuel != null)
                {
                    Goods(c, 512f, y + 84f, 230f, "Rocket fuel", "for launches");
                    c.Arrow(432f, own ? y + 107f : y + 46f, 510f, y + 107f, Palette.Accent);
                }
                c.Arrow(742f, y + 26f, 810f, y + 16f, Palette.Accent);
                c.Arrow(742f, y + 36f, 810f, y + 64f, Palette.Accent);
                y += 146f;
            }

            List<string[]> rows = new List<string[]>();
            foreach (BuildingDefinition d in Sorted.Where(b => b.recipes.Count > 0 || b.mines.Count > 0))
            {
                List<string> uses = new List<string>(), makes = new List<string>();
                foreach (Mine m in d.mines)
                {
                    uses.Add("–");
                    makes.Add(N(m.perDayPerPercent * FootholdSettings.industrySpeed) + " " + Resource(m.resource) + " per % in the ground");
                }
                foreach (Recipe r in d.recipes.Where(r => r.outputs.Count > 0))
                {
                    double speed = (r.outputs.Any(o => LifeSupport.Resources.Contains(o.resource)) ? 1d : FootholdSettings.industrySpeed) * PediaFacts.DayLength();
                    uses.Add(r.inputs.Count == 0 ? "–" : Join(r.inputs.Select(i => N(i.amount * speed, "0.#") + " " + Resource(i.resource)), " + "));
                    makes.Add(Join(r.outputs.Select(o => N(o.amount * speed, "0.#") + " " + Resource(o.resource)), " + "));
                }
                rows.Add(new[] { d.title, d.jobs > 0 ? d.jobs.ToString() : "–", string.Join("\n", uses), string.Join("\n", makes) });
            }
            y = c.Table(Margin, y, new[]
            {
                new PediaCanvas.Column("Building", 210f), new PediaCanvas.Column("Workers", 84f, Right),
                new PediaCanvas.Column("Uses per day", 210f), new PediaCanvas.Column("Makes per day", 456f)
            }, rows, 16f, 23f);
            c.Text(Margin, y + 12f, Full, PediaCanvas.Height - y - 20f, Bullets(
                "Amounts are for a full staff: half the workers make half as much, none make nothing.",
                "A mine needs a scanned planet and depends on the ore at its spot. The ground never runs out.",
                "A building pauses when an input runs out or the storage is full.",
                FootholdSettings.missingAccessSpeed < 0.999d && Sorted.Any(d => d.Produces && (d.needsTunnel || d.needsRoad))
                    ? "Without the tunnel or the road it needs, a building is slower: see Roads and Tunnels." : null,
                "Switch single products off in the Production tab, for example when there is enough of one in stock.",
                FootholdSettings.shipPartsResource != null && workshop != null ? "While the " + workshop.title + " takes vessels apart, it makes nothing else." : null), 16f, Palette.Text);
        }

        private static void RoadsAndTunnels(PediaCanvas c)
        {
            float half = (Full - 24f) / 2f, right = Margin + half + 24f;
            BuildingDefinition tunnel = Sorted.FirstOrDefault(d => d.IsTunnel), road = Sorted.FirstOrDefault(d => d.AutoLayout);
            string slow = N(FootholdSettings.missingAccessSpeed * 100d) + " %", slower = N(FootholdSettings.missingAccessSpeed * FootholdSettings.missingAccessSpeed * 100d) + " %";
            bool matters = FootholdSettings.missingAccessSpeed < 0.999d;
            c.Text(Margin, Top, half, 26f, "Tunnels carry people", 18f, Palette.Accent, Left, true);
            c.Text(right, Top, half, 26f, "Roads carry goods", 18f, Palette.Accent, Left, true);
            if (tunnel != null)
            {
                c.Model(Margin, Top + 34f, 130f, 130f, tunnel.model);
            }
            if (road != null)
            {
                c.Model(right, Top + 34f, 130f, 130f, road.model);
            }
            c.Text(Margin + 146f, Top + 32f, half - 146f, 140f, Bullets(
                "They lead from the core to the airlocks of other buildings, and on through these.",
                "Domes have an airlock on every side a tunnel can dock at. Two domes side by side need no tunnel.",
                "Industrial buildings have one airlock."), 15f, Palette.Text);
            c.Text(right + 146f, Top + 32f, half - 146f, 140f, Bullets(
                "They lead from the core to any side of a building, and on from there.",
                "Buildings side by side still need a road.",
                "Platforms count as roads."), 15f, Palette.Text);

            float y = Top + 196f;
            List<string[]> rows = Sorted.Where(d => d.Produces && (d.needsTunnel || d.needsRoad)).Select(d => new[]
            {
                d.title, d.needsTunnel ? "yes" : "–", d.needsRoad ? "yes" : "–",
                !matters ? "no difference" : d.needsTunnel && d.needsRoad ? "one missing: " + slow + ", both: " + slower : slow
            }).ToList();
            y = c.Table(Margin, y, new[]
            {
                new PediaCanvas.Column("Full speed needs", 260f), new PediaCanvas.Column("Tunnel", 120f), new PediaCanvas.Column("Road", 120f), new PediaCanvas.Column("Speed without", 460f)
            }, rows, 16f, 23f);
            List<string> others = Sorted.Where(d => !d.Produces && (d.needsTunnel || d.needsRoad)).Select(d => d.title).ToList();
            c.Text(Margin, y + 12f, Full, PediaCanvas.Height - y - 20f, Bullets(
                "To work at all, a building only has to be joined to the core somehow: by a road, a tunnel or a building next to it.",
                others.Count > 0 ? Join(others, ", ") + ": no difference, the windows only mention what's missing." : null,
                "While you place a tunnel or a building, blue arrows on the grid show the airlocks of the industrial buildings. Q and E turn a building and its airlock.",
                "Roads and tunnels can't cross: lead them around each other, or through a building.",
                "The Buildings tab and the overview show what has no tunnel or no road."), 16f, Palette.Text);
        }

        private static void Resources(PediaCanvas c)
        {
            List<string> names = new List<string>();
            Action<string> add = r => { if (r != null && !names.Contains(r)) names.Add(r); };
            foreach (BuildingDefinition d in Sorted)
            {
                d.buildCost.ForEach(a => add(a.resource));
            }
            add(FootholdSettings.shipPartsResource);
            foreach (string r in LifeSupport.Resources)
            {
                add(r);
            }
            foreach (BuildingDefinition d in Sorted)
            {
                d.mines.ForEach(m => add(m.resource));
                d.recipes.ForEach(r => { r.inputs.ForEach(a => add(a.resource)); r.outputs.ForEach(a => add(a.resource)); });
                d.storage.ForEach(a => add(a.resource));
            }

            List<string[]> rows = new List<string[]>();
            foreach (string r in names)
            {
                List<string> uses = new List<string>();
                if (Sorted.Any(d => d.buildCost.Any(a => a.resource == r))) uses.Add("construction");
                if (LifeSupport.Resources.Contains(r)) uses.Add("the colonists");
                if (r == FootholdSettings.shipPartsResource) uses.Add("launches");
                uses.AddRange(Sorted.Where(d => d.recipes.Any(x => x.inputs.Any(a => a.resource == r))).Select(d => d.title));
                if (uses.Count == 0) uses.Add("vessels' tanks");
                List<string> from = Sorted.Where(d => d.recipes.Any(x => x.outputs.Any(a => a.resource == r)) || d.mines.Any(m => m.resource == r)).Select(d => d.title).ToList();
                if (from.Count == 0) from.Add("bring it");
                List<string> stores = Sorted.Where(d => d.storage.Any(a => a.resource == r))
                    .Select(d => d.title + " " + N(d.storage.Where(a => a.resource == r).Sum(a => a.amount))).ToList();
                double crate = PediaFacts.Crate(r);
                rows.Add(new[] { Resource(r), Lines(uses, 1), Lines(from, 1), stores.Count > 0 ? Lines(stores, 2) : "–", crate > 0d ? N(crate) : "–" });
            }
            float y = c.Table(Margin, Top, new[]
            {
                new PediaCanvas.Column("Resource", 142f), new PediaCanvas.Column("Used for", 196f), new PediaCanvas.Column("Made by", 194f),
                new PediaCanvas.Column("Stored in (units)", 362f), new PediaCanvas.Column("Crate", 66f, Right)
            }, rows, 15f, 21f);
            c.Text(Margin, y + 12f, Full, PediaCanvas.Height - y - 20f, Bullets(
                "A colony has one stock for all its buildings. Its size is the sum of what the working buildings store.",
                "The Stock tab loads and unloads vessels standing at the colony.",
                "The last column is what Foothold's crates carry; any other container works as well."), 16f, Palette.Text);
        }

        private static void Colonists(PediaCanvas c)
        {
            float half = (Full - 24f) / 2f, right = Margin + half + 24f;
            c.Text(Margin, Top, half, 26f, "People", 18f, Palette.Accent, Left, true);
            c.Text(Margin, Top + 30f, half, 250f, Bullets(
                "Every resident needs a bed. Move them in and out in the People tab.",
                "Only colonists work. Pilots, engineers and scientists can live here too, but they only take a bed and eat.",
                "Residents leave the crew roster and come back to it when they move out.",
                "Colonists are hired in their own tab of the Astronaut Complex on the home world" + (FootholdSettings.colonistHireCost > 0f ? " for " + N(FootholdSettings.colonistHireCost) + " funds each" : "") + "."), 16f, Palette.Text);

            c.Text(right, Top, half, 26f, "Food", 18f, Palette.Accent, Left, true);
            List<ResourceAmount> needs = PediaFacts.ColonistNeeds().ToList();
            c.Text(right, Top + 30f, half, 250f, Bullets(
                (needs.Count > 0 ? "A colonist needs " + Join(needs.Select(n => N(n.amount, "0.##") + " " + Resource(n.resource)), " and ") + " a day" : "Colonists eat") +
                    " (" + LifeSupport.ProfileName + "): " + N(FootholdSettings.rationFactor * 100d) + " % of a normal ration.",
                "After " + N(FootholdSettings.strikeAfterDays / PediaFacts.DayLength(), "0.#") + " days without enough food the workers strike: only buildings that make food keep running.",
                "Nobody dies and nobody leaves. Work goes on as soon as there is food again."), 16f, Palette.Text);

            float y = Top + 256f;
            c.Text(Margin, y, half, 26f, "Beds and jobs", 18f, Palette.Accent, Left, true);
            List<string[]> rows = Sorted.Where(d => d.colonistCapacity > 0 || d.jobs > 0)
                .Select(d => new[] { d.title, d.colonistCapacity > 0 ? d.colonistCapacity.ToString() : "–", d.jobs > 0 ? d.jobs.ToString() : "–" }).ToList();
            c.Table(Margin, y + 32f, new[] { new PediaCanvas.Column("Building", half - 180f), new PediaCanvas.Column("Beds", 90f, Right), new PediaCanvas.Column("Jobs", 90f, Right) }, rows, 16f, 23f);

            c.Text(right, y, half, 26f, "How much is enough?", 18f, Palette.Accent, Left, true);
            List<string> hints = new List<string>();
            foreach (BuildingDefinition d in Sorted.Where(b => b.MakesFood))
            {
                // the food that runs out first
                double fed = needs.Count == 0 ? 0d : needs.Min(n => d.recipes.Sum(r => r.outputs.Where(o => o.resource == n.resource).Sum(o => o.amount)) / n.amount);
                if (fed > 0d)
                {
                    hints.Add("One " + d.title + " with " + d.jobs + " workers feeds " + N(Math.Floor(fed + 1e-6)) + " colonists.");
                }
            }
            List<BuildingDefinition> industry = Industry;
            if (industry.Count > 0)
            {
                int staff = FirstBase.Concat(industry).Sum(d => d.jobs), beds = FirstBase.Sum(d => d.colonistCapacity);
                BuildingDefinition home = Sorted.Where(d => !d.isCore && d.colonistCapacity > 0).OrderByDescending(d => d.colonistCapacity).FirstOrDefault();
                int more = home != null ? Math.Max(0, (int)Math.Ceiling((staff - beds) / (double)home.colonistCapacity)) : 0;
                hints.Add("The first base has " + beds + " beds. With " + Join(industry.Select(d => d.title), ", ") + " at full staff you need " + staff + " workers" +
                    (more > 0 ? ": " + more + " more " + home.title + (more > 1 ? "s" : "") + "." : "."));
            }
            hints.Add("Take food along for the time until the first harvest.");
            c.Text(right, y + 30f, half, 240f, Bullets(hints.ToArray()), 16f, Palette.Text);
        }

        private static void Launches(PediaCanvas c)
        {
            float half = (Full - 24f) / 2f, right = Margin + half + 24f;
            string parts = Resource(FootholdSettings.shipPartsResource);
            BuildingDefinition pad = Sorted.FirstOrDefault(d => d.launchSite != null), workshop = Sorted.FirstOrDefault(d => d.buildsVessels),
                hangar = Sorted.FirstOrDefault(d => d.recycleMassCapacity > 0d);
            string padName = pad != null ? pad.title : "launch pad", shop = workshop != null ? workshop.title : "workshop";
            c.Text(Margin, Top, half, 26f, "Launching", 18f, Palette.Accent, Left, true);
            if (pad != null)
            {
                c.Model(Margin, Top + 34f, 150f, 150f, pad.model);
            }
            c.Text(Margin + 166f, Top + 34f, half - 166f, 156f, "A finished " + padName + " is a launch site you pick in the VAB like any other. It launches while a " + shop +
                " with workers runs." + (pad != null && pad.launchSite.maxMass > 0f ? " Up to " + N(pad.launchSite.maxMass) + "\u00a0t." : ""), 16f, Palette.Text);
            c.Text(Margin, Top + 200f, half, 210f, Bullets(
                "It costs " + N(FootholdSettings.shipPartsPerTon) + " " + parts + " per ton of dry mass, and no funds.",
                "Fuel, food and cargo come from the colony's stock. If something runs short you are warned, and can launch partly filled.",
                "The vessel starts without a crew: residents board it in flight with \"Move out\"."), 16f, Palette.Text);

            c.Text(right, Top, half, 26f, "Recycling", 18f, Palette.Accent, Left, true);
            if (hangar != null)
            {
                c.Model(right, Top + 34f, 150f, 150f, hangar.model);
            }
            c.Text(right + 166f, Top + 34f, half - 166f, 156f, "A vessel without crew standing at the colony can be taken apart in the Launches tab. What it carries goes into the stock, its hull becomes " +
                parts + ".", 16f, Palette.Text);
            c.Text(right, Top + 200f, half, 210f, Bullets(
                "In the open you get back " + N(FootholdSettings.recycleFactor * 100d) + " % of the dry mass" + (hangar != null ? ", in a " + hangar.title + " " +
                    N((FootholdSettings.recycleFactor + FootholdSettings.hangarRecycleBonus) * 100d) + " % (one vessel up to " + N(hangar.recycleMassCapacity) + " t)" : "") + ".",
                "It takes the " + shop + " " + N(FootholdSettings.recycleHoursPerTon, "0.#") + " hours per ton at full staff.",
                hangar != null && hangar.facility != null ? "The " + hangar.title + " also stores vessels: click it in flight." : null), 16f, Palette.Text);

            float y = Top + 384f;
            c.Text(Margin, y, Full, 26f, "What a launch takes", 18f, Palette.Accent, Left, true);
            double perDay = workshop != null ? workshop.recipes.SelectMany(r => r.outputs).Where(o => o.resource == FootholdSettings.shipPartsResource).Sum(o => o.amount) * FootholdSettings.industrySpeed * PediaFacts.DayLength() : 0d;
            List<string[]> rows = new List<string[]>();
            foreach (double tons in new[] { 2d, 5d, 10d, 25d, 50d })
            {
                double units = tons * FootholdSettings.shipPartsPerTon;
                rows.Add(new[] { N(tons) + " t", N(units), perDay > 0d ? N(units / perDay, "0.#") : "–", N(tons * FootholdSettings.recycleHoursPerTon, "0.#") + " h" });
            }
            c.Table(Margin, y + 32f, new[]
            {
                new PediaCanvas.Column("Dry mass", 180f, Right), new PediaCanvas.Column(parts, 240f, Right),
                new PediaCanvas.Column("Days of work for one workshop", 300f, Right), new PediaCanvas.Column("To take it apart", 240f, Right)
            }, rows, 16f, 23f);
        }

        private static void Terrain(PediaCanvas c)
        {
            float half = (Full - 24f) / 2f, right = Margin + half + 24f;
            string tools = Join(FootholdSettings.terrainTools.Select(PediaFacts.PartTitle), " and ");
            c.Text(Margin, Top, half, 26f, "Levelling the ground", 18f, Palette.Accent, Left, true);
            c.Text(Margin, Top + 30f, half, 330f, Bullets(
                "Foothold button, then \"Terrain work…\". Plan a square area, or a strip for a dirt runway.",
                "Dots show the new ground: red is cut away, blue is filled up, green is level already.",
                "Move, turn and raise it with the gizmo, or set size, heading and height in steps.",
                "Engineers on EVA carrying a " + tools + " do the work, or a " + PediaFacts.PartTitle("Foothold_ConstructionRig") + ". It needs no materials.",
                "Keep vessels off the area: the ground changes when the work is finished."), 16f, Palette.Text);
            c.Text(right, Top, half, 26f, "Outposts", 18f, Palette.Accent, Left, true);
            c.Text(right, Top + 30f, half, 330f, Bullets(
                "Levelled ground and decoration without a colony, like a dirt runway with lights next to a monolith.",
                "No stock, no people, nothing to supply.",
                "A strip is a place to land, not a launch site."), 16f, Palette.Text);

            float y = Top + 320f;
            c.Text(Margin, y, half, 26f, "How long it takes", 18f, Palette.Accent, Left, true);
            List<string[]> rows = new List<string[]>();
            double rig = PediaFacts.RigRate(), top = 1d + 5d * FootholdSettings.engineerLevelBonus;
            foreach (double[] size in new[] { new[] { 20d, 20d }, new[] { 50d, 50d }, new[] { 100d, 100d }, new[] { 200d, 20d } })
            {
                double hours = size[0] * size[1] / FootholdSettings.terrainSquareMetersPerHour;
                rows.Add(new[] { N(size[0]) + " × " + N(size[1]) + " m", N(hours, "0") + " h", N(hours / top, "0") + " h", rig > 0d ? N(hours / rig, "0") + " h" : "–" });
            }
            c.Table(Margin, y + 32f, new[]
            {
                new PediaCanvas.Column("Area", 126f), new PediaCanvas.Column("Level 0", 90f, Right), new PediaCanvas.Column("Level 5", 90f, Right), new PediaCanvas.Column("Rig", half - 306f, Right)
            }, rows, 16f, 23f);

            List<BuildingDefinition> decoration = BuildingDatabase.All.Where(d => !d.requiresColony).ToList();
            if (decoration.Count > 0)
            {
                c.Text(right, y, half, 26f, "Decoration", 18f, Palette.Accent, Left, true);
                float w = (half - 2f * 12f) / 3f;
                for (int i = 0; i < Math.Min(3, decoration.Count); i++)
                {
                    c.Model(right + i * (w + 12f), y + 34f, w, w, decoration[i].model);
                    c.Text(right + i * (w + 12f), y + 38f + w, w, 24f, decoration[i].title, 15f, Palette.Text, Center, true);
                    if (!string.IsNullOrEmpty(decoration[i].description))
                    {
                        c.Text(right + i * (w + 12f), y + 62f + w, w, 92f, decoration[i].description, 13f, Palette.Muted, Center);
                    }
                }
                c.Text(right, y + 158f + w, half, 44f, "Free, and finished as soon as it is placed. One fits into each cell of the hex grid (" +
                    N(FootholdSettings.cellEdge * Math.Sqrt(3d), "0") + " m apart).", 14f, Palette.Text);
            }
        }

        // ------------------------------------------------------------------------------------------------ pieces

        private static void Station(PediaCanvas c, float x, float y, float w, string title, string what)
        {
            c.Box(x, y, w, 58f, Palette.Head);
            c.Box(x, y, 4f, 58f, Palette.Accent);
            c.Text(x + 14f, y + 7f, w - 20f, 24f, title, 16f, Palette.Text, Left, true);
            c.Text(x + 14f, y + 31f, w - 20f, 22f, what, 14f, Palette.Muted);
        }

        private static void Goods(PediaCanvas c, float x, float y, float w, string title, string what)
        {
            c.Box(x, y, w, 46f, Palette.Panel);
            c.Text(x + 12f, y + 3f, w - 20f, 22f, title, 15f, Palette.Accent, Left, true);
            c.Text(x + 12f, y + 23f, w - 20f, 20f, what, 13f, Palette.Muted);
        }

        // ------------------------------------------------------------------------------------------------ the numbers

        /// <summary>A colony's buildings: first base, industry, launch, then the pieces that join them</summary>
        private static IEnumerable<BuildingDefinition> Sorted => BuildingDatabase.All.Where(d => d.requiresColony).OrderBy(Group).ThenBy(Order);

        private static int Group(BuildingDefinition d)
        {
            if (d.isConnector) return 3;
            if (d.isCore || d.colonistCapacity > 0 || d.MakesFood) return 0;
            if (d.launchSite != null || d.recycleMassCapacity > 0d || StoresFuelOnly(d)) return 2;
            return 1;
        }

        private static readonly string[] groups = { "Living", "Industry", "Launching", "Roads, tunnels and platforms" };

        private static int Order(BuildingDefinition d)
        {
            if (d.isCore) return 0;
            if (d.isConnector) return (int)Math.Round(Footprint.Cells(d));
            if (d.colonistCapacity > 0) return 1;
            if (d.mines.Count > 0) return 2;
            if (d.recipes.Count > 0) return d.buildsVessels ? 4 : 3;
            return d.launchSite != null ? 5 : 6;
        }

        private static bool StoresFuelOnly(BuildingDefinition d) => d.recipes.Count == 0 && d.mines.Count == 0 && d.storage.Count > 0 && d.storage.All(s => s.resource == "LiquidFuel" ||
            s.resource == "Oxidizer" || s.resource == "MonoPropellant");

        private static BuildingDefinition Core => BuildingDatabase.All.FirstOrDefault(d => d.isCore);

        private static BuildingDefinition Maker(string resource) => Sorted.FirstOrDefault(d => d.recipes.Any(r => r.outputs.Any(o => o.resource == resource)));

        /// <summary>Core, a home and a greenhouse: the first base that feeds itself</summary>
        private static List<BuildingDefinition> FirstBase
        {
            get
            {
                return new[] { Core, Sorted.FirstOrDefault(d => !d.isCore && d.colonistCapacity > 0), Sorted.FirstOrDefault(d => d.MakesFood) }
                    .Where(d => d != null).Distinct().ToList();
            }
        }

        /// <summary>One of each building that needs workers, besides the first base</summary>
        private static List<BuildingDefinition> Industry => Sorted.Where(d => d.jobs > 0 && !d.MakesFood).ToList();

        private static List<string[]> CostTable()
        {
            List<string[]> rows = new List<string[]>();
            int group = -1;
            foreach (BuildingDefinition d in Sorted)
            {
                if (Group(d) != group)
                {
                    group = Group(d);
                    rows.Add(new[] { groups[group] });
                }
                string tech = Tech(d);
                rows.Add(new[]
                {
                    d.title, Footprint.CellsText(d), d.buildCost.Count > 0 ? Materials(d) : "–", d.buildCost.Count > 0 ? N(Tons(d.buildCost), "0.##") + " t" : "–",
                    d.buildHours > 0d ? N(d.buildHours, "0.#") : "–", tech != "" ? tech : "–"
                });
            }
            return rows;
        }

        private static string Materials(BuildingDefinition d) => Materials(d.buildCost);
        private static string Materials(IEnumerable<ResourceAmount> cost) => Join(cost.Select(a => N(a.amount) + " " + Resource(a.resource)), " + ");
        private static double Tons(IEnumerable<ResourceAmount> cost) => cost.Sum(a => a.amount * PediaFacts.Density(a.resource));

        private static List<ResourceAmount> Sum(IEnumerable<BuildingDefinition> buildings)
        {
            return buildings.SelectMany(d => d.buildCost).GroupBy(a => a.resource).Select(g => new ResourceAmount(g.Key, g.Sum(a => a.amount))).ToList();
        }

        private static string Tech(BuildingDefinition d) => string.IsNullOrEmpty(d.techRequired) ? "" : PediaFacts.TechTitle(d);
        private static string Resource(string name) => PediaFacts.ResourceTitle(name);

        private static string N(double value, string format = "0")
        {
            // 1,234.5: a comma every three digits, whatever the system's language
            return value.ToString("#," + format, CultureInfo.InvariantCulture);
        }

        private static string Join(IEnumerable<string> items, string separator) => string.Join(separator, items);

        /// <summary>Items in lines of so many, with commas</summary>
        private static string Lines(IList<string> items, int perLine)
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < items.Count; i += perLine)
            {
                lines.Add(string.Join(", ", items.Skip(i).Take(perLine)) + (i + perLine < items.Count ? "," : ""));
            }
            return string.Join("\n", lines);
        }

        private static string Bullets(params string[] lines) => string.Join("\n", lines.Where(l => !string.IsNullOrEmpty(l)).Select(l => "<color=#" + Palette.Accent + ">•</color><indent=14>" + l + "</indent>"));
    }
}

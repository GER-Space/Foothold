using System;
using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// One resource and an amount (per day for recipes, absolute for storage)
    /// </summary>
    public struct ResourceAmount
    {
        public string resource;
        public double amount;

        public ResourceAmount(string resource, double amount)
        {
            this.resource = resource;
            this.amount = amount;
        }

        internal static List<ResourceAmount> Load(ConfigNode parent, string nodeName, string amountKey)
        {
            List<ResourceAmount> list = new List<ResourceAmount>();
            foreach (ConfigNode node in parent.GetNodes(nodeName))
            {
                string resource = node.GetValue("resource");
                double amount = 0d;
                if (string.IsNullOrEmpty(resource) || !node.TryGetValue(amountKey, ref amount))
                {
                    Log.UserWarning("Ignoring a " + nodeName + " without resource or " + amountKey + " in " + parent.GetValue("name"));
                    continue;
                }
                // @food, @water: the life support profile's resource, the amount in rations; dropped when the profile
                // has none (no water)
                resource = LifeSupport.Resolve(resource, ref amount);
                if (resource == null)
                {
                    continue;
                }
                list.Add(new ResourceAmount(resource, amount));
            }
            return list;
        }
    }


    /// <summary>
    /// A conversion a building runs while it works: inputs per day become outputs per day.
    /// It runs slower when an input runs short or the outputs have no room left.
    /// </summary>
    public class Recipe
    {
        public string name;
        public List<ResourceAmount> inputs;
        public List<ResourceAmount> outputs;

        internal static Recipe Load(ConfigNode node)
        {
            return new Recipe
            {
                name = node.GetValue("name") ?? "recipe",
                inputs = ResourceAmount.Load(node, "INPUT", "perDay"),
                outputs = ResourceAmount.Load(node, "OUTPUT", "perDay")
            };
        }
    }


    /// <summary>
    /// A mine: produces a resource of the planet's resource map at its spot. The rate scales with the abundance there
    /// (perDayPerPercent units per day for each percent); the ground never runs out.
    /// </summary>
    public class Mine
    {
        public string resource;
        public double perDayPerPercent;

        internal static Mine Load(ConfigNode node)
        {
            Mine mine = new Mine { resource = node.GetValue("resource") };
            if (string.IsNullOrEmpty(mine.resource) || !node.TryGetValue("perDayPerPercent", ref mine.perDayPerPercent))
            {
                return null;
            }
            return mine;
        }
    }


    /// <summary>
    /// What a KK model does in a colony: a FOOTHOLD_BUILDING config node. The building's static is a KK static of
    /// that model; the building covers a six-sided base of grid cells around the static's cell.
    /// </summary>
    /// <summary>
    /// A building's KK launch site (LAUNCH_SITE node): the kind of vessels (VAB, SPH or Any) and the limits of what
    /// can be launched there (0: no limit)
    /// </summary>
    public class LaunchSiteDefinition
    {
        public string type = "VAB";
        public float maxMass = 0f;
        public int maxParts = 0;
        public float maxLength = 0f;
        public float maxWidth = 0f;
        public float maxHeight = 0f;

        internal static LaunchSiteDefinition Load(ConfigNode node)
        {
            LaunchSiteDefinition site = new LaunchSiteDefinition();
            site.type = node.GetValue("type") ?? site.type;
            node.TryGetValue("maxMass", ref site.maxMass);
            node.TryGetValue("maxParts", ref site.maxParts);
            node.TryGetValue("maxLength", ref site.maxLength);
            node.TryGetValue("maxWidth", ref site.maxWidth);
            node.TryGetValue("maxHeight", ref site.maxHeight);
            return site;
        }
    }

    public class BuildingDefinition
    {
        /// <summary>Unique name of the definition</summary>
        public string name;
        /// <summary>The KK model (name of its STATIC config) this definition is for</summary>
        public string model;
        public string title;
        /// <summary>What it is for, in a sentence or two (build catalog, KSPedia); null: what the config tells</summary>
        public string description;
        /// <summary>The six-sided base: cells on each side (1 = 1 cell, 4 = 16, 5 = 25, 7 = 49; see Footprint)</summary>
        public int side = 1;
        /// <summary>A colony's core: it is founded with one, and buildings work when they're connected to one</summary>
        public bool isCore = false;
        /// <summary>A road or tunnel piece: only connects buildings</summary>
        public bool isConnector = false;
        /// <summary>Colonists that can live here</summary>
        public int colonistCapacity = 0;
        /// <summary>Colonists working here at full production; 0: runs without workers</summary>
        public int jobs = 0;
        /// <summary>false: decoration (lights, markings, flags) that can stand anywhere, also at an outpost without a colony</summary>
        public bool requiresColony = true;

        public List<ResourceAmount> storage = new List<ResourceAmount>();

        /// <summary>Materials a construction site needs (COST nodes); default: MaterialKits by size</summary>
        public List<ResourceAmount> buildCost = new List<ResourceAmount>();
        /// <summary>Engineer hours to build it (a level 0 engineer; higher levels work faster); default by size</summary>
        public double buildHours = 0d;

        /// <summary>Built by engineers (has materials or hours); otherwise finished when placed</summary>
        public bool NeedsConstruction => buildHours > 0d || buildCost.Count > 0;
        public List<Recipe> recipes = new List<Recipe>();
        public List<Mine> mines = new List<Mine>();

        /// <summary>A launch site of the colony (a pad), or null</summary>
        public LaunchSiteDefinition launchSite;
        /// <summary>Builds vessels: a colony launches (and recycles) only with one of these working and staffed</summary>
        public bool buildsVessels = false;
        /// <summary>Takes vessels apart for ship parts (one at a time, up to this dry mass in t); 0: doesn't</summary>
        public double recycleMassCapacity = 0d;
        /// <summary>
        /// Shapes the building can take (LAYOUT nodes; roads and tunnels): a variant of its model and / or a blend
        /// mask of its ground. The first one is the default.
        /// </summary>
        public List<LayoutDefinition> layouts = new List<LayoutDefinition>();
        /// <summary>The R&amp;D node that unlocks the building in career and science games (null: always)</summary>
        public string techRequired;

        /// <summary>Researched (always in sandbox)</summary>
        public bool Unlocked => string.IsNullOrEmpty(techRequired) ||
            ResearchAndDevelopment.GetTechnologyState(techRequired) == RDTech.State.Available;

        /// <summary>The title of the node that unlocks it</summary>
        public string TechTitle => string.IsNullOrEmpty(techRequired) ? "" : ResearchAndDevelopment.GetTechnologyTitle(techRequired) ?? techRequired;

        /// <summary>
        /// Works at full speed only with a tunnel for its people, a road for its goods (Access); for a building that
        /// makes nothing the windows just say that it has none
        /// </summary>
        public bool needsTunnel = false, needsRoad = false;
        /// <summary>Where its airlocks are; empty: on every side a tunnel can dock at</summary>
        public List<AirlockPlace> airlocks = new List<AirlockPlace>();

        /// <summary>It makes or does something that takes time, so a missing tunnel or road slows it down</summary>
        public bool Produces => recipes.Count > 0 || mines.Count > 0 || buildsVessels;

        /// <summary>Roads lead into this building (false: tunnels)</summary>
        public bool roadLink = true;

        /// <summary>A piece whose shape follows from its neighbors alone (layouts with edges, no variants: roads)</summary>
        public bool AutoLayout => layouts.Any(l => l.edges != null) && !IsTunnel;
        /// <summary>A piece that turns to airlocks and others of its kind (layouts with edges and variants: tunnels)</summary>
        public bool IsTunnel => layouts.Any(l => l.edges != null && l.variant != null);
        /// <summary>A KK facility of the building (FACILITY node: FacilityType and its settings, e.g. a Hangar), or null</summary>
        public ConfigNode facility;

        /// <summary>Makes something colonists eat or drink: keeps working during a strike</summary>
        public bool MakesFood => recipes.Any(r => r.outputs.Any(o => LifeSupport.Resources.Contains(o.resource)));

        internal static BuildingDefinition Load(ConfigNode node)
        {
            BuildingDefinition definition = new BuildingDefinition
            {
                name = node.GetValue("name"),
                model = node.GetValue("model")
            };
            if (string.IsNullOrEmpty(definition.name) || string.IsNullOrEmpty(definition.model))
            {
                Log.UserWarning("Ignoring a FOOTHOLD_BUILDING without name or model");
                return null;
            }
            definition.title = node.GetValue("title") ?? definition.name;
            definition.description = node.GetValue("description");
            int radius = 0;
            if (node.TryGetValue("side", ref definition.side))
            {
                definition.side = Footprint.ValidSide(definition.side);
            }
            else if (node.TryGetValue("radius", ref radius))
            {
                // the old round footprints (radius 0..3): the base of the same size
                definition.side = Footprint.Sizes[Math.Max(0, Math.Min(3, radius))];
            }
            node.TryGetValue("isCore", ref definition.isCore);
            node.TryGetValue("isConnector", ref definition.isConnector);
            node.TryGetValue("roadLink", ref definition.roadLink);
            node.TryGetValue("needsTunnel", ref definition.needsTunnel);
            node.TryGetValue("needsRoad", ref definition.needsRoad);
            foreach (string text in node.GetValues("airlock"))
            {
                if (AirlockPlace.TryParse(text, out AirlockPlace airlock))
                {
                    definition.airlocks.Add(airlock);
                }
                else
                {
                    Log.UserWarning("Building " + definition.name + ": airlock = " + text + " isn't q,r,direction");
                }
            }
            definition.techRequired = node.GetValue("techRequired");
            node.TryGetValue("colonistCapacity", ref definition.colonistCapacity);
            node.TryGetValue("jobs", ref definition.jobs);
            node.TryGetValue("requiresColony", ref definition.requiresColony);
            node.TryGetValue("buildsVessels", ref definition.buildsVessels);
            node.TryGetValue("recycleMassCapacity", ref definition.recycleMassCapacity);
            if (node.HasNode("FACILITY") && node.GetNode("FACILITY").HasValue("FacilityType"))
            {
                definition.facility = node.GetNode("FACILITY").CreateCopy();
            }
            if (node.HasNode("LAUNCH_SITE"))
            {
                definition.launchSite = LaunchSiteDefinition.Load(node.GetNode("LAUNCH_SITE"));
            }
            if (definition.isCore)
            {
                definition.requiresColony = true;
            }

            foreach (ConfigNode layoutNode in node.GetNodes("LAYOUT"))
            {
                LayoutDefinition layout = new LayoutDefinition
                {
                    title = layoutNode.GetValue("title"),
                    variant = layoutNode.GetValue("variant"),
                    blendMask = layoutNode.GetValue("blendMask"),
                    legacyModel = layoutNode.GetValue("legacyModel")
                };
                string edgeList = layoutNode.GetValue("edges");
                if (edgeList != null)
                {
                    layout.edges = new HashSet<int>();
                    foreach (string part in edgeList.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (int.TryParse(part, out int edgeIndex) && edgeIndex >= 0 && edgeIndex < 6)
                        {
                            layout.edges.Add(edgeIndex);
                        }
                    }
                }
                if (string.IsNullOrEmpty(layout.title))
                {
                    Log.UserWarning("Ignoring a LAYOUT without title in " + definition.name);
                    continue;
                }
                definition.layouts.Add(layout);
            }

            definition.storage = ResourceAmount.Load(node, "STORAGE", "amount");
            definition.buildCost = ResourceAmount.Load(node, "COST", "amount");
            double cells = Footprint.Cells(definition);
            if (!node.TryGetValue("buildHours", ref definition.buildHours))
            {
                // decoration needs no construction; everything else 3 engineer hours per cell
                definition.buildHours = definition.requiresColony ? 3d * cells : 0d;
            }
            if (!node.HasNode("COST") && definition.requiresColony)
            {
                definition.buildCost.Add(new ResourceAmount(FootholdSettings.constructionResource, 40d * cells));
            }
            foreach (ConfigNode recipeNode in node.GetNodes("RECIPE"))
            {
                definition.recipes.Add(Recipe.Load(recipeNode));
            }
            foreach (ConfigNode mineNode in node.GetNodes("MINE"))
            {
                Mine mine = Mine.Load(mineNode);
                if (mine != null)
                {
                    definition.mines.Add(mine);
                }
                else
                {
                    Log.UserWarning("Ignoring a MINE without resource or perDayPerPercent in " + definition.name);
                }
            }
            return definition;
        }
    }


    /// <summary>
    /// All building definitions, by name and by KK model
    /// </summary>
    /// <summary>A shape of a building (LAYOUT node): a variant of its model and / or a blend mask of its ground</summary>
    public class LayoutDefinition
    {
        public string title;
        /// <summary>The KK model variant of this shape (VARIANT of the building's model), or null</summary>
        public string variant;
        /// <summary>The blend mask of the ground mesh (a KK texture path), or null to keep it</summary>
        public string blendMask;
        /// <summary>A model the shape had its own static of in older versions (placed statics still use it), or null</summary>
        public string legacyModel;
        /// <summary>
        /// The cell edges the shape leads to at heading 0 (0..5, counter-clockwise from the one at +30°), for pieces
        /// that lay themselves out; null for others
        /// </summary>
        public HashSet<int> edges;
    }


    public static class BuildingDatabase
    {
        private static readonly Dictionary<string, BuildingDefinition> byName = new Dictionary<string, BuildingDefinition>();
        private static readonly Dictionary<string, BuildingDefinition> byModel = new Dictionary<string, BuildingDefinition>();
        private static bool loaded = false;

        public static IEnumerable<BuildingDefinition> All => byName.Values;

        internal static void Load()
        {
            if (loaded)
            {
                return;
            }
            loaded = true;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FOOTHOLD_BUILDING"))
            {
                BuildingDefinition definition = BuildingDefinition.Load(node);
                if (definition == null)
                {
                    continue;
                }
                if (byName.ContainsKey(definition.name))
                {
                    Log.UserWarning("Duplicate FOOTHOLD_BUILDING " + definition.name + ": using the first one");
                    continue;
                }
                if (byModel.ContainsKey(definition.model))
                {
                    Log.UserWarning("The model " + definition.model + " already belongs to " + byModel[definition.model].name + ": ignoring " + definition.name);
                    continue;
                }
                byName.Add(definition.name, definition);
                byModel.Add(definition.model, definition);
                foreach (LayoutDefinition layout in definition.layouts)
                {
                    if (layout.legacyModel != null && !byModel.ContainsKey(layout.legacyModel))
                    {
                        byModel.Add(layout.legacyModel, definition);
                    }
                }
            }
            Log.UserInfo("Loaded " + byName.Count + " building definitions");
        }

        public static BuildingDefinition GetByName(string name)
        {
            return (name != null && byName.TryGetValue(name, out BuildingDefinition definition)) ? definition : null;
        }

        public static BuildingDefinition GetByModel(string model)
        {
            return (model != null && byModel.TryGetValue(model, out BuildingDefinition definition)) ? definition : null;
        }
    }
}

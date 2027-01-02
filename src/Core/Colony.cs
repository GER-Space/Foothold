using System;
using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// A colony: the buildings of one KK group, with one resource stock and its colonists.
    /// The group center is cell (0, 0) of the colony's grid.
    /// </summary>
    public class Colony
    {
        /// <summary>The KK group</summary>
        public string groupName;
        /// <summary>The body of the KK group</summary>
        public string bodyName;

        public List<Building> buildings = new List<Building>();
        public ResourceLedger resources = new ResourceLedger();
        public List<Colonist> colonists = new List<Colonist>();
        /// <summary>
        /// Vessels to take apart, in order: the workshop works on the first one and makes nothing else meanwhile
        /// </summary>
        public List<Disassembly> disassemblies = new List<Disassembly>();
        /// <summary>Days the colonists went without enough food (back to 0 once they are fed)</summary>
        public double hungryDays = 0d;
        /// <summary>Universal time the colony was simulated up to</summary>
        public double lastUpdate = -1d;

        public string Key => MakeKey(bodyName, groupName);

        public static string MakeKey(string bodyName, string groupName) => bodyName + "_" + groupName;

        public Building GetBuilding(string uuid) => buildings.FirstOrDefault(b => b.uuid == uuid);

        public IEnumerable<Building> WorkingBuildings => buildings.Where(b => b.Works);

        public int ColonistCapacity => WorkingBuildings.Sum(b => b.Definition.colonistCapacity);

        public int FreeBeds => ColonistCapacity - colonists.Count;

        public int Jobs => WorkingBuildings.Sum(b => b.Definition.jobs);

        /// <summary>The workers strike when they went hungry for longer than strikeAfterDays</summary>
        public bool OnStrike => hungryDays > FootholdSettings.strikeAfterDays;

        public Colonist GetColonist(string name) => colonists.FirstOrDefault(c => c.name == name);

        public int Residents(Building building) => colonists.Count(c => c.home == building.uuid);

        public int Workers(Building building) => colonists.Count(c => c.work == building.uuid);

        /// <summary>
        /// How much a working building produces, 0..1: its staff (Staffing), and slower without the tunnel or the road it
        /// needs (Building.AccessSpeed)
        /// </summary>
        public double Efficiency(Building building) => Staffing(building) * building.AccessSpeed;

        /// <summary>
        /// A working building's share of the staff it needs, 0..1: 1 without jobs; 0 during a strike (except for the ones
        /// that make food, or the strike would never end)
        /// </summary>
        public double Staffing(Building building)
        {
            BuildingDefinition definition = building.Definition;
            if (!building.Works)
            {
                return 0d;
            }
            if (definition.jobs <= 0)
            {
                return 1d;
            }
            if (OnStrike && !definition.MakesFood)
            {
                return 0d;
            }
            return Math.Min(1d, (double)Workers(building) / definition.jobs);
        }


        /// <summary>
        /// Gives colonists without a bed a free bed in a working habitat, and colonists with a bed but without work a
        /// free job; drops beds and jobs in buildings that don't work (any more). Homeless colonists don't work.
        /// </summary>
        public void AssignHomesAndJobs()
        {
            Dictionary<string, Building> working = WorkingBuildings.ToDictionary(b => b.uuid);
            foreach (Colonist colonist in colonists)
            {
                if (colonist.home != null && (!working.TryGetValue(colonist.home, out Building home) || home.Definition.colonistCapacity <= 0))
                {
                    colonist.home = null;
                }
                if (colonist.work != null && (!colonist.CanWork || colonist.home == null || !working.TryGetValue(colonist.work, out Building job) || job.Definition.jobs <= 0))
                {
                    colonist.work = null;
                }
            }
            // more colonists in a habitat or building than it has room for (it was replaced by a smaller one)
            foreach (Building building in working.Values)
            {
                foreach (Colonist extra in colonists.Where(c => c.home == building.uuid).Skip(building.Definition.colonistCapacity).ToList())
                {
                    extra.home = null;
                    extra.work = null;
                }
                foreach (Colonist extra in colonists.Where(c => c.work == building.uuid).Skip(building.Definition.jobs).ToList())
                {
                    extra.work = null;
                }
            }
            foreach (Colonist colonist in colonists.Where(c => c.home == null))
            {
                Building habitat = working.Values.FirstOrDefault(b => Residents(b) < b.Definition.colonistCapacity);
                if (habitat == null)
                {
                    break;
                }
                colonist.home = habitat.uuid;
            }
            // only colonists work; other kerbals just live here
            foreach (Colonist colonist in colonists.Where(c => c.CanWork && c.home != null && c.work == null))
            {
                Building job = working.Values.FirstOrDefault(b => Workers(b) < b.Definition.jobs);
                if (job == null)
                {
                    break;
                }
                colonist.work = job.uuid;
            }
        }


        /// <summary>
        /// The building covering a cell, or null
        /// </summary>
        public Building BuildingAt(HexCoord cell)
        {
            foreach (Building building in buildings)
            {
                if (building.Cells.Contains(cell))
                {
                    return building;
                }
            }
            return null;
        }


        /// <summary>
        /// Statics of Foothold buildings in the colony's group that the colony doesn't know (it missed the placement):
        /// taken in, placed in the game as construction sites, others as finished buildings. Not the one being placed.
        /// </summary>
        private readonly HashSet<string> missingStatics = new HashSet<string>();

        private void AdoptUntracked()
        {
            List<KerbalKonstructs.Core.StaticInstance> statics;
            try
            {
                statics = KerbalKonstructs.API.GetGroupStatics(groupName, bodyName);
            }
            catch (Exception)
            {
                return;
            }
            if (statics == null)
            {
                return;
            }
            string placing = BuildingPlacement.PlacingUuid;
            foreach (KerbalKonstructs.Core.StaticInstance instance in statics)
            {
                BuildingDefinition definition = BuildingDatabase.GetByModel(instance.model?.name);
                if (definition == null || instance.UUID == placing || GetBuilding(instance.UUID) != null ||
                    FootholdScenario.Instance != null && FootholdScenario.Instance.pendingConstruction.Contains(instance.UUID))
                {
                    continue;
                }
                Building building = new Building { uuid = instance.UUID, definitionName = definition.name };
                if (instance.isInSavegame && definition.NeedsConstruction)
                {
                    building.state = BuildingState.UnderConstruction;
                }
                buildings.Add(building);
                Log.UserWarning(Key + ": took in " + definition.title + " " + instance.UUID + ", which the colony didn't know" +
                    (building.state == BuildingState.UnderConstruction ? " (as a construction site)" : ""));
            }
        }

        /// <summary>
        /// Recalculates which buildings are connected and the storage capacities. Call after buildings were added,
        /// removed or finished.
        /// </summary>
        public void Refresh()
        {
            AdoptUntracked();
            // where the statics are now (moved in KK's editor since they were placed)
            foreach (Building building in buildings)
            {
                if (building.uuid == BuildingPlacement.PlacingUuid)
                {
                    // it's being moved: for the colony it stands where it was until it's placed
                    continue;
                }
                KerbalKonstructs.Core.StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid);
                if (instance != null)
                {
                    building.UpdatePlace(instance);
                }
                else if (missingStatics.Add(building.uuid))
                {
                    // its model didn't load (KK then can't load the static from the save): the building stays in the
                    // colony and its static comes back once the model loads again. One that KK doesn't have in the
                    // save either is gone: FootholdScenario.RemoveLostBuildings
                    Log.UserWarning(Key + ": " + (building.Definition?.title ?? building.definitionName) + " " + building.uuid +
                        " has no static in KK (model " + building.Definition?.model + " not loaded?)");
                }
            }
            Recalculate();
            Layouts.AutoLayout(this);
            Layouts.TurnTunnels(this);
            if (HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.SPACECENTER)
            {
                ColonyLaunches.UpdateLaunchSites(this);
            }
        }

        /// <summary>Connections, storage capacities, homes and jobs, from what the colony knows (without KK)</summary>
        private void Recalculate()
        {
            Connectivity.Update(this);
            Access.Update(this);
            Dictionary<string, double> capacities = new Dictionary<string, double>();
            foreach (Building building in WorkingBuildings)
            {
                foreach (ResourceAmount storage in building.Definition.storage)
                {
                    capacities.TryGetValue(storage.resource, out double capacity);
                    capacities[storage.resource] = capacity + storage.amount;
                }
            }
            resources.SetCapacities(capacities);
            AssignHomesAndJobs();
        }


        internal void Save(ConfigNode node)
        {
            node.AddValue("group", groupName);
            node.AddValue("body", bodyName);
            node.AddValue("lastUpdate", lastUpdate.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            foreach (Building building in buildings)
            {
                building.Save(node.AddNode("BUILDING"));
            }
            node.AddValue("hungryDays", hungryDays.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            foreach (Colonist colonist in colonists)
            {
                colonist.Save(node.AddNode("COLONIST"));
            }
            resources.Save(node.AddNode("RESOURCES"));
            foreach (Disassembly job in disassemblies)
            {
                job.Save(node.AddNode("DISASSEMBLY"));
            }
        }

        /// <summary>
        /// From the save. Refresh it once KK has its statics of the same save, not before every scenario was loaded
        /// (FootholdScenario.Start)
        /// </summary>
        internal static Colony Load(ConfigNode node)
        {
            Colony colony = new Colony
            {
                groupName = node.GetValue("group"),
                bodyName = node.GetValue("body")
            };
            if (string.IsNullOrEmpty(colony.groupName) || string.IsNullOrEmpty(colony.bodyName))
            {
                return null;
            }
            node.TryGetValue("lastUpdate", ref colony.lastUpdate);
            foreach (ConfigNode buildingNode in node.GetNodes("BUILDING"))
            {
                Building building = Building.Load(buildingNode);
                if (building != null)
                {
                    colony.buildings.Add(building);
                }
            }
            node.TryGetValue("hungryDays", ref colony.hungryDays);
            foreach (ConfigNode colonistNode in node.GetNodes("COLONIST"))
            {
                Colonist colonist = Colonist.Load(colonistNode);
                if (colonist != null)
                {
                    colony.colonists.Add(colonist);
                }
            }
            ConfigNode resourcesNode = node.GetNode("RESOURCES");
            if (resourcesNode != null)
            {
                colony.resources.Load(resourcesNode);
            }
            foreach (ConfigNode jobNode in node.GetNodes("DISASSEMBLY"))
            {
                colony.disassemblies.Add(Disassembly.Load(jobNode));
            }
            // from a hangar of an earlier version
            foreach (ConfigNode buildingNode in node.GetNodes("BUILDING").Where(b => b.HasNode("DISASSEMBLY")))
            {
                Disassembly job = Disassembly.Load(buildingNode.GetNode("DISASSEMBLY"));
                job.hangar = buildingNode.GetValue("uuid");
                colony.disassemblies.Add(job);
            }
            colony.Recalculate();
            return colony;
        }
    }
}

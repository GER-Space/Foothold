using KerbalKonstructs.Core;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Keeps the colonies and outposts of a game: saves and loads them, simulates the colonies all the time (also the
    /// ones far away), and follows Kerbal Konstructs: a static whose model has a building definition becomes a
    /// building of the colony of its KK group when it's placed, and leaves it when it's removed. Decoration
    /// (requiresColony = false) outside a colony goes to the outpost of its group instead.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.SPACECENTER, GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.EDITOR)]
    public class FootholdScenario : ScenarioModule
    {
        public static FootholdScenario Instance { get; private set; }

        /// <summary>The colonist applicants at the Astronaut Complex (their roster entries; see ColonistRecruitment)</summary>
        internal List<ConfigNode> colonistApplicants = new List<ConfigNode>();

        /// <summary>Statics spawned from the build list: they become construction sites once placed (not saved)</summary>
        internal HashSet<string> pendingConstruction = new HashSet<string>();

        private readonly Dictionary<string, Colony> colonies = new Dictionary<string, Colony>();
        private readonly Dictionary<string, Outpost> outposts = new Dictionary<string, Outpost>();
        private float nextUpdate = 0f;

        public IEnumerable<Colony> Colonies => colonies.Values;
        public IEnumerable<Outpost> Outposts => outposts.Values;

        public Outpost GetOutpost(string bodyName, string groupName)
        {
            return outposts.TryGetValue(Colony.MakeKey(bodyName, groupName), out Outpost outpost) ? outpost : null;
        }

        private Outpost GetOrCreateOutpost(string bodyName, string groupName)
        {
            Outpost outpost = GetOutpost(bodyName, groupName);
            if (outpost == null)
            {
                outpost = new Outpost { groupName = groupName, bodyName = bodyName };
                outposts[outpost.Key] = outpost;
                Log.Normal("New outpost " + outpost.Key);
            }
            return outpost;
        }


        /// <summary>
        /// Plans levelled ground for a KK group (a colony's, or an outpost's: no colony needed): a square, or a strip
        /// such as a dirt runway (decoration only, not a launch site). Engineers with pickaxe and shovel (or
        /// construction machines) level it (Construction); levelNow levels it at once. Returns the work, or null.
        /// </summary>
        public TerrainWork AddTerrainWork(TerrainWork work, bool levelNow = false)
        {
            if (work == null || string.IsNullOrEmpty(work.groupName))
            {
                return null;
            }
            Outpost outpost = GetOrCreateOutpost(work.bodyName, work.groupName);
            outpost.terrainWorks.Add(work);
            if (levelNow)
            {
                work.Apply();
            }
            return work;
        }

        /// <summary>
        /// Gives the ground of a terrain work back and forgets it
        /// </summary>
        public bool RemoveTerrainWork(string id)
        {
            foreach (Outpost outpost in outposts.Values)
            {
                TerrainWork work = outpost.terrainWorks.Find(w => w.id == id);
                if (work != null)
                {
                    work.Remove();
                    outpost.terrainWorks.Remove(work);
                    if (outpost.IsEmpty)
                    {
                        outposts.Remove(outpost.Key);
                        Groups.MayBeEmpty(outpost.bodyName, outpost.groupName);
                    }
                    return true;
                }
            }
            return false;
        }

        public Colony GetColony(string bodyName, string groupName)
        {
            return colonies.TryGetValue(Colony.MakeKey(bodyName, groupName), out Colony colony) ? colony : null;
        }

        /// <summary>The building of a static, in a colony or an outpost, or null</summary>
        public Building FindBuilding(string uuid)
        {
            return GetColonyOf(uuid)?.GetBuilding(uuid) ?? outposts.Values.Select(o => o.GetBuilding(uuid)).FirstOrDefault(b => b != null);
        }

        /// <summary>
        /// The colony a static belongs to, or null
        /// </summary>
        public Colony GetColonyOf(string uuid)
        {
            foreach (Colony colony in colonies.Values)
            {
                if (colony.GetBuilding(uuid) != null)
                {
                    return colony;
                }
            }
            return null;
        }


        public override void OnAwake()
        {
            Instance = this;
            FootholdSettings.Load();
            LifeSupport.Load();
            BuildingDatabase.Load();
            KerbalKonstructs.API.OnStaticPlaced += OnStaticPlaced;
            KerbalKonstructs.API.OnStaticRemoved += OnStaticRemoved;
            // KSP's GameEvents need an instance method (a static one throws in EventData.Add)
            GameEvents.OnVesselRollout.Add(OnRollout);
        }

        private void Start()
        {
            // after every scenario's OnLoad: KK has its statics from the save by now
            MaskPaths.Migrate();
            RemoveLostBuildings();
            // where the buildings stand in this save: not in OnLoad, where KK can still have its statics from before a
            // quickload or revert
            foreach (Colony colony in colonies.Values)
            {
                colony.Refresh();
            }
            Groups.FindLeftBehind();
        }

        /// <summary>
        /// Buildings whose static is gone from KK without OnStaticRemoved (lost by an older KK, deleted from KK's
        /// config files outside of this game): nothing stands there, so they leave the colony instead of giving it
        /// beds, jobs, storage and connections. One that KK only couldn't load (its model is missing) stays.
        /// </summary>
        private void RemoveLostBuildings()
        {
            foreach (Outpost outpost in outposts.Values.ToList())
            {
                List<Building> lost = outpost.buildings.Where(IsLost).ToList();
                if (lost.Count > 0 && lost.Count == outpost.buildings.Count)
                {
                    // as with a colony below
                    Log.UserWarning(outpost.Key + ": KK knows none of its " + lost.Count + " statics; they are kept");
                    continue;
                }
                foreach (Building building in lost)
                {
                    outpost.buildings.Remove(building);
                    Log.UserWarning(outpost.Key + ": " + building.definitionName + " " + building.uuid + " doesn't exist in KK any more, removed from the outpost");
                }
                if (outpost.IsEmpty)
                {
                    outposts.Remove(outpost.Key);
                    Groups.MayBeEmpty(outpost.bodyName, outpost.groupName);
                }
            }
            foreach (Colony colony in colonies.Values)
            {
                List<Building> lost = colony.buildings.Where(IsLost).ToList();
                if (lost.Count == 0)
                {
                    continue;
                }
                if (lost.Count == colony.buildings.Count)
                {
                    // more likely KK didn't load its statics than that a whole colony vanished: rather keep it
                    Log.UserWarning(colony.Key + ": KK knows none of its " + lost.Count + " buildings; they are kept");
                    continue;
                }
                foreach (Building building in lost)
                {
                    TakeOut(colony, building);
                    Log.UserWarning(colony.Key + ": " + building.definitionName + " " + building.uuid + " doesn't exist in KK any more, removed from the colony");
                }
                Log.Screen(colony.groupName + ": " + lost.Count + " building(s) that don't stand there any more removed from the list (" +
                    string.Join(", ", lost.Select(b => b.Definition?.title ?? b.definitionName)) + ")");
            }
        }

        private static bool IsLost(Building building)
        {
            return KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid) == null && !KerbalKonstructs.API.IsStaticUnloadable(building.uuid);
        }

        /// <summary>
        /// Takes a building out of a colony; the materials delivered to a construction site go back into the stock.
        /// Returns those, as text. Refresh the colony afterwards.
        /// </summary>
        private static string TakeOut(Colony colony, Building building)
        {
            List<string> back = new List<string>();
            if (building.state == BuildingState.UnderConstruction)
            {
                foreach (KeyValuePair<string, double> material in building.delivered.Where(m => m.Value > 0d))
                {
                    colony.resources.Return(material.Key, material.Value);
                    back.Add(material.Value.ToString("0.#") + " " + material.Key);
                }
            }
            colony.buildings.Remove(building);
            return string.Join(", ", back);
        }

        private void OnRollout(ShipConstruct ship)
        {
            ColonyLaunches.OnRollout(ship);
        }

        private void OnDestroy()
        {
            KerbalKonstructs.API.OnStaticPlaced -= OnStaticPlaced;
            KerbalKonstructs.API.OnStaticRemoved -= OnStaticRemoved;
            GameEvents.OnVesselRollout.Remove(OnRollout);
            if (Instance == this)
            {
                Instance = null;
            }
        }


        public override void OnSave(ConfigNode node)
        {
            double now = Planetarium.GetUniversalTime();
            foreach (Colony colony in colonies.Values)
            {
                ColonySimulation.Advance(colony, now);
                colony.Save(node.AddNode("COLONY"));
            }
            foreach (Outpost outpost in outposts.Values)
            {
                outpost.Save(node.AddNode("OUTPOST"));
            }
            ConfigNode applicantsNode = node.AddNode("COLONIST_APPLICANTS");
            foreach (ConfigNode applicant in colonistApplicants)
            {
                applicantsNode.AddNode(applicant);
            }
        }

        public override void OnLoad(ConfigNode node)
        {
            colonies.Clear();
            foreach (ConfigNode colonyNode in node.GetNodes("COLONY"))
            {
                Colony colony = Colony.Load(colonyNode);
                if (colony == null)
                {
                    Log.UserWarning("Ignoring a colony without group or body in the save");
                    continue;
                }
                colonies[colony.Key] = colony;
            }
            outposts.Clear();
            foreach (ConfigNode outpostNode in node.GetNodes("OUTPOST"))
            {
                Outpost outpost = Outpost.Load(outpostNode);
                if (outpost != null)
                {
                    outposts[outpost.Key] = outpost;
                }
            }
            colonistApplicants.Clear();
            ConfigNode applicantsNode = node.GetNode("COLONIST_APPLICANTS");
            if (applicantsNode != null)
            {
                colonistApplicants.AddRange(applicantsNode.GetNodes("CREW"));
            }
            Log.Normal("Loaded " + colonies.Count + " colonies and " + outposts.Count + " outposts");
        }


        /// <summary>
        /// Simulates every colony up to now: the first update after loading catches up on the time that passed
        /// </summary>
        private void Update()
        {
            Groups.RemoveEmpty();
            if (Time.unscaledTime < nextUpdate)
            {
                return;
            }
            nextUpdate = Time.unscaledTime + FootholdSettings.updateInterval;

            double now = Planetarium.GetUniversalTime();
            foreach (Colony colony in colonies.Values)
            {
                ColonySimulation.Advance(colony, now);
                // the planet was scanned after the mine was placed
                foreach (Building mine in colony.buildings.Where(b => b.WaitsForScan && b.uuid != BuildingPlacement.PlacingUuid))
                {
                    mine.ReadAbundance(KerbalKonstructs.API.getStaticInstanceByUUID(mine.uuid));
                }
            }
        }


        private void OnStaticPlaced(StaticInstance instance)
        {
            BuildingDefinition definition = BuildingDatabase.GetByModel(instance.model?.name);
            if (definition == null || instance.CelestialBody == null)
            {
                return;
            }

            string bodyName = instance.CelestialBody.name;
            Colony colony = GetColony(bodyName, instance.Group);
            if (colony == null && !definition.requiresColony)
            {
                // decoration without a colony: it belongs to the outpost of its group
                Outpost outpost = GetOrCreateOutpost(bodyName, instance.Group);
                if (outpost.GetBuilding(instance.UUID) == null)
                {
                    outpost.buildings.Add(new Building
                    {
                        uuid = instance.UUID,
                        definitionName = definition.name,
                        cell = HexCoord.FromLocal(instance.RelativePosition, FootholdSettings.cellEdge),
                        heading = Building.HeadingOf(instance)
                    });
                }
                Log.Normal(outpost.Key + ": " + definition.title + " (outpost)");
                return;
            }
            if (colony == null)
            {
                if (!definition.isCore)
                {
                    // phase 5: placement rules keep buildings inside a colony
                    Log.UserWarning(definition.title + " placed outside a colony (group " + instance.Group + "): it needs a core building first");
                    return;
                }
                colony = new Colony { groupName = instance.Group, bodyName = bodyName };
                colonies[colony.Key] = colony;
                Log.UserInfo("New colony " + colony.Key);
            }

            double now = Planetarium.GetUniversalTime();
            // what happened before the building came counts with the old buildings
            ColonySimulation.Advance(colony, now);

            Building building = colony.GetBuilding(instance.UUID);
            if (building == null)
            {
                building = new Building { uuid = instance.UUID, definitionName = definition.name };
                // placed in the game (Foothold's build list): a construction site; placed in KK's static editor: done
                if (pendingConstruction.Remove(instance.UUID) && definition.NeedsConstruction)
                {
                    building.state = BuildingState.UnderConstruction;
                    Log.Screen(definition.title + ": construction site. It needs " + Construction.Describe(definition) + ".");
                }
                colony.buildings.Add(building);
                Log.Normal(colony.Key + ": new building " + definition.title + " " + instance.UUID + (building.state == BuildingState.UnderConstruction ? " (site)" : ""));
            }
            building.UpdatePlace(instance);

            colony.Refresh();
            Log.Normal(colony.Key + ": " + definition.title + " at " + building.cell + (building.connected ? " (connected)" : " (not connected)"));
        }


        private void OnStaticRemoved(StaticInstance instance)
        {
            foreach (Outpost outpost in outposts.Values)
            {
                if (outpost.buildings.RemoveAll(b => b.uuid == instance.UUID) > 0)
                {
                    if (outpost.IsEmpty)
                    {
                        outposts.Remove(outpost.Key);
                        Groups.MayBeEmpty(outpost.bodyName, outpost.groupName);
                    }
                    return;
                }
            }

            Colony colony = GetColonyOf(instance.UUID);
            if (colony == null)
            {
                return;
            }

            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            Building removed = colony.GetBuilding(instance.UUID);
            string back = TakeOut(colony, removed);
            bool gone = colony.buildings.Count == 0;
            if (removed.state == BuildingState.UnderConstruction)
            {
                // a construction site given up (Cancel, or KK's Destroy)
                Log.Screen((removed.Definition?.title ?? "Construction site") + " cancelled" + (back != "" && !gone ? ": " + back + " back in the stock" : ""));
            }

            if (gone)
            {
                ColonistTransfer.StockToVessels(colony);
                ColonistTransfer.SendHome(colony);
                colonies.Remove(colony.Key);
                Groups.MayBeEmpty(colony.bodyName, colony.groupName);
                Log.UserInfo("Colony " + colony.Key + " has no buildings left and is gone");
                return;
            }
            colony.Refresh();
        }
    }
}

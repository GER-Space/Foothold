using KerbalKonstructs.Core;
using System.Collections.Generic;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// Keeps the colonies of a game: saves and loads them, simulates them all the time (also the ones far away),
    /// and follows Kerbal Konstructs: a static whose model has a building definition becomes a building of the
    /// colony of its KK group when it's placed, and leaves it when it's removed.
    /// </summary>
    [KSPScenario(ScenarioCreationOptions.AddToAllGames, GameScenes.SPACECENTER, GameScenes.FLIGHT, GameScenes.TRACKSTATION, GameScenes.EDITOR)]
    public class FootholdScenario : ScenarioModule
    {
        public static FootholdScenario Instance { get; private set; }

        private readonly Dictionary<string, Colony> colonies = new Dictionary<string, Colony>();
        private float nextUpdate = 0f;

        public IEnumerable<Colony> Colonies => colonies.Values;

        public Colony GetColony(string bodyName, string groupName)
        {
            return colonies.TryGetValue(Colony.MakeKey(bodyName, groupName), out Colony colony) ? colony : null;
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
            BuildingDatabase.Load();
            KerbalKonstructs.API.OnStaticPlaced += OnStaticPlaced;
            KerbalKonstructs.API.OnStaticRemoved += OnStaticRemoved;
        }

        private void OnDestroy()
        {
            KerbalKonstructs.API.OnStaticPlaced -= OnStaticPlaced;
            KerbalKonstructs.API.OnStaticRemoved -= OnStaticRemoved;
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
            Log.Normal("Loaded " + colonies.Count + " colonies");
        }


        /// <summary>
        /// Simulates every colony up to now: the first update after loading catches up on the time that passed
        /// </summary>
        private void Update()
        {
            if (Time.unscaledTime < nextUpdate)
            {
                return;
            }
            nextUpdate = Time.unscaledTime + FootholdSettings.updateInterval;

            double now = Planetarium.GetUniversalTime();
            foreach (Colony colony in colonies.Values)
            {
                ColonySimulation.Advance(colony, now);
            }
        }


        private void OnStaticPlaced(StaticInstance instance)
        {
            BuildingDefinition definition = BuildingDatabase.GetByModel(instance.ModelName);
            if (definition == null || instance.CelestialBody == null)
            {
                return;
            }

            string bodyName = instance.CelestialBody.name;
            Colony colony = GetColony(bodyName, instance.Group);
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
                colony.buildings.Add(building);
            }
            building.cell = HexCoord.FromLocal(instance.RelativePosition, FootholdSettings.cellEdge);

            // mines: the abundance at the spot, read once (the ground never runs out)
            building.abundance.Clear();
            if (definition.mines.Count > 0)
            {
                CelestialBody body = instance.CelestialBody;
                Vector3 position = instance.position;
                double latitude = body.GetLatitude(position);
                double longitude = body.GetLongitude(position);
                foreach (Mine mine in definition.mines)
                {
                    building.abundance[mine.resource] = ResourceScan.Abundance(body, latitude, longitude, mine.resource);
                }
            }

            colony.Refresh();
            Log.Normal(colony.Key + ": " + definition.title + " at " + building.cell + (building.connected ? " (connected)" : " (not connected)"));
        }


        private void OnStaticRemoved(StaticInstance instance)
        {
            Colony colony = GetColonyOf(instance.UUID);
            if (colony == null)
            {
                return;
            }

            ColonySimulation.Advance(colony, Planetarium.GetUniversalTime());
            colony.buildings.RemoveAll(b => b.uuid == instance.UUID);

            if (colony.buildings.Count == 0)
            {
                colonies.Remove(colony.Key);
                Log.UserInfo("Colony " + colony.Key + " has no buildings left and is gone");
                return;
            }
            colony.Refresh();
        }
    }
}

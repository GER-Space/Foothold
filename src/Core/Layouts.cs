using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Foothold
{
    /// <summary>
    /// The shapes of road and tunnel pieces (their building definition's LAYOUT nodes).
    /// Roads lay themselves out: from the cells around a piece (roads, and buildings at a road's ends) Foothold picks
    /// the layout whose edges fit, turned in 60° steps, and gives the piece its blend mask and heading.
    /// Tunnels turn to the airlocks and tunnels next to them. Their shapes are model variants, chosen with the variant
    /// row of KK's placement editor; Foothold changes the shape only when the chosen one can't reach what a piece
    /// should lead to (TunnelPlan), and gives a piece the ground mask of its variant.
    /// </summary>
    public static class Layouts
    {
        private const string groundMesh = "ground";

        /// <summary>The building's layout now (from its static), or null for a building without layouts</summary>
        public static LayoutDefinition Current(Building building)
        {
            BuildingDefinition definition = building.Definition;
            if (definition == null || definition.layouts.Count == 0)
            {
                return null;
            }
            return definition.layouts.FirstOrDefault(l => l.title == building.layout) ?? definition.layouts[0];
        }

        /// <summary>
        /// Reads the layout of a piece from its static (variant, else blend mask; an old piece by its model). A
        /// variant's ground mask follows the variant (switched in KK's editor).
        /// </summary>
        public static void Sync(Building building, KerbalKonstructs.Core.StaticInstance instance)
        {
            BuildingDefinition definition = building.Definition;
            if (definition == null || definition.layouts.Count == 0 || instance?.model == null)
            {
                return;
            }
            LayoutDefinition match;
            if (instance.model.name != definition.model)
            {
                match = definition.layouts.FirstOrDefault(l => l.legacyModel == instance.model.name);
            }
            else if (definition.layouts.Any(l => l.variant != null))
            {
                string variant = KerbalKonstructs.API.GetVariant(building.uuid);
                match = definition.layouts.FirstOrDefault(l => l.variant == variant);
                if (match?.blendMask != null && KerbalKonstructs.API.GetBlendMask(building.uuid, groundMesh) != match.blendMask)
                {
                    KerbalKonstructs.API.SetBlendMask(building.uuid, match.blendMask, groundMesh);
                }
            }
            else
            {
                string mask = KerbalKonstructs.API.GetBlendMask(building.uuid, groundMesh);
                match = definition.layouts.FirstOrDefault(l => l.blendMask != null && l.blendMask == mask);
            }
            if (match != null)
            {
                building.layout = match.title;
            }
        }


        /// <summary>
        /// Lays out the colony's road pieces from their neighbors (after buildings were placed, moved or removed).
        /// The piece being placed in KK's editor is left alone until it's placed.
        /// </summary>
        public static void AutoLayout(Colony colony)
        {
            // every building's cell parts, by cell
            Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells = new Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>>();
            foreach (Building building in colony.buildings)
            {
                foreach (CellPart part in building.Parts)
                {
                    if (!cells.TryGetValue(part.cell, out List<KeyValuePair<CellPart, Building>> list))
                    {
                        cells[part.cell] = list = new List<KeyValuePair<CellPart, Building>>();
                    }
                    list.Add(new KeyValuePair<CellPart, Building>(part, building));
                }
            }

            string placing = BuildingPlacement.PlacingUuid;
            foreach (Building road in colony.buildings)
            {
                BuildingDefinition definition = road.Definition;
                if (definition == null || !definition.AutoLayout || road.uuid == placing)
                {
                    continue;
                }
                HashSet<int> worldEdges = Links(road, cells, out string why);
                if (!Fit(definition, worldEdges, out LayoutDefinition layout, out int steps))
                {
                    Log.UserWarning(colony.Key + ": no road layout for " + road.cell + " (" + why + ")");
                    continue;
                }
                if (Apply(road, layout, steps))
                {
                    Log.Normal(colony.Key + ": road " + road.cell + " -> " + layout.title + " turned " + (60 * steps) + "° (" + why + ")");
                }
            }
        }

        /// <summary>
        /// Turns the colony's tunnel pieces to the airlocks and tunnels around them (TunnelPlan). Only where the models
        /// are loaded: the airlocks are found in them.
        /// </summary>
        public static void TurnTunnels(Colony colony)
        {
            foreach (IGrouping<BuildingDefinition, Building> kind in colony.buildings.Where(b => b.Definition?.IsTunnel == true && b.uuid != BuildingPlacement.PlacingUuid)
                .GroupBy(b => b.Definition).ToList())
            {
                List<LayoutDefinition> layouts = kind.Key.layouts.Where(l => l.edges != null && l.variant != null).ToList();
                List<KeyValuePair<HexCoord, int>> airlocks = new List<KeyValuePair<HexCoord, int>>();
                HashSet<HexCoord> unknown = new HashSet<HexCoord>();
                foreach (Building building in colony.buildings.Where(b => b.Definition != null && !b.Definition.isConnector && b.uuid != BuildingPlacement.PlacingUuid))
                {
                    List<KeyValuePair<HexCoord, int>> own = Airlocks.InFrontOf(KerbalKonstructs.API.getStaticInstanceByUUID(building.uuid));
                    if (own != null)
                    {
                        airlocks.AddRange(own);
                    }
                    else
                    {
                        unknown.UnionWith(building.Cells);
                    }
                }
                Dictionary<TunnelPlan.Piece, Building> pieces = new Dictionary<TunnelPlan.Piece, Building>();
                foreach (Building tunnel in kind)
                {
                    int shape = layouts.IndexOf(Current(tunnel));
                    KerbalKonstructs.Core.StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(tunnel.uuid);
                    if (shape < 0 || instance?.gameObject == null)
                    {
                        continue;
                    }
                    pieces[new TunnelPlan.Piece
                    {
                        cell = tunnel.cell,
                        shape = shape,
                        steps = Mathf.RoundToInt(Building.HeadingOf(instance) / 60f) % 6,
                        // an old piece with a model of its own has no variants to switch
                        locked = !instance.gameObject.activeInHierarchy || instance.model?.name != kind.Key.model || tunnel.cell.Neighbors().Any(unknown.Contains)
                    }] = tunnel;
                }
                if (pieces.Keys.All(p => p.locked))
                {
                    continue;
                }
                new TunnelPlan(layouts.Select(l => l.edges), pieces.Keys, airlocks).Solve();
                foreach (KeyValuePair<TunnelPlan.Piece, Building> pair in pieces.Where(p => p.Key.changed))
                {
                    LayoutDefinition layout = layouts[pair.Key.shape];
                    if (KerbalKonstructs.API.GetVariant(pair.Value.uuid) != layout.variant)
                    {
                        KerbalKonstructs.API.SetVariant(pair.Value.uuid, layout.variant);
                    }
                    if (Apply(pair.Value, layout, pair.Key.steps))
                    {
                        Log.UserInfo(colony.Key + ": tunnel " + pair.Value.cell + " -> " + layout.title + " turned " + (60 * pair.Key.steps) + "°");
                    }
                }
            }
        }

        /// <summary>
        /// The edges of a road piece that lead somewhere, in the group's frame (edge numbering of the layouts at
        /// heading 0): to every road next to it; to buildings (not decoration) only at its ends (when fewer than two roads meet it),
        /// so a road along a building doesn't branch into it at every cell.
        /// </summary>
        private static HashSet<int> Links(Building road, Dictionary<HexCoord, List<KeyValuePair<CellPart, Building>>> cells, out string why)
        {
            List<string> seen = new List<string>();
            CellPart own = new CellPart(road.cell);
            List<int> roads = new List<int>();
            List<int> buildings = new List<int>();
            for (int direction = 0; direction < 6; direction++)
            {
                if (!cells.TryGetValue(road.cell + HexCoord.Direction(direction), out List<KeyValuePair<CellPart, Building>> list))
                {
                    continue;
                }
                bool toRoad = false;
                bool toBuilding = false;
                foreach (KeyValuePair<CellPart, Building> other in list)
                {
                    BuildingDefinition definition = other.Value.Definition;
                    // (no road leads to a light or a flag)
                    if (other.Value == road || definition == null || !definition.requiresColony)
                    {
                        continue;
                    }
                    bool touches = CellPart.Touch(own, other.Key);
                    seen.Add("dir " + direction + ": " + definition.title + " " + other.Key + (touches ? "" : " (no shared edge)"));
                    if (!touches)
                    {
                        continue;
                    }
                    if (definition.AutoLayout)
                    {
                        toRoad = true;
                    }
                    else if (definition.roadLink)
                    {
                        toBuilding = true;
                    }
                }
                if (toRoad)
                {
                    roads.Add(direction);
                }
                else if (toBuilding)
                {
                    buildings.Add(direction);
                }
            }

            List<int> links = new List<int>(roads);
            if (roads.Count == 1 && buildings.Count > 0)
            {
                // a road's end: into the building that lies straightest ahead
                int back = roads[0];
                links.Add(buildings.OrderBy(d => -Turn(back, d)).First());
            }
            else if (roads.Count == 0)
            {
                links.AddRange(buildings.Take(2));
            }
            why = (seen.Count > 0 ? string.Join("; ", seen) : "nothing around") + "; links " + string.Join(",", links);
            // HexCoord's directions run clockwise from +30°, the layouts' edges counter-clockwise from +30°
            return new HashSet<int>(links.Select(d => (6 - d) % 6));
        }

        /// <summary>How far apart two directions are (0 = the same, 3 = opposite)</summary>
        private static int Turn(int a, int b)
        {
            int d = ((b - a) % 6 + 6) % 6;
            return Mathf.Min(d, 6 - d);
        }

        /// <summary>
        /// The layout whose edges, turned by steps × 60° (the static's heading), are the wanted edges. Turning the
        /// static by 60° clockwise (Unity's heading) moves its edge e to the group's edge e - 1.
        /// </summary>
        private static bool Fit(BuildingDefinition definition, HashSet<int> wanted, out LayoutDefinition layout, out int steps)
        {
            foreach (LayoutDefinition candidate in definition.layouts.Where(l => l.edges != null && l.edges.Count == wanted.Count))
            {
                for (int m = 0; m < 6; m++)
                {
                    if (candidate.edges.All(e => wanted.Contains(((e - m) % 6 + 6) % 6)))
                    {
                        layout = candidate;
                        steps = m;
                        return true;
                    }
                }
            }
            layout = null;
            steps = 0;
            return false;
        }

        /// <summary>Gives a road or tunnel piece the layout's blend mask and turns it to the heading (when they differ)</summary>
        /// <returns>true if it changed</returns>
        private static bool Apply(Building road, LayoutDefinition layout, int steps)
        {
            KerbalKonstructs.Core.StaticInstance instance = KerbalKonstructs.API.getStaticInstanceByUUID(road.uuid);
            if (instance?.gameObject == null)
            {
                return false;
            }
            bool changed = false;
            float heading = 60f * steps;
            float now = Building.HeadingOf(instance);
            if (Mathf.Abs(Mathf.DeltaAngle(now, heading)) > 1f)
            {
                Vector3 angles = instance.gameObject.transform.localEulerAngles;
                instance.gameObject.transform.localEulerAngles = new Vector3(angles.x, heading, angles.z);
                instance.Update();
                road.heading = heading;
                changed = true;
            }
            if (layout.blendMask != null && KerbalKonstructs.API.GetBlendMask(road.uuid, groundMesh) != layout.blendMask)
            {
                KerbalKonstructs.API.SetBlendMask(road.uuid, layout.blendMask, groundMesh);
                changed = true;
            }
            if (road.Definition?.AutoLayout == true)
            {
                // the variant that KK's editor shows for this shape; the mesh is the same for all of them
                // (named like the layouts; of layouts with the same mask only the first has one)
                string variant = road.Definition.layouts.First(l => l.blendMask == layout.blendMask).title;
                if (KerbalKonstructs.API.GetVariants(instance.model?.name).Contains(variant))
                {
                    instance.VariantName = variant;
                }
            }
            road.layout = layout.title;
            return changed;
        }
    }
}

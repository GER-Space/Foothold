using System;
using System.Collections.Generic;
using System.Linq;
using KerbalKonstructs.UIKit;

namespace Foothold
{
    /// <summary>What the windows say about a colony: states, food, alerts (shared by the windows)</summary>
    public static class ColonyTexts
    {
        private static string C(UnityEngine.Color color, string text) => "<color=" + Kit.RichHex(color) + ">" + text + "</color>";

        public static string SiteState(Building site)
        {
            BuildingDefinition definition = site.Definition;
            List<string> parts = definition.buildCost.Select(c => (c.amount - site.StillNeeded(c)).ToString("0") + "/" + c.amount.ToString("0") + " " + c.resource).ToList();
            parts.Add(site.workDone.ToString("0.0") + "/" + definition.buildHours.ToString("0.#") + " h");
            return C(Kit.Colors.Caution, "site") + " " + string.Join(", ", parts) + (site.connected ? "" : ", " + C(Kit.Colors.Warn, "not connected"));
        }

        /// <summary>What a building needs for full speed and doesn't have: "no tunnel", "no road", both, or null</summary>
        public static string Lacking(Building building) =>
            building.LacksTunnel ? building.LacksRoad ? "no tunnel, no road" : "no tunnel" : building.LacksRoad ? "no road" : null;

        public static string BuildingState(Colony colony, Building building)
        {
            BuildingDefinition definition = building.Definition;
            string state = building.state == global::Foothold.BuildingState.UnderConstruction ? SiteState(building) :
                definition.isConnector ? (building.connected ? "connected" : C(Kit.Colors.Warn, "not connected")) :
                !building.Works ? C(Kit.Colors.Warn, "not connected") :
                definition.jobs > 0 ? colony.Workers(building) + "/" + definition.jobs + " workers · " + (colony.Efficiency(building) * 100d).ToString("0") + " %" :
                definition.colonistCapacity > 0 ? colony.Residents(building) + "/" + definition.colonistCapacity + " residents" : "works";
            if (building.Works && Lacking(building) is string lacking)
            {
                state += " · " + C(definition.Produces ? Kit.Colors.Caution : Kit.Colors.Muted, lacking);
            }
            if (definition.buildsVessels && colony.disassemblies.Count > 0)
            {
                state += " · taking " + colony.disassemblies[0].vesselName + " apart";
            }
            Disassembly inHangar = colony.disassemblies.FirstOrDefault(j => j.hangar == building.uuid);
            if (inHangar != null)
            {
                state += " · holds " + inHangar.vesselName;
            }
            if (!string.IsNullOrEmpty(building.launchSiteName))
            {
                state += " · launch site";
            }
            return state;
        }

        /// <summary>Days the food (the shortest of the life support needs) lasts; infinity without colonists</summary>
        public static double FoodDays(Colony colony)
        {
            double days = double.PositiveInfinity;
            foreach (LifeSupport.Need need in LifeSupport.Needs)
            {
                double perDay = need.perSecond * colony.colonists.Count * FootholdSettings.rationFactor * KSPUtil.dateTimeFormatter.Day;
                if (perDay > 0d)
                {
                    days = Math.Min(days, colony.resources.Amount(need.resource) / perDay);
                }
            }
            return days;
        }

        public static string Food(Colony colony)
        {
            if (colony.OnStrike)
            {
                return C(Kit.Colors.Warn, "strike!");
            }
            double days = FoodDays(colony);
            if (double.IsInfinity(days))
            {
                return "nobody eats";
            }
            string text = days.ToString(days < 10d ? "0.0" : "0") + " days";
            return days < 5d ? C(Kit.Colors.Caution, text) : C(Kit.Colors.Good, text);
        }

        /// <summary>What needs the player: strikes, food, sites, idle engineers, buildings not connected</summary>
        public static List<string> Alerts(Colony colony)
        {
            List<string> alerts = new List<string>();
            if (colony.OnStrike)
            {
                alerts.Add("The colonists are on strike: no food for " + (colony.hungryDays / Days.Shown).ToString("0.0") + " days. Only food buildings work.");
            }
            else if (FoodDays(colony) < 5d)
            {
                alerts.Add("Food runs out in " + FoodDays(colony).ToString("0.0") + " days");
            }
            foreach (Building building in colony.buildings.Where(b => b.Definition != null))
            {
                if (building.state == global::Foothold.BuildingState.UnderConstruction)
                {
                    foreach (ResourceAmount cost in building.Definition.buildCost.Where(c => building.StillNeeded(c) > 0.5d))
                    {
                        alerts.Add(building.Definition.title + " site waits for " + building.StillNeeded(cost).ToString("0") + " " + cost.resource);
                    }
                }
                else if (!building.connected && !building.Definition.isCore && building.Definition.requiresColony)
                {
                    alerts.Add(building.Definition.title + " isn't connected to the core (road or tunnel)");
                }
                else if (building.Works && building.Definition.jobs > 0 && colony.Workers(building) == 0)
                {
                    alerts.Add(building.Definition.title + " has no workers");
                }
                else if (building.Works && building.Definition.Produces && building.AccessSpeed < 0.999d)
                {
                    alerts.Add(building.Definition.title + " works at " + (building.AccessSpeed * 100d).ToString("0") + " %: " + Lacking(building) + " to the core");
                }
            }
            if (colony.buildings.Any(b => b.state == global::Foothold.BuildingState.UnderConstruction) && Construction.EngineersAt(colony, out int _).Count == 0)
            {
                alerts.AddRange(Construction.IdleEngineers(colony));
            }
            if (colony.colonists.Any(c => c.home == null))
            {
                alerts.Add(colony.colonists.Count(c => c.home == null) + " resident(s) without a bed: build a habitat");
            }
            return alerts;
        }

        /// <summary>A terrain work's state: levelled, or progress, who works on it and what's in the way</summary>
        public static string TerrainState(TerrainWork work, CelestialBody body)
        {
            if (work.state == TerrainWorkState.Done)
            {
                return C(Kit.Colors.Good, "levelled");
            }
            if (work.id == TerrainPlanner.EditingId)
            {
                return "being changed: the work waits";
            }
            List<Construction.Worker> workers = Construction.WorkersAt(work, out int withoutTools);
            // their share for this work, when they have others to do as well
            double rate = workers.Sum(w => w.rate * Construction.Share(w));
            double left = Math.Max(0d, work.HoursNeeded - work.workDone);
            if (left <= 1e-6)
            {
                List<Vessel> inArea = work.VesselsInArea(body);
                return "ready" + (inArea.Count > 0 ? ": move " + C(Kit.Colors.Warn, string.Join(", ", inArea.Select(v => v.vesselName))) + " out of the marked area" : "");
            }
            string state = (100d * work.workDone / Math.Max(1e-6, work.HoursNeeded)).ToString("0") + " % of " + work.HoursNeeded.ToString("0.#") + " h · " +
                (rate > 0d ? workers.Count + " at work (" + rate.ToString("0.#") + " h/h), done in " + KSPUtil.PrintTime(left / rate * 3600d, 3, false)
                           : "nobody at work" + string.Concat(Construction.IdleEngineers(work.bodyName,
                               body.GetWorldSurfacePosition(work.latitude, work.longitude, work.altitude), Construction.WorkRange(work, body))
                               .Select(idle => "; " + C(Kit.Colors.Warn, idle))));
            return state + (withoutTools > 0 ? " · " + C(Kit.Colors.Warn, withoutTools + " without pickaxe and shovel") : "");
        }
    }
}

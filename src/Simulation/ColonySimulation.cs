using System;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// Runs a colony's buildings over time: mines, recipes and the colonists' food. The same code runs while the
    /// colony is in view and in the background, and catches up on the time that passed when a game is loaded:
    /// long times are split into steps of FootholdSettings.maxStep, so a recipe that runs out of an input or room
    /// stops in the right step.
    /// </summary>
    public static class ColonySimulation
    {
        /// <summary>
        /// Simulates a colony up to a universal time
        /// </summary>
        public static void Advance(Colony colony, double now)
        {
            if (colony.lastUpdate < 0d || now < colony.lastUpdate)
            {
                // new colony, or time went back (reverted flight): start counting from now
                colony.lastUpdate = now;
                return;
            }

            double remaining = now - colony.lastUpdate;
            while (remaining > 0d)
            {
                double step = Math.Min(remaining, FootholdSettings.maxStep);
                Step(colony, step);
                remaining -= step;
            }
            colony.lastUpdate = now;
        }


        private static void Step(Colony colony, double seconds)
        {
            ResourceLedger resources = colony.resources;
            double days = seconds / KSPUtil.dateTimeFormatter.Day;

            foreach (Building building in colony.WorkingBuildings)
            {
                BuildingDefinition definition = building.Definition;
                double efficiency = colony.Efficiency(building);
                if (efficiency <= 0d)
                {
                    continue;
                }

                foreach (Mine mine in definition.mines.Where(building.Runs))
                {
                    building.abundance.TryGetValue(mine.resource, out double abundance);
                    resources.Add(mine.resource, mine.perDayPerPercent * abundance * 100d * days * efficiency * FootholdSettings.industrySpeed);
                }

                // a workshop with vessels to take apart does that, and makes nothing else meanwhile
                if (definition.buildsVessels && colony.disassemblies.Count > 0)
                {
                    Disassemble(colony, seconds / 3600d * efficiency);
                    continue;
                }

                foreach (Recipe recipe in definition.recipes.Where(building.Runs))
                {
                    // industry runs at industrySpeed, food and water as configured
                    bool lifeSupport = recipe.outputs.Any(o => LifeSupport.Resources.Contains(o.resource));
                    RunRecipe(resources, recipe, days * efficiency * (lifeSupport ? 1d : FootholdSettings.industrySpeed));
                }
            }

            Feed(colony, seconds);
        }


        /// <summary>
        /// The colonists eat and drink what the life support profile says, at the ration factor. Not enough of it
        /// counts towards a strike (the share they went without); enough of everything ends it.
        /// </summary>
        private static void Feed(Colony colony, double seconds)
        {
            int count = colony.colonists.Count;
            if (count == 0)
            {
                colony.hungryDays = 0d;
                return;
            }
            bool wasOnStrike = colony.OnStrike;
            double fed = 1d;
            foreach (LifeSupport.Need need in LifeSupport.Needs)
            {
                double needed = need.perSecond * count * FootholdSettings.rationFactor * seconds;
                if (needed <= 0d)
                {
                    continue;
                }
                double taken = colony.resources.Take(need.resource, needed);
                fed = Math.Min(fed, taken / needed);
            }
            if (fed >= 0.999d)
            {
                colony.hungryDays = 0d;
                if (wasOnStrike)
                {
                    Log.Screen(colony.groupName + ": the colonists have food again, the strike is over");
                }
                return;
            }
            colony.hungryDays += seconds / KSPUtil.dateTimeFormatter.Day * (1d - fed);
            if (!wasOnStrike && colony.OnStrike)
            {
                Log.Screen(colony.groupName + ": the colonists went hungry for too long and strike until they get food");
            }
        }


        /// <summary>
        /// The workshop takes the first vessel in line apart for some hours: the ship parts come as the work goes on,
        /// as far as there's room in the stock (without room the work waits)
        /// </summary>
        private static void Disassemble(Colony colony, double hours)
        {
            Disassembly job = colony.disassemblies[0];
            string parts = FootholdSettings.shipPartsResource;
            double hoursLeft = job.hoursNeeded - job.hoursDone;
            if (hoursLeft > 0d && hours > 0d)
            {
                double step = Math.Min(hours, hoursLeft);
                double due = job.partsTotal * (job.hoursDone + step) / Math.Max(1e-9, job.hoursNeeded) - job.partsDone;
                double room = colony.resources.Space(parts);
                if (due > room && due > 0d)
                {
                    step *= Math.Max(0d, room / due);
                    due = room;
                }
                job.hoursDone += step;
                job.partsDone += colony.resources.Add(parts, Math.Max(0d, due));
            }
            else if (job.partsDone < job.partsTotal)
            {
                job.partsDone += colony.resources.Add(parts, job.partsTotal - job.partsDone);
            }
            if (job.Done)
            {
                colony.disassemblies.RemoveAt(0);
                Log.Screen(colony.groupName + ": " + job.vesselName + " is taken apart, " + job.partsDone.ToString("0") + " " + parts);
            }
        }


        /// <summary>
        /// Runs a recipe for some days, as far as its inputs and the room for its outputs allow
        /// </summary>
        private static void RunRecipe(ResourceLedger resources, Recipe recipe, double days)
        {
            double share = 1d;
            foreach (ResourceAmount input in recipe.inputs)
            {
                double needed = input.amount * days;
                if (needed > 0d)
                {
                    share = Math.Min(share, resources.Amount(input.resource) / needed);
                }
            }
            foreach (ResourceAmount output in recipe.outputs)
            {
                double produced = output.amount * days;
                if (produced > 0d)
                {
                    share = Math.Min(share, resources.Space(output.resource) / produced);
                }
            }
            if (share <= 0d)
            {
                return;
            }

            foreach (ResourceAmount input in recipe.inputs)
            {
                resources.Take(input.resource, input.amount * days * share);
            }
            foreach (ResourceAmount output in recipe.outputs)
            {
                resources.Add(output.resource, output.amount * days * share);
            }
        }
    }
}

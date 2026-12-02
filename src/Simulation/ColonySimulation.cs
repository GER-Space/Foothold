using System;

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
        /// Set by a life support adapter (phase 3) when the life support mod feeds the colonists itself
        /// </summary>
        public static Func<Colony, bool> lifeSupportFeeds = colony => false;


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
            double secondsPerDay = KSPUtil.dateTimeFormatter.Day;
            while (remaining > 0d)
            {
                double step = Math.Min(remaining, FootholdSettings.maxStep);
                Step(colony, step / secondsPerDay);
                remaining -= step;
            }
            colony.lastUpdate = now;
        }


        private static void Step(Colony colony, double days)
        {
            ResourceLedger resources = colony.resources;

            foreach (Building building in colony.WorkingBuildings)
            {
                BuildingDefinition definition = building.Definition;

                foreach (Mine mine in definition.mines)
                {
                    building.abundance.TryGetValue(mine.resource, out double abundance);
                    resources.Add(mine.resource, mine.perDayPerPercent * abundance * 100d * days);
                }

                foreach (Recipe recipe in definition.recipes)
                {
                    RunRecipe(resources, recipe, days);
                }
            }

            if (!lifeSupportFeeds(colony) && colony.colonists.Count > 0)
            {
                double needed = colony.colonists.Count * FootholdSettings.foodPerColonistPerDay * FootholdSettings.rationFactor * days;
                double eaten = resources.Take(FootholdSettings.foodResource, needed);
                if (eaten < needed * 0.999d)
                {
                    // phase 3: what hunger does to colonists
                    Log.Normal(colony.Key + ": not enough " + FootholdSettings.foodResource + " (" + eaten.ToString("F2") + " of " + needed.ToString("F2") + ")");
                }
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

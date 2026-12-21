using System;
using System.Collections.Generic;

namespace Foothold
{
    /// <summary>
    /// The resources of a colony: one stock per resource for the whole colony, limited by the storage of its working
    /// buildings (the capacities are recalculated from the buildings, only the amounts are saved).
    /// </summary>
    public class ResourceLedger
    {
        private readonly Dictionary<string, double> amounts = new Dictionary<string, double>();
        private readonly Dictionary<string, double> capacities = new Dictionary<string, double>();

        public IEnumerable<string> Resources
        {
            get
            {
                HashSet<string> names = new HashSet<string>(amounts.Keys);
                names.UnionWith(capacities.Keys);
                return names;
            }
        }

        public double Amount(string resource)
        {
            return amounts.TryGetValue(resource, out double amount) ? amount : 0d;
        }

        public double Capacity(string resource)
        {
            return capacities.TryGetValue(resource, out double capacity) ? capacity : 0d;
        }

        /// <summary>Room left for a resource</summary>
        public double Space(string resource)
        {
            return Math.Max(0d, Capacity(resource) - Amount(resource));
        }

        /// <summary>
        /// Adds up to the room left; returns what was added
        /// </summary>
        public double Add(string resource, double amount)
        {
            if (amount <= 0d)
            {
                return 0d;
            }
            double added = Math.Min(amount, Space(resource));
            amounts[resource] = Amount(resource) + added;
            return added;
        }

        /// <summary>
        /// Puts an amount back (a cancelled construction site's materials), also above the capacity: like amounts
        /// above a smaller capacity, it's kept until it's used
        /// </summary>
        public void Return(string resource, double amount)
        {
            if (amount > 0d)
            {
                amounts[resource] = Amount(resource) + amount;
            }
        }

        /// <summary>
        /// Takes up to what's there; returns what was taken
        /// </summary>
        public double Take(string resource, double amount)
        {
            if (amount <= 0d)
            {
                return 0d;
            }
            double taken = Math.Min(amount, Amount(resource));
            amounts[resource] = Amount(resource) - taken;
            return taken;
        }

        /// <summary>
        /// Sets the capacities (from the colony's working buildings). Amounts above a new capacity are kept until
        /// they are used: nothing is thrown away when a storage building stops working.
        /// </summary>
        internal void SetCapacities(Dictionary<string, double> newCapacities)
        {
            capacities.Clear();
            foreach (KeyValuePair<string, double> pair in newCapacities)
            {
                capacities[pair.Key] = pair.Value;
            }
        }

        internal void Save(ConfigNode node)
        {
            foreach (KeyValuePair<string, double> pair in amounts)
            {
                if (pair.Value > 0d)
                {
                    ConfigNode resourceNode = node.AddNode("RESOURCE");
                    resourceNode.AddValue("name", pair.Key);
                    resourceNode.AddValue("amount", pair.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }

        internal void Load(ConfigNode node)
        {
            amounts.Clear();
            foreach (ConfigNode resourceNode in node.GetNodes("RESOURCE"))
            {
                string name = resourceNode.GetValue("name");
                double amount = 0d;
                if (!string.IsNullOrEmpty(name) && resourceNode.TryGetValue("amount", ref amount))
                {
                    amounts[name] = amount;
                }
            }
        }
    }
}

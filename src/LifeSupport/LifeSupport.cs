using System.Collections.Generic;
using System.Linq;

namespace Foothold
{
    /// <summary>
    /// What colonists eat and drink: the profile of the installed life support mod (FOOTHOLD_LIFE_SUPPORT nodes in
    /// GameData/Foothold/LifeSupport.cfg), chosen once at startup.
    ///
    /// A profile names the mod's assembly; the first profile whose assembly is loaded wins, and the profile without
    /// an assembly is the built-in food used when no life support mod is installed. Colonists are not in vessels, so the
    /// life support mods don't see them: Foothold feeds them from the colony's stock, with the mod's resources and
    /// rates, times the ration factor. Never oxygen.
    ///
    /// Building configs use aliases for these resources, so one Buildings.cfg works with every mod:
    ///   @food   the profile's food (built-in Food, USI Supplies, TAC Food, Snacks)
    ///   @water  the profile's water (TAC Water); dropped where the profile has none
    /// An alias' amount counts in rations: what one colonist needs a day at a full ration. So a greenhouse that makes
    /// 8 rations a day feeds 16 colonists at half rations with any mod.
    /// </summary>
    public static class LifeSupport
    {
        public class Need
        {
            public string resource;
            /// <summary>Units per second for one colonist at a full ration</summary>
            public double perSecond;
        }

        /// <summary>The chosen profile's name (shown in the log and the colony window)</summary>
        public static string ProfileName { get; private set; } = "Built-in";

        /// <summary>What one colonist needs at a full ration</summary>
        public static List<Need> Needs { get; private set; } = new List<Need>();

        private static readonly Dictionary<string, Need> aliases = new Dictionary<string, Need>();
        private static bool loaded = false;

        /// <summary>The resources colonists eat or drink</summary>
        public static IEnumerable<string> Resources => Needs.Select(n => n.resource);


        internal static void Load()
        {
            if (loaded)
            {
                return;
            }
            loaded = true;

            HashSet<string> assemblies = new HashSet<string>(AssemblyLoader.loadedAssemblies.Select(a => a.name));
            ConfigNode[] profiles = GameDatabase.Instance.GetConfigNodes("FOOTHOLD_LIFE_SUPPORT");
            // the first profile whose mod is installed, else the built-in one (no assembly)
            ConfigNode chosen = profiles.FirstOrDefault(p => !string.IsNullOrEmpty(p.GetValue("assembly")) && assemblies.Contains(p.GetValue("assembly")))
                ?? profiles.FirstOrDefault(p => string.IsNullOrEmpty(p.GetValue("assembly")));
            if (chosen == null)
            {
                Log.UserWarning("No FOOTHOLD_LIFE_SUPPORT profile found: colonists eat Food, 1 unit a day");
                Needs = new List<Need> { new Need { resource = "Food", perSecond = 1d / KSPUtil.dateTimeFormatter.Day } };
                aliases["@food"] = Needs[0];
                return;
            }

            ProfileName = chosen.GetValue("name") ?? "unnamed";
            double secondsPerDay = KSPUtil.dateTimeFormatter.Day;
            foreach (ConfigNode needNode in chosen.GetNodes("NEED"))
            {
                Need need = new Need { resource = needNode.GetValue("resource") };
                double perDay = 0d;
                if (string.IsNullOrEmpty(need.resource))
                {
                    continue;
                }
                if (!needNode.TryGetValue("perSecond", ref need.perSecond) && needNode.TryGetValue("perDay", ref perDay))
                {
                    need.perSecond = perDay / secondsPerDay;
                }
                if (need.perSecond > 0d)
                {
                    Needs.Add(need);
                }
                string alias = needNode.GetValue("alias");
                if (!string.IsNullOrEmpty(alias) && need.perSecond > 0d)
                {
                    aliases[alias] = need;
                }
            }
            Log.UserInfo("Life support: " + ProfileName + " (" + string.Join(", ", Needs.Select(n => n.resource + " " +
                (n.perSecond * secondsPerDay).ToString("0.###") + "/day")) + ", colonists get " + FootholdSettings.rationFactor.ToString("0.##") + " of it)");
        }


        /// <summary>
        /// A resource from a building config: an alias (@food, @water) becomes the profile's resource, or null when
        /// the profile has none, and its amount (rations) becomes units; any other resource stays as it is.
        /// </summary>
        public static string Resolve(string resource, ref double amount)
        {
            if (string.IsNullOrEmpty(resource) || resource[0] != '@')
            {
                return resource;
            }
            Load();
            if (!aliases.TryGetValue(resource, out Need need))
            {
                return null;
            }
            amount *= need.perSecond * KSPUtil.dateTimeFormatter.Day;
            return need.resource;
        }
    }
}

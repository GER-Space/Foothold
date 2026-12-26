using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using KerbalKonstructs.Core;

namespace Foothold
{
    /// <summary>
    /// The KK groups of colonies and outposts: their names (a colony or outpost is called like its group), and removing
    /// a group when nothing is left in it.
    /// </summary>
    public static class Groups
    {
        public const int MaxNameLength = 40;

        // characters that break a line of the save game, KSP's rich text or a file name
        private static readonly Regex notAllowed = new Regex(@"[{}\[\]<>=/\\|""*?:\^\p{C}]");

        // KK has no list of its groups in its API
        private static readonly PropertyInfo allGroups = typeof(StaticDatabase).GetProperty("allGroupCenters", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // groups to look at in the next frame (body, name): KK is still busy with a static when it says it's removed
        private static readonly HashSet<KeyValuePair<string, string>> leftBehind = new HashSet<KeyValuePair<string, string>>();

        private static IEnumerable<GroupCenter> All => (allGroups?.GetValue(null, null) as GroupCenter[] ?? new GroupCenter[0]).Where(g => g?.CelestialBody != null && g.Group != null);

        private static GroupCenter Find(string bodyName, string name) => All.FirstOrDefault(g => g.CelestialBody.name == bodyName && g.Group == name);


        // ------------------------------------------------------------------------------------------- names

        /// <summary>A name as it's used: no spaces around it, single ones in it</summary>
        public static string Clean(string name) => Regex.Replace(name ?? "", @"\s+", " ").Trim();

        /// <summary>
        /// Why a new colony or outpost can't have this name (cleaned), or null when it can. No two colonies or outposts
        /// have the same name, not on different planets either: their launch sites are called after them. And none is
        /// called like another KK group on its planet.
        /// </summary>
        public static string Problem(string name, CelestialBody body)
        {
            string problem = Problem(name);
            if (problem != null || FootholdScenario.Instance == null)
            {
                return problem;
            }
            foreach (Colony colony in FootholdScenario.Instance.Colonies.Where(c => Same(c.groupName, name)))
            {
                return "there is a colony " + colony.groupName + " on " + BodyTitle(colony.bodyName);
            }
            foreach (Outpost outpost in FootholdScenario.Instance.Outposts.Where(o => Same(o.groupName, name)))
            {
                return "there is an outpost " + outpost.groupName + " on " + BodyTitle(outpost.bodyName);
            }
            GroupCenter group = All.FirstOrDefault(g => g.CelestialBody == body && Same(g.Group, name));
            return group != null ? "Kerbal Konstructs has a group " + group.Group + " on " + BodyTitle(body.name) : null;
        }

        /// <summary>Why a name can't be used at all, or null</summary>
        internal static string Problem(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "it needs a name";
            }
            if (name.Length > MaxNameLength)
            {
                return "the name is too long (" + name.Length + " of " + MaxNameLength + " characters)";
            }
            Match bad = notAllowed.Match(name);
            if (bad.Success)
            {
                return "the name can't have the character " + bad.Value;
            }
            // (# would start a translated text in KSP)
            return char.IsLetterOrDigit(name[0]) ? null : "the name has to start with a letter or a number";
        }

        /// <summary>
        /// Two names that are too much alike: the same but for upper and lower case, or one is the other with KK's
        /// number (Name_0, Name_1, ...: for KK those are one group when they're close to each other)
        /// </summary>
        internal static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || Numbered(a, b) || Numbered(b, a);
        }

        private static bool Numbered(string name, string of)
        {
            return name.StartsWith(of + "_", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(of.Length + 1), out int _);
        }

        /// <summary>A free name for a new colony: "Mun Colony", "Mun Colony 2", ...</summary>
        public static string NewColonyName(CelestialBody body) => FreeName(BodyTitle(body.name) + " Colony", body);

        /// <summary>A free name for a new outpost: "Mun Outpost", "Mun Outpost 2", ...</summary>
        public static string NewOutpostName(CelestialBody body) => FreeName(BodyTitle(body.name) + " Outpost", body);

        private static string FreeName(string name, CelestialBody body)
        {
            string free = name;
            for (int i = 2; i < 10000 && Problem(free, body) != null; i++)
            {
                free = name + " " + i;
            }
            return free;
        }

        private static string BodyTitle(string bodyName)
        {
            CelestialBody body = FlightGlobals.Bodies?.FirstOrDefault(b => b.name == bodyName);
            return body != null ? body.displayName.Replace("^N", "") : bodyName;
        }


        // ------------------------------------------------------------------------------------------- empty groups

        /// <summary>The group of a colony or outpost that may be empty now: it's removed in the next frame if it is</summary>
        public static void MayBeEmpty(string bodyName, string name)
        {
            if (!string.IsNullOrEmpty(bodyName) && !string.IsNullOrEmpty(name))
            {
                leftBehind.Add(new KeyValuePair<string, string>(bodyName, name));
            }
        }

        /// <summary>
        /// The groups that older versions left in the save game, when founding a colony was cancelled or its last building
        /// was removed: the ones with a name that Foothold gives
        /// </summary>
        public static void FindLeftBehind()
        {
            foreach (GroupCenter group in All.Where(g => g.isInSavegame && g.childInstances.Count == 0))
            {
                if (Regex.IsMatch(group.Group, "^" + Regex.Escape(BodyTitle(group.CelestialBody.name)) + @" (Colony|Outpost)( \d+)?$"))
                {
                    MayBeEmpty(group.CelestialBody.name, group.Group);
                }
            }
        }

        /// <summary>Removes the groups that are really empty: no static, no map decal, no colony or outpost (with planned terrain work)</summary>
        internal static void RemoveEmpty()
        {
            if (leftBehind.Count == 0 || FootholdScenario.Instance == null || BuildingPlacement.Active)
            {
                return;
            }
            foreach (KeyValuePair<string, string> key in leftBehind)
            {
                GroupCenter group = Find(key.Key, key.Value);
                if (group == null || !group.isInSavegame || group.childInstances.Count > 0 ||
                    FootholdScenario.Instance.GetColony(key.Key, key.Value) != null || FootholdScenario.Instance.GetOutpost(key.Key, key.Value) != null ||
                    DecalsDatabase.GetAllMapDecalInstances().Any(d => d.Group == key.Value && d.CelestialBody == group.CelestialBody))
                {
                    continue;
                }
                group.DeleteGroupCenter();
                Log.Normal("The KK group " + key.Value + " on " + key.Key + " is empty, removed");
            }
            leftBehind.Clear();
        }
    }
}

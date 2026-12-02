namespace Foothold
{
    /// <summary>
    /// A colonist living in a colony. While they live there they are not in the game's crew roster: the colony keeps
    /// the kerbal (its roster entry, with experience and flight log) and gives it back when they move out. So life
    /// support mods and the astronaut complex don't count them, and the colony feeds them.
    /// </summary>
    public class Colonist
    {
        public string name;
        /// <summary>The habitat they live in (UUID), or null: no bed (homeless colonists don't work)</summary>
        public string home;
        /// <summary>The building they work in (UUID), or null</summary>
        public string work;
        /// <summary>The kerbal's roster entry (ProtoCrewMember.Save)</summary>
        public ConfigNode crew;

        internal void Save(ConfigNode node)
        {
            node.AddValue("name", name);
            if (!string.IsNullOrEmpty(home))
            {
                node.AddValue("home", home);
            }
            if (!string.IsNullOrEmpty(work))
            {
                node.AddValue("work", work);
            }
            if (crew != null)
            {
                ConfigNode copy = crew.CreateCopy();
                copy.name = "CREW";
                node.AddNode(copy);
            }
        }

        internal static Colonist Load(ConfigNode node)
        {
            Colonist colonist = new Colonist
            {
                name = node.GetValue("name"),
                home = node.GetValue("home"),
                work = node.GetValue("work"),
                crew = node.GetNode("CREW")
            };
            return string.IsNullOrEmpty(colonist.name) || colonist.crew == null ? null : colonist;
        }
    }
}

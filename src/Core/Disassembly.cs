namespace Foothold
{
    /// <summary>
    /// A vessel waiting to be taken apart, or being taken apart, by the colony's workshop: its dry mass becomes ship
    /// parts bit by bit as the workshop's workers get on with it (hoursNeeded at full staff). In a hangar (its UUID)
    /// it gives more ship parts.
    /// </summary>
    public class Disassembly
    {
        public string vesselName;
        public string hangar;
        public double dryMass;
        public double partsTotal;
        public double partsDone;
        public double hoursNeeded;
        public double hoursDone;

        public double Progress => hoursNeeded > 0d ? hoursDone / hoursNeeded : 1d;
        public bool Done => hoursDone >= hoursNeeded - 1e-6 && partsDone >= partsTotal - 1e-6;

        internal void Save(ConfigNode node)
        {
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            node.AddValue("vessel", vesselName);
            if (!string.IsNullOrEmpty(hangar))
            {
                node.AddValue("hangar", hangar);
            }
            node.AddValue("dryMass", dryMass.ToString("R", inv));
            node.AddValue("partsTotal", partsTotal.ToString("R", inv));
            node.AddValue("partsDone", partsDone.ToString("R", inv));
            node.AddValue("hoursNeeded", hoursNeeded.ToString("R", inv));
            node.AddValue("hoursDone", hoursDone.ToString("R", inv));
        }

        internal static Disassembly Load(ConfigNode node)
        {
            Disassembly job = new Disassembly { vesselName = node.GetValue("vessel") ?? "a vessel", hangar = node.GetValue("hangar") };
            node.TryGetValue("dryMass", ref job.dryMass);
            node.TryGetValue("partsTotal", ref job.partsTotal);
            node.TryGetValue("partsDone", ref job.partsDone);
            node.TryGetValue("hoursNeeded", ref job.hoursNeeded);
            node.TryGetValue("hoursDone", ref job.hoursDone);
            return job;
        }
    }
}

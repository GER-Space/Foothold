using System.Linq;

namespace Foothold.KSPedia
{
    /// <summary>What the pages ask the game for</summary>
    internal static class GameFacts
    {
        internal static void Connect()
        {
            PediaFacts.DayLength = () => Days.Shown;
            PediaFacts.Density = r => PartResourceLibrary.Instance?.GetDefinition(r)?.density ?? 0d;
            PediaFacts.ResourceTitle = r =>
            {
                string title = PartResourceLibrary.Instance?.GetDefinition(r)?.displayName;
                return string.IsNullOrEmpty(title) ? r : KSP.Localization.Localizer.Format(title);
            };
            PediaFacts.PartTitle = name => PartNamed(name)?.title ?? name;
            PediaFacts.Crate = resource => PartLoader.LoadedPartsList.Where(p => p.partPrefab != null && p.name.StartsWith("Foothold.") && p.name.EndsWith("Crate"))
                .SelectMany(p => p.partPrefab.Resources).Where(r => r.resourceName == resource).Select(r => r.maxAmount).DefaultIfEmpty(0d).Max();
            PediaFacts.RigRate = () => PartNamed("Foothold_ConstructionRig")?.partPrefab?.FindModuleImplementing<FootholdConstructionMachine>()?.workRate ?? 0d;
            PediaFacts.TechTitle = d =>
            {
                string title = d.TechTitle;
                return string.IsNullOrEmpty(title) ? d.techRequired : KSP.Localization.Localizer.Format(title);
            };
            PediaFacts.ColonistNeeds = () => LifeSupport.Needs.Select(n => new ResourceAmount(n.resource, n.perSecond * KSPUtil.dateTimeFormatter.Day * FootholdSettings.rationFactor));
        }

        /// <summary>KSP turns '_' into '.' in part names</summary>
        private static AvailablePart PartNamed(string name) => PartLoader.getPartInfoByName(name.Replace('_', '.'));
    }
}

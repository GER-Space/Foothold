using System.Collections.Generic;
using System.Linq;
using Experience;
using KSP.Localization;

namespace Foothold
{
    /// <summary>
    /// Hiring colonists. They are not among the Astronaut Complex's normal applicants (the Colonist trait is taken
    /// out of the traits KSP picks from for new kerbals); Foothold keeps its own applicants, hired for
    /// FootholdSettings.colonistHireCost, without a crew limit and without raising the price of astronauts
    /// (CrewCountPatch). Only at the Astronaut Complex of the home world (or colonistHireBody).
    /// </summary>
    public static class ColonistRecruitment
    {
        /// <summary>
        /// Takes the Colonist trait out of the traits KSP gives new kerbals at random (applicants, rescued kerbals,
        /// tourists' crews): colonists are only made by Foothold. Hiring with the trait named still works.
        /// </summary>
        internal static void RemoveTraitFromRandomPick()
        {
            ExperienceSystemConfig config = GameDatabase.Instance?.ExperienceConfigs;
            if (config != null && config.TraitNamesNoTourist.Remove(FootholdSettings.colonistTrait))
            {
                Log.UserInfo("New kerbals no longer get the " + FootholdSettings.colonistTrait + " trait at random");
            }
        }

        /// <summary>
        /// Applicants of the stock list that got the Colonist trait before Foothold took it out (older games) get
        /// another trait
        /// </summary>
        internal static void FixStockApplicants()
        {
            List<string> traits = GameDatabase.Instance.ExperienceConfigs.TraitNamesNoTourist;
            if (traits.Count == 0)
            {
                return;
            }
            foreach (ProtoCrewMember applicant in HighLogic.CurrentGame.CrewRoster.Applicants.Where(a => a.trait == FootholdSettings.colonistTrait).ToList())
            {
                string trait = traits[System.Math.Abs(applicant.name.GetHashCode()) % traits.Count];
                KerbalRoster.SetExperienceTrait(applicant, trait);
                Log.UserInfo("Applicant " + applicant.name + " is now a " + trait + " (colonists are hired in their own list)");
            }
        }


        /// <summary>The home world, or colonistHireBody</summary>
        public static string HireBodyName => string.IsNullOrEmpty(FootholdSettings.colonistHireBody) ? FlightGlobals.GetHomeBody().name : FootholdSettings.colonistHireBody;

        /// <summary>Colonists can be hired at the Space Center the player is at</summary>
        public static bool CanHireHere => KerbalKonstructs.API.GetSpaceCenterBody()?.name == HireBodyName;

        /// <summary>The price of a colonist (0 in sandbox, where there are no funds)</summary>
        public static float Price => Funding.Instance == null ? 0f : FootholdSettings.colonistHireCost;


        /// <summary>The colonist applicants, topped up to colonistApplicants</summary>
        public static List<ProtoCrewMember> Applicants()
        {
            FootholdScenario scenario = FootholdScenario.Instance;
            List<ProtoCrewMember> applicants = scenario.colonistApplicants
                .Select(node => new ProtoCrewMember(HighLogic.CurrentGame.Mode, node, ProtoCrewMember.KerbalType.Applicant))
                .Where(k => !NameTaken(k.name, ignorePool: true))
                .ToList();
            while (applicants.Count < FootholdSettings.colonistApplicants)
            {
                ProtoCrewMember applicant = NewApplicant(applicants);
                if (applicant == null)
                {
                    break;
                }
                applicants.Add(applicant);
            }
            scenario.colonistApplicants = applicants.Select(Save).ToList();
            return applicants;
        }

        private static ConfigNode Save(ProtoCrewMember kerbal)
        {
            ConfigNode node = new ConfigNode("CREW");
            kerbal.Save(node);
            return node;
        }

        private static ProtoCrewMember NewApplicant(List<ProtoCrewMember> others)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                ProtoCrewMember kerbal = CrewGenerator.RandomCrewMemberPrototype(ProtoCrewMember.KerbalType.Applicant);
                if (NameTaken(kerbal.name) || others.Any(o => o.name == kerbal.name))
                {
                    continue;
                }
                KerbalRoster.SetExperienceTrait(kerbal, FootholdSettings.colonistTrait);
                return kerbal;
            }
            return null;
        }

        /// <summary>A kerbal of that name is in the roster, among the applicants or living in a colony</summary>
        private static bool NameTaken(string name, bool ignorePool = false)
        {
            if (HighLogic.CurrentGame.CrewRoster.Exists(name))
            {
                return true;
            }
            FootholdScenario scenario = FootholdScenario.Instance;
            if (!ignorePool && scenario.colonistApplicants.Any(n => n.GetValue("name") == name))
            {
                return true;
            }
            return scenario.Colonies.Any(c => c.colonists.Any(k => k.name == name));
        }


        /// <summary>Why the applicant can't be hired now, or null</summary>
        public static string CannotHire()
        {
            if (!CanHireHere)
            {
                return "Colonists can only be hired on " + FlightGlobals.GetBodyByName(HireBodyName)?.displayName.LocalizeRemoveGender();
            }
            if (Price > 0f && !Funding.CanAfford(Price))
            {
                return "Not enough funds";
            }
            return null;
        }

        /// <summary>Hires a colonist applicant: into the crew roster, available, for the colonist price</summary>
        public static bool Hire(ProtoCrewMember applicant)
        {
            string reason = CannotHire();
            if (reason != null)
            {
                Log.Screen(reason);
                return false;
            }
            FootholdScenario scenario = FootholdScenario.Instance;
            scenario.colonistApplicants.RemoveAll(n => n.GetValue("name") == applicant.name);

            applicant.type = ProtoCrewMember.KerbalType.Crew;
            applicant.rosterStatus = ProtoCrewMember.RosterStatus.Available;
            if (!HighLogic.CurrentGame.CrewRoster.AddCrewMember(applicant))
            {
                Log.Screen(applicant.name + " could not be hired (the name is taken)");
                return false;
            }
            if (Price > 0f)
            {
                Funding.Instance.AddFunds(-Price, TransactionReasons.CrewRecruited);
            }
            Log.Screen(applicant.name + " hired as a colonist" + (Price > 0f ? " for " + Price.ToString("N0") + " funds" : ""));
            return true;
        }
    }
}

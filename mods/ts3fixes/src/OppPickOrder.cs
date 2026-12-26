using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // opppickorder (tuning kOppPickOrder, ON by default: same candidates, same weights; docs/3507).
    //
    // [verified, decompiled OpportunityManager.GetRandomOpportunityForSim(Sim, OpportunityAvailability, List, OpportunityCategory)]
    // the pick (household phone calls, PrivateEye cases, celebrity calls, job board) copies the category's opportunity table and
    // runs Opportunity.IsAvailable (repeat check, parent chain walk, every requirement, the requirement delegate) on every entry
    // before it tests the cheap per-entry filters: the availability mask, the disallowed list and ChanceToGetOnPhone > 0. Most
    // entries of the Skill table fail the mask or have no phone chance, so most of the requirement scans are wasted.
    // Fix: a swap of that method (installed only when on at load) that picks the same table EA picks, keeps EA's order, tests the
    // cheap filters first and calls IsAvailable only on what is left, then EA's weights (kUserRejectedOpportunityWeightMultiplier)
    // and EA's RandomUtil.GetWeightedIndex. Same candidate list in the same order; only the requirement checks that could not
    // change the answer are skipped.
    //
    // Counters: [34656] would (a pick, runtime switch off), [34657] picks done the cheap-first way, [34658] IsAvailable calls
    // skipped, [34659] errors. 34660-34663 spare. Check: OppPickOrderChecks.cs.
    public static partial class Fixes
    {
        const int kOpoWould = 34656, kOpoFast = 34657, kOpoSkipped = 34658, kOpoErrors = 34659;
        static readonly Dictionary<string, FieldInfo> sOpoLists = new Dictionary<string, FieldInfo>();

        static void ApplyOppPickOrder()
        {
            if (!ShortcutOn("opppickorder")) return;
            foreach (string n in new string[] { "sSkillOpportunityList", "sCareerPhoneCallOpportunityList", "sAdventureChinaOpportunityList",
                "sAdventureEgyptOpportunityList", "sAdventureFranceOpportunityList", "sDayJobOpportunityList", "sSocialGroupOpportunityList",
                "sDareOpportunityList", "sCelebritySystemOpportunityList" })
            {
                FieldInfo f = typeof(OpportunityManager).GetField(n, BindingFlags.Static | BindingFlags.NonPublic);
                if (f == null) { PatchCounters()[kOpoErrors]++; return; }
                sOpoLists[n] = f;
            }
            Patch(typeof(OpportunityManager), "GetRandomOpportunityForSim",
                new Type[] { typeof(Sim), typeof(OpportunityAvailability), typeof(List<OpportunityNames>), typeof(OpportunityCategory) },
                typeof(OpoHook), "PickHook", "PickOrig");
        }

        // Pure (also used by the check): the table name EA picks for a category (null: none).
        internal static string OpoTable(OpportunityCategory cat, WorldName world, bool celebrity)
        {
            switch (cat)
            {
                case OpportunityCategory.None:
                    return world == WorldName.China ? "sAdventureChinaOpportunityList" : world == WorldName.Egypt ? "sAdventureEgyptOpportunityList"
                        : world == WorldName.France ? "sAdventureFranceOpportunityList" : "sSkillOpportunityList";
                case OpportunityCategory.AdventureChina: return "sAdventureChinaOpportunityList";
                case OpportunityCategory.AdventureEgypt: return "sAdventureEgyptOpportunityList";
                case OpportunityCategory.AdventureFrance: return "sAdventureFranceOpportunityList";
                case OpportunityCategory.Career: return "sCareerPhoneCallOpportunityList";
                case OpportunityCategory.Skill: return "sSkillOpportunityList";
                case OpportunityCategory.Special: return celebrity ? "sCelebritySystemOpportunityList" : null;
                case OpportunityCategory.Dare: return "sDareOpportunityList";
                case OpportunityCategory.DayJob: return "sDayJobOpportunityList";
                case OpportunityCategory.SocialGroup: return "sSocialGroupOpportunityList";
                default: return "sSkillOpportunityList";
            }
        }

        // Pure (also used by the check): EA's cheap per-entry filters.
        internal static bool OpoCheap(OpportunityAvailability entry, OpportunityAvailability wanted, bool disallowed, float chance)
        {
            return (entry & wanted) != 0 && !disallowed && chance > 0f;
        }

        static Dictionary<OpportunityNames, Opportunity> OpoGet(string name)
        {
            FieldInfo f;
            return name != null && sOpoLists.TryGetValue(name, out f) ? f.GetValue(null) as Dictionary<OpportunityNames, Opportunity> : null;
        }

        public class OpoHook
        {
            public static Opportunity PickHook(Sim sim, OpportunityAvailability availability, List<OpportunityNames> disallowedOpps, OpportunityCategory forceCategory)
            {
                if (!ShortcutOn("opppickorder")) { PatchCounters()[kOpoWould]++; return PickOrig(sim, availability, disallowedOpps, forceCategory); }
                List<Opportunity> all;
                try
                {
                    Dictionary<OpportunityNames, Opportunity> d = OpoGet(OpoTable(forceCategory, GameUtils.GetCurrentWorld(), sim.SimDescription.IsCelebrity));
                    if (d == null) return null;
                    all = new List<Opportunity>(d.Values);
                    if (sim.Occupation is GhostHunter)
                    {
                        Dictionary<OpportunityNames, Opportunity> c = OpoGet("sCareerPhoneCallOpportunityList");
                        if (c != null) all.AddRange(c.Values);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOpoErrors]++; return PickOrig(sim, availability, disallowedOpps, forceCategory); }
                PatchCounters()[kOpoFast]++;
                ArrayList picks = new ArrayList();
                List<float> weights = new List<float>();
                int skipped = 0;
                for (int k = 0; k < all.Count; k++)  // index loop: IsAvailable can wait, and the game cannot save an enumerator
                {
                    Opportunity item = all[k];
                    if (!OpoCheap(item.SharedData.mOpportunityAvailability, availability, disallowedOpps.Contains(item.Guid), item.ChanceToGetOnPhone)) { skipped++; continue; }
                    if (!item.IsAvailable(sim)) continue;
                    float m = sim.SimDescription.OpportunityHistory.HasRejectedOpportunity(item.Guid) ? OpportunityHistory.kUserRejectedOpportunityWeightMultiplier : 1f;
                    float w = item.ChanceToGetOnPhone * m;
                    if (w > 0f) { weights.Add(w); picks.Add(item); }
                }
                PatchCounters()[kOpoSkipped] += skipped;
                if (picks.Count == 0) return null;
                int i = RandomUtil.GetWeightedIndex(weights.ToArray());
                if (i >= picks.Count) return null;
                return picks[i] as Opportunity;
            }
            public static Opportunity PickOrig(Sim sim, OpportunityAvailability availability, List<OpportunityNames> disallowedOpps, OpportunityCategory forceCategory) { return null; } // receives EA's body
        }
    }
}

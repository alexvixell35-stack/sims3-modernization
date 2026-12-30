using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spmergelot (tuning kSpMergeLot, ON by default, logic fix; docs/4004).
    //
    // [verified, decompiled MergeHouseholds] The story action picks two NPC households, keeps the home of the one with more
    // bed spots and moves the other household in. Neither the ctor nor IsValid asks whether the kept home can hold the
    // merged household: every other story move-in (MoveInHousehold, MoveToLargerHouse, MoveToSmallerHouse) asks EA's own
    // Lot.CanSupportPopulation(members) first (a fridge and a bed spot per member). So two unrelated families of four can
    // be merged into a 4-spot house, and only a later MoveToLargerHouse undoes it.
    // Fix: IsValid also asks EA's CanSupportPopulation(sum of NumActorMembersCountingPregnancy, the count EA's move-in uses)
    // on the kept home. Partners are let through as EA has it (EA's own Multiplier gives them kScoreMultiplierForParners: a
    // couple should end up together, and MoveToLargerHouse then finds them room). A homeless kept household (no lot) is
    // EA's case too: MoveInHousehold later picks a lot that fits. No new numbers; no EA tuning value changes.
    // Third-party: simler90's core mod replaces MergeHouseholds' ctor, IsValid and Execute; when its assembly is the loaded
    // one, nothing is swapped.
    //
    // Counters: [37640] would (a merge the fix refuses, runtime switch off: EA's answer kept), [37641] merges refused,
    // [37642] errors (EA's answer). Check: SpMergeLotChecks.cs.
    public static partial class Fixes
    {
        const int kMlcifWould = 37640, kMlcifFixed = 37641, kMlcifErrors = 37642;
        static readonly Type sMlcifType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MergeHouseholds");
        static bool sMlcifSwapped;

        static bool MlcifSimler()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplySpMergeLot()
        {
            if (!ShortcutOn("spmergelot")) return;
            if (sMlcifType == null) { AppliedLog().Add("spmergelot: not found: MergeHouseholds"); return; }
            if (MlcifSimler()) { AppliedLog().Add("spmergelot: simler90's core mod replaces MergeHouseholds; left as the mod has it"); return; }
            Patch(sMlcifType, "IsValid", Type.EmptyTypes, typeof(MlcifHook), "ValidHook", "ValidOrig");
            sMlcifSwapped = true;
        }

        static ulong MlcifId(object action, string field)
        {
            FieldInfo f = sMlcifType.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return f == null ? 0 : (ulong)f.GetValue(action);
        }

        // Pure: refuse when the kept home exists, cannot hold everyone, and no partner pair is being joined.
        internal static bool MlcifRefuse(bool hasLot, bool fits, bool partners) { return hasLot && !fits && !partners; }

        // EA's partner test (MergeHouseholds.Multiplier): a non-teen member of one household whose Partner is a non-teen of the other.
        static bool MlcifPartners(Household a, Household b)
        {
            foreach (SimDescription x in a.SimDescriptions)
            {
                if (x == null || x.TeenOrBelow || x.Partner == null) continue;
                foreach (SimDescription y in b.SimDescriptions) if (y != null && !y.TeenOrBelow && x.Partner == y) return true;
            }
            return false;
        }

        // The decision for one action: true = EA's valid merge the fix refuses. out-params feed the check and the force step.
        internal static bool MlcifJudge(object action, out Household kept, out Household other, out int members)
        {
            kept = Household.Find(MlcifId(action, "mPrimaryHouseholdId"));
            other = Household.Find(MlcifId(action, "mSecondaryHouseholdId"));
            members = 0;
            if (kept == null || other == null) return false;
            members = kept.NumActorMembersCountingPregnancy + other.NumActorMembersCountingPregnancy;
            Lot home = kept.LotHome;
            return MlcifRefuse(home != null, home != null && home.CanSupportPopulation(members), MlcifPartners(kept, other));
        }

        public class MlcifHook
        {
            public bool ValidHook()
            {
                bool ea = ValidOrig();
                if (!ea) return false;
                try
                {
                    Household kept, other; int members;
                    if (!MlcifJudge(this, out kept, out other, out members)) return true;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("spmergelot")) { c[kMlcifWould]++; return true; } // switch flipped off after load: EA's answer
                    c[kMlcifFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlcifErrors]++; }
                return ea;
            }
            public bool ValidOrig() { return false; } // the original
        }
    }
}

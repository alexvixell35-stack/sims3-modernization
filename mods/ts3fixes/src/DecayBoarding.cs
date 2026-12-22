using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // decayboarding (tuning kDecayBoarding, ON by default, restores EA intent; docs/3005).
    //
    // [verified, decompiled Sims3.Gameplay.Socializing.Relationship.DecayAll] The midnight decay steps each pair once, under
    // the Sim with the lower SimDescriptionId (the "owner"). A Long Distance Friend is spared on both sides (the owner is
    // skipped whole at the top, the partner in the pair test), but a Sim at boarding school only as the partner: the pair
    // test reads the partner's IsEnrolledInBoardingSchool() and never the owner's. A child at boarding school keeps its
    // relationships with Sims of lower id and loses the others, so it comes back with part of its friends gone.
    // Fix: the pair is also skipped when its owner is at boarding school, at the same place as EA's partner test (after
    // LearnInfoAboutEachOther, before the romance-visibility step and any liking change). Two copies of the step, one switch:
    //   - EA's DecayAll (the path when easpreaddecay is off): a hook on Relationship.DecayAll marks those pairs with EA's own
    //     skip flag Relationship.mIsGenieWishRelationship for the call and puts every flag back after it, so EA's body runs
    //     unchanged and skips them where it skips a partner at boarding school. Only DecayAll reads the flag.
    //   - our sliced copy (EaSpread.cs DecayPair, the path when easpreaddecay is on): the same test in DecayPair / DropsDue.
    // SocialComponent.RelationshipDecay (our DecayHook) runs one of the two, never both, so the pair is skipped once.
    //
    // Counters: [31640] would (an owner-at-boarding-school pair decayed, runtime switch off), [31641] fixed (pair skipped),
    // [31642] errors, [31643] DecayAll calls through the hook. Check: DecayBoardingChecks.cs.
    public static partial class Fixes
    {
        const int kDbsWould = 31640, kDbsFixed = 31641, kDbsErrors = 31642, kDbsEaRuns = 31643;
        static FieldInfo sDbsGenie;  // Relationship.mIsGenieWishRelationship (private bool), DecayAll's first pair skip

        static void ApplyDecayBoarding()
        {
            if (!ShortcutOn("decayboarding")) return;
            sDbsGenie = typeof(Relationship).GetField("mIsGenieWishRelationship", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sDbsGenie == null || sDbsGenie.FieldType != typeof(bool)) { AppliedLog().Add("decayboarding: Relationship.mIsGenieWishRelationship not found, EA's DecayAll path left as it is"); return; }
            Patch(typeof(Relationship), "DecayAll", Type.EmptyTypes, typeof(DbsHook), "AllHook", "AllOrig");
        }

        // Pure (also used by the check): does the step skip a pair whose owner is at boarding school? Only with the switch on.
        internal static bool DbsSkip(bool ownerAway, bool on)
        {
            return ownerAway && on;
        }

        // The pair (owner = lower id, partner) is one EA's step would decay although its owner is at boarding school: the
        // owner is enrolled, and none of DecayAll's own skips (owner Long Distance Friend, genie-wish pair, partner Long
        // Distance Friend or at boarding school) already spares it. Both paths use this.
        internal static bool DbsCase(SimDescription owner, SimDescription partner, bool genie)
        {
            return owner != null && partner != null && owner.SimDescriptionId < partner.SimDescriptionId && owner.IsEnrolledInBoardingSchool()
                && !genie && !owner.TraitManager.HasElement(TraitNames.LongDistanceFriend)
                && !partner.TraitManager.HasElement(TraitNames.LongDistanceFriend) && !partner.IsEnrolledInBoardingSchool();
        }

        // Our copy's step (EaSpread.cs DecayPair): counts and says whether to skip. A pair DbsCase does not name is left alone.
        static bool DbsStepSkips(SimDescription owner, SimDescription partner, bool genie)
        {
            int[] c = PatchCounters();
            try
            {
                if (!DbsCase(owner, partner, genie)) return false;
                if (DbsSkip(true, ShortcutOn("decayboarding"))) { c[kDbsFixed]++; return true; }
                c[kDbsWould]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDbsErrors]++; }
            return false;
        }

        // EA's path: the pairs DbsCase names in EA's store, each once (owner side).
        static List<Relationship> DbsEaPairs()
        {
            List<Relationship> l = new List<Relationship>();
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
            {
                if (kv.Key == null || kv.Value == null || !kv.Key.IsEnrolledInBoardingSchool()) continue;
                foreach (KeyValuePair<SimDescription, Relationship> p in kv.Value)
                    if (p.Value != null && DbsCase(kv.Key, p.Key, (bool)sDbsGenie.GetValue(p.Value))) l.Add(p.Value);
            }
            return l;
        }

        public static class DbsHook
        {
            public static void AllHook()
            {
                int[] c = PatchCounters();
                c[kDbsEaRuns]++;
                List<Relationship> held = new List<Relationship>();
                try
                {
                    List<Relationship> pairs = DbsEaPairs();
                    if (pairs.Count > 0 && DbsSkip(true, ShortcutOn("decayboarding")))
                    {
                        foreach (Relationship r in pairs) { sDbsGenie.SetValue(r, true); held.Add(r); }
                        c[kDbsFixed] += pairs.Count;
                    }
                    else c[kDbsWould] += pairs.Count;
                }
                catch (ResetException) { DbsRelease(held); throw; }
                catch (Exception) { c[kDbsErrors]++; }
                try { AllOrig(); }
                finally { DbsRelease(held); }
            }
            public static void AllOrig() { } // receives Relationship.DecayAll's original body
        }

        static void DbsRelease(List<Relationship> held)
        {
            foreach (Relationship r in held)
            {
                try { sDbsGenie.SetValue(r, false); }
                catch (Exception) { PatchCounters()[kDbsErrors]++; }
            }
            held.Clear();
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // npcchildtrait, retiredstay: two turns in the lives of townspeople; tuning kNpcChildTrait, kRetiredStay, both ON by
    // default (beyond EA, NPCs only); docs/12411.
    //
    // npcchildtrait [verified, decompiled AgingManager.AssignNewTraitsAfterAgeUp]: a toddler who learned to walk, talk or use
    // the potty may draw a bad, neutral or good trait at the birthday to child; one who learned none of them draws from the
    // bad ones only. Nobody teaches toddlers in homes nobody watches, so town children got a bad trait nearly every time.
    // Now they draw from all three kinds, as EA lets an NPC teen with a C. EA asks AssignNewTrait for "bad only, no choice" for
    // a child in this one case, so the hook sits there. A toddler of the played household keeps EA's rule.
    //
    // retiredstay [verified, decompiled GetJob+SimSearchContext.IsValid]: story progression hires any NPC without a job, also
    // one who draws a pension; AcquireOccupation then ends the pension. Now a retired elder (or a SimBot, whom EA lets retire
    // at any age) is no candidate. Elders who never retired are hired as before, and so is an ex-elder made young again.
    // simler90's core has a rule of its own for this in the same method: with it his rule stands.
    //
    // Nothing of ours is saved.
    //
    // Counters: [119891] npcchildtrait would (switch off), [119892] all kinds allowed, [119893] errors; [119894] retiredstay
    // would (switch off), [119895] left in retirement, [119896] left to simler90's rule, [119897] errors.
    public static partial class Fixes
    {
        const int kNlcTraitWould = 119891, kNlcTraitFixed = 119892, kNlcTraitErrors = 119893;
        const int kNlcRetWould = 119894, kNlcRetFixed = 119895, kNlcRetSimler = 119896, kNlcRetErrors = 119897;
        static int sNlcTraitSwaps, sNlcRetSwaps;
        static bool sNlcSimler;

        static void ApplyNpcLifeCourse()
        {
            if (Patch(typeof(AgingManager), "AssignNewTrait", null, typeof(NlcTraitHook), "TraitHook", "TraitOrig")) sNlcTraitSwaps++;
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") sNlcSimler = true;
            Type job = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
            Type search = job == null ? null : job.GetNestedType("SimSearchContext", BindingFlags.Public | BindingFlags.NonPublic);
            if (search == null) { AppliedLog().Add("retiredstay: GetJob.SimSearchContext not found"); return; }
            if (Patch(search, "IsValid", null, typeof(NlcRetiredHook), "RetiredHook", "RetiredOrig")) sNlcRetSwaps++;
        }

        // Pure: is this EA's draw for a child who learned nothing? No other call of EA asks for these three together for a child.
        internal static bool NlcUntaught(CASAgeGenderFlags age, bool negative, bool positive, bool choose)
        {
            return age == CASAgeGenderFlags.Child && negative && !positive && !choose;
        }

        // Pure: does he stay retired?
        internal static bool NlcRests(bool pension, bool elder, bool simBot) { return pension && (elder || simBot); }

        // True: a town child who learned nothing may draw every kind of trait.
        static bool NlcAllKinds(SimDescription sd, bool negative, bool positive, bool choose)
        {
            int[] c = PatchCounters();
            try
            {
                if (sd == null || !NlcUntaught(sd.Age, negative, positive, choose) || !sd.IsHuman) return false;
                Household h = sd.Household;
                if (h == null || h.IsActive || h == GameStates.TravelHousehold || sd.CreatedSim != null && sd.CreatedSim.IsSelectable) return false;
                if (!ShortcutOn("npcchildtrait")) { c[kNlcTraitWould]++; return false; }
                c[kNlcTraitFixed]++;
                return true;
            }
            catch (Exception) { c[kNlcTraitErrors]++; return false; }
        }

        // `accepted`: the answer of the installed rule. False: he is retired and stays so.
        static bool NlcHire(SimDescription sd, bool accepted)
        {
            if (!accepted) return false;
            int[] c = PatchCounters();
            try
            {
                CareerManager m = sd.CareerManager;
                if (m == null || !NlcRests(m.RetiredCareer != null, sd.Elder, sd.IsFrankenstein)) return true;
                if (sNlcSimler) { c[kNlcRetSimler]++; return true; }
                if (!ShortcutOn("retiredstay")) { c[kNlcRetWould]++; return true; }
                c[kNlcRetFixed]++;
                return false;
            }
            catch (Exception) { c[kNlcRetErrors]++; return true; }
        }

        public class NlcTraitHook
        {
            public static Trait TraitHook(SimDescription simDescription, bool negativeTraitsAvailable, bool positiveTraitsAvailable, bool playerCanChoose)
            {
                if (NlcAllKinds(simDescription, negativeTraitsAvailable, positiveTraitsAvailable, playerCanChoose)) positiveTraitsAvailable = true;  // EA lets the neutral ones in with the good
                return TraitOrig(simDescription, negativeTraitsAvailable, positiveTraitsAvailable, playerCanChoose);
            }
            public static Trait TraitOrig(SimDescription simDescription, bool negativeTraitsAvailable, bool positiveTraitsAvailable, bool playerCanChoose) { return null; } // the original
        }

        public class NlcRetiredHook
        {
            public bool RetiredHook(SimDescription sim) { return NlcHire(sim, RetiredOrig(sim)); }
            public bool RetiredOrig(SimDescription sim) { return false; } // the original
        }
    }
}

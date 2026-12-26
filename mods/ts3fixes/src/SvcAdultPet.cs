using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // svcadultpet (tuning kSvcAdultPet, ON by default, restores EA intent; docs/2139).
    //
    // [verified, decompiled PoliceSituation] GetNearestHouseholdAdultSim takes every Sim object on the active household's
    // home lot that IsHouseholdAdultSim accepts (same household, young adult or above, not passing out) and returns the one
    // nearest to the officer. The lot query returns animals, and a grown dog, cat or horse is "young adult or above" and a
    // household member, so the officer's "Talk to Sim", "Express Disappointment", lecture and curfew fallback can pick the
    // pet (after a burglary the dog is often the nearest). The owner is then never spoken to.
    // [verified, decompiled FirefighterSituation+StartBusinessOrChargeFine] With no recorded caller, GetSimToScold picks a
    // random Sim object on the lot that IsAdultSimFromServiceRequestingLot accepts (its household owns the lot, young adult
    // or above): the same hole, so the false-alarm scolding can go to the pet.
    // [verified] EA's own SocialWorkerSituation.IsAdultSimOnLot, the same kind of predicate, tests IsHuman.
    // Fix: both predicates refuse animals. With no human adult left EA's own fallbacks run (police: no talk; firefighter:
    // the worker itself). Service NPC behaviour only; no player order is involved.
    //
    // Counters: [28608] would (an animal accepted with the runtime switch off: EA's answer kept), [28609] fixed (an animal
    // refused), [28610] errors. Check: SvcAdultPetChecks.cs.
    public static partial class Fixes
    {
        const int kSapWould = 28608, kSapFixed = 28609, kSapErrors = 28610;

        static void ApplySvcAdultPet()
        {
            if (!ShortcutOn("svcadultpet")) return;
            Patch(typeof(PoliceSituation), "IsHouseholdAdultSim", null, typeof(SapPoliceHook), "IsHook", "IsOrig");
            Patch(typeof(FirefighterSituation.StartBusinessOrChargeFine), "IsAdultSimFromServiceRequestingLot", null, typeof(SapFireHook), "IsHook", "IsOrig");
        }

        // Pure (also used by the check): the predicate's answer after EA's.
        internal static bool SapAccept(bool ea, bool animal, bool on)
        {
            return ea && !(animal && on);
        }

        // EA accepted this Sim object as the household's adult: keep that unless it is an animal and the switch is on.
        static bool SapAccepted(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.SimDescription == null || s.SimDescription.IsHuman) return true;
                bool on = ShortcutOn("svcadultpet");
                c[on ? kSapFixed : kSapWould]++;
                return SapAccept(true, true, on);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSapErrors]++; }
            return true;
        }

        public class SapPoliceHook
        {
            public static bool IsHook(GameObject obj)
            {
                return IsOrig(obj) && SapAccepted(obj as Sim);
            }
            public static bool IsOrig(GameObject obj) { return false; } // receives PoliceSituation.IsHouseholdAdultSim's original body
        }

        public class SapFireHook
        {
            public static bool IsHook(Sim sim)
            {
                return IsOrig(sim) && SapAccepted(sim);
            }
            public static bool IsOrig(Sim sim) { return false; } // receives IsAdultSimFromServiceRequestingLot's original body
        }
    }
}

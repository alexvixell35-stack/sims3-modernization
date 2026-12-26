using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // boatsamenull / daycaresitnull (tunings kBoatSameNull / kDaycareSitNull, off by default; docs/2235). EA bug fixes, two
    // script errors seen in the 12-19 long soak (one each in about 82 sim days).
    //
    // boatsamenull: Boat.AreSimsUsingTheSameBoat(IEnumerable<Sim>) [verified, decompiled + ilspycmd] reads sim.Posture for
    // every entry with no null check. GoHereWithSituation.ReserveFollowers passes its Followers plus Owner; the situation's
    // CleanUp sets Owner (and Leader) to null and clears Followers, so a PutDownPickUpSimsState that moves on after the
    // situation ended passes { null } and throws NullReferenceException (soak stack: AreSimsUsingTheSameBoat <
    // ReserveFollowers < PutDownPickUpSimsState.GoToNextState). GroupingSituation passes its Participants the same way.
    // Fix: when the list holds a null, EA's own body runs on the same list without the nulls (a null entry is a Sim that is
    // gone, not one sitting in a boat). A list with no null goes to EA's body unchanged, so EA's answer for real Sims stays.
    // For the cleaned-up situation the answer is true (no one left), so ReserveFollowers returns before its follower loop.
    //
    // daycaresitnull: DaycareSituation.GetDaycareSituationForSim(Sim) [verified] reads sim.Autonomy.SituationComponent with
    // no null check. InteractionQueue.InsertInteractionsToHandleBabiesAndToddlers calls it (through
    // GetDaycareSituationForChild, which checks only the Sim) for a carried child whose Autonomy is already gone, and throws
    // (soak stack: offset 0, superop, Sim argument not null). Fix: a null Sim, Autonomy or SituationComponent answers null,
    // EA's own answer for a Sim that is in no daycare situation; every other Sim goes to EA's body.
    //
    // Both are null guards with EA's result for valid Sims, so no household variant. Swapped only when the switch is True at
    // load. Counters: [12350] boat lists with a null cleaned, [12351] boatsamenull errors (EA's call kept), [12352] daycare
    // lookups answered null for a Sim without autonomy, [12353] daycaresitnull errors, [12354] boatsamenull would (switch
    // off: a list with a null went to EA's body), [12355] daycaresitnull would (switch off: a Sim without autonomy went to
    // EA's body). The detection is read-only and the same on and off. NullSimGuardCheck logs one result line per switch.
    // Check: tools/selftest/nullsimguard; forced repro nullsimguard-force (agent step nullsim_force).
    public static partial class Fixes
    {
        static void ApplyNullSimGuard()
        {
            if (Instantiator.kBoatSameNull)
                Patch(typeof(Boat), "AreSimsUsingTheSameBoat", typeof(BoatSameNullHook), "SameBoatHook", "SameBoatOrig");
            if (Instantiator.kDaycareSitNull)
                Patch(typeof(DaycareSituation), "GetDaycareSituationForSim", typeof(DaycareSitNullHook), "DaycareHook", "DaycareOrig");
        }

        // Agent check (repro nullsimguard-force): one line per switch, also to ts3native.log.
        public static string NullSimGuardCheck(string which)
        {
            int[] c = PatchCounters();
            string line;
            if (which == "boatsamenull")
                line = "boatsamenull result (switch " + (ShortcutOn("boatsamenull") ? "on" : "off") + "): would 12354=" + c[12354] + ", fixed 12350=" + c[12350] + ", errors 12351=" + c[12351];
            else if (which == "daycaresitnull")
                line = "daycaresitnull result (switch " + (ShortcutOn("daycaresitnull") ? "on" : "off") + "): would 12355=" + c[12355] + ", fixed 12352=" + c[12352] + ", errors 12353=" + c[12353];
            else return "nullsimguard <boatsamenull|daycaresitnull>";
            DiagLine(line);
            return line;
        }

        public class BoatSameNullHook
        {
            public static bool SameBoatHook(IEnumerable<Sim> sims)
            {
                List<Sim> kept = null;
                try { kept = NullSimGuardCore.WithoutNulls(sims); }
                catch (Exception) { PatchCounters()[12351]++; }
                if (kept != null)
                {
                    if (!ShortcutOn("boatsamenull")) { PatchCounters()[12354]++; return SameBoatOrig(sims); }  // EA's body meets the null
                    PatchCounters()[12350]++;
                    return SameBoatOrig(kept);
                }
                return SameBoatOrig(sims);
            }
            public static bool SameBoatOrig(IEnumerable<Sim> sims) { return false; } // receives Boat.AreSimsUsingTheSameBoat's original body
        }

        public class DaycareSitNullHook
        {
            public static DaycareSituation DaycareHook(Sim sim)
            {
                bool none = false;
                try { none = sim == null || sim.Autonomy == null || sim.Autonomy.SituationComponent == null; }
                catch (Exception) { PatchCounters()[12353]++; }
                if (none)
                {
                    if (!ShortcutOn("daycaresitnull")) { PatchCounters()[12355]++; return DaycareOrig(sim); }  // EA's body meets the null
                    PatchCounters()[12352]++;
                    return null;
                }
                return DaycareOrig(sim);
            }
            public static DaycareSituation DaycareOrig(Sim sim) { return null; } // receives DaycareSituation.GetDaycareSituationForSim's original body
        }
    }
}

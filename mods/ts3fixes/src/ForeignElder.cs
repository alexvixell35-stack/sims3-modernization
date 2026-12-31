using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // foreignelderage (docs/12661), ON by default (EA bug). No tuning change, nothing new in a save.
    // Every midnight EA asks for each Sim of a vacation or university world whether he is old enough for the next age. For an elder it compares his years with
    // SimDaysToAgingYears(GetElderMinimumAge(species)), but that minimum is in years already, so it is divided by the days of a year a second time: he can die
    // 2.4 days after his birthday on every life span, instead of 17 (normal) or 182 (epic). The same line serves pets (dogs 2 days).
    // Here a "yes" for an elder below EA's own minimum becomes "no". A "no" stays, so EA's daily chance is as before from the minimum on.
    // The installed body runs first (EA's or a core mod's): with one that is right already nothing is changed. Other hooks on the method only turn "yes" into "no" too.
    public static partial class Fixes
    {
        const int kFel = 121450;  // elders called old enough too early (off) / held back (on) / errors

        static void ApplyForeignElder()
        {
            Patch(typeof(AgingManager), "SimIsOldEnoughToTransition", new Type[] { typeof(MiniSimDescription) }, typeof(FelHook), "OldHook", "OldOrig");
        }

        internal static bool FelTooEarly(bool elder, float years, float minimumYears) { return elder && years < minimumYears; }

        // The answer for a Sim the installed test calls old enough.
        static bool FelAnswer(AgingManager am, MiniSimDescription msd)
        {
            if (!FelTooEarly(msd.Age == CASAgeGenderFlags.Elder, msd.AgingYearsSinceLastAgeTransition, am.GetElderMinimumAge(msd.Species))) return true;
            bool on = ShortcutOn("foreignelderage");
            PatchCounters()[on ? kFel + 1 : kFel]++;
            return !on;
        }

        public class FelHook
        {
            public bool OldHook(MiniSimDescription msd)
            {
                if (!OldOrig(msd)) return false;
                try { return FelAnswer((AgingManager)(object)this, msd); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFel + 2]++; }
                return true;
            }
            public bool OldOrig(MiniSimDescription msd) { return false; } // receives the installed body
        }
    }
}

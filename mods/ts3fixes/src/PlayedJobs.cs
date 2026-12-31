using System;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // playedjobs (docs/12621), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // [verified, decompiled] A Sim of the active family gets coworkers and a boss (Occupation.CheckCoworkers, Career.CheckBoss) at a new job, and
    // when his family is selected. When the workplace has too few people EA takes a Sim from another workplace of the same career, or any
    // resident without a job, and gives him the job without a word. It leaves out only the special households and the Sim's own. So a family the
    // player plays in turns finds a parent hired or moved to another workplace. PrivateEye.EnsureLawEnforcementWorkers does the same for the police.
    // Here: during these fills a Sim of a household the player has played (PlayedHouseholds.cs), and does not play now, turns the job down. EA's
    // loops then draw the next one, and make a new household when nobody is left, as they always did.
    public static partial class Fixes
    {
        const int kPljWould = 121020;  // would / turned down / errors
        static int sPljFill;           // > 0 while EA fills a workplace (nothing in there waits)

        static bool PljKeep(SimDescription d)
        {
            Household h = d == null ? null : d.Household;
            return h != null && !h.IsActive && !h.IsSpecialHousehold && HouseholdPlayed(h);
        }

        class PljCoworkersHook
        {
            public void CheckHook()
            {
                sPljFill++;
                try { CheckOrig(); }
                finally { sPljFill--; }
            }
            public void CheckOrig() { }
        }

        class PljBossHook
        {
            public void BossHook()
            {
                sPljFill++;
                try { BossOrig(); }
                finally { sPljFill--; }
            }
            public void BossOrig() { }
        }

        class PljPoliceHook
        {
            public void PoliceHook()
            {
                sPljFill++;
                try { PoliceOrig(); }
                finally { sPljFill--; }
            }
            public void PoliceOrig() { }
        }

        class PljAcquireHook
        {
            public bool AcquireHook(AcquireOccupationParameters occupationParameters)
            {
                if (sPljFill > 0)
                {
                    try
                    {
                        if (PljKeep((SimDescription)(object)this))
                        {
                            PatchCounters()[kPljWould]++;
                            if (ShortcutOn("playedjobs")) { PatchCounters()[kPljWould + 1]++; return false; }
                        }
                    }
                    catch (Exception) { PatchCounters()[kPljWould + 2]++; }
                }
                return AcquireOrig(occupationParameters);
            }
            public bool AcquireOrig(AcquireOccupationParameters occupationParameters) { return false; }
        }

        static void ApplyPlayedJobs()
        {
            Patch(typeof(Occupation), "CheckCoworkers", typeof(PljCoworkersHook), "CheckHook", "CheckOrig");
            Patch(typeof(Career), "CheckBoss", typeof(PljBossHook), "BossHook", "BossOrig");
            Patch(typeof(PrivateEye), "EnsureLawEnforcementWorkers", typeof(PljPoliceHook), "PoliceHook", "PoliceOrig");
            Patch(typeof(SimDescription), "AcquireOccupation", null, typeof(PljAcquireHook), "AcquireHook", "AcquireOrig");
            AppliedLog().Add("playedjobs: a new coworker or boss is not taken from another family the player plays (docs/12621)");
        }
    }
}

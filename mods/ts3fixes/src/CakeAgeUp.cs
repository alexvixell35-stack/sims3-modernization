using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cakeageup (tuning kCakeAgeUp, ON by default as it restores EA's intended behavior; docs/2547). EA bug fix, every Sim.
    //
    // [verified, decompiled Cake / AgeUp] Cake.SetPreBirthdaySitution sets the cake's mBirthdaySim. Only the ServeCake
    // callback (AgeUp calls it through CallbackOnCompletion after a successful run) sets mbIsServed, and only Cake.DoReset
    // clears mBirthdaySim. Have Birthday For needs mBirthdaySim == null, Grab a Slice needs mbIsServed, and Clean Up needs the
    // cake spoiled or empty. So when the cake's age-up does not finish, the cake is stuck until it spoils or is reset:
    //   - AgeUp.Execute returns without queuing an AgeUp and without the callback for a Sim with a transform buff, a situation
    //     that refuses the age-up, a pregnancy, or an AgeUp already queued (the cake's callback is then dropped);
    //   - AgeUp.Run / RunNonPersistable return false without the callback (privacy, travel, pre-empted wait, outfit build
    //     timeout or failure), or the AgeUp is cancelled before it runs.
    // Fix: (1) after EA's AgeUp.Execute for a cake (triggeredByCake with a callback) on an instantiated Sim, when no AgeUp
    // carrying that callback is queued, the cake on the Sim's lot whose mBirthdaySim is that Sim and that is not served gets
    // mBirthdaySim = null, the state Cake.DoReset gives an unserved cake; (2) after EA's AgeUp.Cleanup of a cake AgeUp whose
    // Sim did not reach NewAge, the same. The cake can then be used again; the age-up itself stays EA's (no forced age-up,
    // nothing hidden from the player). The Sim's own no-cake aging alarm is untouched.
    //
    // Counters: [13470] cake freed after a refused or dropped age-up, [13471] cake freed after an aborted age-up,
    // [13472] errors, [14220] would (switch off at runtime: a cake that would have been freed, left to EA; the detection is
    // read-only and the same as the on path). Check: Fixes.CakeAgeUpCheck run|result (CakeAgeUpChecks.cs).
    public static partial class Fixes
    {
        const int kCauRefused = 13470, kCauAborted = 13471, kCauErrors = 13472, kCauWould = 14220;
        static readonly FieldInfo sCauBday = typeof(Cake).GetField("mBirthdaySim", kAnyAll);
        static readonly FieldInfo sCauServed = typeof(Cake).GetField("mbIsServed", kAnyAll);

        static void ApplyCakeAgeUp()
        {
            if (!ShortcutOn("cakeageup")) return;
            if (sCauBday == null || sCauServed == null) { AppliedLog().Add("cakeageup: Cake members not found, not patched"); return; }
            Patch(typeof(AgeUp), "Execute", typeof(CauHook), "ExecuteHook", "ExecuteOrig");
            Patch(typeof(AgeUp), "Cleanup", typeof(CauHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): free this cake? Its birthday Sim is the one whose cake age-up ended, and it is not served.
        internal static bool CauFree(bool on, bool cakeForThisSim, bool served, bool ageUpPendingOrDone)
        {
            return on && cakeForThisSim && !served && !ageUpPendingOrDone;
        }

        // Frees (apply) or only counts (!apply, switch off) the unserved cakes on the Sim's lot that wait for this Sim's birthday.
        static int CauRelease(Sim s, bool apply)
        {
            if (s == null || s.HasBeenDestroyed) return 0;
            Lot lot = s.LotCurrent;
            if (lot == null) return 0;
            int n = 0;
            foreach (Cake cake in lot.GetObjects<Cake>())
            {
                if (cake == null || cake.HasBeenDestroyed) continue;
                if (!CauFree(true, sCauBday.GetValue(cake) == s, (bool)sCauServed.GetValue(cake), false)) continue;
                if (apply) sCauBday.SetValue(cake, null);
                n++;
            }
            return n;
        }

        // Is an AgeUp that will call this callback queued (or running) on the Sim?
        static bool CauQueued(Sim s, VoidEventHandler cb)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                AgeUp a = i as AgeUp;
                if (a != null && a.CallbackOnCompletion == cb) return true;
            }
            return false;
        }

        public class CauHook
        {
            public static void ExecuteHook(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion)
            {
                Sim s = triggeredByCake && callbackOnCompletion != null && simDescription != null ? simDescription.CreatedSim : null;
                ExecuteOrig(simDescription, triggeredByCake, allowNpcToAgeViaInteraction, callbackOnCompletion);
                if (s == null) return;
                try
                {
                    if (CauQueued(s, callbackOnCompletion)) return;
                    if (!ShortcutOn("cakeageup")) { PatchCounters()[kCauWould] += CauRelease(s, false); return; }
                    PatchCounters()[kCauRefused] += CauRelease(s, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCauErrors]++; }
            }
            public static void ExecuteOrig(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion) { } // the original

            public void CleanupHook()
            {
                AgeUp a = (AgeUp)(object)this;
                CleanupOrig();
                try
                {
                    if (!a.TriggeredByCake) return;
                    Sim s = a.Actor;
                    if (s == null || s.SimDescription == null || s.SimDescription.Age >= a.NewAge) return;
                    if (!ShortcutOn("cakeageup")) { PatchCounters()[kCauWould] += CauRelease(s, false); return; }
                    PatchCounters()[kCauAborted] += CauRelease(s, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCauErrors]++; }
            }
            public void CleanupOrig() { } // the original
        }
    }
}

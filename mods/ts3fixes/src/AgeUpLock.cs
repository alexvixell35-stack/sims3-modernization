using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ageuplock (tuning kAgeUpLock, ON by default as it restores EA's intended behavior; docs/2548). EA bug fix, every Sim.
    //
    // [verified, decompiled AgeUp / AgeDown] Each class has one static "an age transition is running" flag
    // (ActiveAgingInteraction). Run waits in a loop while it is set, then sets it and calls RunNonPersistable, whose first
    // step is StandardEntry. Cleanup clears the flag without any condition. So an instance that never got the flag (the
    // privacy check failed, a travel request, or it left the wait loop on HigherPriorityNext) clears the flag of the Sim that
    // is still mid-transition. A third age-up (or the same Sim's next retry) then starts at the same time: two camera grabs,
    // two plumbob selects and two cheer broadcasters. AgingState.AgeTransitionWithoutCakeCallback also reads AgeUp's flag.
    // Fix: around EA's Cleanup, when the flag is set and another instance of the same class is mid-transition (the current
    // interaction of a Sim, past StandardEntry and not yet at StandardExit, which only the instance holding the flag can
    // be), the flag is set again after EA's body. Nothing else of EA's Cleanup changes. When no other instance is
    // mid-transition EA's clear stands, so the flag can never stay stuck (the result is never worse than EA's).
    //
    // Counters: [13474] AgeUp lock kept, [13475] AgeDown lock kept, [13476] errors (EA's result kept), [14230] would (switch off at
    //   runtime with the hook in: the flag was set and another instance mid-transition, EA's clear ran; read-only check, only at an
    //   AgeUp / AgeDown Cleanup, the same cost as the on path).
    // Check: Fixes.AgeUpLockCheck run|result (AgeUpLockChecks.cs).
    public static partial class Fixes
    {
        const int kAulUp = 13474, kAulDown = 13475, kAulErrors = 13476, kAulWould = 14230;
        static readonly FieldInfo sAulUpFlag = typeof(AgeUp).GetField("ActiveAgingInteraction", kAnyAll);
        static readonly FieldInfo sAulDownFlag = typeof(AgeDown).GetField("ActiveAgingInteraction", kAnyAll);
        static readonly FieldInfo sAulState = typeof(InteractionInstance).GetField("mInteractionState", kAnyAll);
        // hook entries since load (diagnostic, no counter slot free): AgeUpLockCheck shows them, the first 4 also log a line
        internal static int sAulEnteredUp, sAulEnteredDown;

        static void ApplyAgeUpLock()
        {
            if (!ShortcutOn("ageuplock")) return;
            if (sAulUpFlag == null || sAulDownFlag == null || sAulState == null) { AppliedLog().Add("ageuplock: AgeUp/AgeDown/InteractionInstance members not found, not patched"); return; }
            Patch(typeof(AgeUp), "Cleanup", typeof(AulHook), "UpHook", "UpOrig");
            Patch(typeof(AgeDown), "Cleanup", typeof(AulHook), "DownHook", "DownOrig");
        }

        // Pure (also used by the check): set the flag again after EA's clear?
        internal static bool AulKeep(bool on, bool flagSet, bool otherMidTransition)
        {
            return on && flagSet && otherMidTransition;
        }

        // Pure: InteractionInstance.InteractionState StandardEntry (1) = entered and not yet exited.
        internal static bool AulMid(int state) { return state == 1; }

        // Is a Sim other than me running an instance of type t that is mid-transition?
        static bool AulOtherMid(InteractionInstance me, Type t)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                // the same test as AgeUpLockCheck's reader: an instance of t (is), state StandardEntry; me by reference
                InteractionInstance cur = s.CurrentInteraction;
                if (cur == null || object.ReferenceEquals(cur, me) || !t.IsInstanceOfType(cur)) continue;
                if (AulMid(Convert.ToInt32(sAulState.GetValue(cur)))) return true;
            }
            return false;
        }

        static bool AulBefore(InteractionInstance me, FieldInfo flag, Type t)
        {
            try
            {
                if (!(bool)flag.GetValue(null) || !AulOtherMid(me, t)) return false;
                bool on = ShortcutOn("ageuplock");
                if (!on) PatchCounters()[kAulWould]++;
                return AulKeep(on, true, true);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAulErrors]++; return false; }
        }

        static void AulAfter(FieldInfo flag, int slot)
        {
            try { flag.SetValue(null, true); PatchCounters()[slot]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAulErrors]++; }
        }

        static void AulEnterLog(string what, FieldInfo flag, InteractionInstance me, Type t)
        {
            try { DiagLine("ageuplock: " + what + ".Cleanup hook entered, flag " + flag.GetValue(null) + ", other mid " + AulOtherMid(me, t)); }
            catch (ResetException) { throw; }
            catch (Exception) { }
        }

        public class AulHook
        {
            public void UpHook()
            {
                if (++sAulEnteredUp <= 4) AulEnterLog("AgeUp", sAulUpFlag, (InteractionInstance)(object)this, typeof(AgeUp));
                bool keep = AulBefore((InteractionInstance)(object)this, sAulUpFlag, typeof(AgeUp));
                UpOrig();
                if (keep) AulAfter(sAulUpFlag, kAulUp);
            }
            public void UpOrig() { } // the original

            public void DownHook()
            {
                if (++sAulEnteredDown <= 4) AulEnterLog("AgeDown", sAulDownFlag, (InteractionInstance)(object)this, typeof(AgeDown));
                bool keep = AulBefore((InteractionInstance)(object)this, sAulDownFlag, typeof(AgeDown));
                DownOrig();
                if (keep) AulAfter(sAulDownFlag, kAulDown);
            }
            public void DownOrig() { } // the original
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // hypnotizerrel (tuning kHypnotizerRel, ON by default, restores EA intent; docs/2603). Wires up two tunables EA tuned but
    // never read.
    //
    // [verified, decompiled Sims3.Store.Objects.Hypnotizer] PerformTrick declares kLTRIncreaseOnSuccess ("Positive number that
    // will be added to LTR") and kLTRDecreaseOnFail ("Positive Number that will be subtracted from LTR"), 2 and 2 in code and
    // in the shipped tuning; nothing reads them. PerformTrick.Run calls SuccessStageEvent or FailStageEvent once per trick,
    // and neither touches the relationship with the volunteer. Its twin, BoxOfMystery's trick (the magician's other
    // volunteer trick), applies exactly this: Relationship.Get(Actor, mVolunteerSim, createIfNone: true).LTR.UpdateLiking(
    // +kLTRIncreaseOnSuccess / -kLTRDecreaseOnFail).
    // Fix: after EA's SuccessStageEvent / FailStageEvent, the same BoxOfMystery call with the Hypnotizer's own tunables (read
    // at use). Applies to all Sims (a tunable restored, docs/1024).
    //
    // Counters: [13730] liking raised after a success, [13731] liking lowered after a failure, [13732] errors,
    //   [14350] would: switch off at run time (hooks in), a trick with a volunteer ended and EA left the liking as it was.
    // Check: HypnoRelChecks.cs.
    public static partial class Fixes
    {
        const int kHrUp = 13730, kHrDown = 13731, kHrErrors = 13732, kHrWould = 14350;
        static FieldInfo sHrInc, sHrDec;  // Hypnotizer.PerformTrick.kLTRIncreaseOnSuccess / kLTRDecreaseOnFail (protected static, [Tunable])

        static void ApplyHypnotizerRel()
        {
            if (!ShortcutOn("hypnotizerrel")) return;
            const BindingFlags f = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            sHrInc = typeof(Hypnotizer.PerformTrick).GetField("kLTRIncreaseOnSuccess", f);
            sHrDec = typeof(Hypnotizer.PerformTrick).GetField("kLTRDecreaseOnFail", f);
            Patch(typeof(Hypnotizer.PerformTrick), "SuccessStageEvent", null, typeof(HrHook), "SuccessHook", "SuccessOrig");
            Patch(typeof(Hypnotizer.PerformTrick), "FailStageEvent", null, typeof(HrHook), "FailHook", "FailOrig");
        }

        // Pure (also used by the check): the liking change, signed as BoxOfMystery signs it.
        internal static float HrDelta(bool success, float inc, float dec)
        {
            return success ? inc : -dec;
        }

        static void HrApply(Hypnotizer.PerformTrick pt, bool success)
        {
            try
            {
                Sim a = pt.Actor, v = pt.mVolunteerSim;
                if (a == null || v == null || a == v) return;
                // Read-only test above; Relationship.Get(.., true) below creates a relationship, so the off path stops here.
                if (!ShortcutOn("hypnotizerrel")) { PatchCounters()[kHrWould]++; return; }
                float d = HrDelta(success, (float)sHrInc.GetValue(null), (float)sHrDec.GetValue(null));
                Relationship r = Relationship.Get(a, v, true);
                if (r == null || r.LTR == null) return;
                r.LTR.UpdateLiking(d);
                PatchCounters()[success ? kHrUp : kHrDown]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHrErrors]++; }
        }

        public class HrHook
        {
            public void SuccessHook(StateMachineClient sender, IEvent evt)
            {
                SuccessOrig(sender, evt);
                HrApply((Hypnotizer.PerformTrick)(object)this, true);
            }
            public void FailHook(StateMachineClient sender, IEvent evt)
            {
                FailOrig(sender, evt);
                HrApply((Hypnotizer.PerformTrick)(object)this, false);
            }
            public void SuccessOrig(StateMachineClient sender, IEvent evt) { } // receives PerformTrick.SuccessStageEvent's original body
            public void FailOrig(StateMachineClient sender, IEvent evt) { } // receives PerformTrick.FailStageEvent's original body
        }
    }
}

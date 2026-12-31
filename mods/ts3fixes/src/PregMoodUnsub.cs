using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pregmoodunsub (tuning kPregMoodUnsub, ON by default, cleanup EA forgot; docs/5007). A pregnancy that ends without a
    // birth stays subscribed to the mom's mood changes for as long as she is instantiated.
    //
    // [verified, decompiled Pregnancy] Initialize and Continue subscribe MoodManager_MoodChanged to mMom.MoodManager.MoodChanged
    // (the mood sample for the baby's traits). Only GetAverageMoodForBirth (the birth) unsubscribes. ClearPregnancyData (an
    // aborted pregnancy: Dispose, travel merge, story progression, mods, the harness) removes alarms, buffs, the walk style
    // and nulls SimDescription.Pregnancy, but leaves the handler: the dead Pregnancy (and everything it holds) stays
    // reachable from the mom and runs its sample on every mood change; each later pregnancy adds one more.
    // Fix: after EA's ClearPregnancyData, the same handler (this Pregnancy's MoodManager_MoodChanged) is removed from the
    // mom's MoodChanged, the one EA removes at the birth. Removing a handler that is not subscribed is a no-op.
    // Counters: [43670] handler removed (on), [43671] would (runtime switch off: a cleared pregnancy still subscribed),
    // [43672] errors. Check: PregMoodUnsubChecks.cs.
    public static partial class Fixes
    {
        const int kPmuFixed = 43670, kPmuWould = 43671, kPmuErrors = 43672;
        static MethodInfo sPmuHandler;
        static FieldInfo sPmuMom, sPmuEvent;

        static void ApplyPregMoodUnsub()
        {
            if (!ShortcutOn("pregmoodunsub")) return;
            sPmuHandler = typeof(Pregnancy).GetMethod("MoodManager_MoodChanged", kInstAll, null, Type.EmptyTypes, null);
            sPmuMom = typeof(Pregnancy).GetField("mMom", kInstAll);
            sPmuEvent = typeof(MoodManager).GetField("MoodChanged", kInstAll);
            if (sPmuHandler == null || sPmuMom == null || sPmuEvent == null) { AppliedLog().Add("pregmoodunsub: Pregnancy.MoodManager_MoodChanged or MoodManager.MoodChanged not found, not patched"); return; }
            Patch(typeof(Pregnancy), "ClearPregnancyData", Type.EmptyTypes, typeof(PmuHook), "ClearHook", "ClearOrig");
        }

        // Pure (also used by the check): 0 nothing, 1 would (off), 2 remove.
        internal static int PmuAction(bool on, bool subscribed)
        {
            if (!subscribed) return 0;
            return on ? 2 : 1;
        }

        // is pregnancy p's handler on mood manager mm? 
        internal static bool PmuSubscribed(MoodManager mm, object p)
        {
            Delegate d = mm != null && sPmuEvent != null ? sPmuEvent.GetValue(mm) as Delegate : null;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList()) if (x.Target == p && x.Method.MethodHandle.Value == sPmuHandler.MethodHandle.Value) return true;
            return false;
        }

        public class PmuHook
        {
            public void ClearHook()
            {
                Sim mom = null;
                try { mom = sPmuMom.GetValue(this) as Sim; }
                catch (Exception) { PatchCounters()[kPmuErrors]++; }
                ClearOrig();
                try
                {
                    MoodManager mm = mom != null ? mom.MoodManager : null;
                    int act = PmuAction(ShortcutOn("pregmoodunsub"), PmuSubscribed(mm, this));
                    if (act == 1) PatchCounters()[kPmuWould]++;
                    else if (act == 2)
                    {
                        mm.MoodChanged -= (MoodManager.MoodChangedCallback)Bind(typeof(MoodManager.MoodChangedCallback), this, sPmuHandler);
                        PatchCounters()[kPmuFixed]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPmuErrors]++; }
            }
            public void ClearOrig() { } // Pregnancy.ClearPregnancyData
        }
    }
}

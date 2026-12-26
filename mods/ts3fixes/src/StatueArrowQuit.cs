using System;
using System.Reflection;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // statuearrowquit (tuning kStatueArrowQuit, off by default; docs/2103). EA bug fix in World Adventures' pushable statues.
    //
    // [verified, decompiled] PushableStatue.ShowDirectionIndicator shows the shared push/pull arrow and keeps two plain
    // statics, sDirectionIndicatorFadeAlarm (2 min) and sDirectionIndicatorDisposeAlarm (30 min). It adds a new alarm only
    // when the static is kInvalidHandle, else it moves the old one with SetNewAlarmTime; only the alarms' own callbacks
    // (FadeDirectionIndicator / DestroyDirectionIndicator) set them back to invalid. Nothing resets them at world quit
    // (no ClearStatics, no OnWorldQuit), and the alarms live on the statue's lot AlarmManager, which goes with the world.
    // Leave a vacation world within 30 Sim minutes of a push (2 for the fade) and, for the rest of the session, the next
    // push in any tomb only moves a handle that no longer exists: the arrow never fades and is never destroyed, it stays
    // on the statue at full opacity (and a recycled handle value could be retimed instead). Fix: at world quit the two
    // handles go back to kInvalidHandle and the indicator reference is dropped (its object goes with the world), so the
    // next push adds fresh alarms as EA does on a first push. No Sim, no save data.
    //
    // Counters: [10104] stale handles reset at world quit, [10105] quits with nothing to reset, [10106] errors,
    // [97940] would (block fixes-97940): stale handles kept at a world quit with the switch off (read only, EA's state as is).
    // Check: StatueArrowQuitChecks.cs (result line; quit runs this world-quit handler once for the forced repro).
    public static partial class Fixes
    {
        const BindingFlags kSaqAll = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sSaqFade = typeof(PushableStatue).GetField("sDirectionIndicatorFadeAlarm", kSaqAll);
        static readonly FieldInfo sSaqDispose = typeof(PushableStatue).GetField("sDirectionIndicatorDisposeAlarm", kSaqAll);
        static readonly FieldInfo sSaqIndicator = typeof(PushableStatue).GetField("sDirectionIndicator", kSaqAll);
        static bool sSaqHooked;
        const int kSaqWould = 97940;

        internal static string SaqMissing()
        {
            string m = "";
            if (sSaqFade == null) m += "PushableStatue.sDirectionIndicatorFadeAlarm ";
            if (sSaqDispose == null) m += "PushableStatue.sDirectionIndicatorDisposeAlarm ";
            if (sSaqIndicator == null) m += "PushableStatue.sDirectionIndicator ";
            return m.Trim();
        }

        static void ApplyStatueArrowQuit()
        {
            string m = SaqMissing();
            if (m.Length > 0) { AppliedLog().Add("statuearrowquit: members not found (" + m + ")"); return; }
            if (sSaqHooked) return;
            sSaqHooked = true;
            World.OnWorldQuitEventHandler += delegate { StatueArrowQuit(); };
        }

        // Pure: are the statics reset at world quit?
        internal static bool SaqReset(bool on, bool fadeSet, bool disposeSet, bool indicatorSet)
        {
            return on && (fadeSet || disposeSet || indicatorSet);
        }

        internal static void StatueArrowQuit()
        {
            try
            {
                bool fade = (AlarmHandle)sSaqFade.GetValue(null) != AlarmHandle.kInvalidHandle;
                bool dispose = (AlarmHandle)sSaqDispose.GetValue(null) != AlarmHandle.kInvalidHandle;
                bool ind = sSaqIndicator.GetValue(null) != null;
                if (!ShortcutOn("statuearrowquit"))
                {
                    if (SaqReset(true, fade, dispose, ind)) PatchCounters()[kSaqWould]++;  // EA keeps them past the quit
                    return;
                }
                if (!SaqReset(true, fade, dispose, ind)) { PatchCounters()[10105]++; return; }
                sSaqFade.SetValue(null, AlarmHandle.kInvalidHandle);
                sSaqDispose.SetValue(null, AlarmHandle.kInvalidHandle);
                sSaqIndicator.SetValue(null, null);
                PatchCounters()[10104]++;
            }
            catch (Exception) { PatchCounters()[10106]++; }
        }
    }
}

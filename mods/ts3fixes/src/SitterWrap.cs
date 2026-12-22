using System;
using System.Reflection;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sitterwrap (tuning kSitterWrap, off by default; docs/2491). EA bug fix [verified, decompiled]:
    // BabysitterSituationBase.ParentsAreStillHome.Init arms a hired sitter's TimeToLeave (SetToJobDone) at
    // max(Babysitter.EndTime - SimClock.Hours24, Babysitter.MinBabysittingTime), EndTime 23 ("End time for babysitter to
    // leave"). Hours24 is 0..23, so a sitter who reaches ParentsAreStillHome after midnight (called with the parents home,
    // or the parents back from a short outing) waits for 23:00 of the next day: 23 h at 00:xx, 20 h at 03:xx.
    // Fix: before sunrise (EA's night ends at World.GetSunriseTime) the night's end time has passed, so the timer is EA's
    // MinBabysittingTime (shipped 10 h); from sunrise on EA's value. After EA's Init, the alarm EA armed is replaced by the same
    // alarm (same callback, name, type and owner) with the fixed delay. Live-in services (Butler) arm none: untouched.
    // serviceleave's re-arm of the same alarm after a reset (ServiceLeave.cs) uses the same rule through SwLeaveHours.
    // Every lot (EA bug fix; a service NPC's leave timer, nothing teleported, faked or saved differently). The hook goes in
    // only when the switch is on at load.
    // Counters [13130] timers shortened, [13131] Inits left with EA's value, [13132] errors, [14060] would (the rule would
    // shorten the timer but the runtime switch is off: EA's alarm kept). The detection after EA's Init is read-only and the
    // same work on and off (once per ParentsAreStillHome.Init), so it runs with the switch off too.
    public static partial class Fixes
    {
        const int kSwShort = 13130, kSwKept = 13131, kSwErrors = 13132, kSwWould = 14060;
        static readonly FieldInfo sSwLeave = typeof(BabysitterSituationBase.ParentsAreStillHome).GetField("mBabysitterShouldLeaveAlarm", kInstAll);

        static void ApplySitterWrap()
        {
            if (!ShortcutOn("sitterwrap")) return;
            Patch(typeof(BabysitterSituationBase.ParentsAreStillHome), "Init", new Type[] { typeof(BabysitterSituationBase) }, typeof(SwInitHook), "InitHook", "InitOrig");
        }

        // The hired sitter's leave delay in hours now, EA's expression with the sitterwrap rule when the switch is on.
        internal static float SwLeaveHours() { return SwLeaveHours(ShortcutOn("sitterwrap")); }

        // The same with the rule on or off as asked (the hook's "would" detection asks for the rule with the switch off).
        static float SwLeaveHours(bool on)
        {
            float sunrise = 6f;
            if (on) { try { sunrise = World.GetSunriseTime(); } catch (Exception) { on = false; } }
            return SitterWrapCore.LeaveHours(SimClock.Hours24, Babysitter.EndTime, Babysitter.MinBabysittingTime, sunrise, on);
        }

        static void SwAfterInit(BabysitterSituationBase.ParentsAreStillHome state, BabysitterSituationBase parent)
        {
            try
            {
                if (parent == null || parent.IsLiveInService || sSwLeave == null || parent.Worker == null) return;
                float ea = Math.Max(Babysitter.EndTime - SimClock.Hours24, Babysitter.MinBabysittingTime);
                float hours = SwLeaveHours(true);
                if (hours >= ea) { PatchCounters()[kSwKept]++; return; }
                if (!ShortcutOn("sitterwrap")) { PatchCounters()[kSwWould]++; return; }  // runtime switch off: EA's alarm kept
                AlarmHandle h = (AlarmHandle)sSwLeave.GetValue(state);
                if (h == AlarmHandle.kInvalidHandle) return;
                AlarmManager.Global.RemoveAlarm(h);
                sSwLeave.SetValue(state, AlarmManager.Global.AddAlarm(hours, TimeUnit.Hours, state.TimeToLeave, "Waiting for babysitter to leave", AlarmType.DeleteOnReset, parent.Worker));
                PatchCounters()[kSwShort]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSwErrors]++; }
        }

        // Agent check (repro sitterwrap-check): hooks, switch, counters, the rule now and a table over the day.
        //   result  one line "sitterwrap result (switch on|off): would 14060=, fixed 13130=, errors 13132=, kept 13131=" (also to
        //           ts3native.log)
        public static string SitterWrapCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "sitterwrap result (switch " + (ShortcutOn("sitterwrap") ? "on" : "off") + "): would 14060=" + c[kSwWould]
                    + ", fixed 13130=" + c[kSwShort] + ", errors 13132=" + c[kSwErrors] + ", kept 13131=" + c[kSwKept];
                DiagLine(line);
                return line;
            }
            float sunrise = -1f;
            try { sunrise = World.GetSunriseTime(); } catch (Exception) { }
            string table = "";
            for (int h = 0; h < 24; h += 3)
                table += " " + h + "h:" + SitterWrapCore.LeaveHours(h, Babysitter.EndTime, Babysitter.MinBabysittingTime, sunrise, false)
                    + "/" + SitterWrapCore.LeaveHours(h, Babysitter.EndTime, Babysitter.MinBabysittingTime, sunrise, true);
            return "sitterwrap " + what + ": hooks=" + EpSwapCount(typeof(SwInitHook)) + "/1 switch=" + (ShortcutOn("sitterwrap") ? 1 : 0)
                + " now=" + SimClock.Hours24 + "h sunrise=" + sunrise + " leave=" + SwLeaveHours() + "h; off/on:" + table
                + "; shortened=" + c[kSwShort] + " kept=" + c[kSwKept] + " errors=" + c[kSwErrors];
        }

        // Swapped onto BabysitterSituationBase+ParentsAreStillHome.Init: `this` is EA's state.
        public class SwInitHook
        {
            public void InitHook(BabysitterSituationBase parent)
            {
                InitOrig(parent);
                SwAfterInit((BabysitterSituationBase.ParentsAreStillHome)(object)this, parent);
            }
            public void InitOrig(BabysitterSituationBase parent) { } // receives BabysitterSituationBase+ParentsAreStillHome.Init
        }
    }
}

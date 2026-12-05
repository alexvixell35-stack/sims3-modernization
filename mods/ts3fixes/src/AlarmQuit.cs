using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // alarmquitremove (docs/358 §17.7, default off). 16 world-load starters keep the handle of their repeating alarm on
    // AlarmManager.Global in a static and call RemoveAlarm(handle) before they add the alarm again.
    //
    // [verified, decompiled AlarmManager, AlarmHandle, LotManager, Lot]
    //   - A handle is (lot id, ++mAlarmCounter). The counter belongs to one manager: 0 in a new one, the saved value in
    //     a loaded one. The world lot gets a new manager at every world load, so two worlds issue the same handles.
    //   - When the next world lot's manager takes the global slot and the slot is not empty, it re-adds every live
    //     timer of the old manager under its old handle. A timer of a disposed object is cleared; an ownerless one, as
    //     ours all are, is carried. The slot is emptied only by ShutdownGlobalAlarmManager, which no script DLL calls.
    //     [inferred] Whether native code calls it at world quit (as it calls LotManager.Shutdown) was not checked, so
    //     the carry is likely, not proven. The fix below is right either way; the checks in tools/selftest/alarmquit
    //     run both.
    //   - Timers with the same handle share one list, and RemoveAlarm(handle) clears the whole list.
    // So after a second world load in one process the starter's RemoveAlarm ends our carried alarm, if there is one, and
    // it also ends any alarm of the new world that has the same number: a saved alarm, or one added during the load when
    // the number of alarms added before the starter differs from the load before. Then the next starter's stale handle is
    // the number the starter before it just got, and the starters end each other's new alarms down the line.
    // [inferred] No such loss was reproduced; it needs the two counters to meet.
    //
    // Fix: at world quit each alarm is removed from the manager that issued its handle, where the number is its own, and
    // the handle is forgotten. Nothing of ours is carried, and the starters meet an invalid handle, as in a new process.
    // Off: unchanged. The carried alarm can no longer fire between the quit and the starter, so the switch is not
    // identical to the old code even with no shared number.
    // EpBatch1bLogic.cs sEgStopAlarm (a one-shot) already forgets its handle at world load (ElvisGnomeWorldLoad).
    // Counters: [6208] alarms removed at a world quit, [6209] world quits handled.
    public static partial class Fixes
    {
        const int kAqrRemoved = 6208, kAqrQuits = 6209;

        // Instantiator's world-quit handler.
        public static void AlarmQuitRemove()
        {
            bool on = ShortcutOn("alarmquitremove");
            AlarmManager am = AlarmManager.Global;
            int n = AqrOne(on, am, ref sCcAlarmH) + AqrOne(on, am, ref sDeadRefAlarm) + AqrOne(on, am, ref sDpcAlarm) + AqrOne(on, am, ref sDpAlarm)
                + AqrOne(on, am, ref sEtSimsAlarm) + AqrOne(on, am, ref sFgAlarm) + AqrOne(on, am, ref sHrAlarm) + AqrOne(on, am, ref sHsAlarm)
                + AqrOne(on, am, ref sMtAlarm) + AqrOne(on, am, ref sNseAlarm) + AqrOne(on, am, ref sPpAlarm) + AqrOne(on, am, ref sPcAlarm)
                + AqrOne(on, am, ref sRovAlarm) + AqrOne(on, am, ref sCleanupAlarm) + AqrOne(on, am, ref sUfTpLogAlarm) + AqrOne(on, am, ref sVlAlarm);
            if (!on) return;
            int[] c = PatchCounters();
            c[kAqrQuits]++;
            c[kAqrRemoved] += n;
        }

        static int AqrOne(bool on, AlarmManager am, ref AlarmHandle h)
        {
            if (!AlarmQuitCore.RemoveAtQuit(on, h != AlarmHandle.kInvalidHandle)) return 0;
            if (am != null) am.RemoveAlarm(h);  // no global manager left: the alarm went with it and nothing is carried
            h = AlarmHandle.kInvalidHandle;
            return 1;
        }
    }
}

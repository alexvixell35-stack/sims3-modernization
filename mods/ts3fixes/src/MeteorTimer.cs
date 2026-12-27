using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // meteortimer (tuning kMeteorTimer, ON by default, restores EA intent; docs/2124).
    //
    // [verified, decompiled MeteorShower, CauseEffectService, StellarObservatory] The dystopia meteor roll is a repeating
    // AlwaysPersisted alarm on the global alarm manager (saved with the future world). Its handle
    // (MeteorShower.RandomMeteorShowerAlarmHandler) and the flag mIsActivelyFalling are plain statics: not saved, and not
    // cleared at world quit. Every stop path is "if (handle != invalid) RemoveAlarm(handle)":
    //   - after a game restart the handle is invalid while the saved alarm lives, so DisposeRandomMeteorShowerTimer (the
    //     world left dystopia) removes nothing and the showers go on;
    //   - TemporaryDisableMeteorShower (defense grid, opportunity reward) removes nothing either, then arms a one-shot that
    //     calls StartRandomMeteorShowerTimer, which adds a second repeating roll;
    //   - RecalibrateDefenseGrid's test reads mIsActivelyFalling (false after a restart): greyed out while meteors fall;
    //   - a handle left over from another save makes InitRandomMeteorShowerTimer a no-op in this one.
    // Fix: when a world has loaded, the statics are put back in step with the alarms that are really there (one alarm is
    // kept: the pause one-shot if there is one, else a roll; extras are removed; none is kept outside a dystopia; a dystopia
    // with no alarm gets EA's InitRandomMeteorShowerTimer). At world quit both statics go back to EA's initial values.
    // EA's own start / stop / pause code is unchanged.
    //
    // Counters: [28800] would (switch off: statics out of step, or set at quit), [28801] statics put in step at load,
    // [28802] extra alarms removed, [28803] statics reset at quit, [28804] errors.
    public static partial class Fixes
    {
        const int kMtWould = 28800, kMtSynced = 28801, kMtRemoved = 28802, kMtQuit = 28803, kMtErrors = 28804;
        const string kMtRoll = "RandomMeteorShowerCallback", kMtPause = "StartRandomMeteorShowerTimer";
        static readonly FieldInfo sMtTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly Type sMtTimerType = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sMtCallBack = sMtTimerType == null ? null : sMtTimerType.GetField("CallBack", kInstAll);
        static bool sMtHooked;
        static int[] sMtC0;      // forced check: counters at setup
        static int sMtStage;     // forced check: 0 idle, 1 set up, 2 triggered

        static void ApplyMeteorTimer()
        {
            if (!ShortcutOn("meteortimer")) return;
            if (sMtTimers == null || sMtCallBack == null) { AppliedLog().Add("meteortimer: not found: AlarmManager.mTimers / Timer.CallBack (EA's statics stay)"); return; }
            if (sMtHooked) return;
            sMtHooked = true;
            World.OnWorldLoadFinishedEventHandler += MtWorldLoaded;
            World.OnWorldQuitEventHandler += MtWorldQuit;
            AppliedLog().Add("meteortimer: ok (world load and quit handlers)");
        }

        // Pure (also used by the check): which alarm kind is kept. 0 none (not a dystopia, or no alarm), 1 a roll, 2 the
        // pause one-shot (a pause with a roll next to it is the bug's own state: EA's pause removes the roll).
        internal static int MtKeep(int rolls, int pauses, bool dystopia)
        {
            return !dystopia ? 0 : pauses > 0 ? 2 : rolls > 0 ? 1 : 0;
        }

        // Handles of the global alarms whose callback is MeteorShower's static method `name`.
        static List<AlarmHandle> MtCollect(string name)
        {
            List<AlarmHandle> found = new List<AlarmHandle>();
            AlarmManager g = AlarmManager.Global;
            IDictionary timers = g == null || sMtTimers == null || sMtCallBack == null ? null : sMtTimers.GetValue(g) as IDictionary;
            if (timers == null) return found;
            foreach (DictionaryEntry e in timers)
            {
                IList list = e.Value as IList;
                if (list == null) continue;
                foreach (object t in list)
                {
                    Delegate cb = t == null ? null : sMtCallBack.GetValue(t) as Delegate;
                    if (cb == null || cb.Method.DeclaringType != typeof(MeteorShower) || cb.Method.Name != name) continue;
                    found.Add((AlarmHandle)e.Key);
                    break;
                }
            }
            return found;
        }

        // The load step. Returns what it did (for the check's line).
        static string MtSync(bool dystopia)
        {
            AlarmManager g = AlarmManager.Global;
            if (g == null) return "no global alarm manager";
            List<AlarmHandle> rolls = MtCollect(kMtRoll), pauses = MtCollect(kMtPause);
            AlarmHandle cur = MeteorShower.RandomMeteorShowerAlarmHandler;
            bool falling = MeteorShower.mIsActivelyFalling;
            int keep = MtKeep(rolls.Count, pauses.Count, dystopia);
            AlarmHandle want = AlarmHandle.kInvalidHandle;
            if (keep == 2) want = pauses.Contains(cur) ? cur : pauses[0];
            else if (keep == 1) want = rolls.Contains(cur) ? cur : rolls[0];
            bool wantFalling = keep == 1;
            int extra = rolls.Count + pauses.Count - (keep == 0 ? 0 : 1);
            bool start = keep == 0 && dystopia;  // a dystopia with no alarm: EA's Init did not run here (another save's handle blocked it)
            if (extra == 0 && cur == want && falling == wantFalling && !start) return "in step";
            string what = "rolls " + rolls.Count + ", pauses " + pauses.Count + ", handle " + (cur == AlarmHandle.kInvalidHandle ? "unset" : "set")
                + ", falling " + falling + ", dystopia " + dystopia;
            if (!ShortcutOn("meteortimer")) { PatchCounters()[kMtWould]++; return "out of step, left (" + what + ")"; }
            foreach (AlarmHandle h in rolls) if (h != want) { g.RemoveAlarm(h); PatchCounters()[kMtRemoved]++; }
            foreach (AlarmHandle h in pauses) if (h != want) { g.RemoveAlarm(h); PatchCounters()[kMtRemoved]++; }
            MeteorShower.RandomMeteorShowerAlarmHandler = want;
            MeteorShower.mIsActivelyFalling = wantFalling;
            if (start) MeteorShower.InitRandomMeteorShowerTimer();
            PatchCounters()[kMtSynced]++;
            return "put in step (" + what + "; kept " + (keep == 2 ? "the pause" : keep == 1 ? "a roll" : start ? "none, EA's Init run" : "none") + ", removed " + extra + ")";
        }

        static void MtWorldLoaded(object sender, EventArgs e)
        {
            try { MtSync(CauseEffectService.IsDystopiaWorld); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMtErrors]++; }
        }

        // The alarm manager goes with the world, so a handle kept past the quit names nothing (or another alarm).
        static void MtWorldQuit(object sender, EventArgs e)
        {
            try
            {
                if (MeteorShower.RandomMeteorShowerAlarmHandler == AlarmHandle.kInvalidHandle && !MeteorShower.mIsActivelyFalling) return;
                if (!ShortcutOn("meteortimer")) { PatchCounters()[kMtWould]++; return; }
                MeteorShower.RandomMeteorShowerAlarmHandler = AlarmHandle.kInvalidHandle;
                MeteorShower.mIsActivelyFalling = false;
                PatchCounters()[kMtQuit]++;
            }
            catch (Exception) { PatchCounters()[kMtErrors]++; }
        }

        // Forced check: every meteor alarm removed, statics at EA's initial values.
        static void MtPurge()
        {
            AlarmManager g = AlarmManager.Global;
            if (g != null)
            {
                foreach (AlarmHandle h in MtCollect(kMtRoll)) g.RemoveAlarm(h);
                foreach (AlarmHandle h in MtCollect(kMtPause)) g.RemoveAlarm(h);
            }
            MeteorShower.RandomMeteorShowerAlarmHandler = AlarmHandle.kInvalidHandle;
            MeteorShower.mIsActivelyFalling = false;
        }

        // MeteorTimerCheck run|result|setup|trigger|read.
        //   run: the keep rule's rows and the live alarms (read-only).
        //   setup / trigger / read: the forced repro (meteortimer-force). setup starts EA's roll alarm, then clears the handle
        //     and the flag (the state after a game restart); trigger runs the load step as in a dystopia, then EA's
        //     TemporaryDisableMeteorShower (the defense grid); read counts the alarms (BROKEN: the roll is still there next to
        //     the pause; FIXED: only the pause) and removes them all again. Refused in the future world (real alarms).
        public static object MeteorTimerCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("meteortimer");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28800=" + c[kMtWould] + ", fixed 28801=" + c[kMtSynced] + ", removed 28802=" + c[kMtRemoved] + ", quit 28803=" + c[kMtQuit]
                + ", errors 28804=" + c[kMtErrors];
            try
            {
                if (what == "result")
                {
                    string line = "meteortimer result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = MtKeep(1, 0, true) == 1 && MtKeep(1, 1, true) == 2 && MtKeep(0, 1, true) == 2 && MtKeep(0, 0, true) == 0
                        && MtKeep(2, 0, false) == 0 && MtKeep(0, 1, false) == 0;
                    return "meteortimer check (" + sw + "): rows=" + rows + "; live: rolls " + MtCollect(kMtRoll).Count + ", pauses " + MtCollect(kMtPause).Count
                        + ", handle " + (MeteorShower.RandomMeteorShowerAlarmHandler == AlarmHandle.kInvalidHandle ? "unset" : "set") + ", falling "
                        + MeteorShower.mIsActivelyFalling + "; handlers=" + sMtHooked + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (what == "setup")
                {
                    if (GameUtils.IsFutureWorld()) return "meteortimer force setup refused: future world (its own meteor alarms may be live)";
                    if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "meteortimer force setup refused: EP11 not installed";
                    if (AlarmManager.Global == null || sMtTimers == null || sMtCallBack == null) return "meteortimer force setup refused: no alarm manager or timer fields";
                    MtPurge();
                    MeteorShower.StartRandomMeteorShowerTimer();
                    int rolls = MtCollect(kMtRoll).Count;
                    if (rolls != 1) { MtPurge(); return "meteortimer force setup failed: " + rolls + " roll alarms after EA's start"; }
                    MeteorShower.RandomMeteorShowerAlarmHandler = AlarmHandle.kInvalidHandle;
                    MeteorShower.mIsActivelyFalling = false;
                    sMtC0 = (int[])c.Clone();
                    sMtStage = 1;
                    return "meteortimer force setup, " + sw + ": 1 roll alarm live, handle and flag cleared (as after a game restart)";
                }
                if (what == "trigger")
                {
                    if (sMtStage != 1) return "meteortimer force trigger refused: run setup first";
                    string did = MtSync(true);
                    MeteorShower.TemporaryDisableMeteorShower();
                    sMtStage = 2;
                    return "meteortimer force trigger, " + sw + ": load step: " + did + "; EA's TemporaryDisableMeteorShower ran";
                }
                if (what == "read")
                {
                    if (sMtStage != 2) return "meteortimer force read refused: run setup and trigger first";
                    int rolls = MtCollect(kMtRoll).Count, pauses = MtCollect(kMtPause).Count;
                    int would = c[kMtWould] - sMtC0[kMtWould], synced = c[kMtSynced] - sMtC0[kMtSynced], err = c[kMtErrors] - sMtC0[kMtErrors];
                    string verdict = rolls >= 1 && pauses >= 1 ? "BROKEN" : on && rolls == 0 && pauses == 1 && synced > 0 ? "FIXED" : "NOBUG";
                    MtPurge();
                    sMtStage = 0;
                    return "meteortimer force (" + sw + "): after the defense grid pause: roll alarms " + rolls + ", pause alarms " + pauses + "; deltas would 28800=" + would
                        + ", fixed 28801=" + synced + ", errors 28804=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kMtErrors]++; return "meteortimer " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "meteortimer <run|result|setup|trigger|read>";
        }
    }
}

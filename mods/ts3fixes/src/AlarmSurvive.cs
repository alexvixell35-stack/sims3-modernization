using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // One error in a repeating alarm no longer stops it until the game is restarted (docs/12300). Two switches, both ON by default. No tuning
    // value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   alarmsurvive  [110000-110002] a repeating alarm goes on after an error; after three errors in a row it is dropped, as EA does at the
    //                                 first. Three is our number. Its hook is AkHook (AlarmKillLog.cs), which asks AlsKeep
    //   agingsteps    [110003-110005] in the daily aging pass an error with one Sim costs that Sim one step, not the whole town its day
    public static partial class Fixes
    {
        const int kAlsKeep = 110000, kAlsStep = 110003, kAlsErrorsInARow = 3;
        const BindingFlags kAlsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). AlsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool AlsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void AlsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool AlsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sAlsTimer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sAlsNext = AlsTimerField("AlarmDateAndTime"), sAlsLength = AlsTimerField("RepeatLength"), sAlsHandle = AlsTimerField("Handle");
        static readonly PropertyInfo sAlsUnit = sAlsTimer == null ? null : sAlsTimer.GetProperty("UnitOfTime", kAlsAll), sAlsCleared = sAlsTimer == null ? null : sAlsTimer.GetProperty("Cleared", kAlsAll);

        static FieldInfo AlsTimerField(string name) { return sAlsTimer == null ? null : sAlsTimer.GetField(name, kAlsAll); }

        static void ApplyAlarmSurvive()
        {
            if (ShortcutOn("alarmsurvive")) AlsHave("alarmsurvive", AlsReady() ? sAlsTimer : null, "a member of AlarmManager.Timer");
            if (ShortcutOn("agingsteps"))
            {
                Patch(typeof(AgingManager), "DayPassedCallback", Type.EmptyTypes, typeof(AlsDayHook), "DayHook", "DayOrig");
                Patch(typeof(AgingManager), "CommonDayPassedUpdates", new Type[] { typeof(AgingState), typeof(List<AgingState>), typeof(bool).MakeByRefType(), typeof(bool) }, typeof(AlsSimHook), "SimHook", "SimOrig");
                Patch(typeof(AgingManager), "SimIsCloseToAging", new Type[] { typeof(AgingState), typeof(float) }, typeof(AlsCloseHook), "CloseHook", "CloseOrig");
                Patch(typeof(AgingManager), "AgeVacationWorldSims", new Type[] { typeof(float) }, typeof(AlsAbroadHook), "AbroadHook", "AbroadOrig");
                Patch(typeof(School), "GraduateSim", new Type[] { typeof(SimDescription) }, typeof(AlsGraduateHook), "GraduateHook", "GraduateOrig");
            }
        }

        static bool AlsReady() { return sAlsNext != null && sAlsLength != null && sAlsHandle != null && sAlsUnit != null && sAlsCleared != null; }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // next1 and next2: the run that was due after the first and after the second error. One period apart = no good run in between. A fast
        // alarm can skip runs within one frame, so errors up to an hour apart always count as in a row (our number).
        internal static bool AlsInARow(long next1, long next2, long period, long hour) { return next2 > next1 && next2 - next1 <= Math.Max(period, hour); }

        internal static bool AlsDrop(int errorsInARow) { return errorsInARow >= kAlsErrorsInARow; }

        // ---- alarmsurvive ------------------------------------------------------------------------------------------------

        struct AlsError { public long Next; public int Count; }

        // One entry per timer that has failed: by handle and phase (a weekday alarm has a timer per day under one handle). No object is
        // kept, so the table does not hold on to a world that has been left.
        static readonly Dictionary<string, AlsError> sAlsErrors = new Dictionary<string, AlsError>();

        // For AkHook: the callback of this repeating timer has thrown, and EA is about to take it out. True = it stays. Its next run is in
        // the queue already.
        static bool AlsKeep(object timer)
        {
            try
            {
                if (!AlsReady() || (bool)sAlsCleared.GetValue(timer, null) || !AlsTry("alarmsurvive", kAlsKeep)) return false;  // cleared: the callback has removed its own alarm
                long next = ((DateAndTime)sAlsNext.GetValue(timer)).Ticks;
                long period = Math.Max(1L, SimClock.ConvertToTicks((float)sAlsLength.GetValue(timer), (TimeUnit)sAlsUnit.GetValue(timer, null)));
                string key = sAlsHandle.GetValue(timer) + ":" + next % period;
                AlsError e;
                bool row = sAlsErrors.TryGetValue(key, out e) && AlsInARow(e.Next, next, period, SimClock.ConvertToTicks(1f, TimeUnit.Hours));
                e.Count = row ? e.Count + 1 : 1;
                e.Next = next;
                if (AlsDrop(e.Count)) { sAlsErrors.Remove(key); return false; }
                if (sAlsErrors.Count >= 256) sAlsErrors.Clear();
                sAlsErrors[key] = e;
                AlsDone(true, kAlsKeep);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAlsKeep + 2]++; }
            return false;
        }

        // ---- agingsteps --------------------------------------------------------------------------------------------------

        static readonly FieldInfo sAlsWho = typeof(AgingState).GetField("SimDescription", kAlsAll);  // internal
        static bool sAlsInDay;
        static int sAlsLines;

        static SimDescription AlsWho(AgingState state) { return sAlsWho == null || state == null ? null : sAlsWho.GetValue(state) as SimDescription; }

        // True = the error ends here. Outside the daily pass it goes on to the caller, as before.
        static bool AlsSkip(Exception e, string step, SimDescription d)
        {
            if (!sAlsInDay || !AlsTry("agingsteps", kAlsStep)) return false;
            AlsDone(true, kAlsStep);
            if (sAlsLines++ < 20) ShortcutLog("agingsteps: " + step + (d == null ? "" : " of Sim " + d.SimDescriptionId) + ": " + e.GetType().Name + ": " + e.Message + "; the day goes on for the others");
            return true;
        }

        public class AlsDayHook
        {
            public void DayHook()
            {
                sAlsInDay = true;
                try { DayOrig(); }
                finally { sAlsInDay = false; }
            }
            public void DayOrig() { }
        }

        public class AlsSimHook
        {
            public void SimHook(AgingState state, List<AgingState> statesToGraduate, ref bool silentGraduation, bool noSchools)
            {
                try { SimOrig(state, statesToGraduate, ref silentGraduation, noSchools); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (!AlsSkip(e, "daily update", AlsWho(state))) throw; }
            }
            public void SimOrig(AgingState state, List<AgingState> statesToGraduate, ref bool silentGraduation, bool noSchools) { }
        }

        public class AlsCloseHook
        {
            public bool CloseHook(AgingState state, float howCloseInDays)
            {
                try { return CloseOrig(state, howCloseInDays); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (!AlsSkip(e, "birthday test", AlsWho(state))) throw; }
                return false;
            }
            public bool CloseOrig(AgingState state, float howCloseInDays) { return false; }
        }

        public class AlsAbroadHook
        {
            public void AbroadHook(float agingYearsPassed)
            {
                try { AbroadOrig(agingYearsPassed); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (!AlsSkip(e, "aging of the Sims abroad", null)) throw; }
            }
            public void AbroadOrig(float agingYearsPassed) { }
        }

        public class AlsGraduateHook
        {
            public static void GraduateHook(SimDescription simDesc)
            {
                try { GraduateOrig(simDesc); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (!AlsSkip(e, "graduation", simDesc)) throw; }
            }
            public static void GraduateOrig(SimDescription simDesc) { }
        }
    }
}

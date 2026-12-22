using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // perfectdayxp (tuning kPerfectDayXp, ON by default, restores EA intent; docs/4800). The daily "perfect job" XP of the
    // job-tracker active careers (Stylist, Architect) is given only for a work day that really ended with every job done.
    //
    // [verified, decompiled ActiveCareer / Occupation / Job] ActiveCareer.RegularWorkDayEndAlarmHandler calls the Occupation day
    // end first; that runs MakeJobMapTagsInvisible -> Job.FinishDayAtWork -> MapTagEnabled = false for every job. Only after that
    // does it test `NumActiveJobs == 0 && UsesJobTracker` (NumActiveJobs counts the jobs whose MapTagEnabled is true) and call
    // UpdateXp(DailyPerfectJobBonusExperience) plus the headline. The count is therefore always 0: a stylist who skips every
    // makeover gets the bonus (shipped tuning: 25-50 XP per day) every work day. ActiveCareer.OwnerUnselectableCleanup (a
    // household switch away from the Sim, also Daycare's path) calls the same handler at whatever hour it is, so every switch
    // away grants the bonus again.
    // Fix: the "no job left" count is taken before EA's day end hides the jobs, and the bonus needs a job completed since the
    // Sim's last day end (Job.OnCompletion, within the last 24 sim-hours; for a shift that began before this load, EA's own
    // MoneyEarnedDuringWorkDay > 0). The household-switch call never grants it. When the bonus is not earned, EA's one
    // NumActiveJobs read right after its Occupation day end answers 1, so EA's own branch skips UpdateXp and the headline; the
    // rest of EA's day end (pay, events, cleanup) runs unchanged. No tuning value changes; the bonus amount is EA's.
    //
    // Counters: [42400] would: switch off at runtime, a job-tracker career's day end gave the bonus without a finished day,
    // [42401] fixed: the bonus withheld (EA's check answered 1), [42402] errors, [42403] day ends that earned the bonus (EA
    // granted it), [42404] job completions recorded, [42405] day ends from the household-switch path.
    // Check: PerfectDayXpChecks.cs.
    public static partial class Fixes
    {
        const int kPdxWould = 42400, kPdxFixed = 42401, kPdxErrors = 42402, kPdxEarned = 42403, kPdxDone = 42404, kPdxUnsel = 42405;

        static object sPdxOcc;         // the job-tracker career whose day end runs now with an unearned bonus (switch on)
        static bool sPdxAfterBase;     // EA's Occupation day end returned for sPdxOcc: the next NumActiveJobs read answers 1
        static bool sPdxAnswered;      // that read happened (EA reached its bonus test)
        static object sPdxUnselOcc;    // the career inside OwnerUnselectableCleanup
        static readonly Dictionary<Occupation, long> sPdxLastDone = new Dictionary<Occupation, long>();  // last job completion (sim ticks)
        static readonly Dictionary<Occupation, long> sPdxLastEnd = new Dictionary<Occupation, long>();   // last real day end (sim ticks)
        static bool sPdxQuitHooked;

        static void ApplyPerfectDayXp()
        {
            if (!ShortcutOn("perfectdayxp")) return;
            bool a = Patch(typeof(ActiveCareer), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(PdxHook), "DayEndHook", "DayEndOrig");
            bool b = Patch(typeof(Occupation), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(PdxBaseHook), "BaseDayEndHook", "BaseDayEndOrig");
            bool g = Patch(typeof(Occupation), "get_NumActiveJobs", Type.EmptyTypes, typeof(PdxCountHook), "NumActiveJobsHook", "NumActiveJobsOrig");
            bool u = Patch(typeof(ActiveCareer), "OwnerUnselectableCleanup", Type.EmptyTypes, typeof(PdxUnselHook), "UnselHook", "UnselOrig");
            bool d = Patch(typeof(Job), "OnCompletion", Type.EmptyTypes, typeof(PdxDoneHook), "DoneHook", "DoneOrig");
            if (!sPdxQuitHooked)
            {
                sPdxQuitHooked = true;
                World.OnWorldQuitEventHandler += delegate { sPdxLastDone.Clear(); sPdxLastEnd.Clear(); sPdxOcc = null; sPdxUnselOcc = null; sPdxAfterBase = false; };
            }
            AppliedLog().Add("tuned: kPerfectDayXp on: ActiveCareer/Occupation day end, NumActiveJobs, OwnerUnselectableCleanup, Job.OnCompletion " + (a && b && g && u && d ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): is the day's perfect-job bonus earned?
        //   realDayEnd: EA's work-day-end alarm (not the household-switch cleanup); visibleJobs: jobs still on the map before EA
        //   hid them; lastDone / lastEnd: this session's last job completion and last real day end (0 = none); moneyToday: EA's
        //   MoneyEarnedDuringWorkDay before its day end resets it.
        internal static bool PdxEarned(bool realDayEnd, int visibleJobs, long lastDone, long lastEnd, long now, long dayTicks, int moneyToday)
        {
            if (!realDayEnd || visibleJobs > 0) return false;
            if (lastDone > lastEnd) return now - lastDone <= dayTicks;  // a job finished this shift
            if (lastDone > 0 || lastEnd > 0) return false;              // the whole shift ran in this session with no job finished
            return moneyToday > 0;                                      // the shift began before this load: EA's own day tracker
        }

        // The career's bonus applies (EA's branch would run): a job-tracker career with level data.
        static bool PdxTracked(ActiveCareer ac)
        {
            return ac != null && ac.UsesJobTracker && ac.GetCurrentLevelStaticDataForActiveCareer() != null;
        }

        static bool PdxEarnedNow(ActiveCareer ac, bool real)
        {
            long done, end;
            sPdxLastDone.TryGetValue(ac, out done);
            sPdxLastEnd.TryGetValue(ac, out end);
            return PdxEarned(real, ac.NumActiveJobs, done, end, SimClock.CurrentTicks, SimClock.ConvertToTicks(24f, TimeUnit.Hours), ac.MoneyEarnedDuringWorkDay);
        }

        public class PdxHook
        {
            public void DayEndHook()
            {
                int[] c = PatchCounters();
                ActiveCareer ac = (ActiveCareer)(object)this;
                bool real = !ReferenceEquals(sPdxUnselOcc, ac), on = ShortcutOn("perfectdayxp"), withhold = false;
                try
                {
                    if (!real) c[kPdxUnsel]++;
                    if (PdxTracked(ac) && !PdxEarnedNow(ac, real))
                    {
                        if (on) withhold = true;
                        else c[kPdxWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPdxErrors]++; withhold = false; }
                if (!withhold)
                {
                    bool tracked = false;
                    try { tracked = on && PdxTracked(ac); } catch (ResetException) { throw; } catch (Exception) { }
                    DayEndOrig();
                    if (tracked) c[kPdxEarned]++;
                    if (real) sPdxLastEnd[ac] = SimClock.CurrentTicks;
                    return;
                }
                object prevOcc = sPdxOcc;
                bool prevAfter = sPdxAfterBase, prevAnswered = sPdxAnswered;
                sPdxOcc = ac;
                sPdxAfterBase = false;
                sPdxAnswered = false;
                try
                {
                    DayEndOrig();
                    if (sPdxAnswered) c[kPdxFixed]++;
                    if (real) sPdxLastEnd[ac] = SimClock.CurrentTicks;
                }
                finally
                {
                    sPdxOcc = prevOcc;
                    sPdxAfterBase = prevAfter;
                    sPdxAnswered = prevAnswered;
                }
            }
            public void DayEndOrig() { } // the original
        }

        public class PdxBaseHook
        {
            public void BaseDayEndHook()
            {
                BaseDayEndOrig();
                if (sPdxOcc != null && ReferenceEquals(sPdxOcc, this)) sPdxAfterBase = true;
            }
            public void BaseDayEndOrig() { } // the original
        }

        public class PdxCountHook
        {
            public int NumActiveJobsHook()
            {
                if (sPdxAfterBase && ReferenceEquals(sPdxOcc, this))
                {
                    sPdxAfterBase = false;  // one read: EA's bonus test right after its Occupation day end
                    sPdxAnswered = true;
                    return 1;
                }
                return NumActiveJobsOrig();
            }
            public int NumActiveJobsOrig() { return 0; } // the original
        }

        public class PdxUnselHook
        {
            public void UnselHook()
            {
                object prev = sPdxUnselOcc;
                sPdxUnselOcc = this;
                try { UnselOrig(); }
                finally { sPdxUnselOcc = prev; }
            }
            public void UnselOrig() { } // the original
        }

        public class PdxDoneHook
        {
            public void DoneHook()
            {
                try
                {
                    Occupation o = ((Job)(object)this).Occupation;
                    if (o is ActiveCareer)
                    {
                        sPdxLastDone[o] = SimClock.CurrentTicks;
                        PatchCounters()[kPdxDone]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdxErrors]++; }
                DoneOrig();
            }
            public void DoneOrig() { } // the original
        }
    }
}

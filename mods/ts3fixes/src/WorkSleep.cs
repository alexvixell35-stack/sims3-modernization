using System;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Getting up for work and school (docs/9701). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   workwake          [84020-84022] a Sim who dozed off without an order gets up when it is time to leave for work
    //   alarmclockjob     [84023-84025] a shared alarm clock keeps the earlier of school and job after a promotion or a lost job
    //   alarmclockdayoff  [84026-84028] the alarm clock is quiet on days off
    public static partial class Fixes
    {
        const int kWksWake = 84020, kWksJob = 84023, kWksOff = 84026;
        const BindingFlags kWksAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WksDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WksTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WksDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WksHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sWksRing = WksRingType();
        static readonly FieldInfo sWksSim = sWksRing == null ? null : sWksRing.GetField("mSim", kWksAll);
        static readonly MethodInfo sWksCall = sWksRing == null ? null : sWksRing.GetMethod("AlarmWakeUpCallback", kWksAll);

        static Type WksRingType()
        {
            Type t = typeof(AlarmClock).GetNestedType("SetAlarmClock", kWksAll);
            return t == null ? null : t.GetNestedType("AlarmWakeUp", kWksAll);
        }

        static void ApplyWorkSleep()
        {
            if (ShortcutOn("workwake"))
            {
                Patch(typeof(Career), "RegularWorkDayGoToWorkHandle", Type.EmptyTypes, typeof(WksPushHook), "PushHook", "PushOrig");
                Patch(typeof(CarpoolManager.GetInCarpool), "ConfigureInteraction", Type.EmptyTypes, typeof(WksRideHook), "RideHook", "RideOrig");
            }
            if (ShortcutOn("alarmclockjob"))
            {
                Patch(typeof(Career), "OnSetupWorkDayAlarms", new Type[] { typeof(bool) }, typeof(WksJobHook), "SetHook", "SetOrig");
                Patch(typeof(Career), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, typeof(WksJobHook), "LeaveHook", "LeaveOrig");
            }
            if (ShortcutOn("alarmclockdayoff") && WksHave("alarmclockdayoff", sWksSim, "AlarmWakeUp.mSim") && WksHave("alarmclockdayoff", sWksCall, "AlarmWakeUp.AlarmWakeUpCallback"))
                Patch(typeof(AlarmClock).GetNestedType("SetAlarmClock", kWksAll).GetNestedType("AlarmWakeUp", kWksAll), "AlarmWakeUpCallback", Type.EmptyTypes, typeof(WksRingHook), "RingHook", "RingOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Hours to the earlier of two daily times, as Sim.GetNextWakeupCareer; float.MaxValue: no such time.
        internal static float WksEarlier(float a, float b, float none)
        {
            float r = a < b ? a : b;
            return r == float.MaxValue ? none : r;
        }

        // How far a daily time is away from now, in either direction.
        internal static float WksNear(float hoursUntil) { return hoursUntil > 12f ? 24f - hoursUntil : hoursUntil; }

        // Does this sleep hold back the way to work although nobody ordered it? A bed gives every sleep the rank of an order, a fairy
        // house the next one (High). A lower rank gives way to work by itself; higher ones belong to events.
        internal static bool WksHolds(bool autonomous, InteractionPriorityLevel level) { return autonomous && level >= InteractionPriorityLevel.UserDirected && level <= InteractionPriorityLevel.High; }

        // ---- workwake ------------------------------------------------------------------------------------------------------

        // A sleep that autonomy started raises itself to the rank of an order or above, so the way to work waits behind it.
        static void WksWake(Sim s)
        {
            InteractionInstance i = s == null || !s.IsSleeping ? null : s.CurrentInteraction;
            if (i == null || !WksHolds(i.Autonomous, i.GetPriority().Level) || s.HasExitReason(ExitReason.Canceled)) return;
            if (!WksTry("workwake", kWksWake)) return;
            s.AddExitReason(ExitReason.Canceled);  // as the alarm clock
            WksDone(s.HasExitReason(ExitReason.Canceled), kWksWake);
        }

        public class WksPushHook
        {
            public void PushHook()
            {
                PushOrig();
                try
                {
                    Career c = (Career)(object)this;
                    Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim;
                    if (s == null || s.InteractionQueue == null || !(s.InteractionQueue.HasInteractionOfType(WorkInRabbitHole.Singleton) || s.InteractionQueue.HasInteractionOfType(GoToSchoolInRabbitHole.Singleton))) return;
                    WksWake(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWksWake + 2]++; }
            }
            public void PushOrig() { }
        }

        // The car pool or school bus is at the door and asks its riders in.
        public class WksRideHook
        {
            public void RideHook()
            {
                RideOrig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && s.LotHome != null && s.LotCurrent == s.LotHome) WksWake(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWksWake + 2]++; }
            }
            public void RideOrig() { }
        }

        // ---- alarmclockjob -------------------------------------------------------------------------------------------------

        static void WksClock(Career c, bool leaving, float set)
        {
            Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim;
            if (s == null || s.WakeupAlarm == AlarmHandle.kInvalidHandle || s.CareerManager == null) return;
            Occupation other = c is School ? s.Occupation : s.School;
            if (other == null || other == c) return;
            float right = WksEarlier(other.HoursUntilWakeupTime, leaving ? float.MaxValue : c.HoursUntilWakeupTime, SimClock.HoursUntil(Sim.DefaultWakeupTime));
            if (Math.Abs(right - set) < 0.1f || !WksTry("alarmclockjob", kWksJob)) return;
            s.SetNewAlarmTime(s.WakeupAlarm, right, TimeUnit.Hours);
            WksDone(Math.Abs(s.GetTimeLeft(s.WakeupAlarm, TimeUnit.Hours) - right) < 0.1f, kWksJob);
        }

        public class WksJobHook
        {
            public void SetHook(bool removeJobCreationAlarms)
            {
                SetOrig(removeJobCreationAlarms);
                try
                {
                    Career c = (Career)(object)this;
                    if (!GameUtils.IsOnVacation() && (!GameUtils.IsFutureWorld() || c.AvailableInFutureWorld)) WksClock(c, false, SimClock.HoursUntil(c.WakeupTime));  // else EA did not touch the clock
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWksJob + 2]++; }
            }
            public void SetOrig(bool removeJobCreationAlarms) { }

            public void LeaveHook(Career.LeaveJobReason reason)
            {
                LeaveOrig(reason);
                try { WksClock((Career)(object)this, true, SimClock.HoursUntil(Sim.DefaultWakeupTime)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWksJob + 2]++; }
            }
            public void LeaveOrig(Career.LeaveJobReason reason) { }
        }

        // ---- alarmclockdayoff ----------------------------------------------------------------------------------------------

        // Does the shift or school day this wake-up time belongs to take place? EA's own tests, and EA's rule for holidays.
        static bool WksWorks(Occupation o)
        {
            DateAndTime start = SimClock.CurrentTime();
            start.Ticks += SimClock.ConvertToTicks(SimClock.HoursUntil(o.StartTime) + 0.1f, TimeUnit.Hours);
            if (o.SpecialWorkDay || o.IsAtWork || o.ShouldBeAtWork()) return true;
            return o.IsWorkHour(start) && (HolidayManager.Instance == null || !HolidayManager.Instance.IsThisDayAHoliday(start));
        }

        static bool WksDayOff(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.CareerManager == null || s.WakeupAlarmClocks.Count == 0) return false;
            foreach (IAlarmClock k in s.WakeupAlarmClocks)  // EA drops clocks that are no longer at home while they ring
                if (s.LotHome == null || !(k is AlarmClock) || ((AlarmClock)k).LotCurrent != s.LotHome) return false;
            // the job or school this ring belongs to: the one with the wake-up time next to now
            Occupation a = s.Occupation, b = s.School, due = a == null || b != null && WksNear(b.HoursUntilWakeupTime) <= WksNear(a.HoursUntilWakeupTime) ? b : a;
            Occupation c = due is AcademicCareer || !(due is Career || due is ActiveCareer) ? null : due;  // jobs without a daily start, and the university, ring as before
            if (c == null || c.StartTime < 0f || c.StartTime >= 24f || c.DaysOfWeekToWork == DaysOfTheWeek.None) return false;
            if (WksNear(c.HoursUntilWakeupTime) > WksNear(SimClock.HoursUntil(Sim.DefaultWakeupTime))) return false;  // a ring from the time before the job
            return !WksWorks(c);
        }

        public class WksRingHook
        {
            public void RingHook()
            {
                try
                {
                    Sim s = (Sim)sWksSim.GetValue(this);
                    if (WksDayOff(s) && WksTry("alarmclockdayoff", kWksOff))
                    {
                        // EA's last step: the next ring
                        float next = s.HoursUntilWakeupTime;
                        if (next == float.MaxValue) next = SimClock.HoursUntil(Sim.DefaultWakeupTime);
                        if (next < 0.1f) next += 24f;
                        s.WakeupAlarm = s.AddAlarm(next, TimeUnit.Hours, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), this, sWksCall), "Alarm Clock: Wake Up Time", AlarmType.AlwaysPersisted);
                        WksDone(s.WakeupAlarm != AlarmHandle.kInvalidHandle, kWksOff);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWksOff + 2]++; }
                RingOrig();
            }
            public void RingOrig() { }
        }
    }
}

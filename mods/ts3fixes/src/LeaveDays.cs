using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Days off that cost one working day too many (docs/12657), two switches, ON by default (EA bugs). No tuning change, nothing new in a save.
    // EA takes a day of leave off the account in Occupation.UpdateDaysOff, which only the start of a regular shift runs.
    //
    //   matchsickday       A match of a professional athlete is never a regular shift, and EA's two match alarms do nothing for a Sim who is off. So the day
    //                      stays in the account and the next training day is lost too. Here the start of the match takes the day as the start of a shift does,
    //                      and the end of the match closes it with EA's own end of a shift: pay for a paid day of leave (once, there), sick day marks, countdown.
    //   weekendgraduation  School.GraduateSim gives everybody of the family a paid day off for the ceremony of that day, also those who are free that day
    //                      anyway. Theirs is used up on their next working or school day. Here they do not get it.
    public static partial class Fixes
    {
        const int kLvdMatch = 121360;  // matches with leave that is not used up (off) / used up by the match (on) / errors
        const int kLvdGrad = 121365;   // days off for a free day (off) / taken back (on) / errors
        static int sLvdNoEnd;  // the end hook was refused
        delegate void LvdRun();
        static readonly FieldInfo sLvdPaid = typeof(Occupation).GetField("mDaysOff", kInstAll), sLvdUnpaid = typeof(Occupation).GetField("mUnpaidDaysOff", kInstAll),
            sLvdTook = typeof(Occupation).GetField("mTookDayOff", kInstAll), sLvdPay = typeof(Occupation).GetField("mPaySimForTimeOff", kInstAll);
        static readonly MethodInfo sLvdEnd = typeof(Career).GetMethod("RegularWorkDayEndAlarmHandler", kInstAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);

        // ---- matchsickday ----

        // The end first: without it a day taken at the start would never be paid, so the start does nothing then.
        static void ApplyMatchSickDay()
        {
            if (sLvdPaid == null || sLvdUnpaid == null || sLvdTook == null || sLvdPay == null || sLvdEnd == null) { AppliedLog().Add("matchsickday: not found: a field of Occupation or Career.RegularWorkDayEndAlarmHandler"); return; }
            if (!Patch(typeof(ProSports), "GameDayEndAlarmHandler", Type.EmptyTypes, typeof(LvdEndHook), "EndHook", "EndOrig")) sLvdNoEnd++;
            Patch(typeof(ProSports), "GameDayStartAlarmHandler", Type.EmptyTypes, typeof(LvdStartHook), "StartHook", "StartOrig");
        }

        // As UpdateDaysOff: paid days first. The mark keeps the Sim off until the end of the match.
        static void LvdTake(ProSports p)
        {
            int paid = (int)sLvdPaid.GetValue(p), unpaid = (int)sLvdUnpaid.GetValue(p);
            if (!p.SpecialWorkDay || paid <= 0 && unpaid <= 0) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("matchsickday") || sLvdNoEnd > 0) { c[kLvdMatch]++; return; }
            if (paid > 0) sLvdPaid.SetValue(p, paid - 1);
            else sLvdUnpaid.SetValue(p, unpaid - 1);
            sLvdTook.SetValue(p, true);
            sLvdPay.SetValue(p, paid > 0);
            c[kLvdMatch + 1]++;
        }

        public class LvdStartHook
        {
            public void StartHook()
            {
                StartOrig();
                try { LvdTake((ProSports)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvdMatch + 2]++; }
            }
            public void StartOrig() { } // receives ProSports.GameDayStartAlarmHandler
        }

        public class LvdEndHook
        {
            public void EndHook()
            {
                EndOrig();  // nothing for a Sim who is off
                try
                {
                    // Leave asked for during the match has no mark; it is for the next shift, as in every job.
                    ProSports p = (ProSports)(object)this;
                    if (p.SpecialWorkDay && (bool)sLvdTook.GetValue(p)) ((LvdRun)Bind(typeof(LvdRun), p, sLvdEnd))();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvdMatch + 2]++; }
            }
            public void EndOrig() { } // receives ProSports.GameDayEndAlarmHandler
        }

        // ---- weekendgraduation ----

        static void ApplyWeekendGraduation()
        {
            if (sLvdPaid == null) { AppliedLog().Add("weekendgraduation: not found: Occupation.mDaysOff"); return; }
            Patch(typeof(School), "GraduateSim", new Type[] { typeof(SimDescription) }, typeof(LvdGradHook), "GradHook", "GradOrig");
        }

        // The jobs and schools of the family that have no leave yet: EA gives a day to exactly these.
        static List<Occupation> LvdWithoutLeave(SimDescription graduate)
        {
            List<Occupation> l = new List<Occupation>();
            if (graduate == null || graduate.Household == null) return l;
            foreach (SimDescription d in graduate.Household.SimDescriptions)
            {
                if (d.Occupation != null && !d.Occupation.HasVacationOrLeave) l.Add(d.Occupation);
                School s = d.CareerManager == null ? null : d.CareerManager.School;
                if (s != null && !s.HasVacationOrLeave) l.Add(s);
            }
            return l;
        }

        static void LvdTakeBack(List<Occupation> before)
        {
            int[] c = PatchCounters();
            foreach (Occupation o in before)
            {
                if (o.PaidDaysOff != 1 || o.IsWorkDay || o.SpecialWorkDay) continue;  // a shift or a match on the day of the ceremony: right as it is
                if (!ShortcutOn("weekendgraduation")) { c[kLvdGrad]++; continue; }
                sLvdPaid.SetValue(o, 0);
                o.SetHoursUntilWork();
                c[kLvdGrad + 1]++;
            }
        }

        public class LvdGradHook
        {
            public static void GradHook(SimDescription simDesc)
            {
                List<Occupation> before = null;
                try { before = LvdWithoutLeave(simDesc); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvdGrad + 2]++; }
                GradOrig(simDesc);
                try { if (before != null) LvdTakeBack(before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvdGrad + 2]++; }
            }
            public static void GradOrig(SimDescription simDesc) { } // receives School.GraduateSim
        }
    }
}

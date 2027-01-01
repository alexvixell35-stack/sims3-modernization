using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of ResortStay.cs (docs/12714). Real: a grown Sim of the family with EA's job as a doctor, a school child, and EA's booking, extension and
    // check-out. Forced: the resort's manager stands in for a resort (made for the home lot, in no list of the game) and the pager's mark is set by hand.
    // Job, days off and manager are put back in the same step. No part of the check can hang: with the switch off only a copy of EA's loop runs, 200 steps long,
    // and a real booking without a call only follows when that copy came to an end.
    public static partial class Fixes
    {
        const int kRsfSteps = 200;
        static readonly string[] sRdbMine = { "mHoursUntilWork", "mUnpaidDaysOff", "mTookDayOff", "mUnpaidTimeOffCooldownTimeStamp", "mDaysOff" };
        delegate string RsfForce(Sim doctor, Medical job, ResortManager desk, Sim child);

        static object RsfCheck(string sw, string what, int slot, RsfForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else
                {
                    for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    line += RsfAsDoctor(force);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static FieldInfo RdbField(string name) { return typeof(Occupation).GetField(name, kInstAll); }

        static object[] RdbSave(Occupation o)
        {
            object[] was = new object[sRdbMine.Length];
            if (o != null) for (int i = 0; i < was.Length; i++) was[i] = RdbField(sRdbMine[i]).GetValue(o);
            return was;
        }

        static void RdbRestore(Occupation o, object[] was) { if (o != null) for (int i = 0; i < was.Length; i++) RdbField(sRdbMine[i]).SetValue(o, was[i]); }

        // No day off of any kind, as on an ordinary day
        static void RdbClean(Occupation o)
        {
            if (o == null) return;
            sRsfUnpaid.SetValue(o, 0);
            RdbField("mDaysOff").SetValue(o, 0);
            sRdbTook.SetValue(o, false);
            o.SetHoursUntilWork();
        }

        static string RsfAsDoctor(RsfForce force)
        {
            Sim me = Sim.ActiveActor, who = null, child = null;
            string not = "";
            if (me == null || me.Household == null || me.LotHome == null) return "no selected Sim with a home; verdict: SETUP";
            foreach (Sim s in me.Household.Sims)
            {
                if (s == null || s.SimDescription == null || !s.IsHuman || s.CareerManager == null) continue;
                if (s.SimDescription.YoungAdultOrAbove)
                {
                    // only who gets everything back afterwards: no shift to break off, no pension or job task to lose, no place among the doctors
                    string why = s.SimDescription.IsPregnant ? "pregnant" : s.CurrentInteraction is WorkInRabbitHole ? "at work" : s.CareerManager.RetiredCareer != null ? "retired"
                        : s.Occupation is Medical ? "a doctor already" : s.OpportunityManager != null && s.OpportunityManager.HasOpportunity(OpportunityCategory.Career) ? "has a job task" : null;
                    if (why != null) not += (not == "" ? "" : ", ") + why;
                    else if (who == null || who == me) who = s;
                }
                else if (child == null && s.School != null) child = s;
            }
            Career kind = null;
            foreach (Career k in CareerManager.CareerList) if (k is Medical) { kind = k; break; }
            if (who == null || kind == null || kind.Locations.Count == 0) return "grown Sim " + (who != null) + (not == "" ? "" : " (passed over: " + not + ")") + ", hospital " + (kind != null && kind.Locations.Count > 0) + "; verdict: SETUP";

            FieldInfo job = typeof(CareerManager).GetField("mJob", kInstAll);
            object was = job.GetValue(who.CareerManager);
            object[] school = RdbSave(child == null ? null : child.School), part = RdbSave(child == null ? null : child.Occupation);
            Medical doctor = null;
            // a doctor's job the Sim once had is kept aside, EA would take that one up again
            Dictionary<OccupationNames, Occupation> quit = who.CareerManager.QuitCareers;
            Occupation once;
            bool had = quit.TryGetValue(kind.Guid, out once);
            quit.Remove(kind.Guid);
            job.SetValue(who.CareerManager, null);
            try
            {
                AcquireOccupationParameters ask = new AcquireOccupationParameters(kind.Guid, kind.Locations[0], false, false);
                ask.ForceAutomaticChange = true;  // no question window in a check
                who.AcquireOccupation(ask);
                doctor = who.Occupation as Medical;
                if (doctor == null || doctor.DaysOfWeekToWork == DaysOfTheWeek.None) return "no job as a doctor; verdict: SETUP";
                RdbClean(doctor);
                if (child != null) RdbClean(child.School);
                return force(who, doctor, new ResortManager(me.LotHome), child);
            }
            finally
            {
                if (doctor != null)
                {
                    RsfPage(doctor, false, false);
                    doctor.LeaveJob(false, Career.LeaveJobReason.kTransfered);
                }
                job.SetValue(who.CareerManager, was);
                quit.Remove(kind.Guid);
                if (had) quit.Add(kind.Guid, once);
                if (child != null) { RdbRestore(child.School, school); RdbRestore(child.Occupation, part); }
                sRdbAhead.Clear();
                who.CareerManager.UpdateCareerUI();
            }
        }

        // ---- resortfreeze ----

        static void RsfPage(Medical o, bool page, bool late)
        {
            typeof(Occupation).GetField("mIsSpecialWorkTime", kInstAll).SetValue(o, page);
            typeof(Medical).GetField("mPunishForMissingWork", kInstAll).SetValue(o, late);
        }

        // EA's loop, which gives up. Returns the steps; kRsfSteps = it would go on for good.
        static int RsfCopy(Occupation o, float hours)
        {
            int steps = 0;
            while (o.HoursUntilWork <= hours && steps < kRsfSteps)
            {
                sRsfUnpaid.SetValue(o, (int)sRsfUnpaid.GetValue(o) + 1);
                o.SetHoursUntilWork();
                steps++;
            }
            return steps;
        }

        static string RsfFreeze(Sim doctor, Medical job, ResortManager desk, Sim child)
        {
            bool on = ShortcutOn("resortfreeze");
            if (!sSwapsByHook.ContainsKey(typeof(RsfHook))) return "the hook is not in; verdict: SETUP";
            List<Sim> group = new List<Sim>();
            group.Add(doctor);
            string line = "";
            bool same = true, stuck = true, ends = true, ended = false;
            for (int days = 1; days <= 4; days += 3)
            {
                // the same stay without a pager call: EA's copy and EA's real booking
                RdbClean(job);
                int copy = RsfCopy(job, days * 24f);
                RdbClean(job);
                if (copy == kRsfSteps) return line + days + " days: no end without a call; verdict: SETUP";  // never the real call then
                desk.CheckInSim(doctor, days, ObjectGuid.InvalidObjectGuid, group);
                int plain = (int)sRsfUnpaid.GetValue(job);
                desk.CheckOutSim(doctor);
                if (plain != copy) same = false;
                line += days + " days: no call " + copy + "/" + plain;
                for (int late = 0; late < 2; late++)
                {
                    RdbClean(job);
                    RsfPage(job, true, late == 1);
                    try
                    {
                        float says = job.HoursUntilWork;
                        if (says != 1 - late) stuck = false;
                        line += late == 0 ? ", in a call " : ", late for it ";
                        if (on)
                        {
                            if (!RsfStuck(job, days * 24f)) { stuck = false; line += "not seen"; continue; }  // never the real call then
                            desk.CheckInSim(doctor, days, ObjectGuid.InvalidObjectGuid, group);
                            int got = (int)sRsfUnpaid.GetValue(job);
                            if (got != copy) ends = false;
                            line += got;
                        }
                        else
                        {
                            bool left = RsfTake(job, days * 24f);  // what the hook asks before EA's loop; counts "would"
                            int steps = RsfCopy(job, days * 24f);
                            bool end = left || steps < kRsfSteps;
                            if (end) ended = true;
                            ends = ended;
                            line += steps + " steps and no end " + !end;
                        }
                    }
                    finally { RsfPage(job, false, false); RdbClean(job); desk.CheckOutSim(doctor); }
                }
                line += "; ";
            }
            return line + "without a call as before " + same + ", the call holds the hours " + stuck + "; verdict: " + (!stuck ? "SETUP" : !same ? "WRONG" : ends ? (on ? "FIXED" : "WRONG") : on ? "WRONG" : "BROKEN");
        }

        public static object ResortFreezeCheck(string what) { return RsfCheck("resortfreeze", what, kRsf, RsfFreeze); }

        // ---- resortdaysback ----

        static string RdbForce(Sim doctor, Medical job, ResortManager desk, Sim child)
        {
            bool on = ShortcutOn("resortdaysback");
            if (!sSwapsByHook.ContainsKey(typeof(RdbTowerHook)) || !sSwapsByHook.ContainsKey(typeof(RdbExtendHook)) || !sSwapsByHook.ContainsKey(typeof(RdbOutHook))) return "a hook is not in; verdict: SETUP";
            if (child == null) return "no school child in the family; verdict: SETUP";
            SimDescription d = doctor.SimDescription, k = child.SimDescription;
            List<Sim> two = new List<Sim>(), one = new List<Sim>();
            two.Add(doctor); two.Add(child); one.Add(doctor);
            ObjectGuid none = ObjectGuid.InvalidObjectGuid;

            // both book 4 days, the grown one leaves first
            desk.CheckInSim(doctor, 4, none, two);
            desk.CheckInSim(child, 4, none, two);
            int work = RdbDays(d, 0), school = RdbDays(k, 1);
            bool noted = RdbNoteAt(RdbStay(desk, d.SimDescriptionId)) >= 0 && RdbNoteAt(RdbStay(desk, k.SimDescriptionId)) >= 0;
            desk.CheckOutSim(doctor);
            int workLeft = RdbDays(d, 0), schoolStays = RdbDays(k, 1);
            bool away = job.HasVacationOrLeave && !job.IsWorkHour(SimClock.CurrentTime()) && workLeft > 0;
            // the child stays 2 days longer: the one who left must not get days again
            desk.ExtendStay(child, 2);
            int longer = RdbDays(d, 0) - workLeft, schoolLonger = RdbDays(k, 1);
            desk.CheckOutSim(child);
            int schoolLeft = RdbDays(k, 1);
            string line = "booked 4 days: off work " + work + ", school " + school + ", noted " + noted + "; left early: work " + workLeft + ", school " + schoolStays + ", still on leave " + away
                + "; the child stays longer: work +" + longer + ", school " + schoolLonger + ", after it " + schoolLeft;

            // 2 days asked for by phone before the booking
            RdbClean(job);
            job.TakeUnpaidTimeOff(2, 72);
            desk.CheckInSim(doctor, 6, none, one);
            int both = RdbDays(d, 0);
            desk.CheckOutSim(doctor);
            int phone = RdbDays(d, 0);
            line += "; 2 by phone, then booked " + both + ", after it " + phone;

            // one day used up, then 2 days longer
            RdbClean(job);
            desk.CheckInSim(doctor, 4, none, one);
            sRsfUnpaid.SetValue(job, RdbDays(d, 0) - 1);
            desk.ExtendStay(doctor, 2);
            int used = RdbDays(d, 0);
            desk.CheckOutSim(doctor);
            int usedLeft = RdbDays(d, 0);
            line += "; one used and extended " + used + ", after it " + usedLeft;

            // the days are gone by a paid leave, then the player asks for 2 by phone during the stay
            RdbClean(job);
            desk.CheckInSim(doctor, 4, none, one);
            job.TakePaidTimeOff(1);
            job.TakeUnpaidTimeOff(2, 73);
            desk.CheckOutSim(doctor);
            int asked = RdbDays(d, 0);
            line += "; 2 by phone in the stay, after it " + asked;

            // a guest of two resorts: the second one is the home lot's own manager for this moment, so that it is found like a real one
            Lot home = doctor.LotHome;
            ResortManager wasHere = home.ResortManager, second = new ResortManager(home);
            int twice, first, last;
            RdbClean(job);
            home.ResortManager = second;
            try
            {
                desk.CheckInSim(doctor, 4, none, one);
                second.CheckInSim(doctor, 5, none, one);
                twice = RdbDays(d, 0);
                desk.CheckOutSim(doctor);
                first = RdbDays(d, 0);
                second.CheckOutSim(doctor);
                last = RdbDays(d, 0);
            }
            finally { home.ResortManager = wasHere; }
            line += "; guest of two resorts " + twice + ", left the first " + first + ", left both " + last;

            bool real = twice > 0 && work > 0 && school > 0 && schoolStays == school && both > 2 && used > 0;
            bool good = noted && workLeft == 0 && longer == 0 && schoolLeft == 0 && phone == 2 && usedLeft == 0 && asked == 2 && first == twice && last == 0;
            bool bad = !noted && workLeft == work && away && schoolLeft == schoolLonger && schoolLeft > 0 && phone == both && usedLeft == used && asked == 2 && first == twice && last == twice;
            return line + "; verdict: " + (!real ? "SETUP" : good ? (on ? "FIXED" : "WRONG") : bad && !on ? "BROKEN" : "WRONG");
        }

        public static object ResortDaysBackCheck(string what) { return RsfCheck("resortdaysback", what, kRdb, RdbForce); }
    }
}

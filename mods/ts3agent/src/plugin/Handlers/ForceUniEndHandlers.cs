using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12307, one agent step per switch: op setup | trigger | read | undo {all?: true}.
    // A test Sim of our own joins the active household and is used with the switch off and on; undo {all: true} takes him out again.
    // His term is EA's own enrolment, made in the home world. The hour, the day of the exams and the kind of aid are set for the one
    // call and put back at once, and so is the household's money.
    public static partial class Handlers
    {
        static void RegisterForceUniEnd()
        {
            Dispatcher.Register("examcheatfreeze_force", delegate (Args a) { return FueRun(a, 0); });
            Dispatcher.Register("termdonefee_force", delegate (Args a) { return FueRun(a, 1); });
            Dispatcher.Register("dropoutfail_force", FueVanRun);
        }

        static readonly string[] kFueSwitch = { "examcheatfreeze", "termdonefee" };
        static readonly int[] kFueWould = { 116603, 116606 };
        const BindingFlags kFueAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kFueFirst = "Student", kFueLast = "Endtest";
        static int[] sFueBase;
        static Sim sFueSim;
        static bool sFueBug;
        static string sFueWhat, sFueOdd;  // sFueOdd: the scene or a control case is not as EA makes it, so no verdict

        static FieldInfo FueField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFueAll);
            if (f == null) throw new McpException("EA's field not found: " + t.Name + "." + name);
            return f;
        }

        static void FueSetup()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("setup: University Life is not installed");
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no active household with a home");
            sFueSim = null;
            foreach (SimDescription x in h.AllSimDescriptions) if (x.FirstName == kFueFirst && x.LastName == kFueLast) sFueSim = x.CreatedSim;
            if (sFueSim != null) return;
            int humans = 0;
            foreach (SimDescription x in h.AllSimDescriptions) if (x.IsHuman) humans++;
            if (humans > 7) throw new McpException("setup: the household has no room for a test Sim");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no test Sim");
            d.FirstName = kFueFirst;
            d.LastName = kFueLast;
            h.Add(d);
            Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
            sFueSim = d.Instantiate(pos);
            if (sFueSim == null) throw new McpException("setup: the test Sim got no body");
            if (GlobalFunctions.FindGoodLocationNearby(sFueSim, ref pos, ref fwd)) { sFueSim.SetPosition(pos); sFueSim.SetForward(fwd); }
        }

        // EA's enrolment, one course a day.
        static AcademicCareer FueEnrol()
        {
            if (sFueSim.OccupationAsAcademicCareer == null) AcademicCareer.EnrollSimInAcademicCareer(sFueSim.SimDescription, AcademicDegreeNames.Business, 1u);
            AcademicCareer c = sFueSim.OccupationAsAcademicCareer;
            if (c == null) throw new McpException("the game did not enrol the test Sim");
            return c;
        }

        static void FueUndo(bool all)
        {
            sFueBase = null; sFueWhat = null; sFueOdd = null; sFueBug = false;
            Sim s = sFueSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.OccupationAsAcademicCareer != null) s.OccupationAsAcademicCareer.LeaveJob(false, Career.LeaveJobReason.kNone);
                s.SimDescription.IsDroppingOut = false;
            }
            if (!all) return;
            sFueSim = null;
            Household h = Household.ActiveHousehold;
            if (h == null) return;
            foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
            {
                if (d.FirstName != kFueFirst || d.LastName != kFueLast) continue;
                h.Remove(d);
                d.Dispose();
            }
        }

        static object FueRun(Args a, int part)
        {
            RequireLive();
            string sw = kFueSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FueUndo(a.Bool("all", false)); r["undone"] = true; return r; }
            if (op == "setup") { FueUndo(false); FueSetup(); r["setup"] = sw; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116611) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFueSim == null || sFueSim.HasBeenDestroyed) throw new McpException(sw + "_force: run op setup first");
                sFueBase = null; sFueOdd = null; sFueBug = false; sFueWhat = null;
                int[] was = (int[])c.Clone();
                if (part == 0) FueExam(); else FueFee();
                sFueBase = was;  // last: a trigger that threw leaves nothing to read
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFueBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFueWould[part], would = c[w] - sFueBase[w], fixd = c[w + 1] - sFueBase[w + 1], err = c[w + 2] - sFueBase[w + 2];
            string verdict = err > 0 || sFueOdd != null ? "NOBUG" : would == 1 && fixd == 0 && sFueBug ? "BROKEN" : fixd == 1 && would == 0 && !sFueBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFueWhat + (sFueOdd != null ? "; not as expected: " + sFueOdd : "")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- examcheatfreeze: today is the day of the exams, the exam began a quarter of an hour ago and ends now, as after a caught cheat.
        // Controls: with another exam ahead today, and on a day without exams, the grade must go on changing.

        static void FueExam()
        {
            AcademicCareer c = FueEnrol();
            Motive m = sFueSim.Motives.GetMotive(CommodityKind.AcademicPerformance);
            if (m == null) throw new McpException("the test Sim has no academic performance");
            JobCreationSpec one = new JobCreationSpec(c, JobId.AcademicsGenericRabbitHoleCourse), two = new JobCreationSpec(c, JobId.AcademicsGenericRabbitHoleCourse);
            JobStaticData data = one.JobStaticData;
            if (data == null || data.HoursAvailable < 1) throw new McpException("no data for EA's course");
            FieldInfo day = FueField(typeof(AcademicCourse), "kTestDay"), plan = FueField(typeof(AcademicCareer), "mCourseSchedule"), days = FueField(typeof(JobStaticData), "DaysAvailable");
            object dayWas = day.GetValue(null), planWas = plan.GetValue(c), daysWas = days.GetValue(data);
            DaysOfTheWeek today = SimClock.CurrentDayOfWeek;
            bool last, more, plain;
            try
            {
                days.SetValue(data, data.DaysAvailable | today);
                day.SetValue(null, today);
                plan.SetValue(c, FuePlan(c, one, null));
                last = FueEnds(c, m, one);
                plan.SetValue(c, FuePlan(c, one, two));
                more = FueEnds(c, m, one);
                day.SetValue(null, SimClock.DayBefore(today));
                plan.SetValue(c, FuePlan(c, one, null));
                plain = FueEnds(c, m, one);
            }
            finally
            {
                day.SetValue(null, dayWas);
                plan.SetValue(c, planWas);
                days.SetValue(data, daysWas);
            }
            sFueBug = last;
            sFueWhat = "last exam ended early, the grade still falls " + last + "; with another exam today " + more + "; on a day without exams " + plain;
            if (!more || !plain) sFueOdd = "a control case froze the grade";
        }

        static List<AcademicCareer.CourseCreationSpec> FuePlan(AcademicCareer c, JobCreationSpec one, JobCreationSpec two)
        {
            List<AcademicCareer.CourseCreationSpec> all = new List<AcademicCareer.CourseCreationSpec>();
            foreach (JobCreationSpec s in new JobCreationSpec[] { one, two })
            {
                if (s == null) continue;
                AcademicCareer.CourseCreationSpec x = new AcademicCareer.CourseCreationSpec(c);
                x.mJobCreationSpec = s;
                x.mCourseStartTime = SimClock.HoursPassedOfDay + (s == one ? -0.25f : 1f);
                all.Add(x);
            }
            return all;
        }

        // The call EA makes when a course ends. Does the grade still change afterwards?
        static bool FueEnds(AcademicCareer c, Motive m, JobCreationSpec spec)
        {
            m.RestoreDecay();  // as at the start of each course
            c.RemoveJob(new AcademicCourse(spec), false);
            return m.HasDecay;
        }

        // ---- termdonefee: a Sim with a full scholarship and no term leaves university. Control: in a running term EA takes the money back.

        static void FueFee()
        {
            if (Household.ActiveHousehold.FamilyFunds < 1) throw new McpException("the household has no money that could be taken");
            FueEnrol();
            bool mark;
            int inTerm = FueLeaves(out mark);
            if (sFueSim.OccupationAsAcademicCareer != null) throw new McpException("the test Sim's term did not end");
            int after = FueLeaves(out mark);
            sFueBug = after > 0;
            sFueWhat = "scholarship taken back after the term " + after + ", in a running term " + inTerm + ", marked as leaving " + mark;
            if (inTerm <= 0) sFueOdd = "nothing was taken in a running term";
            else if (!mark) sFueOdd = "the Sim is not marked as leaving";
        }

        static int FueLeaves(out bool mark)
        {
            AcademicDegreeManager m = sFueSim.DegreeManager;
            Household h = sFueSim.Household;
            FieldInfo aid = FueField(typeof(AcademicDegreeManager), "mFinacialAidType");
            object aidWas = aid.GetValue(m);
            int funds = h.FamilyFunds;
            try
            {
                m.IsDroppingOut = false;
                aid.SetValue(m, FinancialAidtype.FullScholarship);
                AcademicDegreeManager.DropOut(sFueSim);
                mark = m.IsDroppingOut;
                return funds - h.FamilyFunds;
            }
            finally
            {
                h.SetFamilyFunds(funds);
                aid.SetValue(m, aidWas);
                m.IsDroppingOut = false;
            }
        }
    }
}

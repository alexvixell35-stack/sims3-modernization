using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // datecallhours_force (repro datecallhours-force, docs/3011): EA's attraction date call alarm on a work day is
    // FinishTime + [1, 3] h with no clamp, so a work day ending at 23:00 gives 24-26 h (after midnight of the next day).
    //   {op: "setup"}   S = the selected Sim; if S has no career, S joins the first career with a workplace in this world
    //                   (EA's AcquireOccupation). S's current career level is made to run 15:00 + 8 h (ends 23:00), every
    //                   day (test only: the level's StartTime / DayLength / DaysToWork, restored by undo). P = an NPC
    //                   human, teen or older; their relationship is made if there is none.
    //   {op: "trigger"} builds EA's AttractionNPCBehaviorController for that relationship (its constructor calls
    //                   SetDateAlarm once; the controller is not attached to the relationship) and reads the date alarm's
    //                   hour counted from tomorrow's start, as EA counts it.
    //   {op: "read"}    "datecallhours force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    //                   BROKEN = the hour is past PhoneService's window (would up); FIXED = inside it (fixed up).
    //   {op: "undo"}    removes the controller's three alarms and puts the career level's hours back.
    public static partial class Handlers
    {
        static void RegisterForceDateCallHours() { Dispatcher.Register("datecallhours_force", ForceDateCallHours); }

        const int kDcfWould = 31690, kDcfFixed = 31691, kDcfErr = 31692;
        const BindingFlags kDcfAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Sim sDcfS;
        static SimDescription sDcfP;
        static Relationship sDcfRel;
        static CareerLevel sDcfLevel;
        static object[] sDcfSaved;
        static AttractionNPCBehaviorController sDcfCtl;
        static int[] sDcfBase, sDcfAfter;
        static float sDcfHour = -1f;
        static readonly string[] kDcfFields = { "StartTime", "DayLength", "DowntownStartTime", "DowntownDayLength", "DaysToWork" };

        static int[] DcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDateCallHours(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = DcfUndo(); return r; }
            if (op == "setup")
            {
                DcfUndo();
                sDcfS = PlumbBob.SelectedActor;
                if (sDcfS == null || sDcfS.SimDescription == null || !sDcfS.SimDescription.TeenOrAbove) throw new McpException("datecallhours_force: needs a selected teen or older Sim");
                Career job = sDcfS.Occupation as Career;
                if (job == null && sDcfS.Occupation == null)
                {
                    foreach (Occupation o in CareerManager.OccupationList)
                    {
                        Career c = o as Career;
                        if (c == null) continue;
                        CareerLocation loc = Career.FindClosestCareerLocation(sDcfS, c.Guid);
                        if (loc == null) continue;
                        AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                        p.CharacterImportRequest = false;
                        if (sDcfS.AcquireOccupation(p)) break;
                    }
                    job = sDcfS.Occupation as Career;
                }
                if (job == null || job.CurLevel == null) throw new McpException("datecallhours_force: the selected Sim has no career with a level (and could not join one)");
                sDcfLevel = job.CurLevel;
                sDcfSaved = new object[kDcfFields.Length];
                for (int i = 0; i < kDcfFields.Length; i++)
                {
                    FieldInfo f = typeof(CareerLevel).GetField(kDcfFields[i], kDcfAll);
                    if (f == null) throw new McpException("datecallhours_force: CareerLevel." + kDcfFields[i] + " not found");
                    sDcfSaved[i] = f.GetValue(sDcfLevel);
                }
                DcfSetLevel(new object[] { 15f, 8f, 15f, 8f, DaysOfTheWeek.All });
                if (!job.IsFollowingDayInTheWorkDayList(SimClock.CurrentDayOfWeek) || Math.Abs(job.FinishTime - 23f) > 0.01f) { DcfUndo(); throw new McpException("datecallhours_force: the career level did not take the test hours"); }
                sDcfP = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && !s.IsSelectable && s.Household != sDcfS.Household) { sDcfP = s.SimDescription; break; }
                if (sDcfP == null) { DcfUndo(); throw new McpException("datecallhours_force: no NPC human in the world"); }
                sDcfRel = Relationship.Get(sDcfS.SimDescription, sDcfP, true);
                if (sDcfRel == null || sDcfRel.GetASelectableSimIfAny() != sDcfS) { DcfUndo(); throw new McpException("datecallhours_force: no relationship with the selected Sim as its selectable side"); }
                sDcfBase = (int[])DcfCounters().Clone(); sDcfAfter = null; sDcfHour = -1f;
                r["sim"] = sDcfS.FullName; r["career"] = job.CareerName; r["finish"] = job.FinishTime; r["npc"] = sDcfP.FullName;
                return r;
            }
            if (sDcfRel == null || sDcfLevel == null) throw new McpException("datecallhours_force: run op setup first");
            if (op == "trigger")
            {
                DcfRemoveAlarms();
                sDcfBase = (int[])DcfCounters().Clone();
                sDcfCtl = new AttractionNPCBehaviorController(sDcfRel);  // EA's constructor: SetDateAlarm, gift and letter alarms
                sDcfAfter = (int[])DcfCounters().Clone();
                FieldInfo hf = typeof(AttractionNPCBehaviorController).GetField("mDateAlarmHandle", kDcfAll);
                AlarmHandle h = (AlarmHandle)hf.GetValue(sDcfCtl);
                DaysOfTheWeek tomorrow = SimClock.DayAfter(SimClock.CurrentDayOfWeek);
                sDcfHour = h == AlarmHandle.kInvalidHandle ? -1f
                    : AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours) - SimClock.ConvertFromTicks(SimClock.GetTicksToNext(tomorrow), TimeUnit.Hours);
                r["hour_from_tomorrow"] = sDcfHour;
                return r;
            }
            if (op != "read") throw new McpException("datecallhours_force: op setup|trigger|read|undo");
            if (sDcfAfter == null) throw new McpException("datecallhours_force: run op trigger before read");
            int would = sDcfAfter[kDcfWould] - sDcfBase[kDcfWould], fix = sDcfAfter[kDcfFixed] - sDcfBase[kDcfFixed], err = sDcfAfter[kDcfErr] - sDcfBase[kDcfErr];
            float early = PhoneService.HourItsTooEarlyToCall, late = PhoneService.HourItsTooLateToCall;
            bool inside = sDcfHour >= early - 0.02f && sDcfHour <= late + 0.02f;
            bool? on = ModOn("datecallhours");
            string verdict = err > 0 || sDcfHour < 0f ? "NOBUG" : would > 0 && fix == 0 && !inside ? "BROKEN" : fix > 0 && would == 0 && inside ? "FIXED" : "NOBUG";
            r["line"] = "datecallhours force (switch " + (on == true ? "on" : "off") + "): " + sDcfS.FullName + "'s work day ends at 23:00 tomorrow; date call alarm at "
                + sDcfHour.ToString("0.00") + " h from tomorrow's start (calling window " + early + "-" + late + ", inside " + inside + "); would " + would
                + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_31690"] = would; r["fixed_31691"] = fix; r["errors_31692"] = err;
            return r;
        }

        static void DcfSetLevel(object[] v)
        {
            for (int i = 0; i < kDcfFields.Length; i++) typeof(CareerLevel).GetField(kDcfFields[i], kDcfAll).SetValue(sDcfLevel, v[i]);
        }

        static void DcfRemoveAlarms()
        {
            if (sDcfCtl == null) return;
            foreach (string m in new string[] { "RemoveDateAlarm", "RemoveGiftAlarm", "RemoveLoveLetterAlarm" })
            {
                try { MethodInfo mi = typeof(AttractionNPCBehaviorController).GetMethod(m, kDcfAll, null, Type.EmptyTypes, null); if (mi != null) mi.Invoke(sDcfCtl, null); }
                catch (Exception) { }
            }
            sDcfCtl = null;  // never attached to the relationship (Dispose would clear the relationship's own controller)
        }

        static bool DcfUndo()
        {
            bool had = sDcfLevel != null;
            DcfRemoveAlarms();
            try { if (sDcfLevel != null && sDcfSaved != null) DcfSetLevel(sDcfSaved); } catch (Exception) { }
            sDcfLevel = null; sDcfSaved = null; sDcfRel = null; sDcfAfter = null;
            return had;
        }
    }
}

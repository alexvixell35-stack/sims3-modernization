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

        const int kDcfqWould = 31690, kDcfqFixed = 31691, kDcfqErr = 31692;
        const BindingFlags kDcfqAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Sim sDcfqS;
        static SimDescription sDcfqP;
        static Relationship sDcfqRel;
        static CareerLevel sDcfqLevel;
        static object[] sDcfqSaved;
        static AttractionNPCBehaviorController sDcfqCtl;
        static int[] sDcfqBase, sDcfqAfter;
        static float sDcfqHour = -1f;
        static readonly string[] kDcfqFields = { "StartTime", "DayLength", "DowntownStartTime", "DowntownDayLength", "DaysToWork" };

        static int[] DcfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDcfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDateCallHours(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = DcfqUndo(); return r; }
            if (op == "setup")
            {
                DcfqUndo();
                sDcfqS = PlumbBob.SelectedActor;
                if (sDcfqS == null || sDcfqS.SimDescription == null || !sDcfqS.SimDescription.TeenOrAbove) throw new McpException("datecallhours_force: needs a selected teen or older Sim");
                Career job = sDcfqS.Occupation as Career;
                if (job == null && sDcfqS.Occupation == null)
                {
                    foreach (Occupation o in CareerManager.OccupationList)
                    {
                        Career c = o as Career;
                        if (c == null) continue;
                        CareerLocation loc = Career.FindClosestCareerLocation(sDcfqS, c.Guid);
                        if (loc == null) continue;
                        AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                        p.CharacterImportRequest = false;
                        if (sDcfqS.AcquireOccupation(p)) break;
                    }
                    job = sDcfqS.Occupation as Career;
                }
                if (job == null || job.CurLevel == null) throw new McpException("datecallhours_force: the selected Sim has no career with a level (and could not join one)");
                sDcfqLevel = job.CurLevel;
                sDcfqSaved = new object[kDcfqFields.Length];
                for (int i = 0; i < kDcfqFields.Length; i++)
                {
                    FieldInfo f = typeof(CareerLevel).GetField(kDcfqFields[i], kDcfqAll);
                    if (f == null) throw new McpException("datecallhours_force: CareerLevel." + kDcfqFields[i] + " not found");
                    sDcfqSaved[i] = f.GetValue(sDcfqLevel);
                }
                DcfqSetLevel(new object[] { 15f, 8f, 15f, 8f, DaysOfTheWeek.All });
                if (!job.IsFollowingDayInTheWorkDayList(SimClock.CurrentDayOfWeek) || Math.Abs(job.FinishTime - 23f) > 0.01f) { DcfqUndo(); throw new McpException("datecallhours_force: the career level did not take the test hours"); }
                sDcfqP = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && !s.IsSelectable && s.Household != sDcfqS.Household) { sDcfqP = s.SimDescription; break; }
                if (sDcfqP == null) { DcfqUndo(); throw new McpException("datecallhours_force: no NPC human in the world"); }
                sDcfqRel = Relationship.Get(sDcfqS.SimDescription, sDcfqP, true);
                if (sDcfqRel == null || sDcfqRel.GetASelectableSimIfAny() != sDcfqS) { DcfqUndo(); throw new McpException("datecallhours_force: no relationship with the selected Sim as its selectable side"); }
                sDcfqBase = (int[])DcfqCounters().Clone(); sDcfqAfter = null; sDcfqHour = -1f;
                r["sim"] = sDcfqS.FullName; r["career"] = job.CareerName; r["finish"] = job.FinishTime; r["npc"] = sDcfqP.FullName;
                return r;
            }
            if (sDcfqRel == null || sDcfqLevel == null) throw new McpException("datecallhours_force: run op setup first");
            if (op == "trigger")
            {
                DcfqRemoveAlarms();
                sDcfqBase = (int[])DcfqCounters().Clone();
                sDcfqCtl = new AttractionNPCBehaviorController(sDcfqRel);  // EA's constructor: SetDateAlarm, gift and letter alarms
                sDcfqAfter = (int[])DcfqCounters().Clone();
                FieldInfo hf = typeof(AttractionNPCBehaviorController).GetField("mDateAlarmHandle", kDcfqAll);
                AlarmHandle h = (AlarmHandle)hf.GetValue(sDcfqCtl);
                DaysOfTheWeek tomorrow = SimClock.DayAfter(SimClock.CurrentDayOfWeek);
                sDcfqHour = h == AlarmHandle.kInvalidHandle ? -1f
                    : AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours) - SimClock.ConvertFromTicks(SimClock.GetTicksToNext(tomorrow), TimeUnit.Hours);
                r["hour_from_tomorrow"] = sDcfqHour;
                return r;
            }
            if (op != "read") throw new McpException("datecallhours_force: op setup|trigger|read|undo");
            if (sDcfqAfter == null) throw new McpException("datecallhours_force: run op trigger before read");
            int would = sDcfqAfter[kDcfqWould] - sDcfqBase[kDcfqWould], fix = sDcfqAfter[kDcfqFixed] - sDcfqBase[kDcfqFixed], err = sDcfqAfter[kDcfqErr] - sDcfqBase[kDcfqErr];
            float early = PhoneService.HourItsTooEarlyToCall, late = PhoneService.HourItsTooLateToCall;
            bool inside = sDcfqHour >= early - 0.02f && sDcfqHour <= late + 0.02f;
            bool? on = ModOn("datecallhours");
            string verdict = err > 0 || sDcfqHour < 0f ? "NOBUG" : would > 0 && fix == 0 && !inside ? "BROKEN" : fix > 0 && would == 0 && inside ? "FIXED" : "NOBUG";
            r["line"] = "datecallhours force (switch " + (on == true ? "on" : "off") + "): " + sDcfqS.FullName + "'s work day ends at 23:00 tomorrow; date call alarm at "
                + sDcfqHour.ToString("0.00") + " h from tomorrow's start (calling window " + early + "-" + late + ", inside " + inside + "); would " + would
                + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_31690"] = would; r["fixed_31691"] = fix; r["errors_31692"] = err;
            return r;
        }

        static void DcfqSetLevel(object[] v)
        {
            for (int i = 0; i < kDcfqFields.Length; i++) typeof(CareerLevel).GetField(kDcfqFields[i], kDcfqAll).SetValue(sDcfqLevel, v[i]);
        }

        static void DcfqRemoveAlarms()
        {
            if (sDcfqCtl == null) return;
            foreach (string m in new string[] { "RemoveDateAlarm", "RemoveGiftAlarm", "RemoveLoveLetterAlarm" })
            {
                try { MethodInfo mi = typeof(AttractionNPCBehaviorController).GetMethod(m, kDcfqAll, null, Type.EmptyTypes, null); if (mi != null) mi.Invoke(sDcfqCtl, null); }
                catch (Exception) { }
            }
            sDcfqCtl = null;  // never attached to the relationship (Dispose would clear the relationship's own controller)
        }

        static bool DcfqUndo()
        {
            bool had = sDcfqLevel != null;
            DcfqRemoveAlarms();
            try { if (sDcfqLevel != null && sDcfqSaved != null) DcfqSetLevel(sDcfqSaved); } catch (Exception) { }
            sDcfqLevel = null; sDcfqSaved = null; sDcfqRel = null; sDcfqAfter = null;
            return had;
        }
    }
}

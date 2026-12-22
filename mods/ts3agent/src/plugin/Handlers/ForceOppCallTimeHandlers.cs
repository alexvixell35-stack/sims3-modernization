using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // oppcalltime_force (repro oppcalltime-force, docs/3505): EA's household opportunity call alarm drops the minutes past the
    // current hour, so the call rings up to 59 sim-minutes after the drawn time.
    //   {op: "setup"}   the active Sim (young adult or older); if the clock is less than 20 minutes past the hour it is
    //                   moved 30 minutes on, so the drift shows
    //   {op: "trigger"} EA's private Sim.ScheduleOpportunityCall(1, Hours24, HourItsTooLateToCall * 60 - 1), the exact call the
    //                   public overload makes for a draw of the latest allowed minute one day ahead
    //   {op: "read"}    line "oppcalltime force (switch off|on): late <min> (alarm <min>, drawn <min>); would .., fixed ..,
    //                   errors ..; verdict: BROKEN|FIXED|NOBUG". late = alarm minutes left - the minutes to the drawn time.
    //                   BROKEN = late >= 19, would up; FIXED = |late| < 1, fixed up.
    //   {op: "undo"}    EA's public ScheduleOpportunityCall() draws a new call for the Sim (what EA does after every call).
    public static partial class Handlers
    {
        delegate void OctScheduleFn(int numDays, int currentHour, float hourToCallInMinutes);
        static void RegisterForceOppCallTime() { Dispatcher.Register("oppcalltime_force", ForceOppCallTime); }

        const int kOctW = 34640, kOctF = 34641, kOctE = 34642;
        static Sim sOctSim;
        static float sOctLeft, sOctWant;
        static bool sOctTrig;
        static int[] sOctBase;

        static int[] OctCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOctE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOppCallTime(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOctSim != null; OctUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                OctUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SimDescription == null || !sim.SimDescription.YoungAdultOrAbove || sim.OpportunityManager == null)
                    throw new McpException("oppcalltime_force: the active Sim must be a young adult or older");
                float pastHour = (SimClock.HoursPassedOfDay - SimClock.Hours24) * 60f;
                if (pastHour < 20f) SimClock.TicksAdvanced += SimClock.ConvertToTicks(30f, TimeUnit.Minutes);
                sOctSim = sim; sOctTrig = false; sOctBase = (int[])OctCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["minutes_past_hour"] = (SimClock.HoursPassedOfDay - SimClock.Hours24) * 60f;
                return r;
            }
            if (sOctSim == null) throw new McpException("oppcalltime_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Sim).GetMethod("ScheduleOpportunityCall", BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(int), typeof(int), typeof(float) }, null);
                if (m == null) throw new McpException("oppcalltime_force: Sim.ScheduleOpportunityCall(int, int, float) not found");
                float drawn = PhoneService.HourItsTooLateToCall * 60f - 1f;
                sOctWant = drawn - SimClock.HoursPassedOfDay * 60f + 1440f;
                ((OctScheduleFn)Delegate.CreateDelegate(typeof(OctScheduleFn), sOctSim, m))(1, SimClock.Hours24, drawn);  // bind-ok: EA's concrete private overload (hooked: Invoke threw TargetException, 12-22 load)
                sOctLeft = AlarmManager.Global.GetTimeLeft(sOctSim.OpportunitiesAlarmHandle, TimeUnit.Minutes);
                sOctTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["alarm_minutes"] = sOctLeft; t["want_minutes"] = sOctWant;
                return t;
            }
            if (op != "read") throw new McpException("oppcalltime_force: op setup|trigger|read|undo");
            if (!sOctTrig) throw new McpException("oppcalltime_force: run op trigger before read");
            int[] k = OctCounters();
            int w = k[kOctW] - sOctBase[kOctW], f = k[kOctF] - sOctBase[kOctF], e = k[kOctE] - sOctBase[kOctE];
            float late = sOctLeft - sOctWant;
            bool? on = ModOn("oppcalltime");
            string verdict = e > 0 ? "NOBUG" : late >= 19f && w >= 1 && f == 0 ? "BROKEN" : Math.Abs(late) < 1f && f >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppcalltime force (switch " + (on == true ? "on" : "off") + "): late " + Math.Round(late) + " (alarm " + Math.Round(sOctLeft) + ", drawn " + Math.Round(sOctWant)
                + "); would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            res["would_34640"] = w; res["fixed_34641"] = f; res["errors_34642"] = e;
            return res;
        }

        static void OctUndo()
        {
            try { if (sOctSim != null && sOctTrig && !sOctSim.HasBeenDestroyed) sOctSim.ScheduleOpportunityCall(); }
            finally { sOctSim = null; sOctTrig = false; sOctBase = null; }
        }
    }
}

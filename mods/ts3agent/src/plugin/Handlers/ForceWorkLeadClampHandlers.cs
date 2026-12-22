using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // workleadclamp_force (repro workleadclamp-force, docs/2815): a trip history above EA's show-up-early window sets the
    // go-to-work push before the window, so EA's own WorkInRabbitHole Test fails at insert and the Sim is never sent.
    //   {op: "setup"}   picks an NPC (not in the active household) with a rabbit-hole Career (not school): day shift, start hour >= 3,
    //                   a work location, in the world, not at work; one not used by an earlier arm. Saves its trip history.
    //   {op: "trigger"} moves the clock forward by whole hours (SimClock.AddOneHour) to a work day where the start is 2-3 h away,
    //                   sets EA's trip history (Career.mHoursToReachWork) to {3,3,3,3,3}, refreshes EA's HoursUntilWork and calls
    //                   EA's own Occupation.CreateGoToWorkHandle. Off: lead 3 h -> push now, 2-3 h before the start -> Test fails.
    //                   On: lead 1 h 55 min -> push inside the window. Counters are taken right before.
    //   {op: "read"}    polls (run it under until): "done": true once the watch window (the on arm's push time + 15 sim-minutes,
    //                   the same for both arms) has passed; line "workleadclamp force (switch off|on): ...; verdict:
    //                   BROKEN|FIXED|NOBUG" + counter deltas. BROKEN = no work interaction seen + would up; FIXED = work seen + fixed up.
    //   {op: "undo"}    puts the saved trip history back.
    public static partial class Handlers
    {
        static void RegisterForceWorkLeadClamp() { Dispatcher.Register("workleadclamp_force", ForceWorkLeadClamp); }

        static Career sWlcCareer;
        static Sim sWlcSim;
        static float[] sWlcSaved;
        static readonly List<ulong> sWlcUsed = new List<ulong>();
        static int[] sWlcBase;
        static DateAndTime sWlcUntil;
        static bool sWlcSeen, sWlcArmed;
        static float sWlcHoursUntil;
        static int sWlcSteps;
        const int kWlcFWould = 30250, kWlcFFixed = 30251, kWlcFErr = 30252;

        static int[] WlcCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWlcFErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo WlcHistField()
        {
            FieldInfo f = typeof(Career).GetField("mHoursToReachWork", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("workleadclamp_force: Career.mHoursToReachWork not found");
            return f;
        }

        static bool WlcWorkInQueue(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null
                && (s.CurrentInteraction is WorkInRabbitHole || s.InteractionQueue.HasInteractionOfType(typeof(WorkInRabbitHole)));
        }

        static object ForceWorkLeadClamp(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                bool had = sWlcCareer != null && sWlcSaved != null;
                if (had) WlcHistField().SetValue(sWlcCareer, sWlcSaved.Clone());
                sWlcSaved = null; sWlcArmed = false;
                Dictionary<string, object> u = Util.Obj(); u["history_restored"] = had; return u;
            }
            if (op == "setup")
            {
                sWlcCareer = null; sWlcSim = null; sWlcArmed = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || sWlcUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    Career c = s.Occupation as Career;
                    if (c == null || c is School || c.CareerLoc == null || c.CurLevel == null || c.IsAtWork) continue;
                    if (c.DayLength <= 0f || c.StartTime < 3f || c.FinishTime <= c.StartTime || c.DaysOfWeekToWork == DaysOfTheWeek.None) continue;
                    if (c.NumHoursEarlyCanShowUpForWork <= 0.5f) continue;
                    sWlcCareer = c; sWlcSim = s; break;
                }
                if (sWlcCareer == null) throw new McpException("workleadclamp_force: no unused NPC with a day-shift rabbit-hole career in the world");
                sWlcUsed.Add(sWlcSim.SimDescription.SimDescriptionId);
                float[] h = WlcHistField().GetValue(sWlcCareer) as float[];
                sWlcSaved = h == null ? null : (float[])h.Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sWlcSim.FullName; r["career"] = sWlcCareer.GetType().Name; r["start"] = sWlcCareer.StartTime;
                r["early_window_h"] = sWlcCareer.NumHoursEarlyCanShowUpForWork;
                return r;
            }
            if (sWlcCareer == null || sWlcSim == null) throw new McpException("workleadclamp_force: run op setup first");
            if (op == "trigger")
            {
                float start = sWlcCareer.StartTime;
                sWlcSteps = 0;
                while (sWlcSteps < 24 * 8)
                {
                    float hu = SimClock.HoursUntil(start);
                    if ((sWlcCareer.DaysOfWeekToWork & SimClock.CurrentDayOfWeek) != 0 && hu > 2.02f && hu <= 3f) break;
                    SimClock.AddOneHour(); sWlcSteps++;
                }
                sWlcHoursUntil = SimClock.HoursUntil(start);
                if (sWlcHoursUntil <= 2.02f || sWlcHoursUntil > 3f) throw new McpException("workleadclamp_force: no work day with the start 2-3 h ahead within 8 days");
                WlcHistField().SetValue(sWlcCareer, new float[] { 3f, 3f, 3f, 3f, 3f });
                sWlcCareer.SetHoursUntilWork();
                MethodInfo create = typeof(Occupation).GetMethod("CreateGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (create == null) throw new McpException("workleadclamp_force: Occupation.CreateGoToWorkHandle not found");
                sWlcBase = (int[])WlcCounters().Clone();
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWlcCareer, create))();  // bind-ok: concrete; hooked, so Invoke would throw
                float onLead = sWlcCareer.NumHoursEarlyCanShowUpForWork - 5f / 60f;
                sWlcUntil = SimClock.CurrentTime();
                sWlcUntil.Ticks += SimClock.ConvertToTicks(Math.Max(0f, sWlcHoursUntil - onLead) + 0.25f, TimeUnit.Hours);
                sWlcSeen = WlcWorkInQueue(sWlcSim);
                sWlcArmed = true;
                Dictionary<string, object> t = Util.Obj();
                t["hours_until_start"] = sWlcHoursUntil; t["clock_hours_added"] = sWlcSteps; t["work_queued_at_once"] = sWlcSeen;
                return t;
            }
            if (op != "read") throw new McpException("workleadclamp_force: op setup|trigger|read|undo");
            if (!sWlcArmed) throw new McpException("workleadclamp_force: run op trigger before read");
            if (WlcWorkInQueue(sWlcSim) || sWlcCareer.IsAtWork) sWlcSeen = true;
            bool done = SimClock.CurrentTime().Ticks >= sWlcUntil.Ticks;
            int[] now = WlcCounters();
            int would = now[kWlcFWould] - sWlcBase[kWlcFWould], fix = now[kWlcFFixed] - sWlcBase[kWlcFFixed], err = now[kWlcFErr] - sWlcBase[kWlcFErr];
            bool? on = ModOn("workleadclamp");
            string verdict = !done ? "WAIT" : err > 0 ? "NOBUG" : !sWlcSeen && would > 0 && fix == 0 ? "BROKEN" : sWlcSeen && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["done"] = done;
            res["line"] = "workleadclamp force (switch " + (on == true ? "on" : "off") + "): " + sWlcSim.FullName + " (" + sWlcCareer.GetType().Name
                + "), start in " + sWlcHoursUntil.ToString("0.00") + " h with a 3 h trip history: work interaction seen " + sWlcSeen
                + "; leads kept " + would + ", capped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30250"] = would; res["fixed_30251"] = fix; res["errors_30252"] = err; res["work_seen"] = sWlcSeen;
            return res;
        }
    }
}

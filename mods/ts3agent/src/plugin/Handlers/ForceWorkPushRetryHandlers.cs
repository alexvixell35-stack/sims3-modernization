using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // workpushretry_force (repro workpushretry-force, docs/2816): EA queues a Sim's work interaction once
    // (Career.RegularWorkDayGoToWorkHandle, from the alarm Occupation.CreateGoToWorkHandle adds); when that entry is lost nothing asks again.
    //   {op: "setup"}   picks an instantiated NPC (not selectable, not of the active household) with a plain Career job (not a school,
    //                   not an ActiveCareer), not at work, a Sim not used by an earlier setup; moves the clock forward whole hours
    //                   (SimClock.AddOneHour, as clock_hour) to the first time 15-75 sim-minutes before its start on a work day,
    //                   then EA's SetHoursUntilWork (the cached hours the work interaction's Test reads).
    //   {op: "trigger"} EA's own Occupation.CreateGoToWorkHandle on that career (what the two-hour alarm calls; our hook starts the watch);
    //                   EA's push alarm fires in 0-15 sim-minutes.
    //   {op: "cancel"}  once EA's push has run (2 sim-minutes past it) and the work interaction is queued: cancels it by script
    //                   (InteractionQueue.CancelInteraction(entry, false) = CanceledByScript, not a player's cancel). "cancelled": true then.
    //                   Poll it with until.
    //   {op: "read"}    "done": true 35 sim-minutes after the cancel (two re-ask slots); line "workpushretry force (switch off|on): ...;
    //                   verdict: BROKEN|FIXED|NOBUG" + counter deltas since trigger. BROKEN = still no work queued and would 30260 rose;
    //                   FIXED = work queued again (or at work) and fixed 30261/30262 rose; errors 30263 must stay 0.
    public static partial class Handlers
    {
        static void RegisterForceWorkPushRetry() { Dispatcher.Register("workpushretry_force", ForceWorkPushRetry); }

        static Sim sWpfzSim;
        static Career sWpfzCareer;
        static readonly List<ulong> sWpfzUsed = new List<ulong>();
        static int[] sWpfzBase;
        static long sWpfzPushAt, sWpfzCancelAt;
        static float sWpfzPushMin;
        const int kWpfzWould = 30260, kWpfzNpc = 30261, kWpfzHh = 30262, kWpfzErr = 30263, kWpfzAsked = 30265, kWpfzRefused = 30266;

        static int[] WpfzCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30269) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static InteractionInstance WpfzQueued()
        {
            PropertyInfo p = typeof(Career).GetProperty("WorkInteractionDefinition", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition def = p == null ? null : p.GetValue(sWpfzCareer, null) as InteractionDefinition;
            if (def == null) throw new McpException("workpushretry_force: Career.WorkInteractionDefinition not found");
            foreach (InteractionInstance i in sWpfzSim.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == def.GetType()) return i;
            return null;
        }

        // Whole hours from now to the first time 15-75 sim-minutes before this career's start on a work day; -1 = none within 8 days.
        static int WpfzHoursAhead(Career c)
        {
            DateAndTime now = SimClock.CurrentTime();
            for (int k = 0; k < 24 * 8; k++)
            {
                DateAndTime t = new DateAndTime(now.Ticks + SimClock.ConvertToTicks(k, TimeUnit.Hours));
                float toStart = (c.StartTime - t.Hour + 24f) % 24f;
                if (toStart <= 0.25f || toStart > 1.25f) continue;
                DateAndTime start = new DateAndTime(t.Ticks + SimClock.ConvertToTicks(toStart * 60f + 5f, TimeUnit.Minutes));
                if (c.IsWorkHour(start)) return k;
            }
            return -1;
        }

        static object ForceWorkPushRetry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null; Career pc = null; int best = -1;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s == PlumbBob.SelectedActor || s.SimDescription == null) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || sWpfzUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    Career c = s.SimDescription.Occupation as Career;
                    if (c == null || c is School || c.CurLevel == null || c.CareerLoc == null || c.StartTime < 0f || c.IsAtWork || s.InteractionQueue == null) continue;
                    int k = WpfzHoursAhead(c);
                    if (k >= 0 && (best < 0 || k < best)) { best = k; pick = s; pc = c; }
                }
                if (pick == null) throw new McpException("hollow: workpushretry_force: no instantiated NPC with a rabbit-hole job and a work day within 8 days");
                for (int i = 0; i < best; i++) SimClock.AddOneHour();
                pc.SetHoursUntilWork();
                sWpfzSim = pick; sWpfzCareer = pc; sWpfzUsed.Add(pick.SimDescription.SimDescriptionId);
                sWpfzBase = null; sWpfzPushAt = 0; sWpfzCancelAt = 0;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["career"] = pc.GetType().Name; r["start"] = pc.StartTime; r["hour"] = SimClock.CurrentTime().Hour;
                r["hours_moved"] = best; r["hours_until_work"] = pc.HoursUntilWork;
                return r;
            }
            if (sWpfzSim == null || sWpfzCareer == null) throw new McpException("workpushretry_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Occupation).GetMethod("CreateGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("workpushretry_force: Occupation.CreateGoToWorkHandle not found");
                sWpfzBase = (int[])WpfzCounters().Clone();
                float toStart = (sWpfzCareer.StartTime - SimClock.CurrentTime().Hour + 24f) % 24f;
                sWpfzPushMin = Math.Max(0f, toStart - sWpfzCareer.AverageTimeToReachWork) * 60f;
                sWpfzPushAt = SimClock.CurrentTicks + SimClock.ConvertToTicks(sWpfzPushMin, TimeUnit.Minutes);
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWpfzCareer, m))();  // bind-ok: concrete; hooked, so Invoke would throw
                Dictionary<string, object> t = Util.Obj();
                t["push_in_min"] = sWpfzPushMin; t["armed"] = WpfzCounters()[30264] - sWpfzBase[30264];
                return t;
            }
            if (sWpfzBase == null) throw new McpException("workpushretry_force: run op trigger first");
            if (op == "cancel")
            {
                Dictionary<string, object> r = Util.Obj();
                InteractionInstance q = WpfzQueued();
                bool due = SimClock.CurrentTicks >= sWpfzPushAt + SimClock.ConvertToTicks(2f, TimeUnit.Minutes);
                r["queued"] = q != null; r["due"] = due; r["cancelled"] = sWpfzCancelAt != 0;
                if (sWpfzCancelAt == 0 && due && q != null)
                {
                    sWpfzSim.InteractionQueue.CancelInteraction(q, false); // CanceledByScript: the lost push (not a player's cancel)
                    sWpfzCancelAt = SimClock.CurrentTicks;
                    r["cancelled"] = true;
                }
                return r;
            }
            if (op != "read") throw new McpException("workpushretry_force: op setup|trigger|cancel|read");
            int[] c2 = WpfzCounters();
            int would = c2[kWpfzWould] - sWpfzBase[kWpfzWould], fixd = c2[kWpfzNpc] - sWpfzBase[kWpfzNpc] + c2[kWpfzHh] - sWpfzBase[kWpfzHh], err = c2[kWpfzErr] - sWpfzBase[kWpfzErr],
                asked = c2[kWpfzAsked] - sWpfzBase[kWpfzAsked], refused = c2[kWpfzRefused] - sWpfzBase[kWpfzRefused];
            float since = sWpfzCancelAt == 0 ? -1f : SimClock.ConvertFromTicks(SimClock.CurrentTicks - sWpfzCancelAt, TimeUnit.Minutes);
            bool queued = WpfzQueued() != null, atWork = sWpfzCareer.IsAtWork;
            bool? on = ModOn("workpushretry");
            string verdict = err > 0 || sWpfzCancelAt == 0 ? "NOBUG" : !queued && !atWork && would > 0 && fixd == 0 ? "BROKEN" : (queued || atWork) && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["done"] = since >= 35f;
            o["line"] = "workpushretry force (switch " + (on == true ? "on" : "off") + "): " + sWpfzSim.FullName + " (" + sWpfzCareer.GetType().Name + ", start " + sWpfzCareer.StartTime
                + "), push " + sWpfzPushMin.ToString("0") + " min after trigger, work cancelled by script " + (since < 0f ? "never" : since.ToString("0") + " sim-min ago")
                + "; now queued " + queued + ", at work " + atWork + "; would " + would + ", fixed " + fixd + ", asked " + asked + ", refused " + refused + ", errors " + err
                + "; verdict: " + verdict;
            o["would_30260"] = would; o["fixed_30261_30262"] = fixd; o["errors_30263"] = err;
            return o;
        }
    }
}

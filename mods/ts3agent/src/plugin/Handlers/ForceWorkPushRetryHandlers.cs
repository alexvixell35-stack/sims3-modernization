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

        static Sim sWpfSim;
        static Career sWpfCareer;
        static readonly List<ulong> sWpfUsed = new List<ulong>();
        static int[] sWpfBase;
        static long sWpfPushAt, sWpfCancelAt;
        static float sWpfPushMin;
        const int kWpfWould = 30260, kWpfNpc = 30261, kWpfHh = 30262, kWpfErr = 30263, kWpfAsked = 30265, kWpfRefused = 30266;

        static int[] WpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30269) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static InteractionInstance WpfQueued()
        {
            PropertyInfo p = typeof(Career).GetProperty("WorkInteractionDefinition", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition def = p == null ? null : p.GetValue(sWpfCareer, null) as InteractionDefinition;
            if (def == null) throw new McpException("workpushretry_force: Career.WorkInteractionDefinition not found");
            foreach (InteractionInstance i in sWpfSim.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == def.GetType()) return i;
            return null;
        }

        // Whole hours from now to the first time 15-75 sim-minutes before this career's start on a work day; -1 = none within 8 days.
        static int WpfHoursAhead(Career c)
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
                    if (s.Household == null || s.Household == Household.ActiveHousehold || sWpfUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    Career c = s.SimDescription.Occupation as Career;
                    if (c == null || c is School || c.CurLevel == null || c.CareerLoc == null || c.StartTime < 0f || c.IsAtWork || s.InteractionQueue == null) continue;
                    int k = WpfHoursAhead(c);
                    if (k >= 0 && (best < 0 || k < best)) { best = k; pick = s; pc = c; }
                }
                if (pick == null) throw new McpException("hollow: workpushretry_force: no instantiated NPC with a rabbit-hole job and a work day within 8 days");
                for (int i = 0; i < best; i++) SimClock.AddOneHour();
                pc.SetHoursUntilWork();
                sWpfSim = pick; sWpfCareer = pc; sWpfUsed.Add(pick.SimDescription.SimDescriptionId);
                sWpfBase = null; sWpfPushAt = 0; sWpfCancelAt = 0;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["career"] = pc.GetType().Name; r["start"] = pc.StartTime; r["hour"] = SimClock.CurrentTime().Hour;
                r["hours_moved"] = best; r["hours_until_work"] = pc.HoursUntilWork;
                return r;
            }
            if (sWpfSim == null || sWpfCareer == null) throw new McpException("workpushretry_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Occupation).GetMethod("CreateGoToWorkHandle", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("workpushretry_force: Occupation.CreateGoToWorkHandle not found");
                sWpfBase = (int[])WpfCounters().Clone();
                float toStart = (sWpfCareer.StartTime - SimClock.CurrentTime().Hour + 24f) % 24f;
                sWpfPushMin = Math.Max(0f, toStart - sWpfCareer.AverageTimeToReachWork) * 60f;
                sWpfPushAt = SimClock.CurrentTicks + SimClock.ConvertToTicks(sWpfPushMin, TimeUnit.Minutes);
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWpfCareer, m))();  // bind-ok: concrete; hooked, so Invoke would throw
                Dictionary<string, object> t = Util.Obj();
                t["push_in_min"] = sWpfPushMin; t["armed"] = WpfCounters()[30264] - sWpfBase[30264];
                return t;
            }
            if (sWpfBase == null) throw new McpException("workpushretry_force: run op trigger first");
            if (op == "cancel")
            {
                Dictionary<string, object> r = Util.Obj();
                InteractionInstance q = WpfQueued();
                bool due = SimClock.CurrentTicks >= sWpfPushAt + SimClock.ConvertToTicks(2f, TimeUnit.Minutes);
                r["queued"] = q != null; r["due"] = due; r["cancelled"] = sWpfCancelAt != 0;
                if (sWpfCancelAt == 0 && due && q != null)
                {
                    sWpfSim.InteractionQueue.CancelInteraction(q, false); // CanceledByScript: the lost push (not a player's cancel)
                    sWpfCancelAt = SimClock.CurrentTicks;
                    r["cancelled"] = true;
                }
                return r;
            }
            if (op != "read") throw new McpException("workpushretry_force: op setup|trigger|cancel|read");
            int[] c2 = WpfCounters();
            int would = c2[kWpfWould] - sWpfBase[kWpfWould], fixd = c2[kWpfNpc] - sWpfBase[kWpfNpc] + c2[kWpfHh] - sWpfBase[kWpfHh], err = c2[kWpfErr] - sWpfBase[kWpfErr],
                asked = c2[kWpfAsked] - sWpfBase[kWpfAsked], refused = c2[kWpfRefused] - sWpfBase[kWpfRefused];
            float since = sWpfCancelAt == 0 ? -1f : SimClock.ConvertFromTicks(SimClock.CurrentTicks - sWpfCancelAt, TimeUnit.Minutes);
            bool queued = WpfQueued() != null, atWork = sWpfCareer.IsAtWork;
            bool? on = ModOn("workpushretry");
            string verdict = err > 0 || sWpfCancelAt == 0 ? "NOBUG" : !queued && !atWork && would > 0 && fixd == 0 ? "BROKEN" : (queued || atWork) && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["done"] = since >= 35f;
            o["line"] = "workpushretry force (switch " + (on == true ? "on" : "off") + "): " + sWpfSim.FullName + " (" + sWpfCareer.GetType().Name + ", start " + sWpfCareer.StartTime
                + "), push " + sWpfPushMin.ToString("0") + " min after trigger, work cancelled by script " + (since < 0f ? "never" : since.ToString("0") + " sim-min ago")
                + "; now queued " + queued + ", at work " + atWork + "; would " + would + ", fixed " + fixd + ", asked " + asked + ", refused " + refused + ", errors " + err
                + "; verdict: " + verdict;
            o["would_30260"] = would; o["fixed_30261_30262"] = fixd; o["errors_30263"] = err;
            return o;
        }
    }
}

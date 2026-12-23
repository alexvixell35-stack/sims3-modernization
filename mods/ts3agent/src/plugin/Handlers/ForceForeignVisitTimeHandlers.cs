using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // foreignvisittime_force (repro foreignvisittime-force, docs/3603): "Invite visitors" before 8:00 sets the arrival a day late.
    //   {op: "setup"}   the active Sim (selectable, with a home lot) and a phone (its own cell phone, else one on the home lot);
    //                   an EA CallInviteOverForeignVisitors instance on it with an empty guest list (no Sim comes).
    //   {op: "trigger"} runs EA's OnCallConnected (the step a connected call runs) on its own script task, because EA's
    //                   dialog there is modal; the repro's auto_dialog step closes it. Remembers the counters.
    //   {op: "read"}    the ForeignVisitorsSituation it made on the home lot: hours from now to its start; line
    //                   "foreignvisittime force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = more than 24 h ahead (tomorrow) and would counted; FIXED = within the day and fixed counted.
    //                   The situation is then ended (Exit).
    public static partial class Handlers
    {
        delegate Phone.Call.ConversationBehavior FvfqConnFn();
        static void RegisterForceForeignVisitTime() { Dispatcher.Register("foreignvisittime_force", ForceForeignVisitTime); }

        static Sim sFvfqSim;
        static InteractionInstance sFvfqCall;
        static int[] sFvfqBase;
        static List<Situation> sFvfqBefore;
        static bool sFvfqDone;
        static string sFvfqErr;
        const int kFvfqWould = 35230, kFvfqFixed = 35231, kFvfqErr = 35232;
        const BindingFlags kFvfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FvfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFvfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceForeignVisitTime(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = Sim.ActiveActor;
                if (s == null || !s.IsSelectable || s.LotHome == null) throw new McpException("foreignvisittime_force: the active Sim needs a home lot");
                Phone phone = s.Inventory == null ? null : s.Inventory.Find<Phone>();
                if (phone == null) foreach (Phone p in s.LotHome.GetObjects<Phone>()) { phone = p; break; }
                if (phone == null) throw new McpException("foreignvisittime_force: no phone in the inventory or on the home lot");
                Type t = typeof(Phone).GetNestedType("CallInviteOverForeignVisitors", kFvfqAll);
                InteractionDefinition def = t == null ? null : t.GetField("Singleton", kFvfqAll).GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("foreignvisittime_force: CallInviteOverForeignVisitors.Singleton not found");
                sFvfqCall = def.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                t.GetField("mSimsToCall", kFvfqAll).SetValue(sFvfqCall, new List<MiniSimDescription>());
                sFvfqSim = s; sFvfqBase = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["phone"] = phone.GetType().Name; r["hour"] = SimClock.HoursPassedOfDay;
                return r;
            }
            if (sFvfqCall == null) throw new McpException("foreignvisittime_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = sFvfqCall.GetType().GetMethod("OnCallConnected", kFvfqAll);
                if (m == null) throw new McpException("foreignvisittime_force: OnCallConnected not found");
                sFvfqBefore = new List<Situation>(Situation.GetSituations<ForeignVisitorsSituation>().ConvertAll<Situation>(delegate(ForeignVisitorsSituation x) { return x; }));
                sFvfqBase = (int[])FvfqCounters().Clone();
                sFvfqDone = false; sFvfqErr = null;
                InteractionInstance call = sFvfqCall;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { ((FvfqConnFn)Delegate.CreateDelegate(typeof(FvfqConnFn), call, m))(); } catch (Exception e) { sFvfqErr = (e.InnerException ?? e).GetType().Name; }  // bind-ok: EA's concrete OnCallConnected; Invoke on the hooked method threw TargetException (12-22 load)
                    sFvfqDone = true;
                }));
                Dictionary<string, object> t = Util.Obj(); t["started"] = true; t["hour"] = SimClock.HoursPassedOfDay; return t;
            }
            if (op != "read") throw new McpException("foreignvisittime_force: op setup|trigger|read");
            if (sFvfqBase == null) throw new McpException("foreignvisittime_force: run op trigger before read");
            if (!sFvfqDone) throw new McpException("foreignvisittime_force: OnCallConnected has not returned yet (its dialog still open?)");
            ForeignVisitorsSituation made = null;
            foreach (ForeignVisitorsSituation x in Situation.GetSituations<ForeignVisitorsSituation>())
                if (!sFvfqBefore.Contains(x) && x.Lot == sFvfqSim.LotHome) made = x;
            float hours = made == null ? -1f : SimClock.ElapsedTime(TimeUnit.Hours, SimClock.CurrentTime(), made.StartTime);
            int[] c = FvfqCounters();
            int would = c[kFvfqWould] - sFvfqBase[kFvfqWould], fix = c[kFvfqFixed] - sFvfqBase[kFvfqFixed], err = c[kFvfqErr] - sFvfqBase[kFvfqErr];
            bool? on = ModOn("foreignvisittime");
            string verdict = err > 0 || made == null ? "NOBUG" : hours > 24f && would > 0 ? "BROKEN" : hours <= 24f && fix > 0 ? "FIXED" : "NOBUG";
            try { if (made != null) made.Exit(); } catch (Exception) { }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "foreignvisittime force (switch " + (on == true ? "on" : "off") + "): " + sFvfqSim.FullName + " called at " + SimClock.HoursPassedOfDay.ToString("0.0")
                + " h; visitors due in " + hours.ToString("0.0") + " h" + (sFvfqErr != null ? " (" + sFvfqErr + ")" : "") + "; would " + would + ", set to today " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_35230"] = would; res["fixed_35231"] = fix; res["errors_35232"] = err; res["hours"] = hours;
            return res;
        }
    }
}

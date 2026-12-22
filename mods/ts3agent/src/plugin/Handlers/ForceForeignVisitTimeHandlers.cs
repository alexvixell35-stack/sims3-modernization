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
        delegate Phone.Call.ConversationBehavior FvfConnFn();
        static void RegisterForceForeignVisitTime() { Dispatcher.Register("foreignvisittime_force", ForceForeignVisitTime); }

        static Sim sFvfSim;
        static InteractionInstance sFvfCall;
        static int[] sFvfBase;
        static List<Situation> sFvfBefore;
        static bool sFvfDone;
        static string sFvfErr;
        const int kFvfWould = 35230, kFvfFixed = 35231, kFvfErr = 35232;
        const BindingFlags kFvfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFvfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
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
                Type t = typeof(Phone).GetNestedType("CallInviteOverForeignVisitors", kFvfAll);
                InteractionDefinition def = t == null ? null : t.GetField("Singleton", kFvfAll).GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("foreignvisittime_force: CallInviteOverForeignVisitors.Singleton not found");
                sFvfCall = def.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                t.GetField("mSimsToCall", kFvfAll).SetValue(sFvfCall, new List<MiniSimDescription>());
                sFvfSim = s; sFvfBase = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["phone"] = phone.GetType().Name; r["hour"] = SimClock.HoursPassedOfDay;
                return r;
            }
            if (sFvfCall == null) throw new McpException("foreignvisittime_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = sFvfCall.GetType().GetMethod("OnCallConnected", kFvfAll);
                if (m == null) throw new McpException("foreignvisittime_force: OnCallConnected not found");
                sFvfBefore = new List<Situation>(Situation.GetSituations<ForeignVisitorsSituation>().ConvertAll<Situation>(delegate(ForeignVisitorsSituation x) { return x; }));
                sFvfBase = (int[])FvfCounters().Clone();
                sFvfDone = false; sFvfErr = null;
                InteractionInstance call = sFvfCall;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    // bind-ok: EA's concrete OnCallConnected; Invoke on the hooked method threw TargetException (12-22 load)
                    try { ((FvfConnFn)Delegate.CreateDelegate(typeof(FvfConnFn), call, m))(); } catch (Exception e) { sFvfErr = (e.InnerException ?? e).GetType().Name; }
                    sFvfDone = true;
                }));
                Dictionary<string, object> t = Util.Obj(); t["started"] = true; t["hour"] = SimClock.HoursPassedOfDay; return t;
            }
            if (op != "read") throw new McpException("foreignvisittime_force: op setup|trigger|read");
            if (sFvfBase == null) throw new McpException("foreignvisittime_force: run op trigger before read");
            if (!sFvfDone) throw new McpException("foreignvisittime_force: OnCallConnected has not returned yet (its dialog still open?)");
            ForeignVisitorsSituation made = null;
            foreach (ForeignVisitorsSituation x in Situation.GetSituations<ForeignVisitorsSituation>())
                if (!sFvfBefore.Contains(x) && x.Lot == sFvfSim.LotHome) made = x;
            float hours = made == null ? -1f : SimClock.ElapsedTime(TimeUnit.Hours, SimClock.CurrentTime(), made.StartTime);
            int[] c = FvfCounters();
            int would = c[kFvfWould] - sFvfBase[kFvfWould], fix = c[kFvfFixed] - sFvfBase[kFvfFixed], err = c[kFvfErr] - sFvfBase[kFvfErr];
            bool? on = ModOn("foreignvisittime");
            string verdict = err > 0 || made == null ? "NOBUG" : hours > 24f && would > 0 ? "BROKEN" : hours <= 24f && fix > 0 ? "FIXED" : "NOBUG";
            try { if (made != null) made.Exit(); } catch (Exception) { }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "foreignvisittime force (switch " + (on == true ? "on" : "off") + "): " + sFvfSim.FullName + " called at " + SimClock.HoursPassedOfDay.ToString("0.0")
                + " h; visitors due in " + hours.ToString("0.0") + " h" + (sFvfErr != null ? " (" + sFvfErr + ")" : "") + "; would " + would + ", set to today " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_35230"] = would; res["fixed_35231"] = fix; res["errors_35232"] = err; res["hours"] = hours;
            return res;
        }
    }
}

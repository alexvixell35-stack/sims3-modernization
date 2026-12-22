using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Opportunities;

namespace Ts3Agent
{
    // Forced repros for docs/10703 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A real trip to France with an opportunity from home that has a deadline and no place.
    public static partial class Handlers
    {
        static void RegisterForceOppDeadline()
        {
            Dispatcher.Register("oppdeadlinetrip_force", delegate (Args a) { return FodRun(a, 0); });
        }

        static readonly string[] kFodSwitch = { "oppdeadlinetrip" };
        static readonly int[] kFodWould = { 94090 };
        const BindingFlags kFodAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFodBase;
        static bool sFodSet;
        static OpportunityNames sFodGuid;
        static float sFodHome, sFodAway;

        static Sim FodMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        // Hours until the deadline; -1 when the Sim does not have the opportunity.
        static float FodHours(Sim me)
        {
            foreach (Opportunity o in me.OpportunityManager.List) if (o.Guid == sFodGuid) return SimClock.ElapsedTime(TimeUnit.Hours, SimClock.CurrentTime(), o.TimeoutTime);
            return -1f;
        }

        static object FodDo(string what, Dictionary<string, object> r)
        {
            if (what != "away") throw new McpException("op do: what is away");
            if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
            foreach (Sim s in Household.ActiveHousehold.Sims) if (FodHours(s) >= 0f) sFodAway = FodHours(s);
            r["hours"] = sFodAway;
            return r;
        }

        static object FodRun(Args a, int part)
        {
            RequireLive();
            string sw = kFodSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FodUndo(); sFodSet = true; FodSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFodSet; FodUndo(); return r; }
            if (!sFodSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94092) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFodBase = (int[])c.Clone(); FodTrigger(part, r); return r; }
            if (op == "do") return FodDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFodBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFodWould[part];
            int would = c[ws] - sFodBase[ws], fixd = c[ws + 1] - sFodBase[ws + 1], err = c[ws + 2] - sFodBase[ws + 2];
            bool bug;
            string detail = FodRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FodSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFodSwitch[part];
            Sim me = FodMe();
            switch (sw)
            {
                case "oppdeadlinetrip":
                {
                    OpportunityManager m = me.OpportunityManager;
                    if (m == null) throw new McpException("the played Sim has no opportunities");
                    Dictionary<ulong, Opportunity> all = (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("sDictionary", kFodAll).GetValue(null);
                    foreach (Opportunity o in new List<Opportunity>(m.List)) m.CancelOpportunity(o.Guid);
                    sFodGuid = OpportunityNames.Undefined;
                    foreach (Opportunity o in all.Values)
                    {
                        if (sFodGuid != OpportunityNames.Undefined || o.TargetWorldRequired != WorldName.Undefined || o.SharedData.mSourceType != OpportunityTargetTypes.Undefined || o.SharedData.mTargetType != OpportunityTargetTypes.Undefined) continue;
                        if (o.Timeout != Opportunity.OpportunitySharedData.TimeoutCondition.SimDays && o.Timeout != Opportunity.OpportunitySharedData.TimeoutCondition.SimHours) continue;
                        try { if (o.IsAvailable(me) && m.AddOpportunityNow(o.Guid, false, false)) sFodGuid = o.Guid; }
                        catch (Exception) { }
                    }
                    if (sFodGuid == OpportunityNames.Undefined) throw new McpException("no opportunity with a deadline and without a place fits the played Sim");
                    r["opportunity"] = sFodGuid.ToString();
                    break;
                }
            }
        }

        static void FodTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFodSwitch[part];
            Sim me = FodMe();
            switch (sw)
            {
                case "oppdeadlinetrip":
                {
                    sFodHome = FodHours(me);
                    r["hours"] = sFodHome;
                    break;
                }
            }
        }

        static string FodRead(int part, out bool bug)
        {
            float now = FodHours(FodMe());
            bug = sFodAway < 24f * 7f;
            if (!bug && Math.Abs(now - sFodHome) > 3f) bug = true;  // at home the old deadline has to stand
            return "an opportunity from home had " + sFodHome + " hours left at home, " + sFodAway + " on the trip and " + now + " after it; it runs out on the trip's clock " + bug;
        }

        static void FodUndo()
        {
            Sim me = Sim.ActiveActor;
            if (me != null && me.OpportunityManager != null && sFodGuid != OpportunityNames.Undefined && me.OpportunityManager.HasOpportunity(sFodGuid)) me.OpportunityManager.CancelOpportunity(sFodGuid);
            sFodGuid = OpportunityNames.Undefined; sFodHome = 0f; sFodAway = -1f;
            sFodSet = false; sFodBase = null;
        }
    }
}

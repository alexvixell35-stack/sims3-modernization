using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // sppickfast_force (repro sppickfast-force, docs/4007): EA's StoryAction.SelectRandomHousehold / SelectRandomSimDescription
    // build a list of every passing household / Sim for each pick.
    //   {op: "setup"}   builds a MergeHouseholds (a major action: the protection test runs) with EA's own factory.
    //   {op: "trigger"} calls the action's SelectRandomHousehold and SelectRandomSimDescription (no predicate, no bucket) 300
    //                   times each by reflection: what every story action's ctor does. Records each result against EA's
    //                   filters (not active, not special, not the travel household), the distinct results, the ms taken
    //                   and GC.GetTotalMemory growth (both informational).
    //   {op: "read"}    line "sppickfast force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's list-building picks (would up); FIXED = the one-pass picks (37671 / 37672 up), every
    //                   result passes EA's filters and the picks spread over more than one item.
    //   {op: "undo"}    nothing to undo (no world change).
    public static partial class Handlers
    {
        static void RegisterForceSpPickFast() { Dispatcher.Register("sppickfast_force", ForceSpPickFast); }

        static StoryAction sPqAct;
        static int[] sPqBase, sPqAfter;
        static int sPqBad, sPqHhDistinct, sPqSimDistinct, sPqNulls;
        static long sPqMs, sPqBytes;
        const int kPqWould = 37670, kPqHh = 37671, kPqSim = 37672, kPqErr = 37673, kPqTries = 300;

        static int[] PqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool PqBadHh(Household h) { return h == null || h.IsSpecialHousehold || h.IsActive || h == GameStates.TravelHousehold; }

        static object ForceSpPickFast(Args a)
        {
            RequireLive();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MergeHouseholds");
                Type ft = t == null ? null : t.GetNestedType("Factory", all);
                if (ft == null) throw new McpException("sppickfast_force: MergeHouseholds+Factory not found");
                StoryActionFactory f = (StoryActionFactory)Activator.CreateInstance(ft, true);
                sPqAct = f.CreateAction(new StoryProgressionService.StoryActionCreationParams("Merge Households"), new ActionTuning("Merge Households", 1f, -1));
                if (sPqAct == null) throw new McpException("sppickfast_force: EA's factory built no action");
                sPqAfter = null;
                sPqBase = (int[])PqCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["action"] = sPqAct.GetType().Name;
                return r;
            }
            if (op == "undo") { bool had = sPqAct != null; sPqAct = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sPqAct == null || sPqBase == null) throw new McpException("sppickfast_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo hh = typeof(StoryAction).GetMethod("SelectRandomHousehold", all);
                MethodInfo sim = null;
                foreach (MethodInfo m in typeof(StoryAction).GetMethods(all)) if (m.Name == "SelectRandomSimDescription" && m.GetParameters().Length == 3) sim = m;
                if (hh == null || sim == null) throw new McpException("sppickfast_force: StoryAction selectors not found");
                StoryProgressionService.StoryActionCreationParams p = StoryProgressionService.kInvalidCreationParams;
                Dictionary<ulong, bool> seenHh = new Dictionary<ulong, bool>(), seenSim = new Dictionary<ulong, bool>();
                sPqBad = sPqNulls = 0;
                sPqBase = (int[])PqCounters().Clone();
                long mem0 = GC.GetTotalMemory(false);
                int t0 = Environment.TickCount;
                for (int i = 0; i < kPqTries; i++)
                {
                    Household h = hh.Invoke(sPqAct, new object[] { null, p }) as Household;
                    if (h == null) sPqNulls++; else { if (PqBadHh(h)) sPqBad++; seenHh[h.HouseholdId] = true; }
                    SimDescription sd = sim.Invoke(sPqAct, new object[] { null, p, false }) as SimDescription;
                    if (sd == null) sPqNulls++; else { if (PqBadHh(sd.Household)) sPqBad++; seenSim[sd.SimDescriptionId] = true; }
                }
                sPqMs = Environment.TickCount - t0;
                sPqBytes = GC.GetTotalMemory(false) - mem0;
                sPqAfter = (int[])PqCounters().Clone();
                sPqHhDistinct = seenHh.Count; sPqSimDistinct = seenSim.Count;
                Dictionary<string, object> t2 = Util.Obj();
                t2["households"] = sPqHhDistinct; t2["sims"] = sPqSimDistinct; t2["bad"] = sPqBad; t2["ms"] = sPqMs;
                return t2;
            }
            if (op != "read") throw new McpException("sppickfast_force: op setup|trigger|read|undo");
            if (sPqAfter == null) throw new McpException("sppickfast_force: run op trigger before read");
            int would = sPqAfter[kPqWould] - sPqBase[kPqWould], fh = sPqAfter[kPqHh] - sPqBase[kPqHh], fs = sPqAfter[kPqSim] - sPqBase[kPqSim], err = sPqAfter[kPqErr] - sPqBase[kPqErr];
            bool? on = ModOn("sppickfast");
            bool sane = sPqBad == 0 && sPqHhDistinct > 1 && sPqSimDistinct > 1;
            string verdict = err > 0 || !sane ? "NOBUG" : would > 0 && fh + fs == 0 ? "BROKEN" : fh > 0 && fs > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "sppickfast force (switch " + (on == true ? "on" : "off") + "): " + kPqTries + " household + " + kPqTries + " Sim picks, " + sPqHhDistinct
                + " households and " + sPqSimDistinct + " Sims seen, " + sPqBad + " outside EA's filters, " + sPqNulls + " null, " + sPqMs + " ms, heap +" + sPqBytes
                + " bytes; would " + would + ", fixed household " + fh + ", fixed Sim " + fs + ", errors " + err + "; verdict: " + verdict;
            res["would_37670"] = would; res["fixed_37671"] = fh; res["fixed_37672"] = fs; res["errors_37673"] = err;
            return res;
        }
    }
}

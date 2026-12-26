using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;

namespace Ts3Agent
{
    // problemchildclear_force (repro problemchildclear-force, docs/2065): DaycareChildManagerProblemChild.Cleanup calls the static
    // ClearProblemChild, which zeroes the town-wide ProblemChildSimDescId whichever child leaves; removing child 1 (already solved)
    // wipes child 2's problem-child id.
    //   {op: "setup"}   remembers the real static id, makes two problem-child managers with EA's private no-argument constructor
    //                   (no Sim, no trait, no motive, no daycare: child ids are made-up values no SimDescription has, so EA's
    //                   RemoveProblemChildMotivesAndTraits returns at ValidateSim), and sets the static to child 2's id (child 2
    //                   is the current problem child, child 1 is leaving). Remembers the counters.
    //   {op: "trigger"} EA's own Cleanup on child 1's manager (the call Daycare.RemoveDaycareChild makes), then reads the static
    //                   and puts the real value back.
    //   {op: "read"}    line "problemchildclear force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = child 2's id was zeroed (would counter up); FIXED = child 2's id kept (fixed counter up).
    public static partial class Handlers
    {
        static void RegisterForceProblemChild() { Dispatcher.Register("problemchildclear_force", ForceProblemChild); }

        const ulong kPcfChild1 = 0x7E57C0DE00000001UL, kPcfChild2 = 0x7E57C0DE00000002UL;
        const int kPcfWould = 24200, kPcfNpc = 24201, kPcfHh = 24202, kPcfErr = 24203;
        static DaycareChildManagerProblemChild sPcfLeaving;
        static ulong sPcfReal, sPcfAfter;
        static bool sPcfTriggered;
        static int[] sPcfBase, sPcfEnd;

        static int[] PcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo PcfField(Type t, string name, BindingFlags kind)
        {
            FieldInfo f = t.GetField(name, kind | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("problemchildclear_force: field " + t.Name + "." + name + " not found");
            return f;
        }

        static DaycareChildManagerProblemChild PcfManager(ulong childId)
        {
            DaycareChildManagerProblemChild m = Activator.CreateInstance(typeof(DaycareChildManagerProblemChild), true) as DaycareChildManagerProblemChild;
            if (m == null) throw new McpException("problemchildclear_force: EA's DaycareChildManagerProblemChild() constructor gave null");
            PcfField(typeof(DaycareChildManager), "mChildSimDescId", BindingFlags.Instance).SetValue(m, childId);
            return m;
        }

        static object ForceProblemChild(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            FieldInfo id = PcfField(typeof(DaycareChildManagerProblemChild), "ProblemChildSimDescId", BindingFlags.Static);
            if (op == "setup")
            {
                sPcfReal = (ulong)id.GetValue(null);
                sPcfLeaving = PcfManager(kPcfChild1);
                PcfManager(kPcfChild2); // child 2's manager stays enrolled (only its id matters to EA's static)
                sPcfTriggered = false;
                sPcfBase = (int[])PcfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["real_id"] = sPcfReal.ToString("X");
                return r;
            }
            if (sPcfLeaving == null || sPcfBase == null) throw new McpException("problemchildclear_force: run op setup first");
            if (op == "trigger")
            {
                id.SetValue(null, kPcfChild2);
                sPcfBase = (int[])PcfCounters().Clone();
                try
                {
                    sPcfLeaving.Cleanup();
                    sPcfAfter = (ulong)id.GetValue(null);
                }
                finally { id.SetValue(null, sPcfReal); }
                sPcfEnd = (int[])PcfCounters().Clone();
                sPcfTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["id_after"] = sPcfAfter.ToString("X");
                return t;
            }
            if (op != "read") throw new McpException("problemchildclear_force: op setup|trigger|read");
            if (!sPcfTriggered) throw new McpException("problemchildclear_force: run op trigger before read");
            int would = sPcfEnd[kPcfWould] - sPcfBase[kPcfWould], npc = sPcfEnd[kPcfNpc] - sPcfBase[kPcfNpc];
            int hh = sPcfEnd[kPcfHh] - sPcfBase[kPcfHh], err = sPcfEnd[kPcfErr] - sPcfBase[kPcfErr];
            bool? on = ModOn("problemchildclear");
            string verdict = err > 0 ? "NOBUG"
                : sPcfAfter == 0UL && would > 0 ? "BROKEN"
                : sPcfAfter == kPcfChild2 && npc + hh > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "problemchildclear force (switch " + (on == true ? "on" : "off") + "): child 1 left with EA's Cleanup while child 2 was the problem child; id after "
                + (sPcfAfter == 0UL ? "0 (child 2's mark lost)" : sPcfAfter == kPcfChild2 ? "child 2 (kept)" : sPcfAfter.ToString("X"))
                + "; would " + would + ", kept " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_24200"] = would; res["fixed_24201"] = npc; res["fixed_hh_24202"] = hh; res["errors_24203"] = err;
            return res;
        }
    }
}

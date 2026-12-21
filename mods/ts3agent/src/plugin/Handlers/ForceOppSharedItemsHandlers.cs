using System;
using System.Collections.Generic;
using Sims3.Gameplay.Opportunities;

namespace Ts3Agent
{
    // oppshareditems_force (repro oppshareditems-force, docs/2060): an Opportunity cloned from its static copy keeps the static
    // OpportunitySharedData, so EA's import path SetTargetInteractionNumberItemsRequired writes one opportunity's required counts into
    // every opportunity of that kind (and the static copy).
    //   {op: "setup"}   picks the first static opportunity (OpportunityManager.GetStaticOpportunity over OpportunityNames) whose
    //                   SharedData has required items, remembers the static counts, makes two clones A and B with EA's Clone.
    //   {op: "trigger"} EA's own SetTargetInteractionNumberItemsRequired: A gets 3 per item, then B gets 5 per item.
    //   {op: "read"}    line "oppshareditems force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = A shows B's 5 (one shared object) and the would counter rose; FIXED = A keeps 3, B 5, the static copy
    //                   is unchanged and the fixed counter rose. The static counts are put back after reading.
    //   {op: "undo"}    puts the static counts back.
    public static partial class Handlers
    {
        static void RegisterForceOppSharedItems() { Dispatcher.Register("oppshareditems_force", ForceOppSharedItems); }

        static Opportunity sOsiProto, sOsiA, sOsiB;
        static int[] sOsiStatic, sOsiBase, sOsiAfter;
        static int sOsiA0 = -1, sOsiB0 = -1, sOsiS0 = -1;
        const int kOsiWould = 23920, kOsiNpc = 23921, kOsiHh = 23922, kOsiErr = 23923;

        static int[] OsiCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOsiErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static List<Opportunity.OpportunitySharedData.RequiredItem> OsiItems(Opportunity o)
        {
            return o != null && o.SharedData != null ? o.SharedData.mRequiredItems : null;
        }

        static List<int> OsiList(int n, int v) { List<int> l = new List<int>(); for (int i = 0; i < n; i++) l.Add(v); return l; }

        static object ForceOppSharedItems(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                OsiUndo();
                Opportunity proto = null;
                foreach (OpportunityNames n in Enum.GetValues(typeof(OpportunityNames)))
                {
                    Opportunity p = OpportunityManager.GetStaticOpportunity(n);
                    List<Opportunity.OpportunitySharedData.RequiredItem> it = OsiItems(p);
                    if (it != null && it.Count > 0 && it.TrueForAll(delegate(Opportunity.OpportunitySharedData.RequiredItem ri) { return ri != null; })) { proto = p; break; }
                }
                if (proto == null) throw new McpException("oppshareditems_force: no static opportunity with required items is loaded");
                List<Opportunity.OpportunitySharedData.RequiredItem> items = OsiItems(proto);
                sOsiStatic = new int[items.Count];
                for (int i = 0; i < items.Count; i++) sOsiStatic[i] = items[i].mTargetInteractionNumberItemsRequired;
                sOsiProto = proto;
                sOsiA = proto.Clone(); sOsiB = proto.Clone();
                if (sOsiA == null || sOsiB == null) throw new McpException("oppshareditems_force: Clone gave null");
                sOsiBase = (int[])OsiCounters().Clone();
                sOsiAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["opportunity"] = proto.Guid.ToString(); r["items"] = items.Count; r["static_count"] = sOsiStatic[0];
                return r;
            }
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["restored"] = OsiUndo(); return u; }
            if (sOsiA == null || sOsiBase == null) throw new McpException("oppshareditems_force: run op setup first");
            if (op == "trigger")
            {
                int n = sOsiStatic.Length;
                sOsiBase = (int[])OsiCounters().Clone(); // deltas of these two synchronous calls only
                sOsiA.SetTargetInteractionNumberItemsRequired(OsiList(n, 3));
                sOsiB.SetTargetInteractionNumberItemsRequired(OsiList(n, 5));
                sOsiAfter = (int[])OsiCounters().Clone();
                sOsiA0 = OsiItems(sOsiA)[0].mTargetInteractionNumberItemsRequired;
                sOsiB0 = OsiItems(sOsiB)[0].mTargetInteractionNumberItemsRequired;
                sOsiS0 = OsiItems(sOsiProto)[0].mTargetInteractionNumberItemsRequired;
                Dictionary<string, object> t = Util.Obj();
                t["a"] = sOsiA0; t["b"] = sOsiB0; t["static"] = sOsiS0;
                return t;
            }
            if (op != "read") throw new McpException("oppshareditems_force: op setup|trigger|read|undo");
            if (sOsiAfter == null) throw new McpException("oppshareditems_force: run op trigger before read");
            int[] c = sOsiAfter;
            int would = c[kOsiWould] - sOsiBase[kOsiWould], npc = c[kOsiNpc] - sOsiBase[kOsiNpc], hh = c[kOsiHh] - sOsiBase[kOsiHh], err = c[kOsiErr] - sOsiBase[kOsiErr];
            bool shared = OsiItems(sOsiA) == OsiItems(sOsiB);
            bool? on = ModOn("oppshareditems");
            string verdict = err > 0 ? "NOBUG" : sOsiA0 == 5 && sOsiB0 == 5 && would > 0 && npc + hh == 0 ? "BROKEN"
                : sOsiA0 == 3 && sOsiB0 == 5 && sOsiS0 == sOsiStatic[0] && !shared && npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppshareditems force (switch " + (on == true ? "on" : "off") + "): " + sOsiProto.Guid + " clones A=3 then B=5 through SetTargetInteractionNumberItemsRequired: A "
                + sOsiA0 + ", B " + sOsiB0 + ", static " + sOsiStatic[0] + " -> " + sOsiS0 + ", one list " + shared + "; would " + would + ", fixed " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_23920"] = would; res["fixed_npc_23921"] = npc; res["fixed_hh_23922"] = hh; res["errors_23923"] = err;
            OsiUndo();
            return res;
        }

        static bool OsiUndo()
        {
            List<Opportunity.OpportunitySharedData.RequiredItem> items = OsiItems(sOsiProto);
            bool done = false;
            if (items != null && sOsiStatic != null && items.Count == sOsiStatic.Length)
            {
                for (int i = 0; i < items.Count; i++) if (items[i] != null) items[i].mTargetInteractionNumberItemsRequired = sOsiStatic[i];
                done = true;
            }
            sOsiA = null; sOsiB = null;
            return done;
        }
    }
}

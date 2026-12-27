using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // oppworldavail_force (repro oppworldavail-force, docs/3504): Opportunity.IsAvailable says yes to an opportunity that
    // AddOpportunityNow then refuses for its world rule.
    //   {op: "setup"}   finds an opportunity with no world rule that is available to the active Sim and has no running
    //                   opportunity in its category, and sets its shared TargetWorldRequired to a world other than the
    //                   current one (FutureWorld, or RiverView when the game is in FutureWorld); the old value is kept
    //   {op: "trigger"} IsAvailable(active Sim) and EA's AddOpportunityNow(guid, null, null, null, false, out _)
    //   {op: "read"}    line "oppworldavail force (switch off|on): available <bool>, added <bool>; would .., refused .., errors ..;
    //                   verdict: BROKEN|FIXED|NOBUG". BROKEN = available, not added (refused by the world rule), would up;
    //                   FIXED = not available, refused 34633 up.
    //   {op: "undo"}    puts TargetWorldRequired back (and drops the opportunity if it was added after all).
    public static partial class Handlers
    {
        static void RegisterForceOppWorldAvail() { Dispatcher.Register("oppworldavail_force", ForceOppWorldAvail); }

        const int kOwaW = 34632, kOwaR = 34633, kOwaE = 34634;
        static Opportunity sOwaOpp;
        static Sim sOwaSim;
        static WorldName sOwaOld;
        static bool sOwaAvail, sOwaAdded, sOwaTrig;
        static int[] sOwaBase;

        static int[] OwaCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOwaE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOppWorldAvail(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOwaOpp != null; OwaUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                OwaUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.OpportunityManager == null) throw new McpException("oppworldavail_force: no active Sim with an opportunity manager");
                FieldInfo f = typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                Dictionary<ulong, Opportunity> all = f == null ? null : f.GetValue(null) as Dictionary<ulong, Opportunity>;
                if (all == null) throw new McpException("oppworldavail_force: opportunity table not found");
                int skipped = 0;
                foreach (Opportunity o in all.Values)
                {
                    if (o == null || o.TargetWorldRequired != WorldName.Undefined || sim.OpportunityManager.HasOpportunity(o.OpportunityCategory)) continue;
                    if (o.GetType() != typeof(Opportunity) || o.SharedData.mRequirementDelegate != null || o.IsChainedOpportunity) continue;  // those ask more than the world
                    if (!o.IsAvailable(sim)) continue;
                    // available also once it belongs to another world, by EA's rules (the switch off)
                    WorldName old = o.SharedData.mTargetWorldRequired;
                    Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
                    if (sw == null) throw new McpException("run patches first");
                    bool had = sw.ContainsKey("oppworldavail"), was = had && sw["oppworldavail"], still;
                    sw["oppworldavail"] = false; Util.SwitchesChanged();
                    try { o.SharedData.mTargetWorldRequired = OwaOther(); still = o.IsAvailable(sim); }
                    finally { o.SharedData.mTargetWorldRequired = old; if (had) sw["oppworldavail"] = was; else sw.Remove("oppworldavail"); Util.SwitchesChanged(); }
                    if (!still) { skipped++; continue; }
                    sOwaOpp = o; break;
                }
                if (sOwaOpp == null) throw new McpException("oppworldavail_force: no opportunity is available to the active Sim (refused for another world: " + skipped + ")");
                sOwaOld = sOwaOpp.SharedData.mTargetWorldRequired;
                sOwaOpp.SharedData.mTargetWorldRequired = OwaOther();
                sOwaSim = sim; sOwaTrig = false; sOwaBase = (int[])OwaCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["opportunity"] = sOwaOpp.Guid.ToString();
                return r;
            }
            if (sOwaOpp == null) throw new McpException("oppworldavail_force: run op setup first");
            if (op == "trigger")
            {
                Opportunity added;
                sOwaAvail = sOwaOpp.IsAvailable(sOwaSim);
                sOwaAdded = sOwaSim.OpportunityManager.AddOpportunityNow(sOwaOpp.Guid, null, null, null, false, out added);
                sOwaTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["available"] = sOwaAvail; t["added"] = sOwaAdded;
                return t;
            }
            if (op != "read") throw new McpException("oppworldavail_force: op setup|trigger|read|undo");
            if (!sOwaTrig) throw new McpException("oppworldavail_force: run op trigger before read");
            int[] k = OwaCounters();
            int w = k[kOwaW] - sOwaBase[kOwaW], rf = k[kOwaR] - sOwaBase[kOwaR], e2 = k[kOwaE] - sOwaBase[kOwaE];
            bool? on = ModOn("oppworldavail");
            string verdict = e2 > 0 || sOwaAdded ? "NOBUG" : sOwaAvail && w >= 1 && rf == 0 ? "BROKEN" : !sOwaAvail && rf >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppworldavail force (switch " + (on == true ? "on" : "off") + "): available " + sOwaAvail + ", added " + sOwaAdded
                + "; would " + w + ", refused " + rf + ", errors " + e2 + "; verdict: " + verdict;
            res["would_34632"] = w; res["refused_34633"] = rf; res["errors_34634"] = e2;
            return res;
        }

        static WorldName OwaOther() { return GameUtils.GetCurrentWorld() == WorldName.FutureWorld ? WorldName.RiverView : WorldName.FutureWorld; }

        static void OwaUndo()
        {
            try
            {
                if (sOwaOpp != null)
                {
                    sOwaOpp.SharedData.mTargetWorldRequired = sOwaOld;
                    if (sOwaAdded && sOwaSim != null && sOwaSim.OpportunityManager != null) sOwaSim.OpportunityManager.CancelOpportunity(sOwaOpp.Guid);
                }
            }
            finally { sOwaOpp = null; sOwaSim = null; sOwaAdded = false; sOwaAvail = false; sOwaTrig = false; sOwaBase = null; }
        }
    }
}

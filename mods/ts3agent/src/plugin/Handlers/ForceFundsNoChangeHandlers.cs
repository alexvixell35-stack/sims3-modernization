using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // fundsnochange_force (repro fundsnochange-force, docs/3804): EA's Household.SetFamilyFunds(-50, false) on an NPC
    // household with 0 funds: EA fires FamilyFundsChanged(0, 0) though nothing changed.
    //   {op: "setup"}   picks an NPC household with a home lot, keeps its funds, sets them to 0 with EA's SetFamilyFunds(0, false)
    //                   and listens to its FamilyFundsChanged event.
    //   {op: "trigger"} EA's SetFamilyFunds(-50, false), counters around it.
    //   {op: "read"}    "fundsnochange force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the event fired with
    //                   no change (would 36440 up); FIXED = no event, funds still 0 (fixed 36441 up).
    //   {op: "undo"}    puts the funds back with EA's SetFamilyFunds(old, false) and stops listening.
    public static partial class Handlers
    {
        static void RegisterForceFundsNoChange() { Dispatcher.Register("fundsnochange_force", ForceFundsNoChange); }

        static Household sFnfHh;
        static int sFnfOld, sFnfEvents;
        static int[] sFnfBase, sFnfAfter;
        static Household.FamilyFundsChangedCallback sFnfHandler;
        const int kFnfWould = 36440, kFnfFixed = 36441, kFnfErr = 36442;

        static int[] FnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFnfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceFundsNoChange(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                FnfUndo();
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null && h.AllSimDescriptions.Count > 0) { sFnfHh = h; break; }
                if (sFnfHh == null) throw new McpException("fundsnochange_force: no NPC household with a home lot");
                sFnfOld = sFnfHh.FamilyFunds;
                sFnfHh.SetFamilyFunds(0, false);
                sFnfEvents = 0;
                sFnfHandler = delegate(int oldFunds, int newFunds) { sFnfEvents++; };
                sFnfHh.FamilyFundsChanged += sFnfHandler;
                sFnfBase = (int[])FnfCounters().Clone(); sFnfAfter = null;
                Dictionary<string, object> r = Util.Obj(); r["household"] = sFnfHh.Name; r["funds"] = sFnfOld; return r;
            }
            if (op == "undo") { bool had = sFnfHh != null; FnfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sFnfHh == null || sFnfBase == null) throw new McpException("fundsnochange_force: run op setup first");
            if (op == "trigger")
            {
                sFnfEvents = 0;
                sFnfBase = (int[])FnfCounters().Clone();
                sFnfHh.SetFamilyFunds(-50, false);
                sFnfAfter = (int[])FnfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["events"] = sFnfEvents; t["funds"] = sFnfHh.FamilyFunds; return t;
            }
            if (op != "read") throw new McpException("fundsnochange_force: op setup|trigger|read|undo");
            if (sFnfAfter == null) throw new McpException("fundsnochange_force: run op trigger before read");
            int would = sFnfAfter[kFnfWould] - sFnfBase[kFnfWould], fixd = sFnfAfter[kFnfFixed] - sFnfBase[kFnfFixed], err = sFnfAfter[kFnfErr] - sFnfBase[kFnfErr];
            bool? on = ModOn("fundsnochange");
            int funds = sFnfHh.FamilyFunds;
            string verdict = err > 0 || funds != 0 ? "NOBUG" : sFnfEvents > 0 && would > 0 && fixd == 0 ? "BROKEN" : sFnfEvents == 0 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "fundsnochange force (switch " + (on == true ? "on" : "off") + "): SetFamilyFunds(-50) at 0 funds on " + sFnfHh.Name + ": funds " + funds
                + ", funds-changed events " + sFnfEvents + "; out-of-range sets passed to EA " + would + ", no-op sets skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36440"] = would; res["fixed_36441"] = fixd; res["errors_36442"] = err;
            return res;
        }

        static void FnfUndo()
        {
            try
            {
                if (sFnfHh != null)
                {
                    if (sFnfHandler != null) sFnfHh.FamilyFundsChanged -= sFnfHandler;
                    sFnfHh.SetFamilyFunds(sFnfOld, false);
                }
            }
            finally { sFnfHh = null; sFnfHandler = null; }
        }
    }
}

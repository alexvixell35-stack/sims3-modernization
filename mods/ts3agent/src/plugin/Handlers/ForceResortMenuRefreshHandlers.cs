using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.Resort;

namespace Ts3Agent
{
    // resortmenurefresh_force (repro resortmenurefresh-force, docs/2801): EA's front desk check-in menu refreshes the
    // resort data once per menu entry. ResortFrontDesk.GetProxyInteractions (the desk's lot menu) runs
    // AskToCheckInOffLot's AddInteractionsHelper for the plain and the "with" definition in a row: two ResortManager.
    // RefreshResortData calls for one manager in one script run.
    //   {op: "trigger"} for the selected Sim and the first front desk on a resort lot (EA's lazy ResortManager made if the
    //                   lot has none yet, as EA's static resort alarms do) calls EA's GetProxyInteractions `times` times
    //                   (default 5) and records each menu (entry count and names, which must not differ between calls).
    //   {op: "read"}    line "resortmenurefresh force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    public static partial class Handlers
    {
        static void RegisterForceResortMenuRefresh() { Dispatcher.Register("resortmenurefresh_force", ForceResortMenuRefresh); }

        const int kRmrfSaved = 30110, kRmrfWould = 30111, kRmrfErr = 30112;
        static int[] sRmrfBase, sRmrfAfter;
        static int sRmrfCalls, sRmrfEntries, sRmrfDiffer;
        static string sRmrfMenu, sRmrfLot;

        static int[] RmrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRmrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceResortMenuRefresh(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim actor = Sim.ActiveActor;
                if (actor == null || actor.Household == null) throw new McpException("resortmenurefresh_force: no selected Sim");
                ResortFrontDesk desk = null;
                foreach (ResortFrontDesk d in Sims3.Gameplay.Queries.GetObjects<ResortFrontDesk>())
                    if (d != null && d.InWorld && d.LotCurrent != null && d.LotCurrent.CommercialLotSubType == CommercialLotSubType.kEP10_Resort) { desk = d; break; }
                if (desk == null) throw new McpException("resortmenurefresh_force: no front desk on a resort lot (needs Island Paradise and a world with a resort)");
                Lot lot = desk.LotCurrent;
                if (lot.ResortManager == null) lot.ResortManager = new ResortManager(lot);
                int times = (int)a.Long("times", 5);
                if (times < 1 || times > 100) throw new McpException("times must be 1..100");
                sRmrfCalls = sRmrfEntries = sRmrfDiffer = 0; sRmrfMenu = null; sRmrfLot = lot.Name;
                sRmrfBase = (int[])RmrfCounters().Clone();
                for (int i = 0; i < times; i++)
                {
                    List<InteractionObjectPair> menu = desk.GetProxyInteractions(null, actor, lot);
                    sRmrfCalls++;
                    string sig = "";
                    foreach (InteractionObjectPair p in menu) sig += (p.InteractionDefinition != null ? p.InteractionDefinition.GetType().Name : "?") + ";";
                    sRmrfEntries = menu.Count;
                    if (sRmrfMenu == null) sRmrfMenu = sig; else if (sig != sRmrfMenu) sRmrfDiffer++;
                }
                sRmrfAfter = (int[])RmrfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["lot"] = sRmrfLot; t["calls"] = sRmrfCalls; t["entries"] = sRmrfEntries; t["menus_differ"] = sRmrfDiffer;
                return t;
            }
            if (op != "read") throw new McpException("resortmenurefresh_force: op trigger|read");
            if (sRmrfAfter == null) throw new McpException("resortmenurefresh_force: run op trigger before read");
            int saved = sRmrfAfter[kRmrfSaved] - sRmrfBase[kRmrfSaved], would = sRmrfAfter[kRmrfWould] - sRmrfBase[kRmrfWould], err = sRmrfAfter[kRmrfErr] - sRmrfBase[kRmrfErr];
            bool? on = ModOn("resortmenurefresh");
            string verdict = err > 0 || sRmrfDiffer > 0 ? "NOBUG" : would > 0 && saved == 0 ? "BROKEN" : saved > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortmenurefresh force (switch " + (on == true ? "on" : "off") + "): " + sRmrfCalls + " desk lot menus on " + sRmrfLot + ", "
                + sRmrfEntries + " entries each, menus differing " + sRmrfDiffer + "; refreshes saved " + saved + ", would save " + would + ", errors " + err + "; verdict: " + verdict;
            res["saved_30110"] = saved; res["would_30111"] = would; res["errors_30112"] = err;
            return res;
        }
    }
}

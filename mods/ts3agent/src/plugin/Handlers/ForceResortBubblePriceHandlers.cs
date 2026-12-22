using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // resortbubbleprice_force (repro resortbubbleprice-force, docs/2802): EA's resort thought-bubble alarm
    // (ResortManager.ThoughtBubbleFeedbackAlarmCallback) computes the resort's expenses and a room price it drops, on
    // every call for a resort the active household owns.
    //   {op: "setup"}   picks a resort lot (EA's lazy ResortManager made if it has none, as EA's static resort alarms do)
    //                   and, when the active household owns no resort, gives it that one with EA's
    //                   RealEstateManager.PurchaseVenue(lot, forFree: true) ("undo" removes the property again).
    //   {op: "trigger"} calls EA's ThoughtBubbleFeedbackAlarmCallback on that manager `times` times (default 5); the
    //                   counters are taken right before. Also reads EA's ResortData expenses and price before and after
    //                   (must not change: the callback writes neither).
    //   {op: "read"}    line "resortbubbleprice force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    public static partial class Handlers
    {
        static void RegisterForceResortBubblePrice() { Dispatcher.Register("resortbubbleprice_force", ForceResortBubblePrice); }

        const int kRbpfSaved = 30120, kRbpfWould = 30121, kRbpfErr = 30122;
        static int[] sRbpfBase, sRbpfAfter;
        static Lot sRbpfLot;
        static PropertyData sRbpfGiven;
        static int sRbpfCalls;
        static bool sRbpfDataSame;

        static int[] RbpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRbpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string RbpfData(ResortManager m)
        {
            ResortManager.ResortData d = m.GetResortData();
            return d.Expenses + "/" + d.PricePerRoom + "/" + d.CurrentOccupancy + "/" + d.Revenue;
        }

        static object ForceResortBubblePrice(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Household hh = Household.ActiveHousehold;
            if (op == "undo")
            {
                bool had = sRbpfGiven != null;
                if (had && hh != null) hh.RealEstateManager.RemoveFromProperties(sRbpfGiven);
                sRbpfGiven = null;
                Dictionary<string, object> u = Util.Obj(); u["property_removed"] = had; return u;
            }
            if (op == "setup")
            {
                if (hh == null) throw new McpException("resortbubbleprice_force: no active household");
                List<Lot> resorts = LotManager.GetCommercialLots(CommercialLotSubType.kEP10_Resort);
                if (resorts == null || resorts.Count == 0) throw new McpException("resortbubbleprice_force: no resort lot (needs Island Paradise and a world with a resort)");
                sRbpfLot = null;
                foreach (Lot l in resorts) if (hh.RealEstateManager.FindVenueProperty(l) != null) { sRbpfLot = l; break; }
                if (sRbpfLot == null)
                {
                    sRbpfLot = resorts[0];
                    if (sRbpfLot.ResortManager == null) sRbpfLot.ResortManager = new ResortManager(sRbpfLot);
                    sRbpfGiven = hh.RealEstateManager.PurchaseVenue(sRbpfLot, true) as PropertyData;
                    if (sRbpfGiven == null) throw new McpException("resortbubbleprice_force: EA's PurchaseVenue gave no property for " + sRbpfLot.Name);
                }
                if (sRbpfLot.ResortManager == null) sRbpfLot.ResortManager = new ResortManager(sRbpfLot);
                if (!sRbpfLot.IsControllable) throw new McpException("resortbubbleprice_force: " + sRbpfLot.Name + " is not controllable (build/buy state?)");
                Dictionary<string, object> r = Util.Obj(); r["lot"] = sRbpfLot.Name; r["given"] = sRbpfGiven != null; return r;
            }
            if (op == "trigger")
            {
                if (sRbpfLot == null || sRbpfLot.ResortManager == null || !sRbpfLot.IsControllable) throw new McpException("resortbubbleprice_force: run op setup first");
                MethodInfo cb = typeof(ResortManager).GetMethod("ThoughtBubbleFeedbackAlarmCallback", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (cb == null) throw new McpException("resortbubbleprice_force: ResortManager.ThoughtBubbleFeedbackAlarmCallback not found");
                int times = (int)a.Long("times", 5);
                if (times < 1 || times > 100) throw new McpException("times must be 1..100");
                ResortManager m = sRbpfLot.ResortManager;
                string before = RbpfData(m);
                sRbpfCalls = 0;
                sRbpfBase = (int[])RbpfCounters().Clone();
                Sims3.Gameplay.Function call = (Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), m, cb);  // bind-ok: concrete; hooked, so Invoke would throw
                for (int i = 0; i < times; i++) { call(); sRbpfCalls++; }
                sRbpfAfter = (int[])RbpfCounters().Clone();
                sRbpfDataSame = before == RbpfData(m);
                Dictionary<string, object> t = Util.Obj(); t["lot"] = sRbpfLot.Name; t["calls"] = sRbpfCalls; t["resort_data_same"] = sRbpfDataSame; return t;
            }
            if (op != "read") throw new McpException("resortbubbleprice_force: op setup|trigger|read|undo");
            if (sRbpfAfter == null) throw new McpException("resortbubbleprice_force: run op trigger before read");
            int saved = sRbpfAfter[kRbpfSaved] - sRbpfBase[kRbpfSaved], would = sRbpfAfter[kRbpfWould] - sRbpfBase[kRbpfWould], err = sRbpfAfter[kRbpfErr] - sRbpfBase[kRbpfErr];
            bool? on = ModOn("resortbubbleprice");
            string verdict = err > 0 || !sRbpfDataSame ? "NOBUG" : would > 0 && saved == 0 ? "BROKEN" : saved > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortbubbleprice force (switch " + (on == true ? "on" : "off") + "): " + sRbpfCalls + " calls of EA's ThoughtBubbleFeedbackAlarmCallback for "
                + sRbpfLot.Name + ", resort data unchanged " + sRbpfDataSame + "; expense scans saved " + saved + ", would save " + would + ", errors " + err + "; verdict: " + verdict;
            res["saved_30120"] = saved; res["would_30121"] = would; res["errors_30122"] = err;
            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // performernoshow_force (repro performernoshow-force, docs/2073): PerformerSituation.ShowSituation.Failed (the show never
    // started) sets LeaveLot, whose Init runs ChargeForService: the active household pays the full Cost for no show.
    //   {op: "setup"}   the active household and its home lot (funds >= 450 needed).
    //   {op: "trigger"} a PerformerSituation made without its constructor (not registered anywhere: the active home lot, Cost 450,
    //                   no service, no worker) and a ShowSituation under it; EA's private ShowSituation.Failed runs on it. EA's
    //                   LeaveLot.Init charges first, then its OnServiceDone callback throws on the missing worker (caught here,
    //                   after the charge). The funds the arm took are given back right after.
    //   {op: "read"}    line "performernoshow force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = billed 450 (would up); FIXED = billed 0 (fixed up).
    public static partial class Handlers
    {
        static void RegisterForcePerformerNoShow() { Dispatcher.Register("performernoshow_force", ForcePerformerNoShow); }

        delegate void PnfFailedFn(Sims3.Gameplay.Actors.Sim s, float x);  // EA's private ShowSituation.Failed called like EA's route callback calls it, so the swapped hook runs
        static Household sPnfHh;
        static Lot sPnfLot;
        static int[] sPnfBase, sPnfAfter;
        static int sPnfBilled;
        static string sPnfThrew;
        static bool sPnfDone;
        const int kPnfWould = 24560, kPnfNpc = 24561, kPnfHh = 24562, kPnfErr = 24563, kPnfCost = 450;
        const BindingFlags kPnfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPnfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo PnfField(Type t, string name)
        {
            for (Type x = t; x != null; x = x.BaseType)
            {
                FieldInfo f = x.GetField(name, kPnfAll | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            throw new McpException("performernoshow_force: field " + t.Name + "." + name + " not found");
        }

        static object ForcePerformerNoShow(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sPnfHh = Household.ActiveHousehold;
                sPnfLot = sPnfHh == null ? null : sPnfHh.LotHome;
                if (sPnfHh == null || sPnfLot == null) throw new McpException("performernoshow_force: no active household with a home lot");
                if (sPnfHh.FamilyFunds < kPnfCost) throw new McpException("performernoshow_force: active household has less than " + kPnfCost + " (EA's steal branch, not the bill)");
                sPnfBase = null; sPnfAfter = null; sPnfDone = false;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = sPnfHh.Name; r["lot"] = sPnfLot.Name; r["funds"] = sPnfHh.FamilyFunds;
                return r;
            }
            if (sPnfHh == null || sPnfLot == null) throw new McpException("performernoshow_force: run op setup first");
            if (op == "trigger")
            {
                PerformerSituation p = (PerformerSituation)FormatterServices.GetUninitializedObject(typeof(PerformerSituation));
                PnfField(typeof(PerformerSituation), "mLot").SetValue(p, sPnfLot);
                PnfField(typeof(PerformerSituation), "Cost").SetValue(p, kPnfCost);
                PerformerSituation.ShowSituation show = (PerformerSituation.ShowSituation)FormatterServices.GetUninitializedObject(typeof(PerformerSituation.ShowSituation));
                PnfField(typeof(PerformerSituation.ShowSituation), "Parent").SetValue(show, p);
                MethodInfo failed = typeof(PerformerSituation.ShowSituation).GetMethod("Failed", kPnfAll);
                if (failed == null) throw new McpException("performernoshow_force: ShowSituation.Failed not found");
                int funds = sPnfHh.FamilyFunds;
                sPnfThrew = null;
                sPnfBase = (int[])PnfCounters().Clone();
                PnfFailedFn failedFn = (PnfFailedFn)Delegate.CreateDelegate(typeof(PnfFailedFn), show, failed);  // bind-ok: private non-virtual method of ShowSituation; MethodInfo.Invoke on the swapped body throws TargetException
                try { failedFn(null, 0f); }
                catch (Exception e) { sPnfThrew = e.GetType().Name; }  // a delegate call throws EA's exception itself (no TargetInvocationException wrap)
                finally
                {
                    sPnfAfter = (int[])PnfCounters().Clone();
                    sPnfBilled = funds - sPnfHh.FamilyFunds;
                    if (sPnfBilled != 0) sPnfHh.ModifyFamilyFunds(sPnfBilled);  // the arm's bill given back
                    sPnfDone = true;
                }
                Dictionary<string, object> t = Util.Obj();
                t["billed"] = sPnfBilled; t["threw_after"] = sPnfThrew;
                return t;
            }
            if (op != "read") throw new McpException("performernoshow_force: op setup|trigger|read");
            if (!sPnfDone) throw new McpException("performernoshow_force: run op trigger before read");
            int would = sPnfAfter[kPnfWould] - sPnfBase[kPnfWould], fixd = sPnfAfter[kPnfNpc] - sPnfBase[kPnfNpc] + sPnfAfter[kPnfHh] - sPnfBase[kPnfHh];
            int err = sPnfAfter[kPnfErr] - sPnfBase[kPnfErr];
            bool? on = ModOn("performernoshow");
            string verdict = err > 0 ? "NOBUG" : sPnfBilled == kPnfCost && would > 0 && fixd == 0 ? "BROKEN" : sPnfBilled == 0 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "performernoshow force (switch " + (on == true ? "on" : "off") + "): " + sPnfHh.Name + " home, show start failed, billed "
                + sPnfBilled + " of " + kPnfCost + " (given back)" + (sPnfThrew != null ? ", EA's leave callback then threw " + sPnfThrew : "")
                + "; would " + would + ", skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_24560"] = would; res["fixed_24561_24562"] = fixd; res["errors_24563"] = err;
            return res;
        }
    }
}

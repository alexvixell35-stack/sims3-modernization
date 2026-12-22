using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // renopurchaseflush_force (repro renopurchaseflush-force, docs/4902): EA's ExitBuildBuyMode skips the purchase flush during
    // an Interior Designer renovation and never clears GameObject.sNewPurchases / sFundsDeltaInBuildBuy, so the next normal
    // exit depreciates and reports the client's objects as the player's purchases.
    //   {op: "seed"}  in build/buy (after buy_open): what a renovation session leaves at its exit. One object on the lot goes
    //                 into sNewPurchases (what OnHandToolPickupBase does for a catalog placement), the funds delta gets -123
    //                 (what Household.SetFamilyFunds does while build/buy is on), and InteriorDesigner's private static
    //                 sActiveRenovation is set to a stand-in Renovation (its Specification has no lot, so BuildBuyModel's
    //                 InteriorDesignerModel answers null; the setter is bypassed, so no renovation event handler runs).
    //                 Only ExitBuildBuyMode's `ActiveRenovation == null` test reads it: EA then takes the renovation branch.
    //   {op: "read"}  in live mode after buy_close: the stand-in is removed first; then line "renopurchaseflush force (switch
    //                 off|on): purchase list left L, funds delta D ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = state left for
    //                 the next session (would 43020 up); FIXED = dropped (fixed 43021 up).
    //   {op: "undo"}  removes the stand-in and drops what the off arm left (so no later exit sends events for it).
    public static partial class Handlers
    {
        static void RegisterForceRenoPurchaseFlush() { Dispatcher.Register("renopurchaseflush_force", ForceRenoPurchaseFlush); }

        static object sRpfStandIn;
        static int[] sRpfBase;
        const int kRpfWouldA = 43020, kRpfFixedA = 43021, kRpfErrA = 43022, kRpfObjA = 43023;
        const BindingFlags kRpfStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kRpfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] RpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRpfObjA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo RpfField(Type t, string n, BindingFlags f)
        {
            FieldInfo fi = t.GetField(n, f);
            if (fi == null) throw new McpException("renopurchaseflush_force: " + t.Name + "." + n + " not found");
            return fi;
        }

        static void RpfRemoveStandIn()
        {
            FieldInfo ar = RpfField(typeof(InteriorDesigner), "sActiveRenovation", kRpfStatic);
            if (sRpfStandIn != null && ReferenceEquals(ar.GetValue(null), sRpfStandIn)) ar.SetValue(null, null);
            sRpfStandIn = null;
        }

        static object ForceRenoPurchaseFlush(Args a)
        {
            string op = a.Str("op", "read");
            FieldInfo np = RpfField(typeof(GameObject), "sNewPurchases", kRpfStatic);
            FieldInfo pk = RpfField(typeof(GameObject), "sObjectsPickedUpInBuildBuy", kRpfStatic);
            if (op == "seed")
            {
                if (!LotManager.sIsBuildBuyModeOn) throw new McpException("renopurchaseflush_force: seed runs in build/buy (buy_open first)");
                FieldInfo ar = RpfField(typeof(InteriorDesigner), "sActiveRenovation", kRpfStatic);
                if (ar.GetValue(null) != null) throw new McpException("renopurchaseflush_force: a real renovation is active; not touching it");
                Lot lot = LotManager.ActiveLot;
                GameObject obj = null;
                if (lot != null) foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && !(g is Sims3.Gameplay.Actors.Sim)) { obj = g; break; }
                if (obj == null) throw new McpException("renopurchaseflush_force: no object on the active lot");
                List<GameObject> list = np.GetValue(null) as List<GameObject>;
                if (list == null) { list = new List<GameObject>(); np.SetValue(null, list); }
                if (!list.Contains(obj)) list.Add(obj);
                GameObject.sFundsDeltaInBuildBuy += -123f;
                object ren = FormatterServices.GetUninitializedObject(typeof(InteriorDesigner.Renovation));
                RpfField(typeof(Job), "Specification", kRpfInst).SetValue(ren, FormatterServices.GetUninitializedObject(typeof(JobCreationSpec)));
                ar.SetValue(null, ren);
                sRpfStandIn = ren;
                sRpfBase = (int[])RpfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["object"] = obj.GetType().Name; r["new_purchases"] = list.Count; r["funds_delta"] = GameObject.sFundsDeltaInBuildBuy;
                return r;
            }
            if (op == "read")
            {
                RequireLive();
                RpfRemoveStandIn();
                if (sRpfBase == null) throw new McpException("renopurchaseflush_force: run op seed (in build/buy) first");
                List<GameObject> list = np.GetValue(null) as List<GameObject>;
                float delta = GameObject.sFundsDeltaInBuildBuy;
                bool left = list != null || pk.GetValue(null) != null || delta != 0f;
                int[] c = RpfCounters();
                int would = c[kRpfWouldA] - sRpfBase[kRpfWouldA], fixd = c[kRpfFixedA] - sRpfBase[kRpfFixedA], err = c[kRpfErrA] - sRpfBase[kRpfErrA];
                bool? on = ModOn("renopurchaseflush");
                string verdict = err > 0 ? "NOBUG" : left && would > 0 && fixd == 0 ? "BROKEN" : !left && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "renopurchaseflush force (switch " + (on == true ? "on" : "off") + "): renovation-branch exit; purchase list left "
                    + (list == null ? "none" : list.Count.ToString()) + ", funds delta " + delta + ", would " + would + ", dropped " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_43020"] = would; res["fixed_43021"] = fixd; res["errors_43022"] = err;
                return res;
            }
            if (op == "undo")
            {
                RpfRemoveStandIn();
                bool had = np.GetValue(null) != null || GameObject.sFundsDeltaInBuildBuy != 0f;
                if (!LotManager.sIsBuildBuyModeOn) { np.SetValue(null, null); pk.SetValue(null, null); GameObject.sFundsDeltaInBuildBuy = 0f; }
                Dictionary<string, object> u = Util.Obj();
                u["dropped"] = had;
                return u;
            }
            throw new McpException("renopurchaseflush_force: op seed|read|undo");
        }
    }
}

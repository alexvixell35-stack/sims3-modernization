using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // fvstandalarm_force (repro fvstandalarm-force, docs/4901): every placement of a newly bought fruit and veg stand adds one
    // more daily consignment alarm (EA's OnPlacedInWorldHandler stays subscribed and never removes the old alarm).
    //   {op: "setup"}   takes a FruitVeggieStand on the active lot (the repro buys one with buy_object first); if it holds no
    //                   daily alarm yet, raises the engine's placed-in-lot callback once for it (its first placement).
    //   {op: "trigger"} raises the engine's own placed-in-lot callback (World.OnObjectPlacedInLot, private static) for the
    //                   stand: what moving it in buy mode does. Daily alarms whose callback targets the stand are counted
    //                   before and after; counters are taken around the call.
    //   {op: "read"}    line "fvstandalarm force (switch off|on): alarms before B after A ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = one more alarm (would 43010 up); FIXED = still one (fixed 43011 up).
    //   {op: "dispose"} destroys the stand (as selling it does).
    //   {op: "gone"}    line "fvstandalarm gone: alarms left N, handler left M".
    public static partial class Handlers
    {
        static void RegisterForceFvStandAlarm() { Dispatcher.Register("fvstandalarm_force", ForceFvStandAlarm); }

        static FruitVeggieStand sFvaS;
        static int[] sFvaBase, sFvaAfter;
        static int sFvaBefore = -1, sFvaAfterN = -1;
        const int kFvaWouldA = 43010, kFvaFixedA = 43011, kFvaErrA = 43012, kFvaRemovedA = 43013;
        const BindingFlags kFvaInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kFvaStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FvaCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFvaRemovedA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // Live timers in AlarmManager.Global whose callback targets o.
        static int FvaAlarmsFor(object o)
        {
            AlarmManager m = AlarmManager.Global;
            FieldInfo tf = m == null ? null : typeof(AlarmManager).GetField("mTimers", kFvaInst);
            IDictionary d = tf == null ? null : tf.GetValue(m) as IDictionary;
            if (d == null) throw new McpException("fvstandalarm_force: AlarmManager.mTimers not readable");
            int n = 0;
            foreach (object list in d.Values)
                foreach (object t in (IEnumerable)list)
                {
                    FieldInfo cb = t.GetType().GetField("CallBack", kFvaInst);
                    Delegate del = cb == null ? null : cb.GetValue(t) as Delegate;
                    if (del != null && ReferenceEquals(del.Target, o)) n++;
                }
            return n;
        }

        static int FvaHandlersFor(object o)
        {
            FieldInfo fi = typeof(World).GetField("sOnObjectPlacedInLotEventHandler", kFvaStatic);
            Delegate d = fi == null ? null : fi.GetValue(null) as Delegate;
            int n = 0;
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (ReferenceEquals(x.Target, o)) n++;
            return n;
        }

        static void FvaRaise(FruitVeggieStand s)
        {
            MethodInfo raise = typeof(World).GetMethod("OnObjectPlacedInLot", kFvaStatic, null, new Type[] { typeof(ulong), typeof(ulong) }, null);
            if (raise == null) throw new McpException("fvstandalarm_force: World.OnObjectPlacedInLot not found");
            raise.Invoke(null, new object[] { s.ObjectId.Value, s.LotCurrent == null ? 0UL : s.LotCurrent.LotId });
        }

        static object ForceFvStandAlarm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Lot lot = LotManager.ActiveLot;
                if (lot == null) throw new McpException("fvstandalarm_force: no active lot");
                FruitVeggieStand s = null;
                foreach (FruitVeggieStand x in lot.GetObjects<FruitVeggieStand>()) if (x != null && !x.HasBeenDestroyed && !x.InInventory) { s = x; break; }
                if (s == null) throw new McpException("fvstandalarm_force: no FruitVeggieStand on the active lot (buy_object type FruitVeggieStand first; store content installed?)");
                bool first = false;
                if (FvaAlarmsFor(s) == 0) { if (FvaHandlersFor(s) == 0) throw new McpException("fvstandalarm_force: the stand has no alarm and no placed-in-lot handler (it was loaded, not bought)"); FvaRaise(s); first = true; }
                sFvaS = s; sFvaBase = (int[])FvaCounters().Clone(); sFvaAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["stand"] = s.ObjectId.Value.ToString("X"); r["first_placement_raised"] = first; r["alarms"] = FvaAlarmsFor(s); r["handlers"] = FvaHandlersFor(s);
                return r;
            }
            if (sFvaS == null) throw new McpException("fvstandalarm_force: run op setup first");
            if (op == "trigger")
            {
                sFvaBefore = FvaAlarmsFor(sFvaS);
                sFvaBase = (int[])FvaCounters().Clone();
                FvaRaise(sFvaS);
                sFvaAfter = (int[])FvaCounters().Clone();
                sFvaAfterN = FvaAlarmsFor(sFvaS);
                Dictionary<string, object> t = Util.Obj();
                t["alarms_before"] = sFvaBefore; t["alarms_after"] = sFvaAfterN;
                return t;
            }
            if (op == "read")
            {
                if (sFvaAfter == null) throw new McpException("fvstandalarm_force: run op trigger before read");
                int[] c = sFvaAfter;
                int would = c[kFvaWouldA] - sFvaBase[kFvaWouldA], fixd = c[kFvaFixedA] - sFvaBase[kFvaFixedA], err = c[kFvaErrA] - sFvaBase[kFvaErrA];
                bool? on = ModOn("fvstandalarm");
                string verdict = err > 0 ? "NOBUG" : sFvaAfterN == sFvaBefore + 1 && would > 0 && fixd == 0 ? "BROKEN"
                    : sFvaAfterN == sFvaBefore && sFvaAfterN >= 1 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "fvstandalarm force (switch " + (on == true ? "on" : "off") + "): stand placed again; daily alarms before " + sFvaBefore
                    + " after " + sFvaAfterN + ", would " + would + ", old removed " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_43010"] = would; res["fixed_43011"] = fixd; res["errors_43012"] = err;
                return res;
            }
            if (op == "dispose")
            {
                sFvaBase = (int[])FvaCounters().Clone();
                sFvaS.Destroy();
                Dictionary<string, object> d = Util.Obj();
                d["destroyed"] = true;
                return d;
            }
            if (op == "gone")
            {
                Dictionary<string, object> g = Util.Obj();
                g["line"] = "fvstandalarm gone: destroyed " + sFvaS.HasBeenDestroyed + ", alarms left " + FvaAlarmsFor(sFvaS) + ", handler left " + FvaHandlersFor(sFvaS)
                    + ", removed " + (FvaCounters()[kFvaRemovedA] - sFvaBase[kFvaRemovedA]);
                return g;
            }
            throw new McpException("fvstandalarm_force: op setup|trigger|read|dispose|gone");
        }
    }
}

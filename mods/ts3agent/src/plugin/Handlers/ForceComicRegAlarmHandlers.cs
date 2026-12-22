using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // comicregalarm_force (repro comicregalarm-force, docs/5401): every comic register's OnStartup adds one more global daily
    // magic-hour alarm (EA's HobbyShopRegister keeps one static handle and overwrites it).
    //   {op: "setup"}   takes a HobbyShopRegister on the active lot (the repro buys one with buy_object first) and counts the
    //                   global alarms whose callback is HobbyShopRegister.OnMagicHourAlarm.
    //   {op: "trigger"} runs the register's OnStartup again (what each register does at a load, and a bought one at once);
    //                   alarms counted before and after, counters taken around the call.
    //   {op: "read"}    line "comicregalarm force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = one more alarm (would 46010 up); FIXED = one alarm in total (fixed 46011 up).
    //   {op: "dispose"} destroys every comic register on the active lot.
    //   {op: "gone"}    line "comicregalarm gone: registers left N, alarms left M, last removed K; GONE|KEPT|STUCK"
    //                   (GONE: none left and no alarm; KEPT: registers elsewhere and one alarm).
    public static partial class Handlers
    {
        delegate void CraStartFn();
        static void RegisterForceComicRegAlarm() { Dispatcher.Register("comicregalarm_force", ForceComicRegAlarm); }

        static HobbyShopRegister sCraR;
        static int[] sCraBase, sCraAfter;
        static int sCraBefore = -1, sCraAfterN = -1;
        const int kCraWouldA = 46010, kCraFixedA = 46011, kCraErrA = 46012, kCraLastA = 46013;
        const BindingFlags kCraAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] CraCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCraLastA + 1) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int CraAlarms()
        {
            MethodInfo cbm = typeof(HobbyShopRegister).GetMethod("OnMagicHourAlarm", kCraAll);
            FieldInfo tf = typeof(AlarmManager).GetField("mTimers", kCraAll);
            IDictionary d = tf == null || AlarmManager.Global == null ? null : tf.GetValue(AlarmManager.Global) as IDictionary;
            if (d == null || cbm == null) throw new McpException("comicregalarm_force: AlarmManager.mTimers / OnMagicHourAlarm not readable");
            int n = 0;
            foreach (object list in d.Values)
                foreach (object t in (IEnumerable)list)
                {
                    FieldInfo cb = t.GetType().GetField("CallBack", kCraAll);
                    Delegate del = cb == null ? null : cb.GetValue(t) as Delegate;
                    if (del != null && del.Method == cbm) { n++; break; }
                }
            return n;
        }

        static int CraRegisters()
        {
            int n = 0;
            foreach (HobbyShopRegister r in Sims3.Gameplay.Queries.GetObjects<HobbyShopRegister>()) if (r != null && !r.HasBeenDestroyed) n++;
            return n;
        }

        static object ForceComicRegAlarm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Lot lot = LotManager.ActiveLot;
                if (lot == null) throw new McpException("comicregalarm_force: no active lot");
                sCraR = null;
                foreach (HobbyShopRegister x in lot.GetObjects<HobbyShopRegister>()) if (x != null && !x.HasBeenDestroyed && !x.InInventory) { sCraR = x; break; }
                if (sCraR == null) throw new McpException("comicregalarm_force: no HobbyShopRegister on the active lot (buy_object type HobbyShopRegister first)");
                sCraAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["register"] = sCraR.ObjectId.Value.ToString("X"); r["registers"] = CraRegisters(); r["alarms"] = CraAlarms();
                return r;
            }
            if (op == "dispose")
            {
                Lot lot = LotManager.ActiveLot;
                sCraBase = (int[])CraCounters().Clone();
                int n = 0;
                if (lot != null) foreach (HobbyShopRegister x in lot.GetObjects<HobbyShopRegister>()) if (x != null && !x.HasBeenDestroyed) { x.Destroy(); n++; }
                Dictionary<string, object> d = Util.Obj();
                d["destroyed"] = n;
                return d;
            }
            if (op == "gone")
            {
                if (sCraBase == null) throw new McpException("comicregalarm_force: run op dispose first");
                int regs = CraRegisters(), al = CraAlarms(), last = CraCounters()[kCraLastA] - sCraBase[kCraLastA];
                string v = regs == 0 && al == 0 && last > 0 ? "GONE" : regs > 0 && al == 1 ? "KEPT" : "STUCK";
                Dictionary<string, object> g = Util.Obj();
                g["line"] = "comicregalarm gone: registers left " + regs + ", alarms left " + al + ", last removed " + last + "; " + v;
                return g;
            }
            if (sCraR == null) throw new McpException("comicregalarm_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo st = typeof(HobbyShopRegister).GetMethod("OnStartup", kCraAll, null, Type.EmptyTypes, null);
                sCraBefore = CraAlarms();
                sCraBase = (int[])CraCounters().Clone();
                ((CraStartFn)Delegate.CreateDelegate(typeof(CraStartFn), sCraR, st))();  // bind-ok: EA's concrete HobbyShopRegister.OnStartup (hooked by a fix: MethodInfo.Invoke throws TargetException)
                sCraAfter = (int[])CraCounters().Clone();
                sCraAfterN = CraAlarms();
                Dictionary<string, object> t = Util.Obj();
                t["alarms_before"] = sCraBefore; t["alarms_after"] = sCraAfterN;
                return t;
            }
            if (op == "read")
            {
                if (sCraAfter == null) throw new McpException("comicregalarm_force: run op trigger before read");
                int would = sCraAfter[kCraWouldA] - sCraBase[kCraWouldA], fixd = sCraAfter[kCraFixedA] - sCraBase[kCraFixedA], err = sCraAfter[kCraErrA] - sCraBase[kCraErrA];
                bool? on = ModOn("comicregalarm");
                string verdict = err > 0 ? "NOBUG" : sCraAfterN == sCraBefore + 1 && sCraBefore >= 1 && would > 0 && fixd == 0 ? "BROKEN"
                    : sCraAfterN == 1 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "comicregalarm force (switch " + (on == true ? "on" : "off") + "): register started again; magic-hour alarms before " + sCraBefore
                    + " after " + sCraAfterN + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_46010"] = would; res["fixed_46011"] = fixd; res["errors_46012"] = err;
                return res;
            }
            throw new McpException("comicregalarm_force: op setup|trigger|read|dispose|gone");
        }
    }
}

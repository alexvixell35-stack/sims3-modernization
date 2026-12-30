using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Test only (docs/handoff/recskip-player-path-gates-1224.md, live gate jobs): drive one RecordSkip player-path gate from a
    // game task (the gates yield) and print one "recskip: gatetest ..." line. Acts on community lots with no household and no
    // player Sim on them only; move-in creates an empty household, so unsaved test games only.
    //   recskip_gate {op: join|buy|build|buildmode|pair|venue|bulldoze|movein}    starts
    //   recskip_gate {}                                                           {done, line} of the last start
    //   outbefore/outafter  records still out for the lot     objs=before/at gate return/100 frames later (joined=1: at == later > before)
    //   refreshed=1 the lot left the value-refresh list       ticked=1 CbStep ran after this op's page-in
    public static partial class Handlers
    {
        static Dictionary<string, object> sRgLast;

        static void RegisterRecSkipGate() { Dispatcher.Register("recskip_gate", RecSkipGate); }

        static object RgCall(string name, params object[] a)
        {
            Type f = FindType("Ts3Fixes.Fixes");
            MethodInfo m = f == null ? null : f.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new McpException("no Ts3Fixes.Fixes." + name + " in this build");
            return m.Invoke(null, a);
        }

        static FieldInfo RgField(string name)
        {
            Type f = FindType("Ts3Fixes.Fixes");
            FieldInfo x = f == null ? null : f.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            if (x == null) throw new McpException("no Ts3Fixes.Fixes." + name + " in this build");
            return x;
        }

        static int RgPaged()
        {
            Type t = FindType("Ts3Fixes.RecSkipNative");
            return (int)t.GetMethod("Stat", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, new object[] { 3 });
        }

        static int RgOut(Lot l) { return (int)RgCall("RsOutOf", l.LotId); }
        static int RgObjs(Lot l) { return l.GetObjects<Sims3.Gameplay.Abstracts.GameObject>().Length; }

        static Lot RgPick()
        {
            foreach (Lot l in LotManager.AllLots)
                if ((bool)RgCall("RsLotOk", l) && !(bool)RgCall("RsHasPlayerSim", l) && RgOut(l) > 0) return l;
            return null;
        }

        static object RecSkipGate(Args a)
        {
            if (!a.Has("op")) { if (sRgLast == null) throw new McpException("no recskip_gate yet"); return sRgLast; }
            if (sRgLast != null && !(bool)sRgLast["done"]) throw new McpException("recskip_gate is still running");
            string op = a.Str("op");
            if (Array.IndexOf(new string[] { "join", "buy", "build", "buildmode", "pair", "venue", "bulldoze", "movein" }, op) < 0) throw new McpException("unknown op " + op);
            Dictionary<string, object> r = Util.Obj();
            r["done"] = false; r["line"] = "";
            sRgLast = r;
            RunAsync("recskip_gate " + op, delegate
            {
                string line = "recskip: gatetest " + op + " none";
                try { line = RgRun(op) ?? line; }
                catch (Exception e) { line = "recskip: gatetest " + op + " threw " + DescribeError(e); throw; }
                finally { RgCall("DiagLine", line); r["line"] = line; r["done"] = true; }
            });
            return r;
        }

        static string RgRun(string op)
        {
            // lot-less build mode: EA's mode lot (the selected Sim's) must pass although other lots have records out
            Lot lot = op == "buildmode" ? null : RgPick();
            if (lot == null && op != "buildmode") return null;
            RgCall("RsRefreshPaged");   // puts the lot on the refresh list, as the gate's own first look would
            System.Collections.IList waiting = (System.Collections.IList)RgField("sRsOutLots").GetValue(null);
            int before = lot == null ? 0 : RgOut(lot), objs = lot == null ? 0 : RgObjs(lot), paged = RgPaged();
            bool listed = lot != null && waiting.Contains(lot.LotId);
            RgField("sRsLast").SetValue(null, "none");
            string extra = "";
            if (op == "join") RgCall("RsGateId", lot.LotId, "join", false);   // the gate alone: nothing of EA's runs between it and the count
            else if (op == "buy") GameStates.TransitionToBuyMode(lot, null);
            else if (op == "build") GameStates.TransitionToBuildMode(lot, null);
            else if (op == "buildmode") GameStates.TransitionToBuildMode();
            else if (op == "bulldoze") lot.Bulldoze(true, true, false, true);
            else if (op == "venue")
            {
                object mgr = Household.ActiveHousehold.RealEstateManager;
                mgr.GetType().GetMethod("PurchaseVenue", new Type[] { typeof(Lot), typeof(bool) }).Invoke(mgr, new object[] { lot, false });
            }
            else if (op == "movein")
            {
                try { lot.MoveIn(Household.Create(), false); }
                catch (Exception e) { extra = " movein-threw=" + e.GetType().Name; }   // EA may refuse a community lot after the gate
            }
            else if (op == "pair")
            {
                // a second gate on a complete lot, queued before the first gate yields
                Lot active = LotManager.ActiveLot;
                string second = "none";
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    Type core = FindType("Ts3Fixes.RecSkipEnsureCore");
                    bool w = (bool)core.GetMethod("Waiting").Invoke(null, new object[] { DateTime.UtcNow.Ticks / 10000 });
                    second = "waiting=" + (w ? "1" : "0") + " second=" + ((bool)RgCall("RsGate", active, "pair") ? "allow" : "block");
                }));
                RgCall("RsGateId", lot.LotId, "pair-first", false);
                for (int i = 0; i < 10 && second == "none"; i++) Simulator.Sleep(0);
                extra = " " + second;
            }
            int at = lot == null ? 0 : RgObjs(lot);
            string gate = (string)RgField("sRsLast").GetValue(null);
            for (int i = 0; i < 100; i++) Simulator.Sleep(0);   // frames, not game time: the game may be paused
            int later = lot == null ? 0 : RgObjs(lot), pagedNow = RgPaged();
            int threw = 0;
            foreach (object o in (List<object>)RgCall("RecentLog"))
                if (o is string && ((string)o).StartsWith("recskip:") && ((string)o).IndexOf(" threw ") >= 0) threw++;   // ring only, not in ts3native.log
            return "recskip: gatetest " + op + " lot=0x" + (lot == null ? 0UL : lot.LotId).ToString("X16") + " outbefore=" + before + " outafter=" + (lot == null ? 0 : RgOut(lot))
                + " gate=" + gate + " joined=" + (at == later && at > objs ? "1" : "0") + " objs=" + objs + "/" + at + "/" + later
                + " refreshed=" + (listed && !waiting.Contains(lot.LotId) ? "1" : "0")
                + " ticked=" + (pagedNow > paged && (int)RgField("sRsPgSeen").GetValue(null) == pagedNow ? "1" : "0")
                + " paused=" + (Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause ? "1" : "0")
                + " buildbuy=" + (GameStates.IsBuildBuyLikeState ? "1" : "0") + " ringthrew=" + threw + extra;
        }
    }
}

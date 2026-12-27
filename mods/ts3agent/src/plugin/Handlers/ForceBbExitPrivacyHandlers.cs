using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // bbexitprivacy_force (repro bbexitprivacy-force, docs/4903): EA's build/buy exit never asks for a door privacy update, so a
    // door left with the privacy route cost (moved out of a privacy room, or its room changed with the walls) keeps it.
    //   {op: "seed"}  in live mode: one door of the active lot gets EA's EnablePrivacy() while no privacy situation covers its
    //                 room (the state a door moved out of a showering Sim's bathroom keeps), or the lot has no privacy at all.
    //                 Counters remembered.
    //   {op: "read"}  in live mode after buy_open + buy_close: line "bbexitprivacy force (switch off|on): door cost C ...;
    //                 verdict: BROKEN|FIXED|NOBUG". BROKEN = still the privacy cost, no request (would 43030 up); FIXED = an
    //                 update was requested (fixed 43031 up) and the cost is back to normal or EA's update is still pending.
    //   {op: "undo"}  EA's DisablePrivacy() on the door (normal cost again).
    public static partial class Handlers
    {
        static void RegisterForceBbExitPrivacy() { Dispatcher.Register("bbexitprivacy_force", ForceBbExitPrivacy); }

        static Door sBxpDoor;
        static int[] sBxpBase;
        const int kBxpWouldA = 43030, kBxpFixedA = 43031, kBxpErrA = 43032, kBxpDoorsA = 43033;
        const BindingFlags kBxpStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kBxpInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] BxpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBxpDoorsA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static float BxpPrivacyCost()
        {
            FieldInfo f = typeof(Door).GetField("kPrivacyPortalCost", kBxpStatic);
            if (f == null) throw new McpException("bbexitprivacy_force: Door.kPrivacyPortalCost not found");
            return (float)f.GetValue(null);
        }

        static object ForceBbExitPrivacy(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "seed")
            {
                Lot lot = LotManager.ActiveLot;
                if (lot == null) throw new McpException("bbexitprivacy_force: no active lot");
                FieldInfo hf = typeof(Lot).GetField("mOnPortalPathPlanHandler", kBxpInst);
                if (hf != null && hf.GetValue(lot) != null) 
                {
                    // EA's own Sim.OnPortalPathPlan is always in the list; only a Sim who wants to be alone is in the way
                    bool any = false;
                    foreach (Delegate x in ((Delegate)hf.GetValue(lot)).GetInvocationList())
                    {
                        Sims3.Gameplay.Situations.PrivacySituation p = x.Target as Sims3.Gameplay.Situations.PrivacySituation;
                        if (p != null) { any = true; p.Exit(); }
                    }
                    if (any)
                    {
                        foreach (Sims3.Gameplay.Actors.Sim s in lot.GetSims()) if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                        throw new McpException("bbexitprivacy_force: a privacy situation on the lot has not ended yet");
                    }
                }
                Door d = null;
                foreach (Door x in lot.GetObjects<Door>()) if (x != null && !x.HasBeenDestroyed && !x.InInventory && !x.HasVelvetRopes) { d = x; break; }
                if (d == null) throw new McpException("bbexitprivacy_force: no door on the active lot");
                d.EnablePrivacy();
                if (d.PortalCost != BxpPrivacyCost()) throw new McpException("bbexitprivacy_force: EnablePrivacy did not set the privacy cost");
                sBxpDoor = d; sBxpBase = (int[])BxpCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["door"] = d.ObjectId.Value.ToString("X"); r["room"] = d.RoomId; r["cost"] = d.PortalCost;
                return r;
            }
            if (sBxpDoor == null || sBxpBase == null) throw new McpException("bbexitprivacy_force: run op seed first");
            if (op == "read")
            {
                int[] c = BxpCounters();
                int would = c[kBxpWouldA] - sBxpBase[kBxpWouldA], fixd = c[kBxpFixedA] - sBxpBase[kBxpFixedA], err = c[kBxpErrA] - sBxpBase[kBxpErrA];
                FieldInfo pf = typeof(Lot).GetField("mbNeedPrivacyUpdate", kBxpInst);
                Lot lot = sBxpDoor.LotCurrent;
                bool pending = pf != null && lot != null && (bool)pf.GetValue(lot);
                float cost = sBxpDoor.PortalCost;
                bool stale = cost == BxpPrivacyCost();
                bool? on = ModOn("bbexitprivacy");
                string verdict = err > 0 ? "NOBUG" : stale && !pending && would > 0 && fixd == 0 ? "BROKEN"
                    : (!stale || pending) && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "bbexitprivacy force (switch " + (on == true ? "on" : "off") + "): door cost " + cost + " after the build/buy exit, update pending "
                    + pending + ", would " + would + ", requested " + fixd + ", errors " + err + "; verdict: " + verdict;
                res["would_43030"] = would; res["fixed_43031"] = fixd; res["errors_43032"] = err;
                return res;
            }
            if (op == "undo")
            {
                if (!sBxpDoor.HasBeenDestroyed) sBxpDoor.DisablePrivacy();
                Dictionary<string, object> u = Util.Obj();
                u["cost"] = sBxpDoor.PortalCost;
                return u;
            }
            throw new McpException("bbexitprivacy_force: op seed|read|undo");
        }
    }
}

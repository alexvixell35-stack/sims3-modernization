using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes maidmoveoutreq (docs/2511): a household moving out through Lot.MoveOut (the step of
    // MoveHomeLot, StoryProgression moves and Household.MoveOut) leaves the maid's recurrent request on the emptied lot.
    // maidmoveoutreq_force {op: "setup"|"trigger"|"read"}:
    //   setup    picks the first residential lot of a known NPC household (not the active one, no virtual residents, no
    //            maid request yet) and books the maid there with EA's Maid.MakeServiceRequest (recurrent, not immediate).
    //   trigger  EA's Lot.MoveOut(household) on that lot (the hooked method).
    //   read     "line" = "maidmoveoutreq force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas, then
    //            puts things back with EA's own methods: Maid.ClearServiceForLot and Lot.MoveIn(household).
    // BROKEN: the maid request is still on the emptied lot; FIXED: it is gone.
    public static partial class Handlers
    {
        static void RegisterForceMaidMoveOutReq()
        {
            Dispatcher.Register("maidmoveoutreq_force", ForceMaidMoveOutReq);
        }

        static readonly int[] sFmmoSlots = { 14260, 13250, 13253 };  // would, fixed, errors
        static Lot sFmmoLot;
        static Household sFmmoHh;
        static bool sFmmoMovedOut;
        static int[] sFmmoBase;

        static int[] FmmoCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static object ForceMaidMoveOutReq(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            Maid maid = Maid.Instance;
            if (maid == null) throw new McpException("maidmoveoutreq_force: no maid service in this world");
            if (op == "setup")
            {
                Lot pick = null;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot || l.LotType != LotType.Residential) continue;
                    Household h = l.Household;
                    if (h == null || h == Household.ActiveHousehold || h == Household.NpcHousehold || l.VirtualSlotsFilled != 0) continue;
                    if (maid.IsServiceRequested(l)) continue;
                    pick = l;
                    break;
                }
                if (pick == null) throw new McpException("maidmoveoutreq_force: no NPC household lot without a maid request");
                maid.MakeServiceRequest(pick, true, ObjectGuid.InvalidObjectGuid);
                if (!maid.IsServiceRequested(pick)) throw new McpException("maidmoveoutreq_force: EA's MakeServiceRequest did not book the maid on " + pick.Name);
                sFmmoLot = pick; sFmmoHh = pick.Household; sFmmoMovedOut = false;
                int[] c = FmmoCounters();
                sFmmoBase = new int[sFmmoSlots.Length];
                for (int i = 0; i < sFmmoSlots.Length; i++) sFmmoBase[i] = c != null && c.Length > sFmmoSlots[i] ? c[sFmmoSlots[i]] : 0;
                r["line"] = "maidmoveoutreq force setup: maid booked on " + pick.Name + " (" + sFmmoHh.Name + ")";
                return r;
            }
            if (sFmmoLot == null) throw new McpException("maidmoveoutreq_force: run op setup first");
            if (op == "trigger")
            {
                Household left = sFmmoLot.MoveOut(sFmmoHh);
                if (left != sFmmoHh) throw new McpException("maidmoveoutreq_force: EA's Lot.MoveOut did not move " + sFmmoHh.Name + " out");
                sFmmoMovedOut = true;
                r["line"] = "maidmoveoutreq force trigger: " + sFmmoHh.Name + " moved out of " + sFmmoLot.Name;
                return r;
            }
            if (!sFmmoMovedOut) throw new McpException("maidmoveoutreq_force: run op trigger first");
            bool? on = ModOn("maidmoveoutreq");
            bool still = maid.IsServiceRequested(sFmmoLot);
            bool empty = sFmmoLot.Household == null;
            string verdict = !empty ? "NOBUG" : still ? "BROKEN" : "FIXED";
            int[] cc = FmmoCounters();
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFmmoSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFmmoSlots[i] ? cc[sFmmoSlots[i]] : 0) - sFmmoBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFmmoSlots[i] + " +" + d;
            }
            r["line"] = "maidmoveoutreq force (switch " + (on == true ? "on" : "off") + "): " + sFmmoHh.Name + " moved out of " + sFmmoLot.Name
                + ", lot empty " + empty + ", maid request " + (still ? "still there" : "gone") + "; " + deltas + "; verdict: " + verdict;
            // put things back (EA's own methods): the request off, the household home again
            if (still) maid.ClearServiceForLot(sFmmoLot);
            if (sFmmoLot.Household == null) sFmmoLot.MoveIn(sFmmoHh);
            r["restored"] = sFmmoLot.Household == sFmmoHh;
            sFmmoMovedOut = false;
            return r;
        }
    }
}

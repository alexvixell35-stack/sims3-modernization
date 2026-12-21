using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes repomanlot (docs/2515): the repo man's arrival states read Lot.Household, not the household
    // he came for; a move-out during his WaitToRoute hour leaves him on an empty lot (NullReferenceException in
    // InitialRepomanNotifications.Init, then RouteToLot with no timer). repomanlot_force {op: "setup"|"trigger"|"read"}:
    //   setup    an NPC household lot and a free NPC adult (known non-active household, not selectable or selected): EA's
    //            RepomanSituation constructor (WaitToRoute) for that lot, then EA's Lot.MoveOut of the household.
    //   trigger  EA's arrival state: SetState(new InitialRepomanNotifications) (its Init is the hooked method); an
    //            exception from EA's Init is caught and reported.
    //   read     "line" = "repomanlot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas, then
    //            EA's Exit() on the situation and Lot.MoveIn(household) put things back.
    // BROKEN: EA's Init threw or he stays in the arrival state on the empty lot; FIXED: EA's Leave state took over.
    public static partial class Handlers
    {
        static void RegisterForceRepomanLot()
        {
            Dispatcher.Register("repomanlot_force", ForceRepomanLot);
        }

        static readonly int[] sFrlSlots = { 14290, 13290, 13292 };  // would, fixed, errors
        static RepomanSituation sFrlSit;
        static Lot sFrlLot;
        static Household sFrlHh;
        static string sFrlThrew;
        static bool sFrlArrived;
        static int[] sFrlBase;

        static int[] FrlCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static object ForceRepomanLot(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                if (Repoman.Instance == null) throw new McpException("repomanlot_force: no repo man service in this world");
                Lot lot = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && !l.IsWorldLot && l.LotType == LotType.Residential && l.Household != null && l.Household != Household.ActiveHousehold
                        && l.Household != Household.NpcHousehold && l.VirtualSlotsFilled == 0) { lot = l; break; }
                if (lot == null) throw new McpException("repomanlot_force: no NPC household lot");
                Sim worker = null;
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove
                        && !s.IsSelectable && s != PlumbBob.SelectedActor && s.Household != null && s.Household != Household.ActiveHousehold
                        && s.Household != lot.Household && s.Service == null && ServiceSituation.FindServiceSituationInvolving(s) == null) { worker = s; break; }
                if (worker == null) throw new McpException("repomanlot_force: no free NPC adult");
                Household hh = lot.Household;
                RepomanSituation sit = new RepomanSituation(Repoman.Instance, lot, worker, 0);
                if (!(sit.Child is RepomanSituation.WaitToRoute)) throw new McpException("repomanlot_force: EA's RepomanSituation is not in WaitToRoute");
                if (lot.MoveOut(hh) != hh || lot.Household != null) throw new McpException("repomanlot_force: EA's Lot.MoveOut did not empty " + lot.Name);
                sFrlSit = sit; sFrlLot = lot; sFrlHh = hh; sFrlThrew = null; sFrlArrived = false;
                int[] c = FrlCounters();
                sFrlBase = new int[sFrlSlots.Length];
                for (int i = 0; i < sFrlSlots.Length; i++) sFrlBase[i] = c != null && c.Length > sFrlSlots[i] ? c[sFrlSlots[i]] : 0;
                r["line"] = "repomanlot force setup: repo man " + worker.FullName + " waiting for " + hh.Name + ", who moved out of " + lot.Name;
                return r;
            }
            if (sFrlSit == null) throw new McpException("repomanlot_force: run op setup first");
            if (op == "trigger")
            {
                try { sFrlSit.SetState(new RepomanSituation.InitialRepomanNotifications(sFrlSit)); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFrlThrew = e.GetType().Name; }
                sFrlArrived = true;
                r["line"] = "repomanlot force trigger: arrival state set" + (sFrlThrew != null ? ", EA threw " + sFrlThrew : "");
                return r;
            }
            if (!sFrlArrived) throw new McpException("repomanlot_force: run op trigger first");
            bool? on = ModOn("repomanlot");
            Type child = sFrlSit.Child != null ? sFrlSit.Child.GetType() : null;
            bool left = sFrlSit.Child is RepomanSituation.Leave || sFrlSit.SituationExited;
            string verdict = left && sFrlThrew == null ? "FIXED" : sFrlThrew != null || sFrlSit.Child is RepomanSituation.InitialRepomanNotifications ? "BROKEN" : "NOBUG";
            int[] cc = FrlCounters();
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFrlSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFrlSlots[i] ? cc[sFrlSlots[i]] : 0) - sFrlBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFrlSlots[i] + " +" + d;
            }
            r["line"] = "repomanlot force (switch " + (on == true ? "on" : "off") + "): arrived on the empty lot " + sFrlLot.Name + ", "
                + (sFrlThrew != null ? "EA threw " + sFrlThrew + ", " : "") + "state " + (child != null ? child.Name : "none") + "; " + deltas + "; verdict: " + verdict;
            if (!sFrlSit.SituationExited) sFrlSit.Exit();
            if (sFrlLot.Household == null) sFrlLot.MoveIn(sFrlHh);
            r["restored"] = sFrlLot.Household == sFrlHh;
            sFrlSit = null;
            return r;
        }
    }
}

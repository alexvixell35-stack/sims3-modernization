using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for ts3fixes burglarstuck (docs/2512): a police situation that ends by any path but its own Leave leaves
    // an arrested burglar waiting (WaitToBeApprehended / WaitByCar) for good. burglarstuck_force {op: "setup"|"trigger"|"read"}:
    //   setup    two NPCs (known non-active household, not selectable or selected, young adult or older, in no service
    //            situation): EA's BurglarSituation constructor on an NPC household's lot for the burglar, EA's
    //            SetToWaitToBeApprehendedState (the arrested state), and EA's PoliceSituation constructor for the cop with
    //            its mBurglar set to him (the field EA's ArrestingBurglar state sets).
    //   trigger  EA's Situation.Exit() on the police situation (CleanUp runs, the hooked method); not its Leave.
    //   read     "line" = "burglarstuck force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas, then
    //            ends a burglar situation still waiting with EA's Exit() so the NPC is free again.
    // BROKEN: the burglar is still in WaitToBeApprehended; FIXED: EA's LeaveUnsuccessful state took over, or has ended by the read.
    public static partial class Handlers
    {
        static void RegisterForceBurglarStuck()
        {
            Dispatcher.Register("burglarstuck_force", ForceBurglarStuck);
        }

        static readonly int[] sFbsSlots = { 14270, 13260, 13263 };  // would, fixed, errors
        static Sim sFbsBurglar, sFbsCop;
        static PoliceSituation sFbsPolice;
        static bool sFbsEnded;
        static int[] sFbsBase;

        static int[] FbsCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static bool FbsNpc(Sim s, Sim not)
        {
            return s != null && s != not && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove
                && s.SimDescription.IsHuman && !s.IsSelectable && s != PlumbBob.SelectedActor && s.Household != null
                && s.Household != Household.ActiveHousehold && s.Service == null && s.InWorld
                && ServiceSituation.FindServiceSituationInvolving(s) == null;
        }

        static object ForceBurglarStuck(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Type tBurglar = typeof(BurglarSituation).Assembly.GetType("Sims3.Gameplay.Services.Burglar");  // internal class
                PropertyInfo pInst = tBurglar != null ? tBurglar.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                Service burglarService = pInst != null ? pInst.GetValue(null, null) as Service : null;
                if (burglarService == null || Police.Instance == null) throw new McpException("burglarstuck_force: no burglar or police service in this world");
                Lot lot = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && !l.IsWorldLot && l.LotType == LotType.Residential && l.Household != null && l.Household != Household.ActiveHousehold) { lot = l; break; }
                if (lot == null) throw new McpException("burglarstuck_force: no NPC household lot");
                Sim burglar = null, cop = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (burglar == null && FbsNpc(s, null)) burglar = s;
                    else if (cop == null && FbsNpc(s, burglar)) cop = s;
                    if (burglar != null && cop != null) break;
                }
                if (burglar == null || cop == null) throw new McpException("burglarstuck_force: need two free NPC adults in the world");
                FieldInfo fBurglar = typeof(PoliceSituation).GetField("mBurglar", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (fBurglar == null) throw new McpException("burglarstuck_force: PoliceSituation.mBurglar not found");
                new BurglarSituation(burglarService, lot, burglar, 0);
                BurglarSituation.SetToWaitToBeApprehendedState(burglar);
                BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(burglar) as BurglarSituation;
                if (b == null || !(b.Child is BurglarSituation.WaitToBeApprehended))
                    throw new McpException("burglarstuck_force: EA did not put " + burglar.FullName + " in BurglarSituation.WaitToBeApprehended");
                PoliceSituation p = new PoliceSituation(Police.Instance, lot, cop, 0, true, false, null, ObjectGuid.InvalidObjectGuid);
                fBurglar.SetValue(p, burglar);
                sFbsBurglar = burglar; sFbsCop = cop; sFbsPolice = p; sFbsEnded = false;
                int[] c = FbsCounters();
                sFbsBase = new int[sFbsSlots.Length];
                for (int i = 0; i < sFbsSlots.Length; i++) sFbsBase[i] = c != null && c.Length > sFbsSlots[i] ? c[sFbsSlots[i]] : 0;
                r["line"] = "burglarstuck force setup: burglar " + burglar.FullName + " arrested (WaitToBeApprehended) on " + lot.Name + ", cop " + cop.FullName;
                return r;
            }
            if (sFbsPolice == null) throw new McpException("burglarstuck_force: run op setup first");
            if (op == "trigger")
            {
                sFbsPolice.Exit();
                sFbsEnded = true;
                r["line"] = "burglarstuck force trigger: police situation of " + sFbsCop.FullName + " ended (exited " + sFbsPolice.SituationExited + ")";
                return r;
            }
            if (!sFbsEnded) throw new McpException("burglarstuck_force: run op trigger first");
            bool? on = ModOn("burglarstuck");
            BurglarSituation bs = ServiceSituation.FindServiceSituationInvolving(sFbsBurglar) as BurglarSituation;
            string state = bs == null ? "none" : bs.Child == null ? "no state" : bs.Child.GetType().Name;
            string verdict = bs != null && bs.Child is BurglarSituation.WaitToBeApprehended ? "BROKEN"
                : bs != null && bs.Child is BurglarSituation.LeaveUnsuccessful ? "FIXED" : "NOBUG";
            int[] cc = FbsCounters();
            // gone altogether: EA's leave is over already; it counts only when the fix started it and nothing threw
            if (bs == null && on == true && cc != null && cc.Length > sFbsSlots[2] && cc[sFbsSlots[1]] > sFbsBase[1] && cc[sFbsSlots[2]] == sFbsBase[2]) verdict = "FIXED";
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFbsSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFbsSlots[i] ? cc[sFbsSlots[i]] : 0) - sFbsBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFbsSlots[i] + " +" + d;
            }
            r["line"] = "burglarstuck force (switch " + (on == true ? "on" : "off") + "): police ended without Leave, burglar state " + state + "; " + deltas + "; verdict: " + verdict;
            if (bs != null && verdict == "BROKEN") bs.Exit();  // free the NPC (EA's Exit; the stuck state has no other way out)
            sFbsPolice = null;
            return r;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.TimeTravel;

namespace Ts3Agent
{
    // repro_descwealthnotice {op: setup | trigger | cleanup} (repro descwealthnotice-forced, docs/2140). Needs Into the Future.
    //   setup: a FutureDescendantHouseholdInfo (EA's public type) whose progenitor is the active Sim is added to EA's
    //     FutureDescendantService active list; the active household's funds are set (no events) just under a wealth band
    //     threshold such that funds + home lot value is over it, then EA's own CalculateHouseholdScores seeds
    //     mPreviousHouseholdWealthScoreOnTNS from the funds (kUseActiveHouseholdHomeLotValue false). Any previous info of
    //     this step is removed first, so the ON arm starts from a fresh one.
    //   trigger: EA's Household.ModifyFamilyFunds(+1): SendEventsOnFundsChanged sends FamilyFundsChangedEvent per Sim, EA's
    //     OnFundsChanged scores funds + home lot and sees a band move the descendants' own score never made.
    //   cleanup: the info is removed and the funds restored (no events).
    //   Answer: {"line":"repro_descwealthnotice <op> funds=.. home=.. props=.. threshold=.. prev=.. infos=.."}.
    //   The switches are flipped by the repro's `patches` steps, not here.
    public static partial class Handlers
    {
        static void RegisterReproDescWealthNotice() { Dispatcher.Register("repro_descwealthnotice", ReproDescWealthNotice); }

        static FutureDescendantService.FutureDescendantHouseholdInfo sRdwInfo;
        static Household sRdwHousehold;
        static int sRdwFunds = -1;

        static List<FutureDescendantService.FutureDescendantHouseholdInfo> RdwActive()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo df = typeof(FutureDescendantService).GetField("sPersistableData", all);
            object data = df == null ? null : df.GetValue(null);
            FieldInfo af = data == null ? null : data.GetType().GetField("ActiveDescendantHouseholdsInfo", all);
            List<FutureDescendantService.FutureDescendantHouseholdInfo> l = af == null ? null
                : af.GetValue(data) as List<FutureDescendantService.FutureDescendantHouseholdInfo>;
            if (FutureDescendantService.GetInstance() == null || l == null)
                throw new McpException("repro_descwealthnotice: no FutureDescendantService data (Into the Future not installed?)");
            return l;
        }

        static void RdwUndo()
        {
            if (sRdwInfo != null) RdwActive().Remove(sRdwInfo);
            if (sRdwHousehold != null && sRdwFunds >= 0) sRdwHousehold.SetFamilyFunds(sRdwFunds, false);
            sRdwInfo = null; sRdwHousehold = null; sRdwFunds = -1;
        }

        static object ReproDescWealthNotice(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            List<FutureDescendantService.FutureDescendantHouseholdInfo> active = RdwActive();
            if (op == "cleanup")
            {
                RdwUndo();
                r["line"] = "repro_descwealthnotice cleanup infos=" + active.Count;
                return r;
            }
            if (op == "setup")
            {
                RdwUndo();
                Sim sim = Sim.ActiveActor;
                Household h = Household.ActiveHousehold;
                if (sim == null || h == null || sim.Household != h) throw new McpException("repro_descwealthnotice: no active Sim in the active household");
                if (h.LotHome == null || h.LotHome.Cost <= 2) throw new McpException("repro_descwealthnotice: the active household needs a home lot with a value");
                FieldInfo useLot = typeof(FutureDescendantService).GetField("kUseActiveHouseholdHomeLotValue", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (useLot != null && (bool)useLot.GetValue(null)) throw new McpException("repro_descwealthnotice: EA tunable kUseActiveHouseholdHomeLotValue is true here, no bug to force");
                FutureDescendantService.FutureDescendantHouseholdInfo info = new FutureDescendantService.FutureDescendantHouseholdInfo();
                info.AddProgenitorSim(sim.SimDescription.SimDescriptionId);
                int props = h.RealEstateManager.GetValueOfAllProperties(), home = h.LotHome.Cost;
                int[] thr = FutureDescendantService.HouseholdWorthLotThresholds;
                int funds = -1, threshold = 0;
                for (int k = thr.Length - 1; k >= 1 && funds < 0; k--)
                {
                    int lo = 0, hi = 99999999;  // smallest worth whose score is over thr[k]
                    if (info.CalculateHouseholdWealthScore(hi) <= thr[k]) continue;
                    while (lo < hi) { int mid = lo + (hi - lo) / 2; if (info.CalculateHouseholdWealthScore(mid) > thr[k]) hi = mid; else lo = mid + 1; }
                    int f = lo - 2 - props;
                    if (f < 0 || info.CalculateHouseholdWealthScore(f + 1 + props + home) <= thr[k]) continue;
                    funds = f; threshold = thr[k];
                }
                if (funds < 0) throw new McpException("repro_descwealthnotice: no funds value puts funds and funds + home lot in different bands");
                sRdwHousehold = h; sRdwFunds = h.FamilyFunds;
                h.SetFamilyFunds(funds, false);
                info.CalculateHouseholdScores();  // EA: seeds mPreviousHouseholdWealthScoreOnTNS from family funds + properties
                active.Add(info);
                sRdwInfo = info;
                r["line"] = "repro_descwealthnotice setup funds=" + funds + " home=" + home + " props=" + props + " threshold=" + threshold
                    + " prev=" + info.mPreviousHouseholdWealthScoreOnTNS + " infos=" + active.Count;
                return r;
            }
            if (op == "trigger")
            {
                if (sRdwInfo == null || sRdwHousehold == null) throw new McpException("repro_descwealthnotice: setup first");
                sRdwHousehold.ModifyFamilyFunds(1);  // EA: SendEventsOnFundsChanged -> FamilyFundsChangedEvent -> OnFundsChanged
                r["line"] = "repro_descwealthnotice trigger funds=" + sRdwHousehold.FamilyFunds + " prev=" + sRdwInfo.mPreviousHouseholdWealthScoreOnTNS + " infos=" + active.Count;
                return r;
            }
            throw new McpException("repro_descwealthnotice: op setup|trigger|cleanup");
        }
    }
}

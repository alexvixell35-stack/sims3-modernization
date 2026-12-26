using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;

namespace Ts3Fixes
{
    // rainstartcheap harness check (docs/2955).
    public static partial class Fixes
    {
        // RainStartCheapCheck
        //   check   read-only: the pure truth table, then for every Sim on a lot the answer in EA's order and in ours.
        //   run     the same read, then the swapped ConsiderCancellingSimInteractions once (what a precipitation start calls):
        //           Sims in a fun / stress-exit or social autonomous interaction outdoors get EA's CanceledByScript, as at
        //           any rain start. One line with the counter deltas and a verdict:
        //           WASTED (switch off: EA ran shelter tests the cheap part makes needless), FIXED (switch on: those tests
        //           were skipped and both orders name the same Sims), NOCASE (no Sim the cheap part rejects), UNEXPECTED.
        //   result  one line "rainstartcheap result (switch on|off): would 31052=, fixed 31050=, ..." (also to ts3native.log)
        public static object RainStartCheapCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rainstartcheap");
            if (what == "result")
            {
                string line = "rainstartcheap result (switch " + (on ? "on" : "off") + "): would 31052=" + c[kRstWould] + ", fixed 31050=" + c[kRstSkipped]
                    + ", shelter run 31051=" + c[kRstRun] + ", passes 31054=" + c[kRstPasses] + ", cancels 31055=" + c[kRstCancels] + ", errors 31053=" + c[kRstErrors];
                DiagLine(line);
                return line;
            }
            if (what != "check" && what != "run") return "rainstartcheap <check|run|result>";
            bool rows = true;
            for (int i = 0; i < 4; i++) { bool w = (i & 1) != 0, sh = (i & 2) != 0; if (RstActs(w, sh) != RstActsEa(w, sh)) rows = false; }
            int sims = 0, eligible = 0, ea = 0, ours = 0, needless = 0, bad = 0;
            bool same = true;
            RstCount(ref sims, ref eligible, ref ea, ref ours, ref needless, ref bad, ref same);
            string head = "rainstartcheap " + what + " (switch " + (on ? "on" : "off") + ", hook " + (sRstPatched ? "in" : "not in") + "): rows=" + rows + "; " + sims
                + " Sims on lots, " + eligible + " eligible, EA's order cancels " + ea + ", cheap-first cancels " + ours + ", same=" + same + ", shelter tests not needed "
                + needless + ", unreadable " + bad;
            if (what == "check") return head + "; would 31052=" + c[kRstWould] + ", errors 31053=" + c[kRstErrors];
            if (!sRstPatched) return head + "; verdict: UNEXPECTED (hook not in: the switch was off at load)";
            int w0 = c[kRstWould], s0 = c[kRstSkipped], r0 = c[kRstRun], e0 = c[kRstErrors], k0 = c[kRstCancels];
            RstHook.ConsiderHook();   // the body the swapped EA method runs
            int dw = c[kRstWould] - w0, ds = c[kRstSkipped] - s0, dr = c[kRstRun] - r0, de = c[kRstErrors] - e0, dk = c[kRstCancels] - k0;
            string verdict = !rows || !same || de != 0 ? "UNEXPECTED"
                : needless == 0 ? "NOCASE"
                : !on ? (dw > 0 && ds == 0 ? "WASTED" : "UNEXPECTED")
                : (ds > 0 && dw == 0 && dk == ours ? "FIXED" : "UNEXPECTED");
            return head + "; would 31052 +" + dw + ", skipped 31050 +" + ds + ", shelter run 31051 +" + dr + ", cancels 31055 +" + dk + ", errors 31053 +" + de + "; verdict: " + verdict;
        }

        // The read over every Sim on a lot. Its own method: it has returned before the run below, so no enumerator is held then
        // (a sleeping frame with an enumerator cannot be saved).
        static void RstCount(ref int sims, ref int eligible, ref int ea, ref int ours, ref int needless, ref int bad, ref bool same)
        {
            foreach (Lot lot in LotManager.AllLots)
            {
                List<Sim> list = lot.GetSims() as List<Sim>;
                if (list == null) continue;
                foreach (Sim s in list)
                {
                    if (s == null || s.SimDescription == null) continue;
                    sims++;
                    try
                    {
                        if (!RstEligible(s) || s.InteractionQueue == null) continue;
                        eligible++;
                        bool sheltered = SeasonsManager.IsShelteredFromPrecipitation(s);
                        bool e = !sheltered && RstWants(s);      // EA's order
                        bool w = RstWants(s), o = w && !SeasonsManager.IsShelteredFromPrecipitation(s);   // ours
                        if (e) ea++;
                        if (o) ours++;
                        if (e != o) same = false;
                        if (!w) needless++;
                    }
                    catch (Exception) { bad++; }
                }
            }
        }
    }
}

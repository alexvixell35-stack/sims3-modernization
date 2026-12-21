using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // docs/2073, one EA Late Night bug. performernoshow + performernoshowhh (default on, EA bug: household too). Rule in PerformerFix1216Core.cs.
    //  performernoshow  PerformerSituation.ShowSituation.Init forces StartShow with callbacks Arrived / Failed. Failed does
    //                   Parent.SetState(new LeaveLot<PerformerSituation>(Parent)): LeaveLot.Init calls ChargeForService (bills the active
    //                   household the full Cost while !mbHasCharged) and CleanUp shows NPCLeavingMessage(NPCJobDone), "all done, that'll be X",
    //                   (until mbTriggeredLeavingMessage). So a performer who never started the show still bills and claims the job done.
    //                   Hook on Failed: when the switch applies, set both private ServiceSituation flags on the parent (ChargeForService then
    //                   skips the charge and still calls its callback; the notice stays silent), then EA's body. Nothing saved.
    // Counters (block 24560-24599): [24560] would (a failed show start that EA bills, runtime switch off; the scope read is the
    // same on and off), [24561] bill and notice skipped (lot of a household not played), [24562] the same for the active
    // household (hh twin), [24563] errors. PerformerFix1216Check "result" logs them.
    public static partial class Fixes
    {
        static FieldInfo sPnsCharged, sPnsNotice;
        static int sPnsLogFrom = -1, sPnsLogTo = -1;
        const int kPnsWould = 24560, kPnsNpc = 24561, kPnsHh = 24562, kPnsErrors = 24563;

        static void ApplyPerformerFix1216()
        {
            sPnsLogFrom = AppliedLog().Count;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sPnsCharged = typeof(ServiceSituation).GetField("mbHasCharged", f);
            sPnsNotice = typeof(ServiceSituation).GetField("mbTriggeredLeavingMessage", f);
            if (sPnsCharged == null || sPnsNotice == null) AppliedLog().Add("performernoshow: ServiceSituation.mbHasCharged / mbTriggeredLeavingMessage not found, not patched");
            else Patch(typeof(PerformerSituation.ShowSituation), "Failed", new Type[] { typeof(Sim), typeof(float) }, typeof(Pns16Hook), "FailedHook", "FailedOrig");
            sPnsLogTo = AppliedLog().Count;
        }

        public class Pns16Hook
        {
            public void FailedHook(Sim s, float x)
            {
                int[] c = PatchCounters();
                try
                {
                    PerformerSituation p = ((PerformerSituation.ShowSituation)(object)this).Parent;
                    if (p != null)
                    {
                        Household hh = p.Lot != null ? p.Lot.EffectiveHousehold : null;
                        bool active = hh != null && hh.IsActive;
                        if (!ShortcutOn("performernoshow"))
                        {
                            // read-only: EA's ChargeForService bills only an active household's lot, once
                            if (active && p.CostTotal() > 0 && !(bool)sPnsCharged.GetValue(p)) c[kPnsWould]++;
                        }
                        else if (PerformerFix1216Core.Applies(true, ShortcutOn("performernoshowhh"), active))
                        {
                            sPnsCharged.SetValue(p, true);
                            sPnsNotice.SetValue(p, true);
                            c[active ? kPnsHh : kPnsNpc]++;
                        }
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kPnsErrors]++; }
                FailedOrig(s, x);
            }
            public void FailedOrig(Sim s, float x) { } // PerformerSituation.ShowSituation.Failed
        }

        static string Pns16Missed()
        {
            if (sPnsLogFrom < 0 || sPnsLogTo < sPnsLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sPnsLogFrom; i < sPnsLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swap in place (1 on a full install), how often a failed show start was kept free of the bill
        // 'result': one line "performernoshow result (switch on|off): would 24560=, fixed 24562= (active household),
        //   fixed npc 24561=, errors 24563=" (only an active household is ever billed, so 24562 is the one that counts)
        //   (also to ts3native.log for the queue's logRequire)
        public static string PerformerFix1216Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "performernoshow result (switch " + (ShortcutOn("performernoshow") ? "on" : "off") + "): would 24560=" + c[kPnsWould]
                    + ", fixed 24562=" + c[kPnsHh] + " (active household), fixed npc 24561=" + c[kPnsNpc] + ", errors 24563=" + c[kPnsErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "performerfix1216 <status|result>";
            return "performerfix1216: status hooks=" + EpSwapCount(typeof(Pns16Hook)) + "/1 missed=" + Pns16Missed()
                + " skipped=" + (c[kPnsNpc] + c[kPnsHh]) + " errors=" + c[kPnsErrors]
                + " switches=" + (ShortcutOn("performernoshow") ? "1" : "0") + (ShortcutOn("performernoshowhh") ? "1" : "0");
        }
    }
}

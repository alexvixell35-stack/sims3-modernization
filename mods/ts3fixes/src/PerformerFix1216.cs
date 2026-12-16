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
    public static partial class Fixes
    {
        static FieldInfo sPnsCharged, sPnsNotice;
        static int sPnsLogFrom = -1, sPnsLogTo = -1, sPnsSkipped, sPnsErrors;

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
                try
                {
                    PerformerSituation p = ((PerformerSituation.ShowSituation)(object)this).Parent;
                    if (p != null && ShortcutOn("performernoshow"))
                    {
                        Household hh = p.Lot != null ? p.Lot.EffectiveHousehold : null;
                        if (PerformerFix1216Core.Applies(true, ShortcutOn("performernoshowhh"), hh != null && hh.IsActive))
                        {
                            sPnsCharged.SetValue(p, true);
                            sPnsNotice.SetValue(p, true);
                            sPnsSkipped++;
                        }
                    }
                }
                catch (Exception) { sPnsErrors++; }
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
        public static string PerformerFix1216Check(string op)
        {
            if (op != "status") return "performerfix1216 <status>";
            return "performerfix1216: status hooks=" + EpSwapCount(typeof(Pns16Hook)) + "/1 missed=" + Pns16Missed()
                + " skipped=" + sPnsSkipped + " errors=" + sPnsErrors
                + " switches=" + (ShortcutOn("performernoshow") ? "1" : "0") + (ShortcutOn("performernoshowhh") ? "1" : "0");
        }
    }
}

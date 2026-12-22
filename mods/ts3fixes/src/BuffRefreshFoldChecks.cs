using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // buffrefreshfold harness check and forced repro (docs/4204).
    public static partial class Fixes
    {
        // BuffRefreshFoldCheck run: pure rows of the fold rule; result: one counter line (also to ts3native.log).
        public static object BuffRefreshFoldCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "buffrefreshfold result (switch " + (ShortcutOn("buffrefreshfold") ? "on" : "off") + "): would 38842=" + c[kBrfWould]
                    + ", fixed 38840=" + c[kBrfFixed] + ", errors 38841=" + c[kBrfErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "buffrefreshfold <run|result>";
            bool rows = BrfFold(true, 5, 5) && !BrfFold(false, 5, 5) && !BrfFold(true, 4, 5);
            return "buffrefreshfold check (switch " + (ShortcutOn("buffrefreshfold") ? "on" : "off") + ", hook " + (sBrfReady ? "in" : "not in")
                + ", pending " + sBrfPending.Count + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        // Forced repro buffrefreshfold-force (reflect_call Ts3Fixes.Fixes.BuffRefreshFoldForce):
        //   setup   picks an instantiated NPC (not selectable, not the active household) and gives it EA's Disgusted buff
        //           (BuffManager.AddElement), a timed buff the game refreshes from broadcasters.
        //   trigger three refreshes in one call (EA's own AddElement of the same buff, each after the instance's timeout is cut
        //           back by one minute so the refresh extends it, as a broadcaster pulse does); synchronous, so all are in one tick.
        //   read    "buffrefreshfold force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = extra alarms posted
        //           (would up), FIXED = folded (fixed up).
        //   undo    removes the buff setup added.
        static Sim sBrfSim;
        static bool sBrfAdded;
        static int[] sBrfBase, sBrfAfter;

        public static string BuffRefreshFoldForce(string op)
        {
            if (op == "undo")
            {
                bool had = sBrfAdded;
                if (sBrfAdded && sBrfSim != null && !sBrfSim.HasBeenDestroyed && sBrfSim.BuffManager != null) sBrfSim.BuffManager.RemoveElement(BuffNames.Disgusted);
                sBrfAdded = false;
                return "buffrefreshfold force undo: " + (had ? "buff removed" : "nothing to remove");
            }
            if (op == "setup")
            {
                BuffRefreshFoldForce("undo");
                sBrfSim = null; sBrfAfter = null;
                if (!sBrfReady) return "buffrefreshfold force: hook not in (package built with kBuffRefreshFold False)";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || (s.Household != null && s.Household == Household.ActiveHousehold) || s.BuffManager == null || s.BuffManager.HasElement(BuffNames.Disgusted)) continue;
                    sBrfSim = s; break;
                }
                if (sBrfSim == null) return "buffrefreshfold force: no instantiated NPC Sim without Disgusted";
                sBrfAdded = sBrfSim.BuffManager.AddElement(BuffNames.Disgusted, Origin.None);
                return "buffrefreshfold force setup: " + sBrfSim.FullName + " Disgusted " + (sBrfAdded ? "added" : "not added");
            }
            if (sBrfSim == null || !sBrfAdded) return "buffrefreshfold force: run op setup first";
            if (op == "trigger")
            {
                sBrfBase = (int[])PatchCounters().Clone();
                int n = 0;
                for (int i = 0; i < 3; i++)
                {
                    BuffInstance bi = sBrfSim.BuffManager.GetElement(BuffNames.Disgusted);
                    if (bi == null || bi.mTimeoutCount == -1f) break;
                    bi.mTimeoutCount -= 1f;  // as after one sim minute, so EA's refresh extends it again
                    sBrfSim.BuffManager.AddElement(BuffNames.Disgusted, Origin.None);
                    n++;
                }
                sBrfAfter = (int[])PatchCounters().Clone();
                return "buffrefreshfold force trigger: refreshes " + n;
            }
            if (op != "read") return "buffrefreshfold force: op setup|trigger|read|undo";
            if (sBrfAfter == null) return "buffrefreshfold force: run op trigger before read";
            int would = sBrfAfter[kBrfWould] - sBrfBase[kBrfWould], fixd = sBrfAfter[kBrfFixed] - sBrfBase[kBrfFixed], err = sBrfAfter[kBrfErrors] - sBrfBase[kBrfErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            string line = "buffrefreshfold force (switch " + (ShortcutOn("buffrefreshfold") ? "on" : "off") + "): " + sBrfSim.FullName
                + ", 3 refreshes in one tick; extra alarms posted " + would + ", folded " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}

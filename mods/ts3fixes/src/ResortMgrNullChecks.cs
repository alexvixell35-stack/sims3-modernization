using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortmgrnull harness check (docs/2804). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ResortMgrNullCheck run: the rule rows (EA's throw goes on unless the null-manager state holds and the switch is on)
        //   and, live, how many resort-type lots have no ResortManager yet.
        //   result  one line "resortmgrnull result (switch on|off): would 30140=, fixed 30141=, errors 30142=, door 30143=,
        //           tests 30144=, vipmenu 30145=, kill 30146=" (also to ts3native.log for the queue's logRequire)
        public static object ResortMgrNullCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortmgrnull");
            string counters = "would 30140=" + c[kRmnWould] + ", fixed 30141=" + c[kRmnFixed] + ", errors 30142=" + c[kRmnErrors]
                + ", door 30143=" + c[kRmnSite] + ", tests 30144=" + c[kRmnSite + 1] + ", vipmenu 30145=" + c[kRmnSite + 2] + ", kill 30146=" + c[kRmnSite + 3];
            if (what == "result")
            {
                string line = "resortmgrnull result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortmgrnull <run|result>";
            bool rows = RmnAnswer(true, true) && !RmnAnswer(true, false) && !RmnAnswer(false, true) && !RmnAnswer(false, false);
            int resorts = 0, nullMgr = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                resorts++;
                if (RmnNullResort(l)) nullMgr++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "resortmgrnull check (switch " + (on ? "on" : "off") + "): rows=" + rows + (sRmnMissing.Length > 0 ? ", missing " + sRmnMissing : "")
                + "; live: " + resorts + " resort lots, " + nullMgr + " without a manager; verdict: " + verdict + "; " + counters;
        }
    }
}

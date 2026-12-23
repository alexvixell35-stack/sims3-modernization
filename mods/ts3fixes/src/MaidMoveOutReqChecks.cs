using System.Collections;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // maidmoveoutreq harness check (docs/2511).
    public static partial class Fixes
    {
        // MaidMoveOutReqCheck run: rows for the empty-lot and move-in rules; live: maid requests now and how many sit on
        //   lots nobody lives on.
        //   sweep   runs the world-load sweep now (drops those maid requests), then the live line
        //   result  one line (also written to ts3native.log): would 14260, fixed 13250 (+ 13251 move-in, 13252 load), errors 13253
        public static object MaidMoveOutReqCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "maidmoveoutreq: cleared at move-out 13250=" + c[13250] + ", cleared at move-in 13251=" + c[13251]
                + ", dropped at load 13252=" + c[13252] + ", errors 13253=" + c[13253];
            if (what == "result")
            {
                string line = "maidmoveoutreq result (switch " + (ShortcutOn("maidmoveoutreq") ? "on" : "off") + "): would 14260=" + c[14260]
                    + ", fixed 13250=" + c[13250] + ", errors 13253=" + c[13253] + ", fixed at move-in 13251=" + c[13251] + ", dropped at load 13252=" + c[13252];
                DiagLine(line);
                return line;
            }
            if (what != "run" && what != "sweep") return "maidmoveoutreq <run|sweep|result>";
            bool on = ShortcutOn("maidmoveoutreq");
            int swept = what == "sweep" ? MmrqSweep() : 0;
            bool rows = MmrqEmpty(false, 0, false, false) && !MmrqEmpty(true, 0, false, false) && !MmrqEmpty(false, 1, false, false)
                && !MmrqEmpty(false, 0, true, false) && !MmrqEmpty(false, 0, false, true)
                && MmrqClearAtMoveIn(true, false, true, false) && !MmrqClearAtMoveIn(true, true, true, false)
                && !MmrqClearAtMoveIn(false, false, true, false) && !MmrqClearAtMoveIn(true, false, false, false) && !MmrqClearAtMoveIn(true, false, true, true);
            int requested = 0, empty = 0;
            Maid maid = Maid.Instance;
            IDictionary req = maid != null && sMmrqRequests != null ? sMmrqRequests.GetValue(maid) as IDictionary : null;
            if (req != null)
                foreach (object k in req.Keys)
                {
                    Lot lot = LotManager.GetLot((ulong)k);
                    if (lot == null || !maid.IsServiceRequested(lot)) continue;
                    requested++;
                    if (MmrqLotEmpty(lot)) empty++;
                }
            string verdict = !rows ? "UNEXPECTED" : empty > 0 ? "BROKEN" : on ? "FIXED" : "OK";
            return "maidmoveoutreq check (switch " + (on ? "on" : "off") + "): rows=" + rows + (what == "sweep" ? "; swept " + swept : "")
                + "; live: " + requested + " maid requests, " + empty + " on empty lots; verdict: " + verdict + "; " + counters;
        }
    }
}

using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;

namespace Ts3Fixes
{
    // divevenuegate harness check (docs/3020). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DiveVenueGateCheck run: the rule rows (EA's yes kept; EA's no kept with the switch off, removed with it on) and, live,
        //   how many (Sim, dive lot) preferred-venue entries EA's rule refuses right now (0 after a fixed Initialize).
        //   result  one line "divevenuegate result (switch on|off): would 31760=, fixed 31761=, errors 31762=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object DiveVenueGateCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("divevenuegate");
            string counters = "would 31760=" + c[kDvgWould] + ", fixed 31761=" + c[kDvgFixed] + ", errors 31762=" + c[kDvgErrors];
            if (what == "result")
            {
                string line = "divevenuegate result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "divevenuegate <run|result>";
            bool rows = DvgKeep(true, true) && DvgKeep(true, false) && DvgKeep(false, false) && !DvgKeep(false, true);
            int dive = 0;
            foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
            {
                Lot lot = v as Lot;
                if (lot != null && lot.IsDivingLot) dive++;
            }
            int refused = sDvgReason == null ? -1 : DvgSweep(false, null);  // counts only (off, no counters): changes nothing
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "divevenuegate check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + dive + " dive lots, " + refused
                + " preferred-venue entries EA's rule refuses; verdict: " + verdict + "; " + counters;
        }
    }
}

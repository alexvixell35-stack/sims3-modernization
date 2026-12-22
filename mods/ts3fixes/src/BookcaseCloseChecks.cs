using Sims3.Gameplay.Objects.Door;

namespace Ts3Fixes
{
    // bookcaseclose harness check (docs/2142). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BookcaseCloseCheck run: decision rows (open + table read + no close step -> stale; a close step pending, table unreadable or
        //   closed -> not; a refusal keeps the earlier routing Sim only with the switch on) and live: sliding bookcases in the world,
        //   how many are open with no close step pending.
        //   result  one line "bookcaseclose result (switch on|off): would 28633=, fixed 28632=, kept 28634=, errors 28635="
        public static object BookcaseCloseCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("bookcaseclose");
            string counters = "would 28633=" + c[kBccWould] + ", fixed 28632=" + c[kBccClosed] + ", kept 28634=" + c[kBccKept] + ", errors 28635=" + c[kBccErrors];
            if (what == "result")
            {
                string line = "bookcaseclose result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "bookcaseclose <run|result>";
            object a = new object(), b = new object();
            bool rows = BccStale(true, true, false) && !BccStale(true, true, true) && !BccStale(true, false, false) && !BccStale(false, true, false)
                && BccRoutingAfter(true, false, a, b) == a && BccRoutingAfter(true, true, a, b) == b && BccRoutingAfter(false, false, a, b) == b
                && sBccComp != null && sBccSmc != null && sBccRouting != null && sBccClose != null;
            int cases = 0, open = 0, stale = 0;
            foreach (SlidingBookcase s in Sims3.Gameplay.Queries.GetObjects<SlidingBookcase>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                cases++;
                object comp = s.PortalComponent; // the bookcase's SlidingBookcasePortalComponent
                if (comp == null || sBccSmc == null || sBccSmc.GetValue(comp) == null) continue;
                open++;
                bool known;
                if (!BccPending(comp, out known) && known) stale++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "bookcaseclose check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + cases + " sliding bookcases, " + open
                + " open, " + stale + " open with no close step pending; verdict: " + verdict + "; " + counters;
        }
    }
}

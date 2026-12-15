namespace Ts3Fixes
{
    // Game-independent rules of ResortFix1215.cs (docs/2067). Self-check: tools/selftest/rsrfix1215.
    public static class ResortFix1215Core
    {
        // resortbankruptclose: DoUpdate writes mClosed directly in two places (no tower, bankruptcy), so the Closed setter's
        // cleanup (check-ins cleared, VIP rooms evicted, guests sent home) never runs. True when EA flipped it false -> true.
        public static bool NeedsCloseCleanup(bool on, bool closedBefore, bool closedAfter)
        {
            return on && !closedBefore && closedAfter;
        }

        // resortcheckinwarn: which check-in entry (index in dictionary order) gets the one-day warning, -1 none, -2 = EA throws.
        // flag[i] is HasCheckinExpired's out value, assigned[i] whether EA's call wrote the shared bool for that entry at all
        // (it writes only when expired, or when more than one day has elapsed). canWarn[i]: the entry's Sim is selectable.
        // gone[i]: SimDescription.Find returned null.
        // on = false is EA's UpdateCheckins: one shared bool, read after the loop too.
        public static int WarnIndex(bool on, bool[] assigned, bool[] flag, bool[] canWarn, bool[] gone)
        {
            bool shared = false;
            int idx = -1;
            for (int i = 0; i < flag.Length; i++)
            {
                bool f;
                if (on) f = assigned[i] && flag[i];
                else { if (assigned[i]) shared = flag[i]; f = shared; }
                if (idx < 0 && f)
                {
                    if (gone[i]) { if (!on) return -2; continue; }
                    if (canWarn[i]) idx = i;
                }
            }
            if (on) return idx;
            return shared && idx >= 0 ? idx : -1;
        }
    }
}

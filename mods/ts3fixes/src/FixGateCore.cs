namespace Ts3Fixes
{
    // Game-independent gates of the 2026-12-10 contributor-PR fixes. Self-check: tools/selftest/contribfix1210.
    public static class FixGateCore
    {
        // An optimisation, cap, skip or cached answer applies only when its switch is on and the Sim is not household,
        // selected or of unknown scope (docs/CLAUDE.md household rule). exempt = Fixes.HouseholdExempt(sim).
        public static bool Cap(bool switchOn, bool exempt) { return switchOn && !exempt; }

        // World load / quit: forget a table that holds Sims, roles or interactions of the world that ended (leak fixes of the
        // 2026-12-10 PR reviews). Returns how many entries were dropped.
        public static int Forget<K, V>(System.Collections.Generic.Dictionary<K, V> d)
        {
            if (d == null) return 0;
            int n = d.Count;
            d.Clear();
            return n;
        }

        // An exception from a hook body must never reach EA's caller (#857 CastColorNow): true = ran to the end.
        public delegate void Fn();
        public static bool Guard(Fn body, Fn onError)
        {
            try { body(); return true; }
            catch (System.Exception) { if (onError != null) onError(); return false; }
        }
    }
}

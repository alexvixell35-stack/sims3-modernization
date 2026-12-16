namespace Ts3Fixes
{
    // Game-independent rule of PerformerFix1216.cs (docs/2073). Self-check: tools/selftest/pnsfix1216.
    public static class PerformerFix1216Core
    {
        // PerformerSituation.ShowSituation.Failed (StartShow could not run) sends the situation to LeaveLot, which bills the household
        // the full Cost and shows the "all done" notice. Only the active household is ever charged, so the hh twin decides for a lot
        // whose EffectiveHousehold is the active one; the base switch for every other lot (nothing billed there, only the notice).
        public static bool Applies(bool baseOn, bool hhOn, bool lotIsActiveHousehold)
        {
            return lotIsActiveHousehold ? hhOn : baseOn;
        }
    }
}

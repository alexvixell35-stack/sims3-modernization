namespace Ts3Fixes
{
    // The household rule of PlayerSims.cs as pure decisions (tools/selftest/householdexempt): true = exempt (household,
    // selected Sim or unknown scope). PlayerSims.IsPlayerSim / IsPlayerDesc read the game facts and call these.
    public static class PlayerScopeCore
    {
        // a Sim: null or destroyed, no description, the selected Sim, an exempt description, or any selectable Sim
        public static bool PlayerSim(bool goneOrNull, bool descNull, bool selected, bool playerDesc, bool selectable)
        {
            return goneOrNull || descNull || selected || playerDesc || selectable;
        }

        // a description: null, no household, no active household (no selected Sim: every scope unknown), the active household,
        // or its live Sim is selected or selectable
        public static bool PlayerDesc(bool descNull, bool householdNull, bool activeNull, bool sameHousehold, bool simSelectedOrSelectable)
        {
            return descNull || householdNull || activeNull || sameHousehold || simSelectedOrSelectable;
        }
    }
}

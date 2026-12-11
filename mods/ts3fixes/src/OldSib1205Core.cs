namespace Ts3Fixes
{
    // gnomegrabwalk, snoopleak and their household gate oldsibhh (OldSib1205.cs, docs/986): the game-independent rules,
    // checked offline by tools/selftest/oldsib1205.
    public static class OldSib1205Core
    {
        // Does the fix act for this Sim? Off: never. On: NPCs always; household and selected Sims only with oldsibhh.
        public static bool Acts(bool on, bool hhOn, bool playerSim) { return on && (hhOn || !playerSim); }

        // Sim-level requests of one walk style the interaction still holds when it ends: what its Run added (count now
        // minus count at Run start) and did not take back. Unknown counts (-1) or a count that fell: none.
        public static int Leftover(int before, int now) { return before < 0 || now < 0 || now <= before ? 0 : now - before; }
    }
}

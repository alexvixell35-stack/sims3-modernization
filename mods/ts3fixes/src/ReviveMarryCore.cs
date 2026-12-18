namespace Ts3Fixes
{
    // Game-independent rule of revivemarry (ReviveMarry.cs, docs/2090). Self-check: tools/selftest/revivemarry.
    public static class ReviveMarryCore
    {
        // What happens after EA's Urnstone.GhostToSim ran. 0 = nothing, 1 = set Marryable back to true (the flag
        // Urnstone.FinalizeSimDeath cleared together with Contactable, which GhostToSim does restore), 2 = would (switch off).
        public const int kNone = 0, kRestore = 1, kWould = 2;
        // mutant: ["pets restored","!human) return kNone","false) return kNone"]
        // mutant: ["still dead restored","|| dead) return kNone","|| false) return kNone"]
        // mutant: ["lamp genie restored","tiedGenie) return kNone","false) return kNone"]
        // mutant: ["off restores","!on) return kWould","false) return kWould"]
        // human: a human Sim (pets have no marriage); marryable: the flag now; dead: the Sim still has a death style (GhostToSim did
        // not finish); tiedGenie: a genie bound to its lamp, which EA keeps unmarryable until it is freed (OccultGenie).
        public static int Decide(bool on, bool human, bool marryable, bool dead, bool tiedGenie)
        {
            if (!human) return kNone;
            if (marryable || dead) return kNone;
            if (tiedGenie) return kNone;
            if (!on) return kWould;
            return kRestore;
        }
    }
}

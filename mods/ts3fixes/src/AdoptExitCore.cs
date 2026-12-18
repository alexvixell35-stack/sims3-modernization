namespace Ts3Fixes
{
    // Game-independent rule of adoptexit (AdoptExit.cs, docs/2093). Self-check: tools/selftest/adoptexit.
    public static class AdoptExitCore
    {
        // What a hooked situation step does. 0 = EA's code, 1 = EA's early-exit branch, then return (the return EA left out),
        // 2 = would (switch off, EA's code).
        public const int kEa = 0, kStop = 1, kWould = 2;
        // mutant: ["normal visits cut","!exitCase) return kEa","false) return kEa"]
        // mutant: ["off stops","!on) return kWould","false) return kWould"]
        // exitCase: the condition of EA's Exit() branch holds (a fire on the lot when the adoption worker arrives; no organizer Sim
        // when the police break up a protest).
        public static int Decide(bool on, bool exitCase)
        {
            if (!exitCase) return kEa;
            if (!on) return kWould;
            return kStop;
        }
    }
}

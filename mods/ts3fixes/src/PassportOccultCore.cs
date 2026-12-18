namespace Ts3Fixes
{
    // Game-independent rule of passportoccult (PassportOccult.cs, docs/2096). Self-check: tools/selftest/passportoccult.
    public static class PassportOccultCore
    {
        public const int kEa = 0;    // EA's AddOccultType runs
        public const int kSkip = 1;  // switch on: the re-add is skipped, the Sim keeps its occult instance
        public const int kWould = 2; // switch off: EA runs, counted

        // Only EA's own re-add inside Passport.RemoveCommon (fromRestore, inside the return) of a type whose instance is
        // still in the list; a restore of an empty list (RestoreOccults during the instantiation) and the AddOccult
        // passport reward (fromRestore false) run unchanged.
        // mutant: ["any add in the return","if (!inReturn || !fromRestore || !inList) return kEa;","if (!inReturn) return kEa;"]
        // mutant: ["skip when off","return on ? kSkip : kWould;","return kSkip;"]
        public static int Decide(bool on, bool inReturn, bool fromRestore, bool inList)
        {
            if (!inReturn || !fromRestore || !inList) return kEa;
            return on ? kSkip : kWould;
        }
    }
}

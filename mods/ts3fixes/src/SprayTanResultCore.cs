namespace Ts3Fixes
{
    // Game-independent rule of spraytanresult (SprayTanResult.cs, docs/1027). Self-check: tools/selftest/spraytanresult.
    public static class SprayTanResultCore
    {
        // What DaySpa+GetSprayTanInRabbitHole.AfterExitingRabbitHole does. kEa = EA's body (TNS + pose by mTanType),
        // kSkip = no tan was applied: no notice, no pose, base result (true), kWould = same case with the switch off at run
        // time: EA's body after mTanType is put back to EA's default.
        public const int kEa = 0, kSkip = 1, kWould = 2;
        // mutant: ["applied skipped","if (!marked) return kEa;","if (false) return kEa;"]
        // mutant: ["off skips","return on ? kSkip : kWould;","return kSkip;"]
        // marked: mTanType still holds the "no tan yet" mark set before EA's InRabbitHole (TanningBooth.ApplyTan never ran).
        public static int Decide(bool on, bool marked)
        {
            if (!marked) return kEa;
            return on ? kSkip : kWould;
        }
    }
}

namespace Ts3Fixes
{
    // Pure rules of BindGhost.cs (docs/5800); no game types, checked offline by tools/selftest/bindghost.
    public static class BindGhostCore
    {
        // 0 = keep EA's answer, 1 = would (switch off), 2 = fix.
        public const int kBgKeep = 0, kBgWould = 1, kBgFix = 2;
        // The alarm after a bind that succeeded: a live handle on the global manager is the Return To Grave alarm.
        public static int BgAlarmRule(bool on, bool bound, bool handleValid, bool inGlobal)
        {
            if (!bound || !handleValid || !inGlobal) return kBgKeep;
            return on ? kBgFix : kBgWould;
        }
        // A picker row: an urn EA itself marked unplayable.
        public static int BgPlayableRule(bool on, bool canBecomePlayable)
        {
            if (canBecomePlayable) return kBgKeep;
            return on ? kBgFix : kBgWould;
        }
        // EA's species test against EA's human test: only a pet the human test lets through and the species test refuses.
        public static int BgCapRule(bool on, bool isHumanOrNone, bool speciesFits, bool humanFits)
        {
            if (isHumanOrNone || speciesFits || !humanFits) return kBgKeep;
            return on ? kBgFix : kBgWould;
        }
    }
}

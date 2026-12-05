namespace Ts3Fixes
{
    // Game-independent rules of stairend / stairendhh (StairEnd.cs, docs/999). Offline selftest: tools/selftest/stairend.
    public static class StairEndCore
    {
        public const int kEa = 0, kFixed = 1, kWould = 2, kExempt = 3;
        public const float kLevelGap = 1.0f;  // ends whose heights differ by less are on one level: EA's 3D pick stays

        // Which end of a flight a Sim at height py starts from: true = the first end (bottom, or spiral slot 0).
        // EA: the end nearer in 3D (dFirst2 / dSecond2: squared 3D distances; stairs pick the first end on a tie, spiral
        // stairs the second). A flight is long and flat in plan and only one level high, so a Sim standing over the far
        // end one level up or down (a stacked flight's landing, a spiral's centre) is nearer in 3D to the end on the
        // other level. Fix: when the two ends are on different levels, the end on the Sim's own level (smaller height
        // difference) is the start; on one level EA's pick.
        public static bool FirstEnd(float py, float firstY, float secondY, float dFirst2, float dSecond2, bool firstOnTie)
        {
            float dyF = py - firstY, dyS = py - secondY;
            if (dyF < 0f) dyF = -dyF;
            if (dyS < 0f) dyS = -dyS;
            float gap = firstY - secondY;
            if (gap < 0f) gap = -gap;
            if (gap >= kLevelGap && dyF != dyS) return dyF < dyS;
            return firstOnTie ? dFirst2 <= dSecond2 : dFirst2 < dSecond2;
        }

        // What the hook does: kEa = EA's pick is right (or the fix has nothing to say), kFixed = the other end is used,
        // kWould = the switch is off (counted), kExempt = household Sim without stairendhh.
        public static int Decide(bool on, bool inScope, bool eaFirst, bool fixFirst)
        {
            if (eaFirst == fixFirst) return kEa;
            if (!on) return kWould;
            if (!inScope) return kExempt;
            return kFixed;
        }
    }
}

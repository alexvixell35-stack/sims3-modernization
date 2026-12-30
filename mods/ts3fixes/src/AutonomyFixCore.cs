// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["non-household Sim needs the hh switch","(hhOn || !player)","(hhOn)"]
// mutant: ["pet gets the human fun-exit limit","human ? humanLimit : petLimit","humanLimit"]
// mutant: ["at the limit does not count as crossed","value <= limit","value < limit"]
// mutant: ["hot temperature limit exclusive","value >= hot","value > hot"]
// mutant: ["stays for a satiable motive above the limit","return crosses && satiable","return satiable"]
// mutant: ["future start counted as a quick exit","minutesRunning >= 0f && ",""]
// mutant: ["zero Energy change keeps the bedtime constant","change > 0f","change >= 0f"]
// mutant: ["Pristine buff ignored in the pool loss"," && !freezeBuff",""]
// mutant: ["chlorinated pool loses Hygiene","resort && !chlorinated","resort"]
// mutant: ["update at the auto-satisfy cap gets no loss","hours <= maxHours","hours < maxHours"]
// mutant: ["refreeze without the buff","return buffActive && hasDecay","return hasDecay"]
namespace Ts3Fixes
{
    // Game-independent rules of the autonomy and motive fixes (AutonomyFix.cs, docs/2034). Self-check: tools/selftest/autonomyfix.
    public static class AutonomyFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. funexittest ----
        // Motives.CheckMotivesForTimeToLeave picks a fun-exit limit by species (human or pet value) from the pair its
        // autonomous flag selects (kAutonomous* / kAutonomousPet* when autonomous). The autonomous FunExit test (EA's
        // FunInteractionTest) is asked for an autonomous interaction, so it gets the autonomous pair.
        public static float SpeciesLimit(bool human, float humanLimit, float petLimit) { return human ? humanLimit : petLimit; }

        // EA's CheckIfTimeToLeave comparison: at or below the limit, at or above it for the hot temperature limit.
        public static bool Crosses(float value, float limit, bool negate) { return negate ? value >= limit : value <= limit; }

        // EA's test for the temperature motive: too cold or too hot.
        public static bool TempOut(float value, float cold, float hot) { return value <= cold || value >= hot; }

        // CheckIfTimeToLeave's normal branch (not fun-maxed, or the interaction still gives a benefit) leaves for a motive
        // at its limit; StressExitCheck does not leave for a motive the interaction itself satisfies. True = stay.
        // In the fun-maxed branch EA already stays for a satisfied motive, so the answer is the same there.
        public static bool StayForSatiable(bool crosses, bool satiable) { return crosses && satiable; }

        // ---- counter: fun-quick-exits ----
        // An exit within one sim-minute of the interaction's start.
        public static bool QuickExit(float minutesRunning) { return minutesRunning >= 0f && minutesRunning <= 1f; }

        // ---- 2. bedtimeenergydesire ----
        // InteractionScorer.HowMuchCommodityChangeIsDesired returns the bedtime constant for any Energy change once the
        // desire curve is flat and it is bedtime. The constant is kept for an Energy gain; for a zero or negative change
        // the answer is EA's own formula there (dY 0 x change = 0).
        public static float BedtimeDesire(bool energy, float change, float ea, float bedtimeConst)
        {
            if (!energy || change > 0f || ea != bedtimeConst) return ea;
            return 0f;
        }

        // ---- 3. resortpoolhygiene ----
        // When EA's own -20/h line in Motive.UpdateMotiveWithDecay would run if swimming did not freeze Hygiene: an
        // unchlorinated resort pool, Hygiene frozen (else EA's line runs itself), no freezing buff (Pristine keeps it
        // frozen), a high-LOD Sim with motive decay on, and an update short enough not to be auto-satisfied.
        public static bool PoolLoss(bool resort, bool chlorinated, bool hygieneFrozen, bool freezeBuff, bool highLod, bool decayEnabled, float hours, float maxHours)
        {
            return resort && !chlorinated && hygieneFrozen && !freezeBuff && highLod && decayEnabled && hours > 0f && hours <= maxHours;
        }

        // EA's line: value + rate per hour x hours (EA's SetValue clamps to the motive's range).
        public static float PoolTarget(float value, float perHour, float hours) { return value + perHour * hours; }

        // ---- 4. decayfreezerestore ----
        // After EA turned decay back on, a motive whose freezing buff is still on the Sim is frozen again.
        public static bool Refreeze(bool buffActive, bool hasDecay) { return buffActive && hasDecay; }
    }
}

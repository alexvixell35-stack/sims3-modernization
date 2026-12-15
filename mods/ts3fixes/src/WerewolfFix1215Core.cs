namespace Ts3Fixes
{
    // Game-independent rules of WerewolfFix1215.cs (docs/2068). Self-check: tools/selftest/wwffix1215.
    public static class WerewolfFix1215Core
    {
        // BuffOnceBittenTwiceShy.ShouldAdd: EA's answer (not a Grim Reaper, no occult yet) and, when on, EA's own
        // OccultWerewolf.CanBecomeWerewolf(desc, false) (no ghost, not pregnant, no robot / imaginary friend / ...).
        public static bool ShouldAdd(bool on, bool eaAnswer, bool canBecomeWerewolf)
        {
            return eaAnswer && (!on || canBecomeWerewolf);
        }

        // BuffOnceBittenTwiceShy.OnRemoval: true when the occult add + ForceTransformation run. EA: no occult yet. On: also CanBecomeWerewolf
        // (a pregnancy that started after the bite, a ghost made since).
        public static bool TurnsIntoWerewolf(bool on, bool noOccultYet, bool canBecomeWerewolf)
        {
            return noOccultYet && (!on || canBecomeWerewolf);
        }
    }
}

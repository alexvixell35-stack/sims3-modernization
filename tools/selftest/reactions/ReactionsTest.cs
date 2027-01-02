using System;
using Ts3Fixes;

// Offline checks of ReactionsCore (mods/ts3fixes/src/Reactions.cs, docs/2029). The mutant rows are EA's own tests:
// each one must give the broken answer the fix is there to change.
static class ReactionsTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's Shy branch: Feeling Shy when no friend group and the unfiltered count reaches the threshold
    static bool EaShy(bool among, int eaCount, int threshold) { return !among && threshold <= eaCount; }

    // EA's first test of FireSource.ShouldReactToFire: laugh and return false only without the buff
    static bool EaFireFirst(bool evil, bool delighted, bool atHome) { return evil && !delighted && !atHome; }

    static int Main()
    {
        // household gate
        Check(ReactionsCore.Applies(true, false, false) && ReactionsCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!ReactionsCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(ReactionsCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!ReactionsCore.Applies(false, true, true) && !ReactionsCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. vampiredangeronenter
        Check(ReactionsCore.VampReact(false, true), "Hunted newly added: react");
        Check(!ReactionsCore.VampReact(true, true), "Hunted already there (another pulse or vampire): no second reaction");
        Check(!ReactionsCore.VampReact(false, false), "friend, Brave, Daredevil, Evil or vampire (EA removes or never adds): no reaction");

        // 2. shycountfilter
        Check(ReactionsCore.ShyCounts(true, true, true), "a stranger, child or older, in the room: counts");
        Check(!ReactionsCore.ShyCounts(false, true, true), "a baby or toddler in the room: not counted");
        Check(!ReactionsCore.ShyCounts(true, true, false), "a stranger in another room or on another floor: not counted");
        Check(!ReactionsCore.ShyCounts(true, false, true), "not human: not counted (EA's Loner test)");
        // XML: kFeelingShySimCount 1, kAmongFriendsSimCount 2, distance 7
        Check(EaShy(false, 1, 1), "mutant (EA): one baby within 7 m makes a Shy parent shy");
        Check(ReactionsCore.ShyHold(false, 1, 0, 1), "fix: the baby alone does not");
        Check(!ReactionsCore.ShyHold(false, 2, 1, 1), "a stranger in the room still does (EA's add stays)");
        Check(!ReactionsCore.ShyHold(true, 3, 0, 1), "among friends: EA's AmongFriends branch, untouched");
        Check(!ReactionsCore.ShyHold(false, 0, 0, 1), "nobody near: EA already removes it");
        Check(!ReactionsCore.ShyHold(false, 5, 0, 0), "threshold 0 (always shy by tuning): left to EA");
        Check(ReactionsCore.ShyHold(false, 3, 1, 2) && !ReactionsCore.ShyHold(false, 3, 2, 2), "threshold 2: held below, EA's at 2");

        // 3. evilfirelaugh
        Check(EaFireFirst(true, false, false), "pulse 1 (EA): Evil away from home laughs, no panic");
        Check(!EaFireFirst(true, true, false), "mutant (EA): pulse 2 with the buff falls through to the panic");
        Check(ReactionsCore.EvilFireSkip(true, true, false), "fix: pulse 2 with the buff: no panic");
        Check(!ReactionsCore.EvilFireSkip(true, true, true), "at home: EA's panic stays");
        Check(!ReactionsCore.EvilFireSkip(false, true, false), "not Evil: EA's path");
        Check(!ReactionsCore.EvilFireSkip(true, false, false), "no buff yet: EA's laugh runs");

        // 4. dancetargetexit
        Check(ReactionsCore.DanceKeep(true, false), "dance to another instrument: kept");
        Check(!ReactionsCore.DanceKeep(true, true), "dance to this instrument: EA ends it");
        Check(!ReactionsCore.DanceKeep(false, false), "no instrument dance: EA's path");

        // 5. interviewanims
        Check(ReactionsCore.InterviewAsk(false), "not interrupted (trait learned): ask animation");
        Check(!ReactionsCore.InterviewAsk(true), "cancel or time up: EA's branch already ran");

        // 7. heartbrokentravel
        Check(ReactionsCore.HbTravel(true, true, false, true) == 1, "travel re-add, ex here: on the ex");
        Check(ReactionsCore.HbTravel(true, true, false, false) == 2, "travel re-add, ex not here: none (EA: on the heartbroken Sim)");
        Check(ReactionsCore.HbTravel(false, true, false, true) == 0, "not a travel re-add: EA's path");
        Check(ReactionsCore.HbTravel(true, false, false, true) == 0, "no broadcaster exported: EA's path");
        Check(ReactionsCore.HbTravel(true, true, true, true) == 0, "already holds one: EA's path (never overwritten)");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

using System;
using Ts3Fixes;

// Offline checks of BlockedUseCore (blockeduse / blockedusehh, docs/686 §10).
static class BlockedUseTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int N = BlockedUseCore.kNone, W = BlockedUseCore.kWould, X = BlockedUseCore.kExempt, G = BlockedUseCore.kGo;

        // which failed plans count
        Check(BlockedUseCore.Kind(BlockedUseCore.kNoPath, false), "no path, furniture or wall");
        Check(BlockedUseCore.Kind(BlockedUseCore.kNoDestination, false), "every slot refused");
        Check(BlockedUseCore.Kind(BlockedUseCore.kNoUnobstructedSlots, false) && BlockedUseCore.Kind(BlockedUseCore.kPointsObstructed, false), "obstructed slots");
        Check(!BlockedUseCore.Kind(BlockedUseCore.kNoPath, true), "a Sim as blocker keeps the game's behaviour");
        Check(!BlockedUseCore.Kind(18, false), "portal locked kept");
        Check(!BlockedUseCore.Kind(17, false), "destination blocked by a Sim kept");
        Check(!BlockedUseCore.Kind(3, false) && !BlockedUseCore.Kind(11, false), "aborted, object not found kept");
        Check(!BlockedUseCore.Kind(BlockedUseCore.kSucceeded, false), "a plan that succeeded");

        // scope: each switch alone
        Check(BlockedUseCore.Decide(false, false, true, true) == N, "not our kind");
        Check(BlockedUseCore.Decide(true, false, false, false) == W && BlockedUseCore.Decide(true, true, false, false) == W, "both off: would");
        Check(BlockedUseCore.Decide(true, false, true, false) == G, "npc, blockeduse");
        Check(BlockedUseCore.Decide(true, true, true, false) == X, "household without blockedusehh");
        Check(BlockedUseCore.Decide(true, true, false, true) == G, "household with blockedusehh alone");
        Check(BlockedUseCore.Decide(true, false, false, true) == W, "npc with only blockedusehh");
        Check(BlockedUseCore.Decide(true, true, true, true) == G && BlockedUseCore.Decide(true, false, true, true) == G, "both on");

        // walk up first
        Check(!BlockedUseCore.NeedNear(true, true, true, 2f, 3f), "near, in the room");
        Check(BlockedUseCore.NeedNear(true, true, true, 3.5f, 3f), "too far");
        Check(BlockedUseCore.NeedNear(true, true, false, 1f, 3f), "other room");
        Check(BlockedUseCore.NeedNear(true, false, true, 1f, 3f), "other level");
        Check(BlockedUseCore.NeedNear(false, true, true, 1f, 3f), "other lot");

        // cooldown
        Check(BlockedUseCore.Cooling(100, 90, 20), "inside the cooldown");
        Check(!BlockedUseCore.Cooling(100, 80, 20), "cooldown over");
        Check(!BlockedUseCore.Cooling(100, 110, 20), "clock went back");

        // slot choice
        float[] dist = { 2.5f, 0.8f, 0.3f, 1.0f };
        float[] dy = { 0f, 0f, 0f, 3f };
        bool[] usable = { true, true, false, true };
        Check(BlockedUseCore.PickSlot(dist, dy, usable, 4, 4f, 1f) == 1, "nearest usable slot on the level");
        Check(BlockedUseCore.PickSlot(dist, dy, usable, 1, 2f, 1f) == -1, "out of range");
        Check(BlockedUseCore.PickSlot(dist, dy, usable, 0, 4f, 1f) == -1, "no slots");
        Check(BlockedUseCore.PickSlot(new float[] { 1f }, new float[] { -3f }, new bool[] { true }, 1, 4f, 1f) == -1, "a floor below");

        // clip, snap or keep
        Check(BlockedUseCore.Step(true, true, 1.5f, 6f, false, 1) == BlockedUseCore.kClip, "short plan through objects");
        Check(BlockedUseCore.Step(true, true, 1.5f, 6f, false, -1) == BlockedUseCore.kClip, "clip needs no snap slot");
        Check(BlockedUseCore.Step(true, true, 14f, 6f, false, 1) == BlockedUseCore.kSnap, "the way round a wall is too long: snap");
        Check(BlockedUseCore.Step(true, false, 0f, 6f, false, 1) == BlockedUseCore.kSnap, "no plan through objects: snap");
        Check(BlockedUseCore.Step(true, true, 1.5f, 6f, true, 1) == BlockedUseCore.kSnap, "a Sim at the plan's end, another slot free: snap");
        Check(BlockedUseCore.Step(true, true, 1.5f, 6f, true, -1) == BlockedUseCore.kKeep, "a Sim at the plan's end, no other slot");
        Check(BlockedUseCore.Step(true, false, 0f, 6f, false, -1) == BlockedUseCore.kKeep, "nothing in range");
        Check(BlockedUseCore.Step(false, true, 1f, 6f, false, 1) == BlockedUseCore.kKeep, "other level or lot");

        // the grace (review 1211 r2-clip #1). Hand mutants: "return sameLotAndLevel && assisted" (the old rule) fails the first,
        // "return true" the other three.
        Check(BlockedUseCore.NeedGrace(true, false, false), "a plain case waits the grace, no policy needed");
        Check(!BlockedUseCore.NeedGrace(false, false, false), "another lot or level: no grace, the case is kept");
        Check(!BlockedUseCore.NeedGrace(true, true, false), "a seat has its own grace");
        Check(!BlockedUseCore.NeedGrace(true, false, true), "a shower is entered at once");

        // where a snap may end (review 1211 r2-clip #2, #3). One input wrong per line: a hand mutant that drops a test from
        // HhSharedCore.SnapEnd fails that line; "cap" instead of min(cap, kSnapCap) fails "never past the cap".
        const int E = HhSharedCore.kEndOk;
        Check(HhSharedCore.SnapEnd(true, true, true, 1.9f, 0.2f, 2f, false, false, false, false) == E, "same room, 1.9 m: snap");
        Check(HhSharedCore.SnapEnd(true, true, true, 2f, 1f, 2f, false, false, false, false) == E, "exactly 2 m and 1 m up");
        Check(HhSharedCore.SnapEnd(false, true, true, 1f, 0f, 2f, false, false, false, false) == HhSharedCore.kEndUnknown, "room not read: refused");
        Check(HhSharedCore.SnapEnd(true, false, true, 1f, 0f, 2f, false, false, false, false) == HhSharedCore.kEndRoom, "a slot behind a wall, another room");
        Check(HhSharedCore.SnapEnd(true, true, false, 1f, 0f, 2f, false, false, false, false) == HhSharedCore.kEndLevel, "another level");
        Check(HhSharedCore.SnapEnd(true, true, true, 1f, -1.1f, 2f, false, false, false, false) == HhSharedCore.kEndLevel, "too far down");
        Check(HhSharedCore.SnapEnd(true, true, true, 2.1f, 0f, 2f, false, false, false, false) == HhSharedCore.kEndFar, "2.1 m: too far");
        Check(HhSharedCore.SnapEnd(true, true, true, 2.1f, 0f, 4f, false, false, false, false) == HhSharedCore.kEndFar, "never past the cap, whatever the caller's limit");
        Check(HhSharedCore.SnapEnd(true, true, true, 1.6f, 0f, 1.5f, false, false, false, false) == HhSharedCore.kEndFar, "a caller's shorter limit holds");
        Check(HhSharedCore.SnapEnd(true, false, true, 1f, 0f, 2f, true, false, false, false) == HhSharedCore.kEndLocked, "the player's door lock");
        Check(HhSharedCore.SnapEnd(true, false, true, 1f, 0f, 2f, false, true, false, false) == HhSharedCore.kEndPrivacy, "an occupied privacy situation");
        Check(HhSharedCore.SnapEnd(true, true, true, 1f, 0f, 2f, false, true, false, false) == HhSharedCore.kEndPrivacy, "privacy refuses on its own, not through the room test");
        Check(HhSharedCore.SnapEnd(true, true, true, 1f, 0f, 2f, true, false, false, false) == HhSharedCore.kEndLocked, "the lock refuses on its own");
        Check(HhSharedCore.SnapEnd(true, true, true, 1f, 0f, 2f, false, false, true, false) == HhSharedCore.kEndSim, "a Sim there");
        Check(HhSharedCore.SnapEnd(true, true, true, 1f, 0f, 2f, false, false, false, true) == HhSharedCore.kEndCrib, "a crib there");
        Check(BlockedUseCore.PickSlot(new float[] { 2.5f }, new float[] { 0f }, new bool[] { true }, 1, HhSharedCore.kSnapCap, 1f) == -1, "a slot 2.5 m away is no snap slot (was 4 m)");

        // no walk ends on a Sim (review 1211 r2-clip #4). Hand mutant "return walked" fails the second.
        Check(BlockedUseCore.ClipArrived(true, false), "clip walk done, nobody there");
        Check(!BlockedUseCore.ClipArrived(true, true), "a Sim came to the slot during the clip walk: not an arrival");
        Check(!BlockedUseCore.ClipArrived(false, false), "a stopped walk");

        // a cancel during the grace stops blockeduse's clip and snap as well (#5)
        Check(HhSharedCore.GraceCancelled(false, true) && HhSharedCore.GraceCancelled(true, false) && !HhSharedCore.GraceCancelled(false, false), "cancelled during the grace");

        // a stopped clip walk cools the case, a cancelled one does not (#10)
        Check(HhSharedCore.StoppedCools(false, false, false) && !HhSharedCore.StoppedCools(false, false, true) && !HhSharedCore.StoppedCools(true, false, false), "stopped clip walk: cooldown unless cancelled");

        // out again
        Check(BlockedUseCore.ExitLook(true, false, 0.1f, 0.75f, 10, 1000) == BlockedUseCore.kExitWait, "the interaction still runs");
        Check(BlockedUseCore.ExitLook(false, true, 0.1f, 0.75f, 10, 1000) == BlockedUseCore.kExitWait, "lying in the bed");
        Check(BlockedUseCore.ExitLook(false, false, 2f, 0.75f, 10, 1000) == BlockedUseCore.kExitGone, "walked away");
        Check(BlockedUseCore.ExitLook(true, true, 0.1f, 0.75f, 2000, 1000) == BlockedUseCore.kExitGone, "too old");
        Check(BlockedUseCore.ExitLook(false, false, 0.1f, 0.75f, -5, 1000) == BlockedUseCore.kExitGone, "clock went back");
        Check(BlockedUseCore.ExitLook(false, false, 0.1f, 0.75f, 10, 1000) == BlockedUseCore.kExitCheck, "done, standing, at the slot");
        Check(BlockedUseCore.ExitSnap(false, true, false), "cannot walk away: put back");
        Check(!BlockedUseCore.ExitSnap(true, true, false), "the plan succeeded");
        Check(!BlockedUseCore.ExitSnap(false, false, false), "a plan from a named point");
        Check(!BlockedUseCore.ExitSnap(false, true, true), "can walk to where it came from");

        // the snap out's end (review 1211 r2-clip #6). Hand mutant "return true" fails lines 2-4; "ownRules" dropped fails line 3.
        Check(HhSharedCore.SnapOutOk(HhSharedCore.kEndOk, true) && HhSharedCore.SnapOutOk(HhSharedCore.kEndOk, false), "a spot that passes: put back");
        Check(!HhSharedCore.SnapOutOk(HhSharedCore.kEndSim, true) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndCrib, true) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndLocked, true)
            && !HhSharedCore.SnapOutOk(HhSharedCore.kEndPrivacy, true) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndLevel, true) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndUnknown, true), "a Sim, a crib, a lock, privacy, another level: not put back");
        Check(!HhSharedCore.SnapOutOk(HhSharedCore.kEndFar, true) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndRoom, true), "blockeduse's own way out: 2 m, same room");
        Check(!HhSharedCore.SnapOutOk(HhSharedCore.kEndSim, false) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndCrib, false) && !HhSharedCore.SnapOutOk(HhSharedCore.kEndLocked, false)
            && !HhSharedCore.SnapOutOk(HhSharedCore.kEndPrivacy, false), "another owner's way out never ends on a Sim, a crib, or behind a lock or privacy");
        Check(HhSharedCore.SnapOutOk(HhSharedCore.kEndFar, false) && HhSharedCore.SnapOutOk(HhSharedCore.kEndRoom, false), "another owner's way out may be longer (its snap in was)");
        Check(HhSharedCore.SnapEnd(true, true, true, 5.5f, 0f, 2f, false, false, false, false) == HhSharedCore.kEndFar, "the spot it came from, 5.5 m away after a clip walk: no snap out");

        // the snap out runs on the Sim's own task only (review 1211 r2-clip #8). Hand mutant "return true" fails the second.
        Check(HhSharedCore.OwnTask(77UL, 77UL), "the Sim's own task: snap out");
        Check(!HhSharedCore.OwnTask(78UL, 77UL) && !HhSharedCore.OwnTask(0UL, 77UL) && !HhSharedCore.OwnTask(0UL, 0UL), "another task or none: the entry waits");

        Console.WriteLine(sFail == 0 ? "blockeduse selftest: " + sRun + " checks passed" : "blockeduse selftest: " + sFail + " of " + sRun + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}

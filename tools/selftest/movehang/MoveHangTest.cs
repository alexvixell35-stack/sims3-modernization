using System;
using Ts3Fixes;

// Offline checks of MoveHangCore (mods/ts3fixes/src/MoveHang.cs, docs/2048). The mutant rows are EA's own behaviour: each
// one must give the broken result the fix is there to change.
static class MoveHangTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's MovingSituation.CleanUp (:376-387): no Sim is moved, the flag is cleared whatever else is moving
    static bool EaTeleport(bool hasLot, bool onLot, bool inRabbitHole, bool dying, bool queued, bool fading) { return false; }
    // the first build of the watchdog: EA's Exit() for every live move, the state's arrival never runs
    static int ExitOnly(bool arrivalLeaf, bool toNpcLot, bool hasLot, bool hasMover) { return 0; }
    static bool EaFlagAfterCleanUp(bool otherLive) { return false; }
    // EA: no watchdog; an exception in a callback ends nothing
    static int EaWatch(bool exited, bool listed, bool seen, float alive, float limit) { return 0; }
    static bool EaGuardExit(bool returned, bool exited) { return false; }

    // movers left off the new lot after the move ended (each: on the lot?), with a teleport rule
    delegate bool TeleportRule(bool hasLot, bool onLot, bool inRabbitHole, bool dying, bool queued, bool fading);
    static int LeftOff(TeleportRule rule, bool[] onLot)
    {
        int n = 0;
        foreach (bool on in onLot) if (!on && !rule(true, on, false, false, false, false)) n++;
        return n;
    }

    static int Main()
    {
        // household gate (FamilyFixCore.Applies): most moves are the player's own
        Check(!FamilyFixCore.Applies(true, false, true), "base switch alone: never the player's household");
        Check(FamilyFixCore.Applies(true, false, false), "base switch: an NPC household's move");
        Check(FamilyFixCore.Applies(true, true, true) && !FamilyFixCore.Applies(false, true, true), "hh widens it, alone it does nothing");

        // 1. movefinish: the leader is reset two blocks from the new home; ReachedLot ends the move where everyone stands
        bool[] resetMidWalk = { false, false, false, true };  // leader and two followers on the street, a toddler already carried in
        Check(LeftOff(EaTeleport, resetMidWalk) == 3, "mutant (EA): three movers stay on the street, the move counts as done");
        Check(LeftOff(MoveHangCore.Teleport, resetMidWalk) == 0, "fix: each off-lot mover gets EA's teleport to the mailbox");
        Check(!MoveHangCore.Teleport(true, true, false, false, false, false), "a mover on the lot: left alone (normal arrival)");
        Check(!MoveHangCore.Teleport(false, false, false, false, false, false), "no lot (moved off-screen, to the bin): nothing to reach");
        Check(!MoveHangCore.Teleport(true, false, true, false, false, false), "in a rabbit hole (work, school): left alone");
        Check(!MoveHangCore.Teleport(true, false, false, true, false, false), "dying: the reaper's, left alone");
        Check(!MoveHangCore.Teleport(true, false, false, false, true, false), "EA's own timeout teleport already queued: not a second one");
        Check(!MoveHangCore.Teleport(true, false, false, false, false, true), "EA is fading it out (to the bin, its own teleport): left alone");
        // a normal arrival: a follower one metre past the lot line keeps its place
        float near = MoveHangCore.NearLimit(15f);
        Check(MoveHangCore.NearLot(1f, near) && MoveHangCore.NearLot(15f, near), "within 15 m of the lot: arrived, not teleported");
        Check(!MoveHangCore.NearLot(40f, near), "40 m off (stopped two lots away): teleported");
        Check(MoveHangCore.NearLimit(2f) == 5f && MoveHangCore.NearLimit(0f) == 5f && MoveHangCore.NearLimit(30f) == 30f, "near tuning never below 5 m");
        Check(MoveHangCore.FadeCallback("DestroyObjectOnFadeOutCallBack", "GameObject"), "fading to be destroyed (to the bin, off-screen)");
        Check(MoveHangCore.FadeCallback("Callback", "GoHereFailureHelper") && MoveHangCore.FadeCallback("Callback", "PlaceSimHelper"),
            "EA's GoHereWith failure fade (its teleport or safe spot next)");
        Check(!MoveHangCore.FadeCallback("Callback", "SomeOtherHelper") && !MoveHangCore.FadeCallback("DestroyObject", "GameObject"), "other alarms: not a fade");

        // watchdog limit: never at or below EA's horse walk timeout (60 x 3) plus the wave stage
        Check(MoveHangCore.Limit(240f) == 240f && MoveHangCore.Limit(600f) == 600f, "tuned limit kept from 240 up");
        Check(MoveHangCore.Limit(60f) == 240f && MoveHangCore.Limit(0f) == 240f, "a lower tuning is raised to 240");
        Check(MoveHangCore.Limit(0f) > MoveHangCore.kEaLongestWalkMinutes, "the limit stays above EA's 180-minute horse timeout");

        // watchdog: a move alive past the limit
        float lim = MoveHangCore.Limit(240f);
        Check(EaWatch(false, true, false, 5000f, lim) == 0, "mutant (EA): a move stuck in the wave stage lives forever (autonomy off, no socials)");
        Check(MoveHangCore.Watch(false, true, false, 5000f, lim) == 1, "fix: past the limit, EA's Exit()");
        Check(MoveHangCore.Watch(false, true, false, 240f, lim) == 0, "a horse group at EA's 180 minutes + the wave stage: still EA's");
        Check(MoveHangCore.Watch(false, true, false, 30f, lim) == 0, "a walking move: left alone");
        // exited, never cleaned up (a child's CleanUp threw inside Exit)
        Check(EaWatch(true, true, true, 10f, lim) == 0, "mutant (EA): role, autonomy count, hidden socials stay on every mover");
        Check(MoveHangCore.Watch(true, true, false, 10f, lim) == 0, "first sight of an exited, listed move: wait one pass (an Exit may be in progress)");
        Check(MoveHangCore.Watch(true, true, true, 10f, lim) == 2, "second sight: the root CleanUp body");
        Check(MoveHangCore.Watch(true, false, false, 0f, lim) == 2, "dropped from the list by the load (PostLoad): the root CleanUp body at once");
        Check(MoveHangCore.Watch(false, false, false, 5000f, lim) == 1, "a live move only a Sim's role list holds: the age rule");
        // how the watchdog ends a live move: the state's own EA arrival
        Check(ExitOnly(true, true, true, true) == 0, "mutant (Exit without arrival): an NPC-lot move never runs Lot.MoveIn, the household stays homeless");
        Check(MoveHangCore.WatchEnd(true, true, true, true) == 1, "fix: NPC-lot move: its ReachedLot (Lot.MoveIn, then EA's Exit)");
        Check(ExitOnly(true, true, false, true) == 0 && MoveHangCore.WatchEnd(true, true, false, true) == 2,
            "move to no lot: mutant leaves the Sims in the world; fix: ReachedOffscreen (fade to the bin)");
        Check(MoveHangCore.WatchEnd(true, false, true, true) == 1, "active-lot moves: their ReachedLot (buffs, the old lot's cleanup)");
        Check(MoveHangCore.WatchEnd(false, false, true, true) == 0, "no child state (or none with an arrival): EA's Exit()");
        Check(MoveHangCore.WatchEnd(true, true, true, false) == 0, "no mover left to pass: EA's Exit()");

        // 3. moveflagkeep: a marriage move walks two groups (GMM :749-750); the first CleanUp clears the flag
        bool other = MoveHangCore.OtherLive(true, false, false);
        Check(!EaFlagAfterCleanUp(other), "mutant (EA): Edit Town, Build and Move open while the second group still walks");
        Check(other, "fix: the flag stays set while the other group walks");
        Check(!MoveHangCore.OtherLive(true, true, false), "the move being cleaned up does not count");
        Check(!MoveHangCore.OtherLive(true, false, true), "an exited move does not count");
        Check(!MoveHangCore.OtherLive(false, false, false), "another kind of situation does not count");

        // 2. movereachguard: an exception in ReachedLot (a CC object's ThrowAwayImmediately in Lot.CleanUpForMoving)
        Check(!EaGuardExit(false, false), "mutant (EA): the move stays alive with no interaction left to end it");
        Check(MoveHangCore.GuardExit(false, false), "fix: EA's Exit() ends it");
        Check(!MoveHangCore.GuardExit(true, false), "a wave that returned (other movers still waving): not ended");
        Check(!MoveHangCore.GuardExit(true, true) && !MoveHangCore.GuardExit(false, true), "already exited: not a second Exit");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

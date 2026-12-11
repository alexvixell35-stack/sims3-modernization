using System;
using Ts3Fixes;

static class VhomeFadeWalkTest
{
    static int sFail;
    static void Eq(object got, object want, string what)
    {
        if (!Equals(got, want)) { sFail++; Console.WriteLine("FAIL " + what + ": got " + got + ", want " + want); }
    }

    static int Main()
    {
        // exhaustive over (on, ctx, household, offLot, standing, seen): only ctx && !household && offLot && standing leaves "exempt"
        int walks = 0, woulds = 0;
        for (int m = 0; m < 64; m++)
        {
            bool on = (m & 1) != 0, ctx = (m & 2) != 0, hh = (m & 4) != 0, off = (m & 8) != 0, seen = (m & 16) != 0, standing = (m & 32) != 0;
            int v = VhomeFadeWalkCore.Decide(on, ctx, hh, off, standing, seen);
            bool ours = ctx && !hh && off && standing;
            if (!ours) Eq(v, VhomeFadeWalkCore.kExempt, "exempt (mask " + m + ")");
            else if (!seen) Eq(v, VhomeFadeWalkCore.kUnseen, "unseen left to EA (mask " + m + ")");
            else Eq(v, on ? VhomeFadeWalkCore.kWalk : VhomeFadeWalkCore.kWould, "seen (mask " + m + ")");
            if (v == VhomeFadeWalkCore.kWalk) walks++;
            if (v == VhomeFadeWalkCore.kWould) woulds++;
        }
        Eq(walks, 1, "exactly one walking input of 64");
        Eq(woulds, 1, "exactly one would input of 64");
        Eq(VhomeFadeWalkCore.Decide(true, true, false, true, false, true), VhomeFadeWalkCore.kExempt, "parented or out of world (boat driver, review 12-11 M1): EA's fade, no walk");
        // the walk goal: not a step, not beyond EA's search radius
        Eq(VhomeFadeWalkCore.GoalOk(1f, 200f), false, "goal at the Sim's feet");
        Eq(VhomeFadeWalkCore.GoalOk(60f, 200f), true, "goal 60 m");
        Eq(VhomeFadeWalkCore.GoalOk(200.4f, 200f), true, "goal just past the 200 m ask (s2804: the engine answers about the asked distance)");
        Eq(VhomeFadeWalkCore.GoalOk(31f, 30f), true, "goal just past the 30 m ask");
        Eq(VhomeFadeWalkCore.GoalOk(60f, 30f), false, "goal far past the 30 m ask");
        Eq(VhomeFadeWalkCore.GoalOk(300f, 200f), false, "goal far past the 200 m ask");
        Eq(VhomeFadeWalkCore.kAsks[0] == 30f && VhomeFadeWalkCore.kAsks[1] == 200f, true, "EA's service asks: 30 m, then 200 m");
        // deferred fade re-check (review 12-11 H2): StillFade(otherService, serviceHousehold, virtualHome, household)
        Eq(VhomeFadeWalkCore.StillFade(false, true, false, false), true, "worker unchanged: fade");
        Eq(VhomeFadeWalkCore.StillFade(true, true, false, false), false, "taken by a new service: no fade");
        Eq(VhomeFadeWalkCore.StillFade(false, false, false, false), false, "left the service household: no fade");
        Eq(VhomeFadeWalkCore.StillFade(false, true, true, false), false, "has a virtual home now: no fade");
        Eq(VhomeFadeWalkCore.StillFade(false, true, false, true), false, "household / selectable now: no fade");
        // probe labels
        Eq(VhomeFadeWalkCore.ProbeWho("Ann Bee 0x1", "Cy Dee"), "Ann Bee 0x1 (router Cy Dee, its door rights)", "named resident");
        Eq(VhomeFadeWalkCore.ProbeWho(null, "Cy Dee"), "an NPC (router Cy Dee, its door rights)", "unknown NPC");
        // resident spot outcomes
        Eq(VhomeFadeWalkCore.RsOutcome(2, true, true, -1, false), "accepted (residentspawnslot)", "slot on");
        Eq(VhomeFadeWalkCore.RsOutcome(2, true, false, -1, false), "would accept (residentspawnslot off)", "slot off");
        Eq(VhomeFadeWalkCore.RsOutcome(0, false, true, 1, false), "would accept (residentspawnwalk off)", "elevator case, walk off (the 12-09 log's case)");
        Eq(VhomeFadeWalkCore.RsOutcome(0, false, true, 1, true), "accepted (residentspawnwalk)", "elevator case, walk on");
        Eq(VhomeFadeWalkCore.RsOutcome(0, false, true, 0, true), "kept: no way out for the resident either", "no way out");
        Eq(VhomeFadeWalkCore.RsOutcome(1, false, true, -1, true), "kept: a locked door the resident cannot pass", "door kept");
        // servicefadewalk (docs/783 §3): ServiceDecide(on, live, fade, household, pendingShow, standing, onLot, special, seen)
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, false, true, true, false, true), VhomeFadeWalkCore.kWalk, "seen worker, drive-away failed on the lot: walk off first");
        Eq(VhomeFadeWalkCore.ServiceDecide(false, true, true, false, false, true, true, false, true), VhomeFadeWalkCore.kWould, "switch off: would");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, false, true, true, false, false), VhomeFadeWalkCore.kUnseen, "unseen: EA's fade");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, false, true, false, false, true, true, false, true), VhomeFadeWalkCore.kExempt, "not live (travel, shutdown): EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, false, false, false, true, true, false, true), VhomeFadeWalkCore.kExempt, "EA would not fade (virtual home, kept worker): EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, true, false, true, true, false, true), VhomeFadeWalkCore.kExempt, "household Sim: EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, true, true, true, false, true), VhomeFadeWalkCore.kExempt, "still hidden (show alarm pending): EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, false, false, true, false, true), VhomeFadeWalkCore.kExempt, "in the car (drive-away worked): EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, false, true, false, false, true), VhomeFadeWalkCore.kExempt, "on the street: EA");
        Eq(VhomeFadeWalkCore.ServiceDecide(true, true, true, false, false, true, true, true, true), VhomeFadeWalkCore.kExempt, "game-state cleanup: EA");
        Eq(VhomeFadeWalkCore.FadeNow(true, true, 1f), true, "walk over: fade");
        Eq(VhomeFadeWalkCore.FadeNow(false, false, 1f), true, "nobody sees it mid-walk: fade");
        Eq(VhomeFadeWalkCore.FadeNow(false, true, 29f), false, "seen and walking: not yet");
        Eq(VhomeFadeWalkCore.FadeNow(false, true, 30f), true, "cap: fade");
        Console.WriteLine(sFail == 0 ? "vhomefadewalk: ok (64 inputs + 31 cases)" : "vhomefadewalk: " + sFail + " failures");
        return sFail == 0 ? 0 : 1;
    }
}

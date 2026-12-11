using System;
using Ts3Fixes;

// Offline self-check of the docs/891 rules (ExitClipCore as ExitClip.cs calls them, with HhSharedCore's scope and grace):
// a model of EA's exit wait (one push, then a poll of the slot every 5 ticks) and of a push site (push, test, EA's
// alternative), run with and without the rule. EA alone must wait for as long as an unpushable Sim stands on the slot.
static class ExitClipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    const int K = ExitClipCore.kKeep, W = ExitClipCore.kWait, R = ExitClipCore.kRepush, C = ExitClipCore.kClip;

    // One wait at a wait site, polled every pollMs. blockerLeavesOnPushAt: the blocker becomes pushable at that ms (-1 never).
    // Returns the ms at which the leaver got out (-1 = still waiting at limitMs); clip: whether by a clip.
    static int Wait(bool on, bool hh, bool player, bool bySim, int small, bool pair, int graceMs, int pollMs, int pauseAt, int pauseMs, int blockerLeavesOnPushAt, int limitMs, out bool clip, out int repushes)
    {
        clip = false; repushes = 0;
        int scope = HhSharedCore.Scope(true, true, player, on, on && hh);
        bool acts = ExitClipCore.Acts(scope);
        bool blocked = true;
        int elapsed = 0, last = 0, repush = 0;
        for (int now = 0; now <= limitMs; now += pollMs)
        {
            if (pauseAt >= 0 && now >= pauseAt) { now += pauseMs; pauseAt = -1; }
            if (!blocked) return now;                       // EA's own test: free
            elapsed = ExitClipCore.Elapsed(elapsed, now - last);
            if (elapsed == 0) repush = now;
            last = now;
            int step = ExitClipCore.WaitStep(acts, ExitClipCore.Clippable(bySim, 1, small, pair), elapsed, graceMs, now - repush);
            if (step == R)
            {
                repush = now; repushes++;
                if (blockerLeavesOnPushAt >= 0 && now >= blockerLeavesOnPushAt) blocked = false;   // EA's push works now
            }
            else if (step == C) { clip = true; return now; }
        }
        return -1;
    }

    static void Main()
    {
        bool clip; int rp;
        int npcGrace = HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, true, true));
        int hhGrace = HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, true, false));
        Check(npcGrace == 1000 && hhGrace == 2500, "npcclipgrace: NPC 1 s, household 2.5 s");
        Check(HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, false, true)) == 2500, "npcclipgrace off: the shared grace for NPCs too");

        // ---- wait sites
        Check(Wait(false, false, false, true, 0, false, npcGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1 && !clip && rp == 0, "switch off: EA's wait holds (and nothing is pushed)");
        int t = Wait(true, false, false, true, 0, false, npcGrace, 100, -1, 0, -1, 60000, out clip, out rp);
        Check(t == 1000 && clip && rp == 1, "NPC held by an unpushable Sim: out at its 1 s grace, one push made again before");
        t = Wait(true, true, true, true, 0, false, hhGrace, 100, -1, 0, -1, 60000, out clip, out rp);
        Check(t == 2500 && clip && rp == 4, "household Sim with the hh switch: out at 2.5 s");
        Check(Wait(true, false, true, true, 0, false, hhGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1 && !clip, "household Sim without the hh switch: EA's wait");
        Check(Wait(false, true, true, true, 0, false, hhGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1 && !clip, "hh switch alone (base off): nothing");
        Check(Wait(true, true, false, false, 0, false, npcGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1 && rp == 0, "an object or a wall on the slot: EA's wait, no push");
        Check(Wait(true, true, false, true, 1, false, npcGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1, "a toddler on the slot: never stood on");
        Check(Wait(true, true, false, true, 0, true, npcGrace, 100, -1, 0, -1, 60000, out clip, out rp) == -1, "showertogether pair: its own exit gate");
        t = Wait(true, true, true, true, 0, false, hhGrace, 100, -1, 0, 400, 60000, out clip, out rp);
        Check(t == 600 && !clip && rp == 1, "the blocker leaves on the push made again: EA's test ends the wait, no clip");
        t = Wait(true, true, true, true, 0, false, hhGrace, 100, 1000, 30000, -1, 90000, out clip, out rp);
        Check(clip && t == 1000 + 30000 + 2500, "a pause inside the wait starts the grace again");
        Check(ExitClipCore.Elapsed(900, ExitClipCore.kGapResetMs) == 900 + ExitClipCore.kGapResetMs && ExitClipCore.Elapsed(900, ExitClipCore.kGapResetMs + 1) == 0 && ExitClipCore.Elapsed(900, -5) == 0, "gap rule edges (tick counter wrap = restart)");
        Check(ExitClipCore.WaitStep(true, true, 999, 1000, 499) == W && ExitClipCore.WaitStep(true, true, 999, 1000, 500) == R && ExitClipCore.WaitStep(true, true, 1000, 1000, 500) == C, "wait step edges");
        Check(ExitClipCore.WaitStep(false, true, 9999, 1000, 9999) == K && ExitClipCore.WaitStep(true, false, 9999, 1000, 9999) == K, "out of scope / not clippable: keep, no push");

        // ---- the test that is EA's exit test
        Check(ExitClipCore.ExitTest(true, true, true, false, true, false), "the plain 2-argument test of a Sim using the object");
        Check(!ExitClipCore.ExitTest(false, true, true, false, true, false) && !ExitClipCore.ExitTest(true, false, true, false, true, false)
            && !ExitClipCore.ExitTest(true, true, false, false, true, false) && !ExitClipCore.ExitTest(true, true, true, true, true, false)
            && !ExitClipCore.ExitTest(true, true, true, false, false, false) && !ExitClipCore.ExitTest(true, true, true, false, true, true), "any other slot test is EA's");
        Check(ExitClipCore.WaitSite(ExitClipCore.kSiteShower) && ExitClipCore.WaitSite(ExitClipCore.kSiteSpace) && !ExitClipCore.WaitSite(ExitClipCore.kSiteBed) && !ExitClipCore.WaitSite(ExitClipCore.kSiteRocker) && !ExitClipCore.WaitSite(ExitClipCore.kSiteNone), "wait sites");
        Check(ExitClipCore.PushSite(ExitClipCore.kSiteBed) && ExitClipCore.PushSite(ExitClipCore.kSiteRocker) && !ExitClipCore.PushSite(ExitClipCore.kSiteShower) && !ExitClipCore.PushSite(ExitClipCore.kSiteSpace) && !ExitClipCore.PushSite(ExitClipCore.kSiteNone), "push sites");

        // ---- who may be clipped through
        Check(ExitClipCore.Clippable(true, 1, 0, false) && ExitClipCore.Clippable(true, 3, 0, false), "Sims only");
        Check(!ExitClipCore.Clippable(false, 1, 0, false) && !ExitClipCore.Clippable(true, 0, 0, false) && !ExitClipCore.Clippable(true, 2, 1, false) && !ExitClipCore.Clippable(true, 1, 0, true), "object / nobody found / a child among them / pair");

        // ---- push sites
        Check(ExitClipCore.PushStart(true, true, 0, false) == K && ExitClipCore.PushStart(true, false, 1, true) == K, "nothing in the way: EA's answer");
        Check(ExitClipCore.PushStart(false, true, 0, false) == W, "a Sim on the bed side's footprint: the grace");
        Check(ExitClipCore.PushStart(false, true, 0, true) == K, "a single bed's other side is free: EA's own swap first");
        Check(ExitClipCore.PushStart(false, false, 0, false) == K && ExitClipCore.PushStart(false, true, 1, false) == K, "an object / a child: EA's push and wait");
        // which pushes the hook takes
        int Sh = ExitClipCore.kSiteShower, Sp = ExitClipCore.kSiteSpace, Bd = ExitClipCore.kSiteBed, Rk = ExitClipCore.kSiteRocker;
        Check(ExitClipCore.PushMode(Sh, true, true, true, true, true, false, false) == 1 && ExitClipCore.PushMode(Sp, true, false, true, true, true, false, false) == 1, "a wait site's exit push in scope: started without EA's wait");
        Check(ExitClipCore.PushMode(Sh, true, true, true, true, true, false, true) == 1, "a wait site ignores exit reasons (EA's wait does too)");
        Check(ExitClipCore.PushMode(Sh, false, true, true, true, true, false, false) == 0 && ExitClipCore.PushMode(Sh, true, true, false, true, true, false, false) == 0
            && ExitClipCore.PushMode(Sh, true, true, true, false, true, false, false) == 0 && ExitClipCore.PushMode(Sh, true, true, true, true, false, false, false) == 0
            && ExitClipCore.PushMode(Sh, true, true, true, true, true, true, false) == 0, "wait site: switch off / another footprint / not the user / out of scope / a pair: EA's call");
        Check(ExitClipCore.PushMode(Bd, false, true, false, true, true, false, false) == 2 && ExitClipCore.PushMode(Rk, true, true, true, true, true, true, false) == 2, "a push site in scope (any footprint of the bed; pairs are a shower matter)");
        Check(ExitClipCore.PushMode(Bd, true, false, true, true, true, false, false) == 0 && ExitClipCore.PushMode(Bd, true, true, true, false, true, false, false) == 0
            && ExitClipCore.PushMode(Bd, true, true, true, true, false, false, false) == 0 && ExitClipCore.PushMode(Bd, true, true, true, true, true, false, true) == 0, "push site: switch off / not in it / out of scope / cancelled: EA's call");
        Check(ExitClipCore.PushMode(ExitClipCore.kSiteNone, true, true, true, true, true, false, false) == 0, "any other object: EA's call");
        Check(ExitClipCore.PushEnd(true, false, true) == K && ExitClipCore.PushEnd(true, true, true) == K, "cancelled in the grace: EA's answer");
        Check(ExitClipCore.PushEnd(false, true, true) == R && ExitClipCore.PushEnd(false, true, false) == R, "cleared in the grace: no clip");
        Check(ExitClipCore.PushEnd(false, false, true) == C && ExitClipCore.PushEnd(false, false, false) == K, "still Sims only: clip; a child or an object arrived: keep");
        Check(ExitClipCore.GrantLive(true, true, 0) && ExitClipCore.GrantLive(true, true, ExitClipCore.kGrantMs) && !ExitClipCore.GrantLive(true, true, ExitClipCore.kGrantMs + 1)
            && !ExitClipCore.GrantLive(false, true, 10) && !ExitClipCore.GrantLive(true, false, 10) && !ExitClipCore.GrantLive(true, true, -1), "a grant is for one object, one slot, 3 s");

        // ---- the step off
        Check(ExitClipCore.StepOff(true, 0) && !ExitClipCore.StepOff(true, 1) && !ExitClipCore.StepOff(false, 0), "step off only with nothing else queued (a player's queue is never touched)");
        Check(ExitClipCore.Acts(HhSharedCore.kGo) && !ExitClipCore.Acts(HhSharedCore.kWould) && !ExitClipCore.Acts(HhSharedCore.kExempt) && !ExitClipCore.Acts(HhSharedCore.kNone), "only scope go acts");

        if (sFails > 0) { Console.WriteLine("exitclip selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("exitclip selftest: ok");
    }
}

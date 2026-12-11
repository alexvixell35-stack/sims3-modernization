// Usage: node tools/selftest/standwaitlane/run.ts  (compiles this with StandWaitLaneCore.cs and StandWaitCore.cs)
// Also standwaitlaneclip (docs/686 §7d): its rules run against hand mutants, each of which must fail a check.
// Offline self-check of the docs/686 §7c lane-end rule: when the cycle is the shape, which lane holders are taken, and a
// model of the Collins deadlock (two waiters, each on the far lane end of the other's door) run cycle by cycle. Exit 1 on failure.
using System;
using Ts3Fixes;

static class StandWaitLaneTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Shape()
    {
        Check(StandWaitLaneCore.Applies(true, 0, false, true), "portal locked, no door locked, no answer, a door: the shape");
        Check(!StandWaitLaneCore.Applies(true, 1, false, true), "a door the plan locked (player lock, door rule): EA's wait");
        Check(!StandWaitLaneCore.Applies(true, 0, true, true), "a locked callback answer in the wait (privacy, mod): EA's wait");
        Check(!StandWaitLaneCore.Applies(true, 0, false, false), "nearest portal not a door (stairs, ladder): other rules");
        Check(!StandWaitLaneCore.Applies(false, 0, false, true), "another plan answer: not ours");
    }

    static void Holders()
    {
        Check(StandWaitLaneCore.Holder(true, false, false, false) == StandWaitLaneCore.kSelf, "the waiter itself");
        Check(StandWaitLaneCore.Holder(false, false, false, true) == StandWaitLaneCore.kPrivacy, "a privacy situation's Sim is never asked");
        Check(StandWaitLaneCore.Holder(false, true, true, true) == StandWaitLaneCore.kPrivacy, "privacy first");
        Check(StandWaitLaneCore.Holder(false, false, true, false) == StandWaitLaneCore.kPlayerOrder, "a Sim on a player's order is never asked");
        Check(StandWaitLaneCore.Holder(false, true, false, false) == StandWaitLaneCore.kWalking, "a Sim walking through is not asked");
        Check(StandWaitLaneCore.Holder(false, false, false, false) == StandWaitLaneCore.kTake, "an idle or waiting Sim is taken");
        Check(StandWaitLaneCore.kHolderNames.Length == 5, "a name per holder answer");
    }

    static StandWaitCore.Blocker Holder(ulong id, int rank, bool lane, bool waiting, bool namedMe)
    {
        StandWaitCore.Blocker b = new StandWaitCore.Blocker();
        b.Id = id; b.Rank = rank; b.Pushable = true; b.InScope = true; b.Partner = true; b.Lane = lane; b.Waiting = waiting; b.NamedMe = namedMe;
        return b;
    }

    // Collins: Rosemarie (id 1) and Cristobel (id 2), social partners, each on the other's lane end; plans fail with blocker
    // None. Without the rule neither is named (n = 0): no push, both wait to the timeout. With it each names the other.
    static void Collins()
    {
        int rank = StandWaitCore.Rank(1, false);
        bool[] push = new bool[1];
        StandWaitCore.Blocker[] none = new StandWaitCore.Blocker[0];
        StandWaitCore.Decision off = StandWaitCore.Decide(false, false, rank, 1, none, 0, new bool[0]);
        Check(off.Pushes == 0 && !off.Yield, "before: nobody named, nothing pushed (the 22 sim-min wait)");

        // the first cycle in which they name each other, neither has yet named the other in a past cycle, so both may push once
        // cycle 2+: mutual, equal rank: only the outranked Sim is pushed
        StandWaitCore.Blocker[] b = { Holder(2, rank, true, true, true) };
        StandWaitCore.Decision a = StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        bool aPushes = push[0];
        b[0] = Holder(1, rank, true, true, true);
        StandWaitCore.Decision c = StandWaitCore.Decide(false, false, rank, 2, b, 1, push);
        bool cPushes = push[0];
        Check(aPushes != cPushes && a.Withheld + c.Withheld == 1, "mutual: exactly one of the pair pushes, the other is withheld");
        Check(aPushes && !cPushes, "the lower object id outranks at equal rank: Rosemarie pushes Cristobel");
        StandWaitCore.Decision y = StandWaitCore.Decide(true, false, rank, 2, b, 1, push);
        Check(y.Yield && !y.YieldTerminate, "the pushed Sim yields with the game's push exit (the route goes on after the step aside)");

        b[0] = Holder(2, rank, true, false, false);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(push[0], "an idle Sim on the lane end (not waiting) is pushed, as the door does");
        b[0] = Holder(2, rank, false, false, false);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "a partner that is not on a lane end is spared as before");
        b[0] = Holder(2, rank, true, false, false); b[0].InScope = false;
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "a household holder without standwaitlanehh is out of scope");
        b[0] = Holder(2, rank, true, false, false); b[0].Pushable = false;
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "the game's IsSimPushable refusal holds");
        b[0] = Holder(2, StandWaitCore.Rank(3, false), true, true, true);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "mutual with a higher-priority holder: the waiter yields instead");
    }

    // standwaitlaneclip (docs/686 §7d). The rule under test is passed in, so the same checks run on the real rule and on
    // hand-written mutants (each one guard dropped or reordered); every mutant must fail at least one check.
    delegate int ClipRule(bool playerLock, bool privacy, bool toHolder, float nearDist, float farToGoal, float nearToGoal, bool spot);
    delegate bool DueRule(int laneRun, bool clipped);

    static int ClipChecks(ClipRule clip, DueRule due, bool report)
    {
        int fails = 0;
        Action<bool, string> chk = (ok, what) => { if (!ok) { fails++; if (report) Console.WriteLine("FAIL: " + what); } };
        // Rosemarie, lnsoak1211: 1 m from the near lane end, the mirror beyond the door, a free spot in the bathroom
        chk(clip(false, false, false, 1.0f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipOk, "the held lane with a free spot beyond clips");
        chk(clip(true, false, false, 1.0f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipLock, "a player's door lock is never bypassed");
        chk(clip(true, true, true, 3f, 3f, 1f, false) == StandWaitLaneCore.kClipLock, "the lock is named first, whatever else holds");
        chk(clip(false, true, false, 1.0f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipPrivacy, "a privacy situation beyond (owner inside) is never entered");
        chk(clip(false, true, true, 1.0f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipPrivacy, "privacy before the walk-to-holder rule");
        chk(clip(false, false, true, 1.0f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipToHolder, "Omar: a walk to a Sim on the lane end is not clipped past it");
        chk(clip(false, false, false, StandWaitLaneCore.kClipReach + 0.5f, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipFar, "Martina: 3 m from the door is no portal clip");
        chk(clip(false, false, false, StandWaitLaneCore.kClipReach, 1.2f, 2.1f, true) == StandWaitLaneCore.kClipOk, "at 2 m it still is");
        chk(clip(false, false, false, 1.0f, 2.1f, 1.2f, true) == StandWaitLaneCore.kClipSide, "a goal on the waiter's side is not beyond the door");
        chk(clip(false, false, false, 1.0f, 1.5f, 1.5f, true) == StandWaitLaneCore.kClipSide, "a goal level with the door: not beyond");
        chk(clip(false, false, false, 1.0f, float.MaxValue, 0f, true) == StandWaitLaneCore.kClipSide, "no goal: no clip");
        chk(clip(false, false, false, 1.0f, 1.2f, 2.1f, false) == StandWaitLaneCore.kClipNoSpot, "no free spot (a Sim on every one, a crib, not routable): no clip");
        chk(!due(StandWaitLaneCore.kClipAfterCycles - 1, false), "the pushes come first: not due before kClipAfterCycles");
        chk(due(StandWaitLaneCore.kClipAfterCycles, false), "due once the holders outlasted the push cycles");
        chk(!due(StandWaitLaneCore.kClipAfterCycles + 5, true), "once per wait");
        chk(!due(0, false), "a run that broke (holder left, plan ok) starts again");
        return fails;
    }

    static void Clip()
    {
        Check(ClipChecks(StandWaitLaneCore.Clip, StandWaitLaneCore.ClipDue, true) == 0, "standwaitlaneclip rules");
        Check(StandWaitLaneCore.kClipNames.Length == 9, "a name per clip answer");
        // review r6 F6; hand mutants: PlanLeft always true -> 2nd fails; <= for < -> 2nd fails; always false -> 1st fails
        Check(StandWaitLaneCore.PlanLeft(0) && StandWaitLaneCore.PlanLeft(StandWaitLaneCore.kClipMaxPlans - 1), "spot plans left");
        Check(!StandWaitLaneCore.PlanLeft(StandWaitLaneCore.kClipMaxPlans) && !StandWaitLaneCore.PlanLeft(99), "after the failed spot plans the clip is over for the wait");
        Check(StandWaitLaneCore.kClipAfterCycles >= 2, "at least one cycle of pushes before a clip");

        // hand mutants: each must be caught
        ClipRule[] mClip = {
            (l, p, h, nd, fg, ng, s) => p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar
                : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk,                      // lock dropped
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : h ? StandWaitLaneCore.kClipToHolder : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar
                : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk,                      // privacy dropped
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar
                : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk,                      // walk-to-holder dropped
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder
                : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk,                      // reach dropped (a teleport)
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder
                : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk, // side dropped
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder
                : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar : !(fg < ng) ? StandWaitLaneCore.kClipSide : StandWaitLaneCore.kClipOk, // spot dropped (ends on a Sim)
            (l, p, h, nd, fg, ng, s) => h ? StandWaitLaneCore.kClipToHolder : l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy
                : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk, // order: holder before lock
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder
                : nd >= StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar : !(fg < ng) ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk, // off by one at 2 m
            (l, p, h, nd, fg, ng, s) => l ? StandWaitLaneCore.kClipLock : p ? StandWaitLaneCore.kClipPrivacy : h ? StandWaitLaneCore.kClipToHolder
                : nd > StandWaitLaneCore.kClipReach ? StandWaitLaneCore.kClipFar : fg > ng ? StandWaitLaneCore.kClipSide : !s ? StandWaitLaneCore.kClipNoSpot : StandWaitLaneCore.kClipOk, // level goal passes
        };
        DueRule[] mDue = {
            (r, c) => r >= StandWaitLaneCore.kClipAfterCycles,          // twice per wait
            (r, c) => !c && r >= StandWaitLaneCore.kClipAfterCycles - 1, // one push cycle short
            (r, c) => !c,                                               // no push first
        };
        int caught = 0;
        for (int i = 0; i < mClip.Length; i++)
            if (ClipChecks(mClip[i], StandWaitLaneCore.ClipDue, false) > 0) caught++; else Console.WriteLine("FAIL: clip mutant " + i + " not caught");
        for (int i = 0; i < mDue.Length; i++)
            if (ClipChecks(StandWaitLaneCore.Clip, mDue[i], false) > 0) caught++; else Console.WriteLine("FAIL: due mutant " + i + " not caught");
        Check(caught == mClip.Length + mDue.Length, "all " + (mClip.Length + mDue.Length) + " hand mutants caught");
        Console.WriteLine("standwaitlaneclip: " + caught + " of " + (mClip.Length + mDue.Length) + " hand mutants caught");

        // spot acceptance (socialdoor1211 asked whether a clip can land on the waiter's own place): run on the rule and mutants
        Func<Func<bool, bool, bool, float, bool, bool>, bool, int> spotChecks = (ok, report) =>
        {
            int f = 0;
            Action<bool, string> chk = (good, what) => { if (!good) { f++; if (report) Console.WriteLine("FAIL: " + what); } };
            chk(ok(true, false, false, 0.9f, true), "a free routable spot 0.9 m on, in the far room, is taken");
            chk(!ok(true, false, false, 0.0f, true), "the waiter's own place is never a clip spot");
            chk(!ok(true, false, false, StandWaitLaneCore.kClipMinMove - 0.01f, true), "nor a spot just beside it");
            chk(ok(true, false, false, StandWaitLaneCore.kClipMinMove, true), "kClipMinMove itself is far enough");
            chk(!ok(false, false, false, 0.9f, true), "another room (back on the waiter's side) is no spot");
            chk(!ok(true, true, false, 0.9f, true), "never on a Sim");
            chk(!ok(true, false, true, 0.9f, true), "never in a crib");
            chk(!ok(true, false, false, 0.9f, false), "never where the game cannot stand a Sim");
            return f;
        };
        Check(spotChecks(StandWaitLaneCore.SpotOk, true) == 0, "spot rules");
        Func<bool, bool, bool, float, bool, bool>[] mSpot = {
            (r, s, c, d, ok) => r && !s && !c && ok,                              // no minimum move (the clip onto its own place)
            (r, s, c, d, ok) => r && !s && !c && d > StandWaitLaneCore.kClipMinMove && ok,  // off by one at the minimum
            (r, s, c, d, ok) => !s && !c && d >= StandWaitLaneCore.kClipMinMove && ok,      // room dropped
            (r, s, c, d, ok) => r && !c && d >= StandWaitLaneCore.kClipMinMove && ok,       // Sim dropped
            (r, s, c, d, ok) => r && !s && d >= StandWaitLaneCore.kClipMinMove && ok,       // crib dropped
            (r, s, c, d, ok) => r && !s && !c && d >= StandWaitLaneCore.kClipMinMove,       // routable dropped
        };
        int spotCaught = 0;
        for (int i = 0; i < mSpot.Length; i++)
            if (spotChecks(mSpot[i], false) > 0) spotCaught++; else Console.WriteLine("FAIL: spot mutant " + i + " not caught");
        Check(spotCaught == mSpot.Length, "all " + mSpot.Length + " spot mutants caught");
        Console.WriteLine("standwaitlaneclip spots: " + spotCaught + " of " + mSpot.Length + " hand mutants caught");

        // spots beyond the far lane end: on it first, then further in on the lane's axis, then to the sides, never back
        // toward the door; a degenerate axis gives none
        float x, z;
        Check(StandWaitLaneCore.Spot(0, 10f, 20f, 0f, -2f, out x, out z) && x == 10f && z == 20f, "spot 0 is the far lane end");
        Check(StandWaitLaneCore.Spot(1, 10f, 20f, 0f, -2f, out x, out z) && Math.Abs(x - 10f) < 1e-4 && Math.Abs(z - 19.4f) < 1e-4, "spot 1 is 0.6 m further in");
        Check(StandWaitLaneCore.Spot(2, 10f, 20f, 0f, -2f, out x, out z) && Math.Abs(Math.Abs(x - 10f) - 0.6f) < 1e-4 && Math.Abs(z - 19.7f) < 1e-4, "spot 2 is to a side, 0.3 m in");
        float x3, z3;
        Check(StandWaitLaneCore.Spot(3, 10f, 20f, 0f, -2f, out x3, out z3) && Math.Abs(x3 + x - 20f) < 1e-4, "spot 3 is the other side");
        bool beyond = true;
        for (int i = 0; i < StandWaitLaneCore.SpotCount; i++)
            if (!StandWaitLaneCore.Spot(i, 10f, 20f, 0f, -2f, out x, out z) || z > 20f + 1e-4) beyond = false;
        Check(beyond, "no spot lies back toward the door");
        Check(!StandWaitLaneCore.Spot(0, 10f, 20f, 0f, 0f, out x, out z), "no axis, no spot");
        Check(!StandWaitLaneCore.Spot(StandWaitLaneCore.SpotCount, 10f, 20f, 0f, -2f, out x, out z), "no spot past the list");
    }

    // standwaitlanesocial (docs/686 §7e): Omar (room 9, hall) walks to Cristobel in the bathroom doorway (her room 15, the
    // ring's room, beyond the door).
    delegate int SocialRule(bool starter, bool jig, bool partner, int partnerRoom, int nearRoom, int farRoom);
    delegate int ClipSocialRule(bool l, bool p, float nd, bool s);

    static int SocialChecks(SocialRule soc, ClipSocialRule clip, bool verbose)
    {
        int fails = 0;
        Action<bool, string> chk = (ok, what) => { if (!ok) { fails++; if (verbose) Console.WriteLine("FAIL: " + what); } };
        chk(soc(true, false, true, 15, 9, 15) == StandWaitLaneCore.kSocOk, "Omar: a plain social's starter, its partner on the lane end, her room beyond");
        chk(soc(false, false, true, 15, 9, 15) == StandWaitLaneCore.kSocNotStarter, "not a plain SocialInteractionA starter (a subclass, the partner side, no social)");
        chk(soc(true, true, true, 15, 9, 15) == StandWaitLaneCore.kSocJig, "a jig social walks to slots, no ring in a room");
        chk(soc(true, false, false, 15, 9, 15) == StandWaitLaneCore.kSocNotPartner, "a holder that is not its waiting partner");
        chk(soc(false, true, false, 15, 9, 15) == StandWaitLaneCore.kSocNotStarter, "starter named first");
        chk(soc(true, false, true, 9, 9, 15) == StandWaitLaneCore.kSocNotBeyond, "her room on the waiter's side: passing leads away");
        chk(soc(true, false, true, 12, 9, 15) == StandWaitLaneCore.kSocNotBeyond, "her room neither side of this door");
        chk(soc(true, false, true, 15, 15, 15) == StandWaitLaneCore.kSocNotBeyond, "both lane ends in one room: no door between");
        chk(soc(true, false, true, -1, 9, -1) == StandWaitLaneCore.kSocNotBeyond, "unknown rooms: kept");
        chk(clip(false, false, 0.4f, true) == StandWaitLaneCore.kClipOk, "Omar 0.4 m from the near end, a free spot: clipped");
        chk(clip(true, false, 0.4f, true) == StandWaitLaneCore.kClipLock, "a player's door lock is never bypassed");
        chk(clip(false, true, 0.4f, true) == StandWaitLaneCore.kClipPrivacy, "a privacy situation beyond (owner inside) is never entered");
        chk(clip(true, true, 3f, false) == StandWaitLaneCore.kClipLock, "lock first");
        chk(clip(false, false, StandWaitLaneCore.kClipReach + 0.5f, true) == StandWaitLaneCore.kClipFar, "Martina 2.5 m from the near end: no teleport for a walk");
        chk(clip(false, false, StandWaitLaneCore.kClipReach, true) == StandWaitLaneCore.kClipOk, "at 2 m still a portal clip");
        chk(clip(false, false, 0.4f, false) == StandWaitLaneCore.kClipNoSpot, "no free spot (Sim, crib, not routable): kept");
        return fails;
    }

    static void Social()
    {
        Check(SocialChecks(StandWaitLaneCore.Social, StandWaitLaneCore.ClipSocial, true) == 0, "standwaitlanesocial rules");
        Check(StandWaitLaneCore.kSocNames.Length == 5, "a name per social answer");
        SocialRule[] mSoc = {
            (st, j, pa, pr, nr, fr) => j ? StandWaitLaneCore.kSocJig : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr < 0 || pr != fr || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                       // starter dropped
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr < 0 || pr != fr || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                       // jig dropped
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig
                : (pr < 0 || pr != fr || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                       // partner dropped
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr < 0 || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                                   // any room passes
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr < 0 || pr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                                   // "not the near room" (third room passes)
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr != fr || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                                 // unknown room passes
            (st, j, pa, pr, nr, fr) => !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig : !pa ? StandWaitLaneCore.kSocNotPartner
                : (pr < 0 || pr != fr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                                   // one-room lane passes
            (st, j, pa, pr, nr, fr) => !pa ? StandWaitLaneCore.kSocNotPartner : !st ? StandWaitLaneCore.kSocNotStarter : j ? StandWaitLaneCore.kSocJig
                : (pr < 0 || pr != fr || fr == nr) ? StandWaitLaneCore.kSocNotBeyond : StandWaitLaneCore.kSocOk,                       // order: partner before starter
        };
        ClipSocialRule[] mClip = {
            (l, p, nd, s) => StandWaitLaneCore.Clip(false, p, false, nd, 0f, 1f, s),             // lock dropped
            (l, p, nd, s) => StandWaitLaneCore.Clip(l, false, false, nd, 0f, 1f, s),             // privacy dropped
            (l, p, nd, s) => StandWaitLaneCore.Clip(l, p, false, 0f, 0f, 1f, s),                 // reach dropped (a teleport)
            (l, p, nd, s) => StandWaitLaneCore.Clip(l, p, false, nd, 0f, 1f, true),              // spot dropped (ends on a Sim)
            (l, p, nd, s) => StandWaitLaneCore.Clip(l, p, true, nd, 0f, 1f, s),                  // walk-to-holder kept: never clips
            (l, p, nd, s) => StandWaitLaneCore.Clip(l, p, false, nd, 1.5f, 1.5f, s),             // goal-side test kept: never clips
        };
        int caught = 0;
        for (int i = 0; i < mSoc.Length; i++)
            if (SocialChecks(mSoc[i], StandWaitLaneCore.ClipSocial, false) > 0) caught++; else Console.WriteLine("FAIL: social mutant " + i + " not caught");
        for (int i = 0; i < mClip.Length; i++)
            if (SocialChecks(StandWaitLaneCore.Social, mClip[i], false) > 0) caught++; else Console.WriteLine("FAIL: social clip mutant " + i + " not caught");
        Check(caught == mSoc.Length + mClip.Length, "all " + (mSoc.Length + mClip.Length) + " standwaitlanesocial hand mutants caught");
        Console.WriteLine("standwaitlanesocial: " + caught + " of " + (mSoc.Length + mClip.Length) + " hand mutants caught");
    }

    static int Main()
    {
        Shape();
        Holders();
        Collins();
        Clip();
        Social();
        Console.WriteLine(sFails == 0 ? "standwaitlane self-check: PASS" : "standwaitlane self-check: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}

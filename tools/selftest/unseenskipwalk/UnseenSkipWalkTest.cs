using System;
using Ts3Fixes;

// Offline checks of UnseenSkipWalkCore (unseenskipwalk, docs/893 §2) and of the NPC grace in HhSharedCore
// (npcclipgrace, docs/893 §3).
static class UnseenSkipWalkTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // the case that goes: an unseen NPC alone on foot, own-task plan failed, ordinary unseen lot, goal on it
    static UnseenSkipWalkCore.Case Go()
    {
        UnseenSkipWalkCore.Case k = new UnseenSkipWalkCore.Case();
        k.Failed = k.OwnTask = k.Travel = k.Npc = k.Standing = k.Plain = k.LotKind = k.GoalOnLot = k.LotUnseen = true;
        return k;
    }
    static UnseenSkipWalkCore.SpotCase Spot()
    {
        UnseenSkipWalkCore.SpotCase s = new UnseenSkipWalkCore.SpotCase();
        s.Found = s.StillCase = s.OnLot = s.Ground = s.Unseen = true;
        return s;
    }

    static int Main()
    {
        const int N = UnseenSkipWalkCore.kNone, G = UnseenSkipWalkCore.kGo;
        UnseenSkipWalkCore.Case k = Go();
        Check(UnseenSkipWalkCore.Decide(k) == G, "the case goes");

        // not a case at all: nothing counted, EA untouched
        k = Go(); k.Failed = false; Check(UnseenSkipWalkCore.Decide(k) == N, "a plan that succeeded is never touched");
        k = Go(); k.OwnTask = false; Check(UnseenSkipWalkCore.Decide(k) == N, "another task's plan is never touched");
        k = Go(); k.Nested = true; Check(UnseenSkipWalkCore.Decide(k) == N, "our own plan from the spot does not place again");
        k = Go(); k.Travel = false; Check(UnseenSkipWalkCore.Decide(k) == N, "only the lot trips");
        k = Go(); k.Npc = false; Check(UnseenSkipWalkCore.Decide(k) == N, "household, selected and unknown-scope Sims are never a case");
        // the household rule holds whatever else is true
        k = Go(); k.Npc = false; k.Why = 0; k.LotUnseen = true; k.Followers = 0;
        Check(UnseenSkipWalkCore.Decide(k) != G, "household: never go, even unseen");

        // seen Sims: every ufplan why code but 0
        int[] whys = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, -1 };
        foreach (int w in whys) { k = Go(); k.Why = w; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kSeen, "why " + w + " keeps EA's failed plan"); }
        k = Go(); k.Standing = false; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kSeen, "a Sim not standing on foot walks");

        // groups
        k = Go(); k.Plain = false; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup, "pets, toddlers and carriers walk");
        k = Go(); k.Followers = 1; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup, "a Sim with a follower walks");
        k = Go(); k.Followers = -1; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup, "followers unknown = walks");
        k = Go(); k.HorseLater = true; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup, "GoHome of a pet household walks (EA may add the horse after the plan)");

        // lots
        k = Go(); k.LotKind = false; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLot, "active lot, shell, moving houseboat, resort, diving: EA's trip");
        k = Go(); k.OnLot = true; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLot, "a Sim already on the lot is not moved");
        k = Go(); k.GoalOnLot = false; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLot, "a plan that goes elsewhere is not the trip");
        k = Go(); k.LotUnseen = false; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kDestSeen, "a lot in view: EA's failed plan stands");
        k = Go(); k.Loop = true; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLoop, "placed a moment ago: left to EA");
        // order: seen before group before lot before dest before loop
        k = Go(); k.Why = 6; k.Followers = 2; k.LotKind = false; k.LotUnseen = false; k.Loop = true;
        Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kSeen, "order: seen first");
        k.Why = 0; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup, "order: group second");
        k.Followers = 0; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLot, "order: lot third");
        k.LotKind = true; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kDestSeen, "order: destination fourth");
        k.LotUnseen = true; Check(UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kLoop, "order: loop last");

        // goal
        Check(UnseenSkipWalkCore.GoalOnLot(true, true, false, 500f), "a goal on the lot");
        Check(!UnseenSkipWalkCore.GoalOnLot(true, false, false, 21.6f) && !UnseenSkipWalkCore.GoalOnLot(true, false, false, 0f), "a goal on another real lot inside the circle: not the trip (review 12-11 F3)");
        Check(UnseenSkipWalkCore.GoalOnLot(true, false, true, 21.6f) && UnseenSkipWalkCore.GoalOnLot(true, false, true, 64f), "a world-lot goal at the lot's edge (mailbox, street)");
        Check(!UnseenSkipWalkCore.GoalOnLot(true, false, true, 64.5f), "a goal far from the lot");
        Check(!UnseenSkipWalkCore.GoalOnLot(false, true, true, 0f) && !UnseenSkipWalkCore.GoalOnLot(true, false, true, float.NaN) && !UnseenSkipWalkCore.GoalOnLot(true, false, true, -1f), "no goal, NaN or negative distance: not the trip");

        // loop guard
        Check(!UnseenSkipWalkCore.Loop(false, 0, 100, 50), "never placed: no loop");
        Check(UnseenSkipWalkCore.Loop(true, 100, 100, 50) && UnseenSkipWalkCore.Loop(true, 100, 149, 50), "inside the window");
        Check(!UnseenSkipWalkCore.Loop(true, 100, 150, 50), "the window ends");
        Check(!UnseenSkipWalkCore.Loop(true, 100, 40, 50), "a clock that went back does not hold the Sim");

        // spots
        UnseenSkipWalkCore.SpotCase s = Spot();
        Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotOk, "a good spot");
        s = Spot(); s.Found = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotNone, "no spot: EA's failed plan stands");
        s = Spot(); s.StillCase = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotStale, "the Sim came into view during the search");
        s = Spot(); s.OnLot = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad, "a spot off the lot");
        s = Spot(); s.Ground = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad, "a room (locked or not, crib or not) or a raised floor");
        s = Spot(); s.Water = true; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad, "a pool");
        s = Spot(); s.Hidden = true; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad, "a tomb or hidden room");
        s = Spot(); s.SimThere = true; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad, "another Sim stands there");
        s = Spot(); s.Unseen = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotSeen, "a spot in view");
        s = Spot(); s.Found = false; s.StillCase = false; s.Unseen = false; Check(UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotNone, "order: no spot first");

        // counters: every refusal has its own slot inside the reserved 12, none shares the placed / replan slots
        int[] ds = { UnseenSkipWalkCore.kSeen, UnseenSkipWalkCore.kGroup, UnseenSkipWalkCore.kLot, UnseenSkipWalkCore.kDestSeen, UnseenSkipWalkCore.kLoop };
        bool[] used = new bool[12];
        bool slots = true;
        foreach (int d in ds) { int c = UnseenSkipWalkCore.DecideCounter(d); if (c < 4 || c > 11 || used[c]) slots = false; else used[c] = true; }
        Check(slots, "each Decide refusal counts in its own slot 4-11");
        Check(UnseenSkipWalkCore.DecideCounter(G) == -1 && UnseenSkipWalkCore.DecideCounter(N) == -1, "go and none count nowhere in DecideCounter");
        Check(UnseenSkipWalkCore.SpotCounter(UnseenSkipWalkCore.kSpotNone) == UnseenSkipWalkCore.kCNoSpot && UnseenSkipWalkCore.SpotCounter(UnseenSkipWalkCore.kSpotBad) == UnseenSkipWalkCore.kCSpotBad
            && UnseenSkipWalkCore.SpotCounter(UnseenSkipWalkCore.kSpotSeen) == UnseenSkipWalkCore.kCDestSeen && UnseenSkipWalkCore.SpotCounter(UnseenSkipWalkCore.kSpotStale) == UnseenSkipWalkCore.kCSeen
            && UnseenSkipWalkCore.SpotCounter(UnseenSkipWalkCore.kSpotOk) == -1, "spot refusals count as no spot / bad / dest seen / seen");
        Check(UnseenSkipWalkCore.kCCases == 0 && UnseenSkipWalkCore.kCPlaced == 1 && UnseenSkipWalkCore.kCReplanOk == 2 && UnseenSkipWalkCore.kCReplanFail == 3 && UnseenSkipWalkCore.kCErrors == 11, "counter layout as docs/registry.md");

        // uswcascade (docs/893 §7)
        Check(UnseenSkipWalkCore.CascadeStep(false, true, 16) == UnseenSkipWalkCore.kStepOutside, "cascade: switch off = the first-step pass as before");
        Check(UnseenSkipWalkCore.CascadeStep(true, false, 16) == UnseenSkipWalkCore.kStepOutside, "cascade: a plan outside PlanRouteIntoLot = as before");
        Check(UnseenSkipWalkCore.CascadeStep(true, true, 16) == UnseenSkipWalkCore.kStepDefer, "cascade: NoPath of a step is left to EA's next step");
        Check(UnseenSkipWalkCore.CascadeStep(true, true, 10) == UnseenSkipWalkCore.kStepDefer && UnseenSkipWalkCore.CascadeStep(true, true, 19) == UnseenSkipWalkCore.kStepDefer, "cascade: no destination / portal locked deferred");
        Check(UnseenSkipWalkCore.CascadeStep(true, true, 9) == UnseenSkipWalkCore.kStepDefer && UnseenSkipWalkCore.CascadeStep(true, true, 3) == UnseenSkipWalkCore.kStepDefer, "cascade: start blocked by a Sim / aborted deferred");
        bool startNow = true;
        for (int t = 4; t <= 8; t++) if (UnseenSkipWalkCore.CascadeStep(true, true, t) != UnseenSkipWalkCore.kStepNow) startNow = false;
        Check(startNow, "cascade: start-side failures (4-8) decide at once");
        Check(!UnseenSkipWalkCore.StartSide(2) && !UnseenSkipWalkCore.StartSide(9) && !UnseenSkipWalkCore.StartSide(16) && UnseenSkipWalkCore.StartSide(4) && UnseenSkipWalkCore.StartSide(8), "cascade: start side is 4-8 only");
        Check(UnseenSkipWalkCore.CascadeEnd(true, true), "cascade: deferred and EA's last step failed = decide");
        Check(!UnseenSkipWalkCore.CascadeEnd(true, false), "cascade: EA's later step walked = no placement");
        Check(!UnseenSkipWalkCore.CascadeEnd(false, true), "cascade: nothing deferred = nothing to decide at the end");
        Check(UnseenSkipWalkCore.kCascadeSlot == 9540 && UnseenSkipWalkCore.kCcErrors == 7, "cascade: counters 9540-9547 as docs/registry.md");

        // npcclipgrace
        Check(HhSharedCore.kNpcGraceMin == 1f, "the NPC grace: 1 sim-min");
        Check(HhSharedCore.GraceFor(2.5f, 1f, true, true) == 1f && HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, true, true)) == 1000, "switch on, NPC: 1 sim-min = 1000 ms");
        Check(HhSharedCore.GraceFor(2.5f, 1f, true, false) == 2.5f, "switch on, household / selected / unknown scope: the shared 2.5");
        Check(HhSharedCore.GraceFor(2.5f, 1f, false, true) == 2.5f && HhSharedCore.GraceFor(2.5f, 1f, false, false) == 2.5f, "switch off: everyone the shared grace");
        Check(HhSharedCore.GraceFor(2.5f, 4f, true, true) == 2.5f, "the NPC value never lengthens the wait");
        Check(HhSharedCore.GraceFor(2.5f, -1f, true, true) == 2.5f && HhSharedCore.GraceFor(2.5f, float.NaN, true, true) == 2.5f, "negative or NaN NPC value: the shared grace");
        Check(HhSharedCore.GraceFor(2.5f, 0f, true, true) == 0f, "an NPC grace of 0 is a tuning choice");
        Check(HhSharedCore.GraceFor(-1f, 1f, true, true) == 0f && HhSharedCore.GraceFor(float.NaN, 1f, true, false) == 0f, "a broken shared tunable: no grace, as before");
        Check(HhSharedCore.GraceFor(3f, 1f, true, false) == 3f && HhSharedCore.GraceMin(3f) == 3f, "household follows the shared tunable only");

        Console.WriteLine((sFail == 0 ? "OK" : "FAILED") + " unseenskipwalk selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

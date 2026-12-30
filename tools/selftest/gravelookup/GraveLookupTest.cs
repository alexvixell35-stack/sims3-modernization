using System;
using C = Ts3Fixes.GraveLookupCore;

static class GraveLookupTest
{
    static int sBad;
    static void Is(string got, string want, string what) { if (got != want) { sBad++; Console.WriteLine("FAIL " + what + ": " + (got ?? "null") + ", want " + (want ?? "null")); } }
    static void Chk(bool ok, string what) { if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        //              on    held  known busy   saving travel out    check  loaded backoff spent
        Is(C.Decide(true, true, true, false, false, false, true, false, false, false, 0), C.kPageIn, "grave out: its lot comes in");
        Is(C.Decide(true, true, true, false, false, false, true, true, true, false, C.kBudgetMs - 1), C.kPageIn, "grave out, budget left: its lot comes in");
        Is(C.Decide(true, true, true, false, false, false, false, true, false, false, 0), C.kBind, "lot just in, check waiting: bind now");
        Is(C.Decide(true, true, true, false, false, false, false, true, true, true, C.kBudgetMs), C.kBind, "bind needs no page-in: no budget, no backoff");

        Is(C.Decide(true, false, true, false, false, false, true, false, false, false, 0), null, "no grave of this Sim out (a Sim who just died): the game goes on");
        Is(C.Decide(true, false, false, true, true, true, true, true, true, true, 9999), null, "no grave of this Sim out: never refused, whatever runs");
        Is(C.Decide(true, true, true, false, false, false, false, false, false, false, 0), null, "lot in, grave gone: the game may make one");
        Is(C.Decide(true, true, true, true, true, true, false, false, false, true, 9999), null, "lot in, grave gone, save running: still not refused");

        Is(C.Decide(false, true, true, false, false, false, true, false, false, false, 0), null, "clouding off: as without it");

        Is(C.Decide(true, true, true, false, true, false, true, false, false, false, 0), "save-running", "save running");
        Is(C.Decide(true, true, true, false, false, true, true, false, false, false, 0), "travelling", "travel");
        Is(C.Decide(true, true, true, true, false, false, true, false, false, false, 0), "page-in-running", "lookup inside its own page-in");
        Is(C.Decide(true, true, false, false, false, false, false, false, false, false, 0), "lot-unknown", "held grave without a lot");
        Is(C.Decide(true, true, true, false, false, false, true, false, false, true, 0), "page-in-failed-before", "page-in not possible: backoff kept");
        Is(C.Decide(true, true, true, false, false, false, true, false, false, false, C.kBudgetMs), "time-budget", "over the time budget");
        Is(C.Decide(true, true, true, false, false, false, false, false, true, false, 0), "page-out-running", "grave on its way out");

        Chk(!C.Refused(null) && !C.Refused(C.kPageIn) && !C.Refused(C.kBind) && C.Refused("save-running"), "refused = a reason only");

        Chk(!C.CreateAsks(true, true), "a Sim with a body (dying now): the game's own grave, never null");
        Chk(C.CreateAsks(true, false), "a dead Sim without a body: asks for the grave that is out");
        Chk(!C.CreateAsks(false, false), "no description: the game's own create");

        Is(C.Answer(true, true, true), null, "bound and placed: answered");
        Is(C.Answer(false, true, true), "not-bound", "no urn after the page-in");
        Is(C.Answer(true, false, true), "not-bound", "urn of another Sim");
        Is(C.Answer(true, true, false), "not-placed", "urn not in the world");

        Chk(C.NewWindow(-1) && C.NewWindow(C.kWindowMs + 1) && !C.NewWindow(0) && !C.NewWindow(C.kWindowMs), "budget window");

        Is(C.Line(0x1A, 0x2B, true, "page-in", 12.34), "gravelookup: lot=0x000000000000001A sim=0x000000000000002B result=paged-in reason=page-in ms=12.3", "line, paged in");
        Is(C.Line(0x1A, 0x2B, false, "time-budget", 0), "gravelookup: lot=0x000000000000001A sim=0x000000000000002B result=refused reason=time-budget ms=0.0", "line, refused");

        if (sBad == 0) Console.WriteLine("gravelookup: ok");
        return sBad == 0 ? 0 : 1;
    }
}

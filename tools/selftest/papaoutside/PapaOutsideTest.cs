using System;
using Ts3Fixes;

// Offline self-check of PapaOutsideCore (PapaOutside.cs, docs/385 §3): a paparazzo nobody greeted waits outside a closed
// house (walks out first when it got in), and RoomChanged's auto-greet of it is withheld; everything else is EA's.
static class PapaOutsideTest
{
    delegate int FollowFn(bool on, bool scope, bool visiting, bool closed, bool selfIn);
    delegate int GreetFn(bool on, bool scope, bool visiting, bool fromRoom);

    static int FollowChecks(FollowFn f, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(f(true, true, false, true, false) == PapaOutsideCore.kWaitOutside, "celebrity indoors in a closed house: wait outside, no plan in");
        ck(f(true, true, false, true, true) == PapaOutsideCore.kRouteOut, "already inside (an arch): walk out first");
        ck(f(true, true, false, false, false) == PapaOutsideCore.kEa && f(true, true, false, false, true) == PapaOutsideCore.kEa, "celebrity outdoors, or a house it may enter: EA's follow");
        ck(f(true, false, false, true, true) == PapaOutsideCore.kEa, "not a paparazzo NPC (household, other roles): EA's");
        ck(f(true, true, true, true, true) == PapaOutsideCore.kEa, "invited (a visit): EA's");
        ck(f(false, true, false, true, false) == PapaOutsideCore.kWould && f(false, true, false, true, true) == PapaOutsideCore.kWould, "off: would, EA's follow");
        ck(f(false, false, false, true, true) == PapaOutsideCore.kEa, "off and out of scope: not counted");
        return n;
    }

    static int GreetChecks(GreetFn g, bool loud)
    {
        int n = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { n++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(g(true, true, false, true) == PapaOutsideCore.kWithhold, "RoomChanged auto-greet of an uninvited paparazzo: withheld");
        ck(g(true, true, false, false) == PapaOutsideCore.kEa, "a greet EA means (Greet social, CallOverPaparazzi): EA's");
        ck(g(true, false, false, true) == PapaOutsideCore.kEa, "anyone else's RoomChanged greet: EA's");
        ck(g(true, true, true, true) == PapaOutsideCore.kEa, "an invited paparazzo: greeted as EA does");
        ck(g(false, true, false, true) == PapaOutsideCore.kWould, "off: would, greeted");
        ck(g(false, true, false, false) == PapaOutsideCore.kEa, "off, not from RoomChanged: not counted");
        return n;
    }

    static void Main()
    {
        int fails = FollowChecks(PapaOutsideCore.Follow, true) + GreetChecks(PapaOutsideCore.Greet, true);
        FollowFn[] mf = {
            (o, s, v, c, i) => !s || !c ? PapaOutsideCore.kEa : !o ? PapaOutsideCore.kWould : i ? PapaOutsideCore.kRouteOut : PapaOutsideCore.kWaitOutside,  // visit ignored
            (o, s, v, c, i) => !s || v || !c ? PapaOutsideCore.kEa : !o ? PapaOutsideCore.kWould : PapaOutsideCore.kWaitOutside,                             // never walks out
            (o, s, v, c, i) => !s || v ? PapaOutsideCore.kEa : !o ? PapaOutsideCore.kWould : i ? PapaOutsideCore.kRouteOut : PapaOutsideCore.kWaitOutside,  // open house refused
            (o, s, v, c, i) => !s || v || !c ? PapaOutsideCore.kEa : i ? PapaOutsideCore.kRouteOut : PapaOutsideCore.kWaitOutside,                          // acts off
            (o, s, v, c, i) => v || !c ? PapaOutsideCore.kEa : !o ? PapaOutsideCore.kWould : i ? PapaOutsideCore.kRouteOut : PapaOutsideCore.kWaitOutside,  // any Sim
        };
        GreetFn[] mg = {
            (o, s, v, r) => !s || v ? PapaOutsideCore.kEa : o ? PapaOutsideCore.kWithhold : PapaOutsideCore.kWould,     // every greet withheld
            (o, s, v, r) => !r || v ? PapaOutsideCore.kEa : o ? PapaOutsideCore.kWithhold : PapaOutsideCore.kWould,     // any Sim
            (o, s, v, r) => !r || !s ? PapaOutsideCore.kEa : o ? PapaOutsideCore.kWithhold : PapaOutsideCore.kWould,    // invited withheld
            (o, s, v, r) => !r || !s || v ? PapaOutsideCore.kEa : PapaOutsideCore.kWithhold,                            // acts off
        };
        int caught = 0;
        for (int i = 0; i < mf.Length; i++) if (FollowChecks(mf[i], false) > 0) caught++; else Console.WriteLine("FAIL follow mutant " + i + " not caught");
        for (int i = 0; i < mg.Length; i++) if (GreetChecks(mg[i], false) > 0) caught++; else Console.WriteLine("FAIL greet mutant " + i + " not caught");
        int total = mf.Length + mg.Length;
        Console.WriteLine("papaoutside: " + caught + " of " + total + " hand mutants caught");
        if (fails > 0 || caught != total) { Console.WriteLine("papaoutside selftest: FAIL"); Environment.Exit(1); }
        Console.WriteLine("papaoutside selftest: PASS");
    }
}

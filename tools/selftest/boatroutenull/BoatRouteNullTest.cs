using System;
using Ts3Fixes;

// Offline self-check of BoatRouteNullCore (BoatRouteNull.cs): the entry answer and the swallowed NullReferenceException.
static class BoatRouteNullTest
{
    delegate int EntryFn(bool on, bool gone);
    delegate bool SwallowFn(bool on, bool nre, bool gone);

    static int EntryChecks(EntryFn e, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(e(true, false) == BoatRouteNullCore.kEa && e(false, false) == BoatRouteNullCore.kEa, "a live boat runs EA's body, either switch state");
        ck(e(true, true) == BoatRouteNullCore.kFail, "switch on, boat gone: EA's failed-plan answer");
        ck(e(false, true) == BoatRouteNullCore.kWould, "switch off, boat gone: counted, EA's body runs (and throws)");
        return f;
    }

    static int SwallowChecks(SwallowFn s, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(s(true, true, true), "on, NRE, boat gone now: answered false");
        ck(!s(false, true, true), "off: EA's exception goes on");
        ck(!s(true, false, true), "another exception goes on");
        ck(!s(true, true, false), "an NRE with a live boat is not ours: goes on");
        return f;
    }

    static void Main()
    {
        int fails = EntryChecks(BoatRouteNullCore.Entry, true) + SwallowChecks(BoatRouteNullCore.Swallow, true);
        EntryFn[] me = {
            (on, g) => on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kEa,                 // a live boat refused too
            (on, g) => g ? BoatRouteNullCore.kFail : BoatRouteNullCore.kEa,                  // acts with the switch off
            (on, g) => BoatRouteNullCore.kEa,                                                // never acts
            (on, g) => g && on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kEa,            // off not counted
        };
        SwallowFn[] ms = {
            (on, n, g) => on && n,                                                           // any NRE swallowed
            (on, n, g) => on && g,                                                           // any exception swallowed
            (on, n, g) => n && g,                                                            // swallowed with the switch off
            (on, n, g) => false,                                                             // never
        };
        int caught = 0;
        for (int i = 0; i < me.Length; i++) if (EntryChecks(me[i], false) > 0) caught++; else Console.WriteLine("FAIL entry mutant " + i + " not caught");
        for (int i = 0; i < ms.Length; i++) if (SwallowChecks(ms[i], false) > 0) caught++; else Console.WriteLine("FAIL swallow mutant " + i + " not caught");
        int total = me.Length + ms.Length;
        Console.WriteLine("boatroutenull: " + caught + " of " + total + " hand mutants caught");
        if (fails > 0 || caught != total) { Console.WriteLine("boatroutenull selftest: FAIL"); Environment.Exit(1); }
        Console.WriteLine("boatroutenull selftest: PASS");
    }
}

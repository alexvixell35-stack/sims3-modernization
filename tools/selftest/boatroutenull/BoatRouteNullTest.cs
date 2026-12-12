using System;
using Ts3Fixes;

// Offline self-check of BoatRouteNullCore (BoatRouteNull.cs): the entry answer, the swallowed NullReferenceException and
// GetOutIntoWater's empty routing-slot answer.
static class BoatRouteNullTest
{
    delegate int EntryFn(bool on, bool gone);
    delegate bool SwallowFn(bool on, bool nre, bool gone);
    delegate int WaterFn(bool on, bool specific, bool mapped, int slots);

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

    // GetOutIntoWater (docs/2007 §3): only the unmapped seat with no specific position on a boat with no routing slots acts
    static int WaterChecks(WaterFn w, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, x) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + x); } };
        ck(w(true, false, false, 0) == BoatRouteNullCore.kFail, "on, taxi passenger seat, no routing slots: GetOutIntoWater's failed answer");
        ck(w(false, false, false, 0) == BoatRouteNullCore.kWould, "off: counted only, EA's body runs (and throws)");
        ck(w(true, true, false, 0) == BoatRouteNullCore.kEa, "a specific water position never reads the routing slot: EA's body");
        ck(w(true, false, true, 0) == BoatRouteNullCore.kEa, "a seat EA maps itself (ContainmentSlot_1..6, or an override): EA's body");
        ck(w(true, false, false, 1) == BoatRouteNullCore.kEa && w(true, false, false, 4) == BoatRouteNullCore.kEa, "a boat with routing slots: EA's random pick works");
        ck(w(false, true, true, 2) == BoatRouteNullCore.kEa, "off, nothing wrong: EA's body");
        return f;
    }

    static void Main()
    {
        int fails = EntryChecks(BoatRouteNullCore.Entry, true) + SwallowChecks(BoatRouteNullCore.Swallow, true) + WaterChecks(BoatRouteNullCore.WaterEntry, true);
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
        WaterFn[] mw = {
            (on, sp, m, n) => n == 0 ? (on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kWould) : BoatRouteNullCore.kEa,   // ignores the specific position
            (on, sp, m, n) => sp || n > 0 ? BoatRouteNullCore.kEa : (on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kWould), // ignores the mapped seat
            (on, sp, m, n) => sp || m ? BoatRouteNullCore.kEa : (on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kWould),     // ignores the slot count
            (on, sp, m, n) => sp || m || n > 0 ? BoatRouteNullCore.kEa : BoatRouteNullCore.kFail,                              // acts with the switch off
            (on, sp, m, n) => BoatRouteNullCore.kEa,                                                                           // never acts
            (on, sp, m, n) => sp || m || n > 1 ? BoatRouteNullCore.kEa : (on ? BoatRouteNullCore.kFail : BoatRouteNullCore.kWould), // off by one: one slot treated as empty
        };
        int caught = 0;
        for (int i = 0; i < me.Length; i++) if (EntryChecks(me[i], false) > 0) caught++; else Console.WriteLine("FAIL entry mutant " + i + " not caught");
        for (int i = 0; i < ms.Length; i++) if (SwallowChecks(ms[i], false) > 0) caught++; else Console.WriteLine("FAIL swallow mutant " + i + " not caught");
        for (int i = 0; i < mw.Length; i++) if (WaterChecks(mw[i], false) > 0) caught++; else Console.WriteLine("FAIL water mutant " + i + " not caught");
        int total = me.Length + ms.Length + mw.Length;
        Console.WriteLine("boatroutenull: " + caught + " of " + total + " hand mutants caught");
        if (fails > 0 || caught != total) { Console.WriteLine("boatroutenull selftest: FAIL"); Environment.Exit(1); }
        Console.WriteLine("boatroutenull selftest: PASS");
    }
}

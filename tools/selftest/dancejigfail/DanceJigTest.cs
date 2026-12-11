using System;
using Ts3Fixes;

// Offline self-check of DanceJigCore (DanceJig.cs, docs/385 §2): a failed dancing-jig plan goes to DoRoute only for a
// Sim in scope; a planned walk is always EA's.
static class DanceJigTest
{
    delegate int DecideFn(bool planned, int scope);

    static int Checks(DecideFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        Func<bool, bool, bool, bool, int> sc = DanceJigCore.Scope;
        ck(d(true, sc(true, false, true, false)) == DanceJigCore.kWalk && d(true, sc(true, true, false, false)) == DanceJigCore.kWalk, "a planned walk is EA's, any scope");
        ck(d(false, sc(true, false, true, false)) == DanceJigCore.kHandOver, "NPC, switch on: the failed plan goes to DoRoute");
        ck(d(false, sc(true, false, false, false)) == DanceJigCore.kWould, "switch off: would (EA's silent false)");
        ck(d(false, sc(true, true, true, false)) == DanceJigCore.kExempt, "household without dancejigfailhh: exempt");
        ck(d(false, sc(true, true, true, true)) == DanceJigCore.kHandOver, "household with dancejigfailhh: DoRoute");
        ck(d(false, sc(true, true, false, true)) == DanceJigCore.kWould, "hh alone does nothing");
        ck(d(false, sc(false, false, true, true)) == DanceJigCore.kExempt, "not human: exempt");
        ck(d(false, HhSharedCore.kNone) == DanceJigCore.kEaSilent, "no scope: EA's silent false");
        return f;
    }

    static void Main()
    {
        int fails = Checks(DanceJigCore.Decide, true);
        DecideFn[] m = {
            (p, s) => DanceJigCore.kHandOver,                                                        // every plan to DoRoute
            (p, s) => p ? DanceJigCore.kWalk : DanceJigCore.kHandOver,                               // scope ignored
            (p, s) => p ? DanceJigCore.kWalk : s == HhSharedCore.kExempt ? DanceJigCore.kExempt : DanceJigCore.kHandOver, // off acts
            (p, s) => p ? DanceJigCore.kWalk : s == HhSharedCore.kGo || s == HhSharedCore.kExempt ? DanceJigCore.kHandOver : DanceJigCore.kWould, // exempt acts
            (p, s) => s == HhSharedCore.kGo ? DanceJigCore.kHandOver : DanceJigCore.kWalk,           // a planned walk handed over / failed walked
            (p, s) => DanceJigCore.kWalk,                                                            // never acts
        };
        int caught = 0;
        for (int i = 0; i < m.Length; i++) if (Checks(m[i], false) > 0) caught++; else Console.WriteLine("FAIL mutant " + i + " not caught");
        Console.WriteLine("dancejigfail: " + caught + " of " + m.Length + " hand mutants caught");
        if (fails > 0 || caught != m.Length) { Console.WriteLine("dancejigfail selftest: FAIL"); Environment.Exit(1); }
        Console.WriteLine("dancejigfail selftest: PASS");
    }
}

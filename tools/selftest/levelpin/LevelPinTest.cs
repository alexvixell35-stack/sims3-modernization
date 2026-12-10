// Offline self-check of levelpin's rules (mods/ts3fixes/src/LevelPinCore.cs, docs/699).
using System;
using Ts3Fixes;

static class LevelPinTest
{
    static int fails, n;
    static void Check(bool ok, string what) { n++; if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(LevelPinCore.Differs(true, true, true, -1, 1), "the 1210c case: engine level -1, floor level 1");
        Check(!LevelPinCore.Differs(true, true, true, 1, 1), "same level: nothing");
        Check(!LevelPinCore.Differs(false, true, true, -1, 1), "parented, routing or not standing: nothing (a route's pin is the route's)");
        Check(!LevelPinCore.Differs(true, false, true, -1, 1), "engine on another lot (boat, lot edge): nothing");
        Check(!LevelPinCore.Differs(true, true, false, -1, 1), "no valid floor under the Sim: nothing");

        Check(LevelPinCore.Scope(true, false, false) == LevelPinCore.kGo, "NPC with levelpin");
        Check(LevelPinCore.Scope(true, false, true) == LevelPinCore.kExempt, "household with only levelpin: left alone");
        Check(LevelPinCore.Scope(true, true, true) == LevelPinCore.kGo, "household with levelpinhh");
        Check(LevelPinCore.Scope(false, true, true) == LevelPinCore.kNone && LevelPinCore.Scope(false, true, false) == LevelPinCore.kNone,
            "levelpinhh alone does nothing");

        Check(!LevelPinCore.Cooling(false, 5, 0), "first try");
        Check(LevelPinCore.Cooling(true, 9999, 0) && !LevelPinCore.Cooling(true, 10000, 0), "one try per Sim in 10 s");
        Check(!LevelPinCore.Cooling(true, 0, 5), "a clock that went back does not block");

        Check(LevelPinCore.Outcome(2, true) == 3 && LevelPinCore.Outcome(1, true) == 3, "pin cleared, level now the floor's: fixed");
        Check(LevelPinCore.Outcome(2, false) == 4, "pin cleared, still differs");
        Check(LevelPinCore.Outcome(0, false) == 5, "not pinned: left alone");
        Check(LevelPinCore.Outcome(-1, false) == 6 && LevelPinCore.Outcome(-2, true) == 6 && LevelPinCore.Outcome(-3, false) == 6, "not now / no record / no native");

        Console.WriteLine(fails == 0 ? "levelpin selftest: " + n + " checks ok" : "levelpin selftest: " + fails + " of " + n + " FAILED");
        return fails == 0 ? 0 : 1;
    }
}

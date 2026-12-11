// Usage: node tools/selftest/ladderkeep/run.ts  (compiles this with mods/ts3fixes/src/LadderKeepCore.cs)
// Offline self-check of LadderKeepCore.cs (docs/992): a replan request is kept only for a ladder or spiral stair action
// inside its walk to the lane start, near that start, young, with the switch on and the Sim in scope; the parts of a
// ladder use (walk, line, climb). Exit code 1 on failure.
using System;
using Ts3Fixes;

static class LadderKeepTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }
    const int L = LadderKeepCore.kLadder, S = LadderKeepCore.kSpiral, N = LadderKeepCore.kNone;

    static int D(int kind, bool load, bool anim, bool approaching, bool gone, bool near, float age, bool on, bool scope)
    {
        return LadderKeepCore.Decide(kind, load, anim, approaching, gone, near, age, 10f, on, scope);
    }

    static int Main()
    {
        Check(D(L, false, false, true, false, true, 1.2f, true, true) == LadderKeepCore.kKeep, "ladder, approaching, near, on, in scope: kept");
        Check(D(S, false, false, true, false, true, 0.3f, true, true) == LadderKeepCore.kKeep, "spiral stairs: kept");
        Check(D(L, false, false, true, false, true, 0f, true, true) == LadderKeepCore.kKeep, "age 0: kept");
        Check(D(L, false, false, true, false, true, 10f, true, true) == LadderKeepCore.kKeep, "age at the limit: kept");
        // everything that must stay the game's, whatever the switches say
        for (int on = 0; on < 2; on++)
            for (int scope = 0; scope < 2; scope++)
            {
                bool o = on == 1, s = scope == 1;
                string tag = " (on " + on + ", scope " + scope + ")";
                Check(D(N, false, false, true, false, true, 1f, o, s) == LadderKeepCore.kPass, "straight stairs, doors, elevators: the game's" + tag);
                Check(D(7, false, false, true, false, true, 1f, o, s) == LadderKeepCore.kPass, "unknown kind: the game's" + tag);
                Check(D(L, true, false, true, false, true, 1f, o, s) == LadderKeepCore.kPass, "load / build mode replan: the game's" + tag);
                Check(D(L, false, true, true, false, true, 1f, o, s) == LadderKeepCore.kPass, "climb begun: the game's own deferral" + tag);
                Check(D(L, false, false, false, false, true, 1f, o, s) == LadderKeepCore.kPass, "not inside the walk to the lane start: the game's" + tag);
                Check(D(L, false, false, true, true, true, 1f, o, s) == LadderKeepCore.kPass, "ladder destroyed: the game's" + tag);
                Check(D(L, false, false, true, false, false, 1f, o, s) == LadderKeepCore.kFar, "far from the lane start: the game's stop and replan" + tag);
                Check(D(S, false, false, true, false, true, 10.01f, o, s) == LadderKeepCore.kOld, "approach older than the limit: the game's stop and replan" + tag);
                Check(D(L, false, false, true, false, true, -1f, o, s) == LadderKeepCore.kOld, "unknown age: the game's" + tag);
                Check(D(L, false, false, true, false, true, float.NaN, o, s) == LadderKeepCore.kOld, "NaN age: the game's" + tag);
            }
        Check(D(L, false, false, true, false, true, 1f, false, true) == LadderKeepCore.kWould, "off: would");
        Check(D(L, false, false, true, false, true, 1f, false, false) == LadderKeepCore.kWould, "off, out of scope: would (compare mode counts both)");
        Check(D(L, false, false, true, false, true, 1f, true, false) == LadderKeepCore.kExempt, "on, household Sim without the hh switch: exempt");

        Check(LadderKeepCore.Near(0f, 0f, 0f, 1.5f), "on the lane start: near");
        Check(LadderKeepCore.Near(1.5f, 0f, 0f, 1.5f), "at the limit: near");
        Check(LadderKeepCore.Near(1f, 0.2f, 1f, 1.5f), "1.41 m: near");
        Check(!LadderKeepCore.Near(1.1f, 0f, 1.1f, 1.5f), "1.56 m: not near");
        Check(!LadderKeepCore.Near(0f, 3f, 0f, 1.5f), "one level up: not near");
        Check(!LadderKeepCore.Near(0f, -3f, 0f, 1.5f), "one level down: not near");
        Check(!LadderKeepCore.Near(0f, 0f, 0f, 0f), "limit 0: the rule is off");
        Check(!LadderKeepCore.Near(0f, 0f, 0f, -1f), "negative limit: off");
        Check(!LadderKeepCore.Near(float.NaN, 0f, 0f, 1.5f), "NaN position: not near");
        Check(!LadderKeepCore.Near(0f, 0f, 0f, float.NaN), "NaN limit: off");

        float w, l, c;
        LadderKeepCore.Split(100f, 101.1f, 101.1f, 107.5f, out w, out l, out c);
        Check(Math.Abs(w - 1.1f) < 1e-3 && Math.Abs(l) < 1e-3 && Math.Abs(c - 6.4f) < 1e-3, "use without a line wait: walk 1.1, line 0, climb 6.4");
        LadderKeepCore.Split(100f, 102f, 107f, 112.3f, out w, out l, out c);
        Check(Math.Abs(w - 2f) < 1e-3 && Math.Abs(l - 5f) < 1e-3 && Math.Abs(c - 5.3f) < 1e-3, "use behind another climber: walk 2, line 5, climb 5.3");
        LadderKeepCore.Split(100f, -1f, -1f, 101.2f, out w, out l, out c);
        Check(w < 0f && l < 0f && c < 0f, "approach stopped before the climb asked: no parts");
        LadderKeepCore.Split(100f, 101f, -1f, 131f, out w, out l, out c);
        Check(Math.Abs(w - 1f) < 1e-3 && l < 0f && c < 0f, "line refused (timeout): walk only");
        LadderKeepCore.Split(100f, 99f, 99.5f, 105f, out w, out l, out c);
        Check(w < 0f, "ask before the start (stale mark): no parts");
        Console.WriteLine(sFails == 0 ? "ladderkeep selftest: ok (" + sChecks + " checks)" : "ladderkeep selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}

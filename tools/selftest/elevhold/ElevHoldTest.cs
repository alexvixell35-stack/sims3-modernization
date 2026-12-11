using System;
using Ts3Fixes;

// Offline checks of ElevHoldCore (elevhold, docs/952).
static class ElevHoldTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int D(bool on, bool scope, bool ready, bool due, float held, float join, float left, float ext) { float x; return ElevHoldCore.Decide(on, scope, ready, due, held, join, left, ext, out x); }
    static float To(float join, float left, float ext) { float x; ElevHoldCore.Decide(true, true, true, false, 2f, join, left, ext, out x); return x; }

    static int Main()
    {
        const float INF = ElevHoldCore.kInfinite;
        // Decide(on, inScope, ready, eaDue, heldMin, joinEta, eaLeftMin, extendedMin)
        Check(D(true, true, true, false, 1.5f, INF, 3.5f, 0f) == ElevHoldCore.kLaunch, "nobody can come: launch now");
        Check(D(false, true, true, false, 1.5f, INF, 3.5f, 0f) == ElevHoldCore.kWould, "off: would");
        Check(D(true, false, true, false, 1.5f, INF, 3.5f, 0f) == ElevHoldCore.kExempt, "household rider without elevholdhh: exempt");
        Check(D(true, true, true, false, 0.5f, INF, 4.5f, 0f) == ElevHoldCore.kKeep, "last rider just sat: EA's hold for now");
        Check(D(true, true, false, false, 3f, INF, 2f, 0f) == ElevHoldCore.kKeep, "a rider is still stepping in");
        Check(D(true, true, true, true, 3f, INF, 0f, 0f) == ElevHoldCore.kNone, "EA's hold ran out: EA launches");
        Check(D(true, true, true, false, 3f, INF, 0.4f, 0f) == ElevHoldCore.kNone, "EA launches within the step: nothing to win");
        // grouping
        Check(D(true, true, true, false, 3f, 1f, 2f, 0f) == ElevHoldCore.kKeep, "joiner EA's hold catches: keep");
        Check(D(true, true, true, false, 3f, 3f, 2f, 0f) == ElevHoldCore.kExtend, "joiner just missed: stretch");
        Check(Math.Abs(To(3f, 2f, 0f) - 3.5f) < 1e-4f, "stretch to the joiner's ETA + margin");
        Check(D(true, true, true, false, 3f, 3f, 2f, 1f) == ElevHoldCore.kLaunch, "stretch budget spent: launch");
        Check(D(true, true, true, false, 3f, 9f, 2f, 0f) == ElevHoldCore.kLaunch, "joiner too far for any stretch: launch");
        Check(D(false, true, true, false, 3f, 3f, 2f, 0f) == ElevHoldCore.kWould, "off: would stretch");
        Check(D(true, false, true, false, 3f, 3f, 2f, 0f) == ElevHoldCore.kExempt, "household: no stretch either");
        Check(D(true, true, true, false, 0.2f, 9f, 4.8f, 0f) == ElevHoldCore.kKeep, "far joiner but rider just sat: keep for now");
        // never longer than EA + the cap
        Check(ElevHoldCore.kExtendMaxMinutes <= 2f, "stretch cap");
        Check(ElevHoldCore.JoinEta(3f) == 2f && ElevHoldCore.JoinEta(-1f) == INF, "walk ETA");
        Check(ElevHoldCore.InScope(2, 0, false) && !ElevHoldCore.InScope(2, 1, false) && ElevHoldCore.InScope(2, 1, true) && !ElevHoldCore.InScope(0, 0, true), "scope");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

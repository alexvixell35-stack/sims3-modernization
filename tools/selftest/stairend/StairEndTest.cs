using System;
using Ts3Fixes;

// Offline checks of StairEndCore (stairend, docs/999).
static class StairEndTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's pick (plain 3D distance) for straight stairs: bottom on a tie.
    static bool Ea(float px, float py, float bx, float by, float tx, float ty)
    {
        float db = (px - bx) * (px - bx) + (py - by) * (py - by), dt = (px - tx) * (px - tx) + (py - ty) * (py - ty);
        return db <= dt;
    }

    static bool Fix(float px, float py, float bx, float by, float tx, float ty)
    {
        float db = (px - bx) * (px - bx) + (py - by) * (py - by), dt = (px - tx) * (px - tx) + (py - ty) * (py - ty);
        return StairEndCore.FirstEnd(py, by, ty, db, dt, true);
    }

    static int Main()
    {
        // Basement flight in plan x 0..4: bottom slot at x 4.5, y -3 (level -1); top slot at x -0.5, y 0 (level 0).
        // A Sim on level 0 at x 4.5 (the ground flight's landing, right over the basement bottom end), wants down.
        Check(Ea(4.5f, 0f, 4.5f, -3f, -0.5f, 0f), "repro: EA picks the bottom end (3 m away in 3D) for a Sim on level 0");
        Check(!Fix(4.5f, 0f, 4.5f, -3f, -0.5f, 0f), "fix: the top end, on the Sim's own level");
        // ordinary cases agree with EA
        Check(Fix(5f, -3f, 4.5f, -3f, -0.5f, 0f) == Ea(5f, -3f, 4.5f, -3f, -0.5f, 0f), "Sim in the basement: same as EA");
        Check(Fix(-1f, 0f, 4.5f, -3f, -0.5f, 0f) == Ea(-1f, 0f, 4.5f, -3f, -0.5f, 0f), "Sim at the top landing: same as EA");
        // spiral stairs: ends almost on one plan spot, 3 m apart; a Sim on the upper level next to the stair
        Check(!StairEndCore.FirstEnd(3f, 0f, 3f, 0.25f + 9f, 4f, false), "spiral: upper Sim starts at the upper slot");
        // ends on one level (a 0.5 m step): EA's 3D pick, both tie rules
        Check(StairEndCore.FirstEnd(0f, 0f, 0.5f, 1f, 1f, true) && !StairEndCore.FirstEnd(0f, 0f, 0.5f, 1f, 1f, false), "one level: EA's tie rules");
        // a Sim halfway between the levels (equal height difference): EA's pick
        Check(StairEndCore.FirstEnd(-1.5f, -3f, 0f, 2f, 9f, true), "halfway: EA's 3D pick");
        // Decide(on, inScope, eaFirst, fixFirst)
        Check(StairEndCore.Decide(true, true, true, false) == StairEndCore.kFixed, "on: other end used");
        Check(StairEndCore.Decide(false, true, true, false) == StairEndCore.kWould, "off: counted only");
        Check(StairEndCore.Decide(true, false, true, false) == StairEndCore.kExempt, "household without stairendhh");
        Check(StairEndCore.Decide(true, true, false, false) == StairEndCore.kEa, "same pick: nothing to do");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

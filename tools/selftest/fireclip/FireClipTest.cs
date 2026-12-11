using System;
using Ts3Fixes;

// Offline self-check of FireClipCore (docs/629).
static class FireClipTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // IsCase(result, plansOk, plansFailed, exitReason, burningSimWaiting, stalledFar)
        Check(FireClipCore.IsCase(false, 0, 6, false, false, false), "no plan to any of 6 tiles: the case");
        Check(FireClipCore.IsCase(false, 1, 0, false, false, true), "a plan, the walk stopped short: the case");
        Check(!FireClipCore.IsCase(true, 0, 6, false, false, false), "control: the put-out worked");
        Check(!FireClipCore.IsCase(false, 0, 0, false, false, false), "control: no tile was tried (no fire left)");
        Check(!FireClipCore.IsCase(false, 1, 0, false, false, false), "control: a plan, the walk arrived (timed loop or burning-Sim check ended it)");
        Check(!FireClipCore.IsCase(false, 0, 6, true, false, false), "control: exit reason (cancelled, pushed, reset)");
        Check(!FireClipCore.IsCase(false, 0, 6, false, true, false), "control: a burning Sim waits for help (EA's own switch to it)");
        // Decide(isCase, player, on, hhOn)
        Check(FireClipCore.Decide(true, false, true, false) == FireClipCore.kGo, "NPC, fireclip on: go");
        Check(FireClipCore.Decide(true, false, false, true) == FireClipCore.kWould, "NPC, only firecliphh on: would");
        Check(FireClipCore.Decide(true, true, true, false) == FireClipCore.kExempt, "household, only fireclip on: exempt");
        Check(FireClipCore.Decide(true, true, false, true) == FireClipCore.kGo, "household, firecliphh on: go");
        Check(FireClipCore.Decide(true, true, false, false) == FireClipCore.kWould, "both off: would");
        Check(FireClipCore.Decide(false, false, true, true) == FireClipCore.kNone, "not a case: none");
        // cap
        Check(FireClipCore.UnderCap(0) && FireClipCore.UnderCap(FireClipCore.kMaxPerRun - 1) && !FireClipCore.UnderCap(FireClipCore.kMaxPerRun), "per-run cap");
        // grace
        Check(FireClipCore.GraceLeftMs(0, 2500) == 2500, "grace from the failed plan");
        Check(FireClipCore.GraceLeftMs(1000, 2500) == 1500, "the walk counts toward the grace");
        Check(FireClipCore.GraceLeftMs(4000, 2500) == 0, "a long walk: no wait");
        Check(FireClipCore.GraceLeftMs(0, 0) == 0 && FireClipCore.GraceLeftMs(-5, 2500) == 2500, "no grace tuned / clock wrap");
        // order: normal place, clip in the room, clip anywhere, snap, give up; only the two clip steps clip
        int s = FireClipCore.kStepPlace; string order = "";
        for (int i = 0; i < 10 && s != FireClipCore.kStepGiveUp; i++, s = FireClipCore.Next(s)) order += s;
        Check(order == "0123", "step order " + order);
        Check(FireClipCore.Next(FireClipCore.kStepSnap) == FireClipCore.kStepGiveUp && FireClipCore.kStepGone != FireClipCore.kStepGiveUp && !FireClipCore.Clips(FireClipCore.kStepGone), "give-up and gone are distinct ends");
        Check(!FireClipCore.Clips(FireClipCore.kStepPlace) && FireClipCore.Clips(FireClipCore.kStepClipRoom) && FireClipCore.Clips(FireClipCore.kStepClipAny) && !FireClipCore.Clips(FireClipCore.kStepSnap), "clip steps");
        // snap point
        float px, pz, m;
        Check(FireClipCore.SnapPoint(3.5f, 0f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out m) && Math.Abs(px - 2.25f) < 1e-3 && Math.Abs(pz) < 1e-3 && Math.Abs(m - 1.25f) < 1e-3, "snap 1.25 m toward the tile");
        Check(FireClipCore.SnapPoint(0f, 3.75f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out m) && Math.Abs(pz - 2.25f) < 1e-3, "snap on z, exactly 1.5 m");
        Check(!FireClipCore.SnapPoint(4f, 0f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out m), "control: 1.75 m is too far to snap");
        Check(!FireClipCore.SnapPoint(2f, 0f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out m), "control: already in reach, no snap");
        // place
        Check(FireClipCore.PlaceOk(2.5f, 0f, 2.5f, 0.25f, 1.5f, false, false), "in reach, level, free");
        Check(!FireClipCore.PlaceOk(2.8f, 0f, 2.5f, 0.25f, 1.5f, false, false), "control: out of reach");
        Check(!FireClipCore.PlaceOk(1f, 3f, 2.5f, 0.25f, 1.5f, false, false), "control: another level");
        Check(!FireClipCore.PlaceOk(1f, 0f, 2.5f, 0.25f, 1.5f, true, false), "control: a burning tile");
        Check(!FireClipCore.PlaceOk(1f, 0f, 2.5f, 0.25f, 1.5f, false, true), "control: a wall between");
        // offline review additions (A7, 12-10): boundaries the mutants showed untested
        Check(FireClipCore.IsCase(false, 0, 1, false, false, false), "one failed plan is already the case");
        Check(FireClipCore.kMaxPerRun == 20 && FireClipCore.UnderCap(19) && !FireClipCore.UnderCap(20), "cap is 20 per run");
        Check(FireClipCore.PlaceOk(2.75f, 0f, 2.5f, 0.25f, 1.5f, false, false), "exactly reach + slack is in");
        Check(FireClipCore.PlaceOk(2.7f, 0f, 2.5f, 0.25f, 1.5f, false, false), "slack counts (2.7 m with reach 2.5)");
        Check(FireClipCore.PlaceOk(1f, 1.5f, 2.5f, 0.25f, 1.5f, false, false) && FireClipCore.PlaceOk(1f, -1.5f, 2.5f, 0.25f, 1.5f, false, false), "exactly maxDy up or down is in");
        Check(!FireClipCore.PlaceOk(1f, -3f, 2.5f, 0.25f, 1.5f, false, false), "a level below is another level");
        Console.WriteLine("fireclip selftest: " + (sChecks - sFails) + "/" + sChecks + " ok");
        if (sFails > 0) Environment.Exit(1);
    }
}

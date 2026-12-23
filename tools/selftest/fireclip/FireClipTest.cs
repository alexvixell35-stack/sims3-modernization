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
        // FireReactOnly(onlyHigherPriorityNext, cancelledOtherwise, outranking, outrankingFireReact)
        Check(FireClipCore.FireReactOnly(true, false, 1, 1), "only the fire's ReactToFire outranks the put-out: not an exit");
        Check(FireClipCore.FireReactOnly(true, false, 2, 2), "two ReactToFire pushes of the same lot's fire: not an exit");
        Check(!FireClipCore.FireReactOnly(true, false, 2, 1), "control: another outranking interaction (a real order) besides");
        Check(!FireClipCore.FireReactOnly(false, false, 1, 1), "control: a cancel or other exit reason besides HigherPriorityNext");
        Check(!FireClipCore.FireReactOnly(true, true, 1, 1), "control: the put-out was cancelled for another reason");
        Check(!FireClipCore.FireReactOnly(true, false, 0, 0), "control: nothing outranks (the exit reason is from elsewhere)");
        Check(!FireClipCore.FireReactOnly(true, false, 1, 0), "control: a ReactToFire of another lot's fire");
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
        // react flee (fireclip-stuck-1220): the Sim must not be walked closer, nor onto fire, nor stop short of the broadcast radius
        Check(FireClipCore.FleeMin(10f) == 11f && FireClipCore.FleeMin(0f) == 4f && FireClipCore.FleeMin(50f) == 16f && FireClipCore.FleeMin(2f) == 4f, "flee min: radius + 1, floor 4, ceiling 16");
        Check(FireClipCore.FleeOk(11f, 11f, 2f, false) && FireClipCore.FleeOk(10.5f, 11f, 2f, false), "flee: far enough (slack 0.5)");
        Check(!FireClipCore.FleeOk(10.4f, 11f, 2f, false), "control: short of the radius");
        Check(!FireClipCore.FleeOk(12f, 11f, 2f, true), "control: a burning tile");
        Check(!FireClipCore.FleeOk(13f, 11f, 20f, false) && FireClipCore.FleeOk(20f, 11f, 20f, false) && FireClipCore.FleeOk(20.005f, 11f, 20f, false), "control: never closer than the Sim stands");
        // PutsOut(emergency, activeFf, selectable, isFire, noPutOut, brave, protector, power)
        Check(FireClipCore.PutsOut(false, false, false, true, false, true, false, false, false, false), "brave puts out");
        Check(FireClipCore.PutsOut(false, true, false, true, false, false, false, false, false, false) && FireClipCore.PutsOut(false, false, false, true, false, false, true, false, false, false) && FireClipCore.PutsOut(false, false, false, true, false, false, false, true, false, false), "firefighter, protector, power put out");
        Check(!FireClipCore.PutsOut(false, false, false, true, false, false, false, false, false, false), "control: a plain Sim panics");
        Check(!FireClipCore.PutsOut(false, true, true, true, true, true, true, true, false, false), "control: repoman / burglar / mummy never put out");
        Check(!FireClipCore.PutsOut(false, false, false, false, false, true, true, true, false, false), "control: target is not a Fire and no burning Sim to help");
        Check(!FireClipCore.PutsOut(true, false, false, true, false, true, true, true, false, false), "control: emergency fire, brave Sim still panics");
        Check(FireClipCore.PutsOut(true, true, true, true, false, false, false, false, false, false) && !FireClipCore.PutsOut(true, true, false, true, false, false, false, false, false, false), "emergency: only a selectable firefighter");
        Check(FireClipCore.PutsOut(false, false, false, true, false, false, false, false, true, false), "ice-blast power puts out (the game's own test passed)");
        Check(!FireClipCore.PutsOut(true, false, false, true, false, false, false, false, true, false), "control: ice blast does not count in an emergency fire");
        Check(!FireClipCore.PutsOut(false, false, false, true, true, false, false, false, true, false), "control: repoman / burglar / mummy with ice blast never put out");
        Check(FireClipCore.PutsOut(false, false, false, false, false, true, false, false, false, true) && !FireClipCore.PutsOut(false, false, false, false, false, false, false, true, true, true), "burning Sim, no Fire: a brave Sim helps; a power Sim does not");
        Check(FireClipCore.NeedsFlee(2f, 5f) && !FireClipCore.NeedsFlee(4.6f, 5f) && !FireClipCore.NeedsFlee(8f, 5f), "NeedsFlee: only EA's place inside the radius (min less slack)");
        Check(FireClipCore.ReplanStep(true, true) == FireClipCore.kReplanFled && FireClipCore.ReplanStep(false, true) == FireClipCore.kReplanFled, "re-plan ok: fled");
        Check(FireClipCore.ReplanStep(true, false) == FireClipCore.kReplanRestore, "ea mode re-plan failed: EA's plan is restored");
        Check(FireClipCore.ReplanStep(false, false) == FireClipCore.kReplanKeep, "control: EA's plan had failed, nothing to restore");
        // PathNearFire(ax, az, bx, bz, fx[], fz[], r)
        float[] ffx = { 5f }, ffz = { 0.5f }, nox = { 5f }, noz = { 3f };
        Check(FireClipCore.PathNearFire(0f, 0f, 10f, 0f, ffx, ffz, 1f), "a burning tile 0.5 m from the line rejects the place");
        Check(!FireClipCore.PathNearFire(0f, 0f, 10f, 0f, nox, noz, 1f), "control: a tile 3 m off the line is fine");
        Check(!FireClipCore.PathNearFire(0f, 0f, 10f, 0f, new float[] { 0.5f }, new float[] { 0f }, 1f), "control: a tile beside the start does not count");
        Check(!FireClipCore.PathNearFire(0f, 0f, 10f, 0f, new float[] { 12f }, new float[] { 0f }, 1f) && FireClipCore.PathNearFire(0f, 0f, 10f, 0f, new float[] { 10.5f }, new float[] { 0f }, 1f), "line ends at the place: beyond 1 m is fine, 0.5 m past is near");
        Check(!FireClipCore.PathNearFire(0f, 0f, 0f, 0f, ffx, ffz, 1f), "control: zero-length line");
        Console.WriteLine("fireclip selftest: " + (sChecks - sFails) + "/" + sChecks + " ok");
        if (sFails > 0) Environment.Exit(1);
    }
}

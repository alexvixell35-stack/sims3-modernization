using System;
using Ts3Fixes;

// Offline self-check of SocialJigClipCore (docs/761).
static class SocialJigClipTest
{
    static int sFails, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // IsCase(resultType, blockerIsSocialJig, simInThatSocial)
        Check(SocialJigClipCore.IsCase(16, true, false), "no path, another pair's jig: the case");
        Check(SocialJigClipCore.IsCase(14, true, false) && SocialJigClipCore.IsCase(15, true, false) && SocialJigClipCore.IsCase(10, true, false), "obstructed slots / points, no destination: the case");
        Check(!SocialJigClipCore.IsCase(16, true, true), "control: the Sim is in that social (EA routes it into its own jig)");
        Check(!SocialJigClipCore.IsCase(16, false, false), "control: another blocker (object, Sim, wall)");
        Check(!SocialJigClipCore.IsCase(18, true, false) && !SocialJigClipCore.IsCase(1, true, false), "control: other results (portal locked, succeeded)");
        // Scope(human, player, on, hhOn)
        Check(SocialJigClipCore.Scope(true, false, true, false) == HhSharedCore.kGo, "NPC, socialjigclip on: go");
        Check(SocialJigClipCore.Scope(true, true, true, false) == HhSharedCore.kExempt, "household, only socialjigclip on: exempt");
        Check(SocialJigClipCore.Scope(true, true, true, true) == HhSharedCore.kGo, "household, both on: go");
        Check(SocialJigClipCore.Scope(true, true, false, true) != HhSharedCore.kGo, "household, only socialjigcliphh: not go (needs socialjigclip)");
        Check(SocialJigClipCore.Scope(true, false, false, false) == HhSharedCore.kWould, "both off: would");
        Check(SocialJigClipCore.Scope(false, false, true, true) == HhSharedCore.kExempt, "a pet: exempt");
        // InJig: TeachToWalk-like jig at the origin, slots 0.6 m to either side on x
        float[] sx = { -0.6f, 0.6f }, sz = { 0f, 0f };
        Check(SocialJigClipCore.InJig(0f, 0f, 0f, 0f, sx, sz, 2), "the centre is inside");
        Check(SocialJigClipCore.InJig(0.5f, 0.2f, 0f, 0f, sx, sz, 2), "between the slots is inside");
        Check(SocialJigClipCore.InJig(0.6f, 0f, 0f, 0f, sx, sz, 2), "a Sim slot is inside");
        Check(!SocialJigClipCore.InJig(0f, 1f, 0f, 0f, sx, sz, 2), "1 m beside the line is outside");
        Check(!SocialJigClipCore.InJig(1.2f, 0f, 0f, 0f, sx, sz, 2), "0.6 m past a slot is outside");
        Check(!SocialJigClipCore.InJig(-0.7f, -0.7f, 0f, 0f, sx, sz, 0) , "no slots: only the centre counts");
        Check(Math.Abs(SocialJigClipCore.SegDist(0f, 1f, -1f, 0f, 1f, 0f) - 1f) < 1e-4f && Math.Abs(SocialJigClipCore.SegDist(3f, 0f, -1f, 0f, 1f, 0f) - 2f) < 1e-4f, "segment distance");
        // EndOk(inJig, simThere, crib, len)
        Check(SocialJigClipCore.EndOk(false, false, false, 4f), "end outside, free: ok");
        Check(!SocialJigClipCore.EndOk(true, false, false, 4f), "never end inside the jig");
        Check(!SocialJigClipCore.EndOk(false, true, false, 4f), "never end on a Sim");
        Check(!SocialJigClipCore.EndOk(false, false, true, 4f), "never end in a crib");
        Check(!SocialJigClipCore.EndOk(false, false, false, SocialJigClipCore.kClipMax + 1f), "never a long detour");
        // MoreJig(blockerIsSocialJig, simInThatSocial, alreadyIgnored, ignored)
        Check(SocialJigClipCore.MoreJig(true, false, false, 1), "a second other pair's jig: ignore it too");
        Check(!SocialJigClipCore.MoreJig(false, false, false, 1), "control: the next blocker is an object");
        Check(!SocialJigClipCore.MoreJig(true, true, false, 1), "control: the next jig is the Sim's own social");
        Check(!SocialJigClipCore.MoreJig(true, false, true, 1), "control: already ignored (no loop)");
        Check(!SocialJigClipCore.MoreJig(true, false, false, SocialJigClipCore.kMaxJigs), "cap: kMaxJigs");
        // Step(graceOk, clipPlanned, endOk)
        Check(SocialJigClipCore.Step(true, true, true) == SocialJigClipCore.kGrace, "the grace first");
        Check(SocialJigClipCore.Step(false, true, true) == SocialJigClipCore.kClip, "then the jig walk");
        Check(SocialJigClipCore.Step(false, true, false) == SocialJigClipCore.kKeep && SocialJigClipCore.Step(false, false, true) == SocialJigClipCore.kKeep, "else the game's answer");
        Console.WriteLine("socialjigclip self-check: " + (sChecks - sFails) + "/" + sChecks + (sFails == 0 ? " ok" : " FAILED"));
        if (sFails > 0) Environment.Exit(1);
    }
}

using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of FglFamilyCore (docs/931): which FindGoodLocationNearby calls the memo takes, the memo's answer
// (TTL, build epoch, lot move), and fglnadjroom's room rule (EA's loop with the start's room).
static class FglFamilyTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int P = FglFamilyCore.kSamePosition, R = FglFamilyCore.kSameRoom, A = FglFamilyCore.kAdjacent;
        Check(FglFamilyCore.AnywhereFallback(FglFamilyCore.kAnywhere | FglFamilyCore.kOutdoors) == (FglFamilyCore.kAnywhere | FglFamilyCore.kOutdoors) && FglFamilyCore.AnywhereFallback(FglFamilyCore.kAnywhere | FglFamilyCore.kIndoors) == FglFamilyCore.kAnywhere, "fglnsaneany fallback keeps EA's Outdoors filter, nothing else (#911)");
        Check(!FglFamilyCore.Memoable(P), "probes only: no memo (they depend on the exact point and facing)");
        Check(FglFamilyCore.Memoable(P | R), "same room: memo");
        Check(FglFamilyCore.Memoable(0x7F), "All: memo");
        Check(!FglFamilyCore.Memoable(0), "nothing asked: no memo");
        long ft = 600, st = 3600;
        Check(FglFamilyCore.Answer(false, false, 0, ft, st, true, true) == FglFamilyCore.kMiss, "no entry");
        Check(FglFamilyCore.Answer(true, false, 10, ft, st, true, true) == FglFamilyCore.kFail, "fresh failure");
        Check(FglFamilyCore.Answer(true, false, 600, ft, st, true, true) == FglFamilyCore.kMiss, "failure expired at the TTL");
        Check(FglFamilyCore.Answer(true, true, 3599, ft, st, true, true) == FglFamilyCore.kSpot, "spot inside its TTL");
        Check(FglFamilyCore.Answer(true, true, 3600, ft, st, true, true) == FglFamilyCore.kMiss, "spot expired");
        Check(FglFamilyCore.Answer(true, false, 10, ft, st, false, true) == FglFamilyCore.kMiss, "build/buy since: miss");
        Check(FglFamilyCore.Answer(true, true, 10, ft, st, true, false) == FglFamilyCore.kMiss, "lot moved: miss");
        Check(FglFamilyCore.Answer(true, true, -5, ft, st, true, true) == FglFamilyCore.kMiss, "clock behind the entry (another world): miss");
        // objects near the start moved since a failure was stored: the failure is dropped; a stored spot is re-tested anyway
        Check(FglFamilyCore.Answer(true, false, 10, ft, st, true, true, false) == FglFamilyCore.kMiss, "object moved near the start: failure dropped");
        Check(FglFamilyCore.Answer(true, false, 10, ft, st, true, true, true) == FglFamilyCore.kFail, "nothing moved near the start: failure kept");
        Check(FglFamilyCore.Answer(true, true, 10, ft, st, true, true, false) == FglFamilyCore.kSpot, "object moved: a spot is still re-tested by the caller");
        ulong a = FglFamilyCore.NearPart(7, 10f, 20f, 0), b = FglFamilyCore.NearPart(9, 12f, 20f, 0);
        Check(a + b == b + a, "near stamp: order of objects does not matter");
        Check(FglFamilyCore.NearPart(7, 10.3f, 20f, 0) != a, "near stamp: a move of 0.3 m changes it");
        Check(FglFamilyCore.NearPart(7, 10.1f, 20.1f, 0) == a, "near stamp: same quarter-metre tile, same part");
        Check(FglFamilyCore.NearPart(7, 10f, 20f, 1) != a, "near stamp: another level changes it");
        Check(FglFamilyCore.NearPart(8, 10f, 20f, 0) != a, "near stamp: another object changes it");
        // fglnadjroom: a new jig (room -1) in a room: the fix runs; EA's stage would search nothing
        Check(FglFamilyCore.AdjFix(0x7F, true, 3, -1, 3), "new jig, start in room 3");
        Check(!FglFamilyCore.AdjFix(0x7F, true, 3, 3, 3), "object already in the start room: EA's stage is right");
        Check(FglFamilyCore.AdjFix(A, true, 3, 5, 3), "reused object from room 5");
        Check(!FglFamilyCore.AdjFix(P | R, true, 3, -1, 3), "adjoining rooms not asked");
        Check(!FglFamilyCore.AdjFix(0x7F, false, 3, -1, 3), "no lot");
        Check(!FglFamilyCore.AdjFix(0x7F, true, 0, -1, 0), "start outdoors: EA's gate (light-blocking room > 0)");
        List<int> seen = new List<int>(); seen.Add(3);
        Check(!FglFamilyCore.AdjTake(FglFamilyCore.kNoRoom, seen), "door not on the start room");
        Check(!FglFamilyCore.AdjTake(0, seen), "outdoors is not an adjoining room (EA: > 0)");
        Check(!FglFamilyCore.AdjTake(3, seen), "the start room itself");
        Check(FglFamilyCore.AdjTake(4, seen), "a new room");
        seen.Add(4);
        Check(!FglFamilyCore.AdjTake(4, seen), "a room already searched");
        // fglropfloor: outdoor-only with no floors given -> floor 0; anything else untouched
        Check(FglFamilyCore.RopFloorFix(false, true, 0), "outdoor only, no floors: fix");
        Check(!FglFamilyCore.RopFloorFix(false, true, 1), "caller gave floors: EA");
        Check(!FglFamilyCore.RopFloorFix(true, true, 0), "inside valid too: EA (rooms have floors)");
        Check(!FglFamilyCore.RopFloorFix(true, false, 0), "inside only: EA");
        // fglsocialmid: SetupTwoPersonSocial's step 1 (starter's feet) and outdoor step 2 (mailbox)
        const int B = FglFamilyCore.kTemporaryPlacement | FglFamilyCore.kRoutable | 2;
        Check(FglFamilyCore.SocialStep(P | R, B, true, true, true, false) == FglFamilyCore.kStepStarter, "step 1, partner outside");
        Check(FglFamilyCore.SocialStep(P | R, B, true, false, true, false) == FglFamilyCore.kStepNone, "partner inside: EA (step 2 indoors is not the mailbox)");
        Check(FglFamilyCore.SocialStep(P | R, B, false, true, true, false) == FglFamilyCore.kStepNone, "not a two-person jig");
        Check(FglFamilyCore.SocialStep(P | R, B, true, true, false, false) == FglFamilyCore.kStepNone, "step 0 (partner's feet): EA");
        Check(FglFamilyCore.SocialStep(P | R, B & ~FglFamilyCore.kTemporaryPlacement, true, true, true, false) == FglFamilyCore.kStepNone, "not the social's constraints");
        Check(FglFamilyCore.SocialStep(FglFamilyCore.kSameLot, B, true, true, false, true) == FglFamilyCore.kStepMailbox, "step 2 from the mailbox");
        Check(FglFamilyCore.SocialStep(FglFamilyCore.kSameLot, B, true, true, false, false) == FglFamilyCore.kStepNone, "SameLot not from the mailbox");
        Check(FglFamilyCore.WithinFlat(0, 0, 6, 0, 6f), "6 m: inside EA's limit");
        Check(!FglFamilyCore.WithinFlat(0, 0, 4.3f, 4.3f, 6f), "6.08 m: outside");
        // fglnsaneskip: fglnsaneany's own search only when it can find more than EA's same-lot stage already did
        Check(FglFamilyCore.SaneUseful(0x7F, 0x10 | FglFamilyCore.kPreferEmptyTiles), "PreferEmptyTiles asked: the sane search may find a tile with an object");
        Check(!FglFamilyCore.SaneUseful(0x7F, 0x10), "no PreferEmptyTiles, same lot searched: the same failure");
        Check(!FglFamilyCore.SaneUseful(0x7F, 0x10 | 2), "StayInRoom is cleared by both");
        Check(FglFamilyCore.SaneUseful(FglFamilyCore.kAnywhere | FglFamilyCore.kOutdoors, 0x10), "same lot not asked: the sane search is new");
        if (sFails > 0) { Console.WriteLine("fglfamily selftest: " + sFails + " FAILED"); Environment.Exit(1); }
        Console.WriteLine("fglfamily selftest: ok");
    }
}

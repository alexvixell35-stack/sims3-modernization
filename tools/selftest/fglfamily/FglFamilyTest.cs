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
        if (sFails > 0) { Console.WriteLine("fglfamily selftest: " + sFails + " FAILED"); Environment.Exit(1); }
        Console.WriteLine("fglfamily selftest: ok");
    }
}

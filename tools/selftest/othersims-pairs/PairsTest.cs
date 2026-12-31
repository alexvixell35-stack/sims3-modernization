using System;
using C = Ts3Fixes.OtherSimsCore;
using P = Ts3Fixes.OtherSimsPairsCore;

static class PairsTest
{
    static int bad;
    static void Eq(object got, object want, string what) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + what + ": " + got); } }
    // unseen, on the lot, nothing queued, no household
    static string H(int kind, double together, double since) { return P.Hold(kind, false, true, true, false, together, 120, since, 30, 60); }

    static int Main()
    {
        const bool T = true, F = false;
        Eq(H(P.kRide, 119, -1), "riding", "ride 119"); Eq(H(P.kRide, 120, -1), null, "ride 120");
        Eq(H(P.kChild, 0, -1), null, "a child at once");
        Eq(H(P.kPet, 999, -1), "carried pet", "pet"); Eq(H(P.kOther, 999, -1), "carried, posture not known", "other");
        Eq(H(P.kRide, 999, 0), "pushed, not apart yet", "just pushed"); Eq(H(P.kChild, 999, 29), "pushed, not apart yet", "29 since the push");
        Eq(H(P.kRide, 999, 30), "push failed, tried again later", "30 since the push"); Eq(H(P.kChild, 999, 89), "push failed, tried again later", "89");
        Eq(H(P.kChild, 999, 90), null, "again after limit and pause");
        foreach (int k in new[] { P.kRide, P.kChild, P.kPet, P.kOther }) Eq(P.Hold(k, T, T, T, F, 999, 120, -1, 30, 60), "pair with the household", "household " + k);
        Eq(P.Hold(P.kRide, F, F, T, F, 999, 120, -1, 30, 60), "pair not on the lot", "not on the lot");
        Eq(P.Hold(P.kRide, F, T, F, F, 999, 120, -1, 30, 60), "pair seen", "seen");
        Eq(P.Hold(P.kRide, F, T, T, T, 999, 120, -1, 30, 60), "EA's own is queued", "queued");
        Eq(C.ActName(C.kPush), "push", "act name"); Eq(C.ActName(C.kHold), "hold", "hold name");
        Eq(C.HeldWhy(C.kCarrier, "carrying"), "held back: carrier, carrying", "held-back line");
        return bad;
    }
}

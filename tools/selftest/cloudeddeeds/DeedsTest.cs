using System;
using Ts3Fixes;

// CloudedCore.DeedLot / DeedHolds: which lot a household property stands on (EA's rabbit-hole property answers LotId 0)
static class DeedsTest
{
    static int sBad;
    static void Eq(string what, object want, object got) { if (!want.Equals(got)) { sBad++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    const ulong A = 0xF590000000000001UL, B = 0xF590000000000002UL;

    static bool Holds(ulong lot, ulong deedLot, bool otherWorld, ulong live, ulong record)
    {
        bool known;
        ulong at = CloudedCore.DeedLot(deedLot, otherWorld, live, record, out known);
        return CloudedCore.DeedHolds(lot, at, known);
    }

    static int Main()
    {
        // owner of a venue or a vacation home: EA names the lot
        Eq("venue on its lot", true, Holds(A, A, false, 0, 0));
        Eq("venue elsewhere", false, Holds(B, A, false, 0, 0));
        // partner in a rabbit hole: LotId 0, the object names the lot
        Eq("rabbit hole on its lot", true, Holds(A, 0, false, A, 0));
        Eq("rabbit hole elsewhere", false, Holds(B, 0, false, A, 0));
        // its lot is clouded: the object is gone, the mark's record names the lot
        Eq("clouded rabbit hole on its lot", true, Holds(A, 0, false, 0, A));
        Eq("clouded rabbit hole elsewhere", false, Holds(B, 0, false, 0, A));
        Eq("the live object beats an old record", true, Holds(A, 0, false, A, B));
        Eq("the live object beats an old record (other lot)", false, Holds(B, 0, false, A, B));
        // neither: the property may stand on any lot, so every lot counts as the household's
        Eq("unknown object, lot A", true, Holds(A, 0, false, 0, 0));
        Eq("unknown object, lot B", true, Holds(B, 0, false, 0, 0));
        // a rabbit hole of another world (the household travels): on no lot here
        Eq("rabbit hole of another world", false, Holds(A, 0, true, 0, 0));
        Eq("an id of another world is not looked up here", false, Holds(A, 0, true, A, A));
        Console.WriteLine(sBad == 0 ? "cloudeddeeds rules: ok" : "cloudeddeeds rules: " + sBad + " FAIL");
        return sBad == 0 ? 0 : 1;
    }
}

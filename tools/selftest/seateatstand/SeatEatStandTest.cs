using System;
using Ts3Fixes;

// Offline self-check of SeatEatStandCore (docs/2077).
static class SeatEatStandTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Dining = 0, Living = 1, Stool = 2, NotSitting = -1;
        // seats: EA's SitStyle and its IChairBarStool test
        Check(SeatEatStandCore.Seat(false, Living, false) == SeatEatStandCore.kNotSeated, "standing: not seated");
        Check(SeatEatStandCore.Seat(true, Dining, false) == SeatEatStandCore.kDining, "dining chair");
        Check(SeatEatStandCore.Seat(true, Dining, true) == SeatEatStandCore.kStool, "a bar stool tagged dining is a stool (EA's barStool test)");
        Check(SeatEatStandCore.Seat(true, Stool, false) == SeatEatStandCore.kStool, "stool style");
        Check(SeatEatStandCore.Seat(true, Living, false) == SeatEatStandCore.kOther, "sofa / loveseat / living chair");
        Check(SeatEatStandCore.Seat(true, NotSitting, false) == SeatEatStandCore.kUnknown, "sitting but not a SittingPosture (hot tub, pool bar)");

        int other = SeatEatStandCore.kOther;
        // only EA's seated inventory branch on an unknown-to-the-animation seat changes
        Check(SeatEatStandCore.Decide(true, other, false, true) == SeatEatStandCore.kStand, "sofa, inventory, on: stand first");
        Check(SeatEatStandCore.Decide(true, other, false, false) == SeatEatStandCore.kWould, "sofa, switch off: would (EA's code)");
        Check(SeatEatStandCore.Decide(false, other, false, true) == SeatEatStandCore.kEa, "not from the inventory: EA already stands the Sim up");
        Check(SeatEatStandCore.Decide(true, SeatEatStandCore.kDining, false, true) == SeatEatStandCore.kEa, "dining chair: EA's seated eat");
        Check(SeatEatStandCore.Decide(true, SeatEatStandCore.kStool, false, true) == SeatEatStandCore.kEa, "stool: EA's seated eat");
        Check(SeatEatStandCore.Decide(true, SeatEatStandCore.kUnknown, false, true) == SeatEatStandCore.kEa, "hot tub, pool bar: EA's code");
        Check(SeatEatStandCore.Decide(true, SeatEatStandCore.kNotSeated, false, true) == SeatEatStandCore.kEa, "standing: EA's code");
        Check(SeatEatStandCore.Decide(true, other, true, true) == SeatEatStandCore.kEa, "hand full: EA returns false first");

        Console.WriteLine(sFails == 0 ? "seateatstand selftest: ok" : "seateatstand selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

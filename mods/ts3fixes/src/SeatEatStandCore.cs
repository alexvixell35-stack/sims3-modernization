namespace Ts3Fixes
{
    // Game-independent rule of seateatstand (SeatEatStand.cs, docs/2077). Self-check:
    // tools/selftest/seateatstand.
    public static class SeatEatStandCore
    {
        // The seat a Sim eats from: EA's eat-ingredient state machines (EatIngredient for Ingredient and PlantableNonIngredient,
        // PoisonedApple's copy) know a dining chair, a bar stool and standing only. Any other seat (sofa, loveseat, living
        // chair: SitStyle.Living) takes the dining-chair branch, so the Sim plays the upright dining pose and slides back into
        // the sofa pose at the end.
        public const int kNotSeated = 0, kDining = 1, kStool = 2, kOther = 3, kUnknown = 4;

        // style: SitData.SitStyle (0 Dining, 1 Living, 2 Stool, -1 = not a SittingPosture); barStool: the seat is an IChairBarStool
        // (EA's own test for its barStool parameter).
        public static int Seat(bool sitting, int style, bool barStool)
        {
            if (!sitting) return kNotSeated;
            if (style < 0) return kUnknown;    // hot tub, pool bar, ...: a sitting posture that is not a SittingPosture
            if (barStool || style == 2) return kStool;
            return style == 0 ? kDining : kOther;
        }

        // What the hook does on an inventory eat (EA's seated branch). 0 = EA's code, 1 = stand first (EA's own
        // non-inventory branch: standing posture precondition, the same interaction pushed again as a continuation),
        // 2 = would stand (switch off, counted only).
        public const int kEa = 0, kStand = 1, kWould = 2;
        // mutant: ["dining stands","seat != kOther","seat == kNotSeated"]
        // mutant: ["hand ignored","handFull) return kEa","false) return kEa"]
        // Every Sim, household included (CLAUDE.md: EA bug fixes apply to all Sims; no teleport, fake or save change here).
        public static int Decide(bool fromInventory, int seat, bool handFull, bool on)
        {
            if (!fromInventory || seat != kOther) return kEa;  // not EA's seated inventory branch, or a seat EA's animation knows
            if (handFull) return kEa;                          // EA returns false before anything else
            if (!on) return kWould;
            return kStand;
        }
    }
}

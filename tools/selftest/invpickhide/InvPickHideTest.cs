using System;
using Ts3Fixes;

// Offline checks of InvPickHideCore (docs/2175): a model of CarrySystem.PickUpFromSimInventory interrupted by a reset.
static class InvPickHideTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    const int kInWorld = 4, kInInventory = 0x10;

    // EA's order: TryToRemove, AddToWorld, SetHiddenFlags(Everything), [clip: parented at its event], SetHiddenFlags(Nothing).
    // resetAt: 0 = no reset, 1 = reset in the clip before the hand event, 2 = reset in the clip after it.
    // Returns the object's saved bits after the reset and whether it ended in an inventory.
    static void Run(int resetAt, bool fix, out int bits, out bool inInventory)
    {
        int before = kInInventory;               // in the Sim's inventory, nothing hidden
        bits = kInWorld;                          // TryToRemove + AddToWorld
        bits |= InvPickHideCore.kHiddenBits;      // SetHiddenFlags(Everything) writes Footprint, Model and DarkLot
        bool parented = resetAt != 1;
        inInventory = false;
        if (resetAt == 0) { bits &= ~InvPickHideCore.kHiddenBits; return; }
        if (fix)
        {
            bool hidden = InvPickHideCore.HiddenAdded(before, bits);
            bool lost = InvPickHideCore.Lost(true, false, parented, false);
            if (InvPickHideCore.Decide(true, hidden, lost, true, true, true) == InvPickHideCore.kFix)
            {
                if (hidden) bits = (bits & ~InvPickHideCore.kHiddenBits) | (before & InvPickHideCore.kHiddenBits);
                if (lost) inInventory = true;
            }
        }
        if (parented) inInventory = true;         // EA's reset: ResetParentingHierarchy -> TryToAdd (hidden bits kept)
    }

    static int Main()
    {
        int bits; bool inv;
        Run(0, false, out bits, out inv);
        Check((bits & InvPickHideCore.kModel) == 0, "no reset: EA shows the object");
        Run(2, false, out bits, out inv);
        Check((bits & InvPickHideCore.kModel) != 0 && inv, "mutant (EA): reset after the hand event, back in the inventory but still hidden");
        Run(2, true, out bits, out inv);
        Check((bits & InvPickHideCore.kHiddenBits) == 0 && inv, "fixed: back in the inventory, visible");
        Run(1, false, out bits, out inv);
        Check(!inv, "mutant (EA): reset before the hand event, item in no inventory");
        Run(1, true, out bits, out inv);
        Check(inv && (bits & InvPickHideCore.kModel) == 0, "fixed: item back in the inventory, visible");

        Check(InvPickHideCore.Decide(false, true, true, true, true, false) == InvPickHideCore.kNone, "no throw: EA's");
        Check(InvPickHideCore.Decide(true, false, false, true, true, false) == InvPickHideCore.kNone, "threw before hiding, nothing lost: EA's");
        Check(InvPickHideCore.Decide(true, true, false, false, true, false) == InvPickHideCore.kSeen, "switch off: counted only");
        Check(InvPickHideCore.Decide(true, true, false, true, false, true) == InvPickHideCore.kSeen, "household Sim without hh: counted only");
        Check(InvPickHideCore.Decide(true, true, false, true, false, false) == InvPickHideCore.kFix, "NPC with the switch on: fixed");
        Check(!InvPickHideCore.HiddenAdded(InvPickHideCore.kModel | kInInventory, InvPickHideCore.kModel | kInWorld), "an object hidden before the call keeps its bits (no change)");
        Check(InvPickHideCore.ToHiddenFlags(InvPickHideCore.kModel) == 1u && InvPickHideCore.ToHiddenFlags(InvPickHideCore.kFootprint) == 2u
            && InvPickHideCore.ToHiddenFlags(InvPickHideCore.kDarkLot) == 4u && InvPickHideCore.ToHiddenFlags(0) == 0u, "bits map to HiddenFlags Model 1 / Footprint 2 / Darklot 4");
        Check(!InvPickHideCore.Lost(true, false, false, true), "a destroyed object is not put back");
        Check(!InvPickHideCore.Lost(false, false, false, false), "an object not taken from the Sim's inventory is not put there");
        Check(!InvPickHideCore.Lost(true, true, false, false), "still in an inventory (removeFromInventory false): not lost");
        Console.WriteLine("invpickhide: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}

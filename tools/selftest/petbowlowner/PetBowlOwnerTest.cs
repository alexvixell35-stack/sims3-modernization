using System;
using Ts3Fixes;

// Offline checks of PboCore (petbowlowner, docs/2119).
static class PetBowlOwnerTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, onHh, household, eaTakes, resident, hasOwner)
        foreach (bool on in new bool[] { false, true })
            foreach (bool hh in new bool[] { false, true })
            {
                Check(PboCore.Decide(on, hh, hh, false, false, true) == PboCore.Ea, "EA's own gate refuses: EA's call alone");
                Check(PboCore.Decide(on, hh, hh, true, true, false) == PboCore.Ea, "a resident takes a bowl with no owner: EA's call alone");
            }
        Check(PboCore.Decide(true, false, false, true, false, false) == PboCore.Refuse, "on, NPC lot: a stray is refused");
        Check(PboCore.Decide(true, false, false, true, false, true) == PboCore.Refuse, "on, NPC lot: a visitor does not take an owned bowl");
        Check(PboCore.Decide(true, false, false, true, true, true) == PboCore.Release, "on, NPC lot: a resident takes it after the old owner is released");
        Check(PboCore.Decide(true, false, true, true, false, false) == PboCore.Would, "household scope without the hh switch: only counted");
        Check(PboCore.Decide(false, true, true, true, false, false) == PboCore.Would, "hh alone does not act: the base switch is needed");
        Check(PboCore.Decide(true, true, true, true, false, true) == PboCore.Refuse, "on + hh: a stray on the family lot is refused");
        Check(PboCore.Decide(true, true, true, true, true, true) == PboCore.Release, "on + hh: the family pets swap bowls with the old owner released");
        Check(PboCore.Decide(false, false, false, true, false, false) == PboCore.Would, "off: only counted");
        Console.WriteLine("petbowlowner: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}

using System;
using Ts3Fixes;

// Offline self-check of CasCategoryResetCore (docs/2079).
static class CasCategoryResetTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const uint Everyday = 2u, Formal = 4u, Outerwear = 262144u, Career = 256u;
        Check(CasCategoryResetCore.Category(98288898u) == Everyday, "Everyday button");
        Check(CasCategoryResetCore.Category(98288899u) == Formal, "Formal button");
        Check(CasCategoryResetCore.Category(98288903u) == Outerwear, "Outerwear button");
        Check(CasCategoryResetCore.Category(98288905u) == Career, "Career button (98288904 is unused)");
        Check(CasCategoryResetCore.Category(98288904u) == 0u, "98288904: not a category");
        Check(CasCategoryResetCore.Category(98278400u) == 0u, "Done button: not a category");
        Check(CasCategoryResetCore.kIds.Length == CasCategoryResetCore.kCats.Length, "ids and categories pair up");

        Check(CasCategoryResetCore.Decide(Formal, Everyday, true) == CasCategoryResetCore.kReset, "Everyday -> Formal, on: reset");
        Check(CasCategoryResetCore.Decide(Formal, Everyday, false) == CasCategoryResetCore.kWould, "switch off: would");
        Check(CasCategoryResetCore.Decide(Formal, Formal, true) == CasCategoryResetCore.kEa, "same category: EA returns at once, nothing reset");
        Check(CasCategoryResetCore.Decide(0u, Everyday, true) == CasCategoryResetCore.kEa, "not a category button: EA");

        // panel load: Tops 0, Bottoms 1, Outfits 2, Shoes 3, CollarBridle 4, Saddles 5, Accessories 6
        Check(CasCategoryResetCore.DecideLoad(3, true) == CasCategoryResetCore.kReset, "load after shoes: reset");
        Check(CasCategoryResetCore.DecideLoad(3, false) == CasCategoryResetCore.kWould, "load after shoes, off: would");
        Check(CasCategoryResetCore.DecideLoad(1, true) == CasCategoryResetCore.kReset && CasCategoryResetCore.DecideLoad(2, true) == CasCategoryResetCore.kReset
            && CasCategoryResetCore.DecideLoad(6, true) == CasCategoryResetCore.kReset, "bottoms, outfits, accessories: reset");
        Check(CasCategoryResetCore.DecideLoad(0, true) == CasCategoryResetCore.kEa, "tops: nothing to do");
        Check(CasCategoryResetCore.DecideLoad(4, true) == CasCategoryResetCore.kEa && CasCategoryResetCore.DecideLoad(5, true) == CasCategoryResetCore.kEa, "pet tabs: EA");
        Check(CasCategoryResetCore.DecideLoad(7, true) == CasCategoryResetCore.kEa && CasCategoryResetCore.DecideLoad(-1, true) == CasCategoryResetCore.kEa, "out of range: EA");

        Console.WriteLine(sFails == 0 ? "cascategoryreset selftest: ok" : "cascategoryreset selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

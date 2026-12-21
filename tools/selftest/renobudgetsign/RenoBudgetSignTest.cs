using System;
using Ts3Fixes;

// Offline self-check of RenoBudgetSignCore (docs/2580).
static class RenoBudgetSignTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // budget left 1000, item worth 1500, funds 2000: the family can cover the 500 overrun
        Check(!RenoBudgetSignCore.EaCould(1000, -1500, 2000, true), "EA greys out a coverable item");
        Check(RenoBudgetSignCore.Could(1000, -1500, 2000, true), "fixed: coverable item usable");
        // the overrun is larger than the funds
        Check(!RenoBudgetSignCore.Could(1000, -1500, 400, true), "fixed: overrun above funds refused");
        Check(RenoBudgetSignCore.Could(1000, -1500, 500, true), "fixed: overrun equal to funds allowed");
        // budget already over: EA lets an item through that AvailableFunds does not cover
        Check(RenoBudgetSignCore.EaCould(-200, -100, 0, true), "EA too lenient with a negative balance");
        Check(!RenoBudgetSignCore.Could(-200, -100, 0, true), "fixed: negative balance, no funds, refused");
        // within budget: both allow; family funds not allowed: both refuse an overrun
        Check(RenoBudgetSignCore.EaCould(2000, -1500, 0, true) && RenoBudgetSignCore.Could(2000, -1500, 0, true), "within budget");
        Check(!RenoBudgetSignCore.Could(1000, -1500, 99999, false) && !RenoBudgetSignCore.EaCould(1000, -1500, 99999, false), "family funds off");
        // EA's AvailableFunds rule: Could == (balance + funds + delta >= 0) whenever family funds are allowed
        for (int b = -300; b <= 300; b += 50)
            for (int d = -600; d <= 0; d += 50)
                for (int f = 0; f <= 600; f += 100)
                    Check(RenoBudgetSignCore.Could(b, d, f, true) == (b + d >= 0 || b + f + d >= 0), "matches AvailableFunds " + b + "," + d + "," + f);
        Console.WriteLine(sFails == 0 ? "renobudgetsign selftest: ok" : "renobudgetsign selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

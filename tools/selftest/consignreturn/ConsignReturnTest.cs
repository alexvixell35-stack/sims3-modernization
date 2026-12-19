using System;
using Ts3Fixes;

// Offline self-check of ConsignReturnCore (docs/2099).
static class ConsignReturnTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(ConsignReturnCore.Decide(true, false, true) == ConsignReturnCore.kEnable, "on, item back and still disabled: enable once");
        Check(ConsignReturnCore.Decide(false, false, true) == ConsignReturnCore.kWould, "off, item back and still disabled: would");
        Check(ConsignReturnCore.Decide(true, true, true) == ConsignReturnCore.kLeave, "on, item destroyed by EA: leave");
        Check(ConsignReturnCore.Decide(false, true, true) == ConsignReturnCore.kLeave, "off, item destroyed: leave");
        Check(ConsignReturnCore.Decide(true, false, false) == ConsignReturnCore.kLeave, "on, interactions already on: leave");
        Check(ConsignReturnCore.Decide(false, false, false) == ConsignReturnCore.kLeave, "off, interactions already on: leave");
        Console.WriteLine(sFails == 0 ? "consignreturn selftest: ok" : "consignreturn selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

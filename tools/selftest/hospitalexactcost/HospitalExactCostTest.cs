using System;
using Ts3Fixes;

// Offline self-check of HospitalExactCostCore (docs/2105).
static class HospitalExactCostTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(HospitalExactCostCore.Decide(true, 200, 200, false) == HospitalExactCostCore.kCharge, "on, exact funds: charged");
        Check(HospitalExactCostCore.Decide(false, 200, 200, false) == HospitalExactCostCore.kBill, "off, exact funds: EA bills");
        Check(HospitalExactCostCore.Decide(true, 201, 200, false) == HospitalExactCostCore.kCharge, "on, more: charged");
        Check(HospitalExactCostCore.Decide(true, 199, 200, false) == HospitalExactCostCore.kBill, "on, less: billed");
        Check(HospitalExactCostCore.Decide(true, 199, 200, true) == HospitalExactCostCore.kFree, "on, less, future world: free");
        Check(HospitalExactCostCore.Decide(false, 200, 200, true) == HospitalExactCostCore.kFree, "off, exact, future world: free");
        Console.WriteLine(sFails == 0 ? "hospitalexactcost selftest: ok" : "hospitalexactcost selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

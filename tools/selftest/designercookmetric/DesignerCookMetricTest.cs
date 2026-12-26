using System;
using Ts3Fixes;

// Offline checks of DesignerCookMetricCore (mods/ts3fixes/src/DesignerCookMetricCore.cs, docs/2226). EA's points as the mutant.
static class DesignerCookMetricTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // EA's shipped XML (InteriorDesigner+Renovation): food prep 50, cooking appliance 100
        const float prep = 50f, cook = 100f, existed = 0.5f;
        // mutant (EA): a cooking appliance earns the food-prep points
        Check(DesignerCookMetricCore.PointsPerCookingAppliance(false, prep, cook) == prep, "mutant: EA scores a stove at the food-prep points");
        Check(DesignerCookMetricCore.PointsPerCookingAppliance(true, prep, cook) == cook, "fix: a stove at the cooking-appliance points");
        // one new counter + one new stove
        Check(DesignerCookMetricCore.Metric(false, prep, cook, 1, 0, 1, 0, existed) == 100f, "mutant: counter + stove = 100");
        Check(DesignerCookMetricCore.Metric(true, prep, cook, 1, 0, 1, 0, existed) == 150f, "fix: counter + stove = 150");
        // no cooking appliance: unchanged
        Check(DesignerCookMetricCore.Metric(false, prep, cook, 3, 1, 0, 0, existed) == DesignerCookMetricCore.Metric(true, prep, cook, 3, 1, 0, 0, existed), "no stove: same score");
        // an existing stove keeps EA's existed multiplier
        Check(DesignerCookMetricCore.Metric(true, prep, cook, 0, 0, 0, 1, existed) == 50f, "fix: existing stove at cook * existed");
        // equal tunables: the fix changes nothing
        Check(DesignerCookMetricCore.Metric(true, prep, prep, 2, 0, 2, 0, existed) == DesignerCookMetricCore.Metric(false, prep, prep, 2, 0, 2, 0, existed), "equal tunables: same score");
        Console.WriteLine("designercookmetric: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}

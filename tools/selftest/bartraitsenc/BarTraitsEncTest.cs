using System;
using Ts3Fixes;

// bartraitsenc rule check (docs/2215): which column text is used, and EA's weight rule.
static class BarTraitsEncTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(BarTraitsEncCore.kColumn != BarTraitsEncCore.kDataColumn, "the two column names differ");
        Check(BarTraitsEncCore.kColumn.Replace("Encouraged", "Enouraged") == BarTraitsEncCore.kDataColumn, "only the missing c differs");
        Check(BarTraitsEncCore.PickText("Flirty", "Loner") == "Flirty", "EA's column has text: it wins");
        Check(BarTraitsEncCore.PickText("", "Excitable,Friendly") == "Excitable,Friendly", "EA's column empty: the XML's column");
        Check(BarTraitsEncCore.PickText(null, "Athletic") == "Athletic", "EA's column missing: the XML's column");
        Check(BarTraitsEncCore.PickText(null, null) == "", "neither: empty");
        Check(BarTraitsEncCore.Weight(3f, 0, 0) == 3f, "no traits: base weight");
        Check(BarTraitsEncCore.Weight(3f, 2, 0) == 5f, "two encouraged: +2");
        Check(BarTraitsEncCore.Weight(3f, 1, 1) == 3f, "one each: base");
        Check(BarTraitsEncCore.Weight(1f, 0, 3) == 0f, "never below 0");
        Console.WriteLine(sFail == 0 ? "bartraitsenc self-check ok" : "bartraitsenc self-check FAILED: " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}

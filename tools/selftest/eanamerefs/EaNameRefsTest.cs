using System;
using Ts3Fixes;

// eanamerefs rule check (docs/2214): only the two dead names are remapped, only when on, and each real name differs
// from the dead one only where the dead one is wrong.
static class EaNameRefsTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        string e = EaNameRefsCore.EiffelWooHooAsked, c = EaNameRefsCore.CookClassFutureAsked;
        Check(EaNameRefsCore.Pick(false, e) == e, "off: EA's effect name");
        Check(EaNameRefsCore.Pick(false, c) == c, "off: EA's sound name");
        Check(EaNameRefsCore.Pick(true, e) == EaNameRefsCore.EiffelWooHooReal, "on: Eiffel woohoo petals");
        Check(EaNameRefsCore.Pick(true, c) == EaNameRefsCore.CookClassReal, "on: cooking class sound without the space");
        Check(EaNameRefsCore.Pick(true, EaNameRefsCore.EiffelWooHooReal) == EaNameRefsCore.EiffelWooHooReal, "on: real name kept");
        Check(EaNameRefsCore.Pick(true, EaNameRefsCore.CookClassReal) == EaNameRefsCore.CookClassReal, "on: present-day sound kept");
        Check(EaNameRefsCore.Pick(true, "ep1EiffelTowerWooHo") == "ep1EiffelTowerWooHo", "on: other name unchanged");
        Check(EaNameRefsCore.Pick(true, null) == null, "on: null");
        Check(EaNameRefsCore.EiffelWooHooReal.StartsWith(e) && EaNameRefsCore.EiffelWooHooReal != e, "effect: real name extends EA's");
        Check(c.TrimEnd(' ') == EaNameRefsCore.CookClassReal && c != EaNameRefsCore.CookClassReal, "sound: only the trailing space differs");
        Console.WriteLine(sFail == 0 ? "eanamerefs self-check ok" : "eanamerefs self-check FAILED: " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}

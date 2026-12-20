using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of NullSimGuardCore (mods/ts3fixes/src/NullSimGuardCore.cs, docs/2235).
static class NullSimGuardTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static string J(List<string> l) { return l == null ? "<none>" : string.Join(",", l.ToArray()); }

    static IEnumerable<string> Lazy(params string[] xs) { foreach (string x in xs) yield return x; }

    static int Main()
    {
        Check(NullSimGuardCore.WithoutNulls<string>(null) == null, "null sequence left to EA");
        Check(NullSimGuardCore.WithoutNulls(new List<string>()) == null, "empty list unchanged");
        Check(NullSimGuardCore.WithoutNulls(new List<string> { "a", "b" }) == null, "no null: unchanged (EA's own list)");
        Check(J(NullSimGuardCore.WithoutNulls(new List<string> { null })) == "", "cleaned-up situation: { Owner = null } -> empty");
        Check(J(NullSimGuardCore.WithoutNulls(new List<string> { "a", null, "b" })) == "a,b", "middle null dropped, order kept");
        Check(J(NullSimGuardCore.WithoutNulls(new List<string> { null, "a", "b", null })) == "a,b", "leading and trailing null dropped");
        Check(J(NullSimGuardCore.WithoutNulls(Lazy("a", null, "c"))) == "a,c", "one-pass enumerable");
        Check(NullSimGuardCore.WithoutNulls(Lazy("a", "c")) == null, "one-pass enumerable without null unchanged");
        Console.WriteLine("nullsimguard: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}

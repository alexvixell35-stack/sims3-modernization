using System;
using Ts3Fixes;

// Offline self-check of RouteFailOwnerCore (routefailowner).
static class RouteFailOwnerTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        ulong owner = 0xE54500F500001234UL, key = ~owner;
        Check(RouteFailOwnerCore.Rewrite(key, true, true, owner) == owner, "complemented key: the owner's id");
        Check(RouteFailOwnerCore.Rewrite(owner, true, false, owner) == owner, "raw key names the object: untouched");
        Check(RouteFailOwnerCore.Rewrite(key, false, false, 0) == key, "ghost (neither form): untouched");
        Check(RouteFailOwnerCore.Rewrite(0, true, true, ~0UL) == 0, "no blocker: untouched");
        Check(RouteFailOwnerCore.Rewrite(key, true, true, owner ^ 1) == key, "an owner id that is not ~key: untouched");
        Console.WriteLine(sFails == 0 ? "routefailowner selftest ok" : "routefailowner selftest FAILED: " + sFails);
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

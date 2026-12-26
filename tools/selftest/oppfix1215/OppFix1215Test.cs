using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of OppFix1215Core (mods/ts3fixes/src/OppFix1215Core.cs, docs/2060). EA's own sharing as the mutant.
static class OppFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    class Item { public int Required; public int Collected; }

    static int Main()
    {
        List<Item> shared = new List<Item>();
        shared.Add(new Item());
        // mutant (EA): two opportunities hold the one list
        List<Item> a = shared, b = shared;
        a[0].Required = 3; b[0].Required = 5;
        Check(a[0].Required == 5, "mutant (EA): the second Sim overwrites the first one's required count");
        // fix: each gets its own list of copies
        shared[0].Required = 0;
        List<Item> a2 = OppFix1215Core.OwnList(shared, delegate(Item i) { Item c = new Item(); c.Required = i.Required; c.Collected = i.Collected; return c; });
        List<Item> b2 = OppFix1215Core.OwnList(shared, delegate(Item i) { Item c = new Item(); c.Required = i.Required; c.Collected = i.Collected; return c; });
        a2[0].Required = 3; b2[0].Required = 5; b2[0].Collected = 2;
        Check(a2[0].Required == 3 && b2[0].Required == 5 && a2[0].Collected == 0 && shared[0].Required == 0, "fix: separate counts and progress, the static data untouched");
        Check(OppFix1215Core.OwnList<Item>(null, null) == null, "no list: nothing to copy");
        Check(OppFix1215Core.OwnList(new List<Item>(), delegate(Item i) { return i; }).Count == 0, "empty list: empty copy");
        Console.WriteLine("oppfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}

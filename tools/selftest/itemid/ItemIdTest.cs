using System;
using System.Collections.Generic;
using Ts3Fixes;

static class ItemIdTest
{
    static int sFail, sRun;
    static void Eq(string got, string want, string what) { sRun++; if (got != want) { sFail++; Console.WriteLine("FAIL " + what + ": " + got + ", wanted " + want); } }

    static string Cmp(ulong[] now, params string[] cls)
    {
        int kept, fresh;
        ItemIdCore.Compare(new List<ulong>(new ulong[] { 1, 2, 3 }), new List<string>(new string[] { "T", "T", "F" }), new List<ulong>(now), new List<string>(cls), out kept, out fresh);
        return kept + "/" + fresh;
    }

    static int Main()
    {
        Eq(Cmp(new ulong[] { 3, 1, 2 }, "F", "T", "T"), "3/0", "same ids, other order");
        Eq(Cmp(new ulong[] { 7, 8, 9 }, "T", "T", "F"), "0/3", "new ids");
        Eq(Cmp(new ulong[] { 1, 2, 3 }, "T", "T", "X"), "2/0", "id handed to another class");
        Eq(Cmp(new ulong[] { 1, 9 }, "T", "X"), "1/0", "a class that was not put");
        Eq(ItemIdCore.Verdict(5, 5, 0, 3, true), "ids stable", "stable");
        Eq(ItemIdCore.Verdict(5, 0, 5, 3, true), "ids changed", "changed");
        Eq(ItemIdCore.Verdict(5, 2, 3, 3, true), "ids changed", "some changed");
        Eq(ItemIdCore.Verdict(5, 2, 2, 3, true), "no answer (items gone)", "one gone");
        Eq(ItemIdCore.Verdict(5, 5, 0, 2, true), "no answer (control ids changed)", "control");
        Eq(ItemIdCore.Verdict(5, 5, 0, 3, false), "no answer (world was not loaded again)", "no load");
        Eq(ItemIdCore.Verdict(2, 2, 0, 3, true), "no answer (no list)", "short list");
        Console.WriteLine("itemid: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}

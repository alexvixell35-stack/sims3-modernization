using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of ErrTextCore (docs/12111).
static class ErrTextTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        Dictionary<string, int> seen = new Dictionary<string, int>();
        Check(ErrTextCore.First(seen, "a", "X at F"), "first of a kind is written");
        Check(!ErrTextCore.First(seen, "a", "X at F"), "the same kind is not written again");
        Check(ErrTextCore.First(seen, "a", "X at G"), "another frame is another kind");
        Check(ErrTextCore.First(seen, "b", "X at F"), "another switch has its own kinds");
        int a = 2;
        for (int i = 0; i < 20; i++) if (ErrTextCore.First(seen, "a", "Y" + i)) a++;
        Check(a == ErrTextCore.kPerSwitch, "limit per switch: " + a);
        int all = a + 1;
        for (int i = 0; i < 500; i++) if (ErrTextCore.First(seen, "s" + i, "X")) all++;
        Check(all == ErrTextCore.kAll, "limit in all: " + all);
        int size = seen.Count;
        for (int i = 0; i < 500; i++) ErrTextCore.First(seen, "t" + i, "X");
        Check(seen.Count == size, "a refused kind is not stored");
        Check(ErrTextCore.Line("a", "X at F", null) == "a: error (counted, once per kind): X at F", "line without a message");
        Check(ErrTextCore.Line("a", "X at F", "m\r\nn") == "a: error (counted, once per kind): X at F: m  n", "one line only");
        if (sFails > 0) { Console.WriteLine("errtext: " + sFails + " failed"); Environment.Exit(1); }
        Console.WriteLine("errtext: all checks passed");
    }
}

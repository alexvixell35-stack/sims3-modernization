using System;
using System.Collections.Generic;
using Ts3Fixes;

// lockeyremap rule check (docs/2202): table shape, and Pick swaps only a listed, missing key whose sibling has text.
static class LocKeyRemapTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        string[,] p = LocKeyRemapCore.kPairs;
        Dictionary<string, string> m = LocKeyRemapCore.Map();
        Check(p.GetLength(0) == 11, "eleven pairs");
        Check(m.Count == p.GetLength(0), "no asked key listed twice");
        for (int i = 0; i < p.GetLength(0); i++)
        {
            string a = p[i, 0], b = p[i, 1];
            Check(a != b, "pair " + i + " maps to itself");
            Check(!m.ContainsKey(b), "pair " + i + " target is itself an asked key (chain)");
            Check(a.IndexOf(':') > 0 && b.IndexOf(':') > 0, "pair " + i + " keys have a Path:Name form");
            Check(a.Substring(a.LastIndexOf(':')) == b.Substring(b.LastIndexOf(':')), "pair " + i + " keeps the entry name (same message, other path)");
        }

        string asked = p[0, 0], sib = p[0, 1];
        HashSet<string> table = new HashSet<string>();
        LocKeyRemapCore.Has has = delegate (string k) { return table.Contains(k); };
        table.Add(sib);
        Check(LocKeyRemapCore.Pick(false, asked, has) == asked, "off: EA's key");
        Check(LocKeyRemapCore.Pick(true, asked, has) == sib, "on, asked key missing, sibling there: sibling");
        Check(LocKeyRemapCore.Pick(true, "Gameplay/Not/Listed:Key", has) == "Gameplay/Not/Listed:Key", "on, key not listed: unchanged");
        Check(LocKeyRemapCore.Pick(true, null, has) == null, "on, null key: null");
        table.Add(asked);
        Check(LocKeyRemapCore.Pick(true, asked, has) == asked, "on, asked key has text (strings mod): kept");
        table.Clear();
        Check(LocKeyRemapCore.Pick(true, asked, has) == asked, "on, neither has text: EA's key");

        Console.WriteLine(sFail == 0 ? "lockeyremap self-check ok (" + p.GetLength(0) + " pairs)" : "lockeyremap self-check FAILED: " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}

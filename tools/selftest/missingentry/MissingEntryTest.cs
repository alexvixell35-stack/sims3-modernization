using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of MissingEntryCore (docs/929): the fvstandpick pad reaches every item once and EA's draw never reaches
// item 0; the telescope pad keeps every roll's index in range and leaves full tables alone; the guards act only when on
// and missing; the empty-list exception shapes (produced for real here) match their kinds.
static class MissingEntryTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        for (int n = 1; n <= 30; n++)
        {
            int[] p = MissingEntryCore.FvHits(n, true), e = MissingEntryCore.FvHits(n, false);
            bool each = true;
            for (int i = 0; i < n; i++) if (p[i] != 1) each = false;
            Check(each && p[n] == 0, "fvstandpick n=" + n + ": padded draws buy every item exactly once, none out of range");
            Check(e[0] == 0 && e[n] == 0, "fvstandpick n=" + n + ": EA never buys item 0");
        }
        int[] one = MissingEntryCore.FvHits(1, false);
        Check(one[0] == 0, "EA: a one-item stand never sells");
        Check(MissingEntryCore.FvPad(true, 3) && !MissingEntryCore.FvPad(false, 3) && !MissingEntryCore.FvPad(true, 0), "pad only on, only with items");

        Check(MissingEntryCore.PadChances(new int[] { 25, 25, 25, 25 }, 4) == null, "EA's shipped 25/25/25/25 left alone");
        Check(MissingEntryCore.PadChances(new int[] { 40, 40, 40, 40 }, 4) == null, "a table over 100 left alone (EA's loop always returns)");
        foreach (int[] t in new int[][] { new int[] { 20, 20, 20, 20 }, new int[] { 0, 0, 0, 0 }, new int[] { 50, 49, 0, 0 }, new int[] { 30, 30 }, new int[0], null })
        {
            int[] p = MissingEntryCore.PadChances(t, 4);
            bool ok = p != null && p.Length == 4;
            int sum = 0;
            if (ok) foreach (int v in p) sum += v;
            for (int r = 0; r < 100 && ok; r++) { int i = MissingEntryCore.EaReaction(p, 4, r); if (i < 0 || i > 3) ok = false; }
            for (int k = 0; ok && t != null && k < t.Length && k < 3; k++) if (p[k] != t[k]) ok = false;  // first three unchanged
            Check(ok && sum == 100, "telescope pad of " + (t == null ? "null" : string.Join(",", Array.ConvertAll(t, x => x.ToString()))) + ": every roll gives an index 0..3, earlier chances kept");
        }
        Check(MissingEntryCore.EaReaction(new int[] { 20, 20, 20, 20 }, 4, 95) == 20, "EA (control): a roll past the sum returns the chance value 20 as index");

        Check(MissingEntryCore.Guard(true, true) && !MissingEntryCore.Guard(false, true) && !MissingEntryCore.Guard(true, false), "guard: on and missing only");

        string type = null, msg = null;
        try { List<int> none = new List<int>(); int x = none[0]; Console.WriteLine(x); }
        catch (Exception ex) { type = ex.GetType().Name; msg = ex.Message; }
        Check(MissingEntryCore.Matches(MissingEntryCore.kListIndexZero, type, msg), "list[0] on an empty List is the kListIndexZero shape");
        Check(!MissingEntryCore.Matches(MissingEntryCore.kListIndexZero, "NullReferenceException", ""), "other exceptions do not match kListIndexZero");
        Check(MissingEntryCore.Matches(EmptyPick2Core.kEmpty, "ArgumentException", EmptyPick2Core.kEmptyMessage), "RandomUtil's empty pick passes through to EmptyPick2Core");
        Check(!MissingEntryCore.Matches(EmptyPick2Core.kEmpty, "ArgumentException", "other"), "other ArgumentExceptions do not match");

        Console.WriteLine("missingentry: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}

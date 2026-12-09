using System;
using Ts3Fixes;

// Offline self-check of TendSkipCore (docs/891).
static class TendSkipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // scope: hh gated by the base switch
        Check(TendSkipCore.Decide(false, false, false) == TendSkipCore.kWould, "both off: would");
        Check(TendSkipCore.Decide(false, true, true) == TendSkipCore.kWould, "hh alone does nothing: would");
        Check(TendSkipCore.Decide(true, false, false) == TendSkipCore.kGo, "base on: NPC goes");
        Check(TendSkipCore.Decide(true, false, true) == TendSkipCore.kExempt, "base on, hh off: household exempt");
        Check(TendSkipCore.Decide(true, true, true) == TendSkipCore.kGo, "both on: household goes");

        TendSkipCore m = new TendSkipCore();
        Check(!m.Skip(1, 7, 9), "nothing remembered: no skip");
        Check(!m.Failed(0, 7, 9) && !m.Failed(1, 0, 9) && !m.Failed(1, 7, 0) && m.Count == 0, "no ids: not stored");
        Check(m.Failed(1, 7, 9) && m.Count == 1, "failure stored");
        Check(m.Skip(1, 7, 9), "same run, same plant: skipped");
        Check(m.Skip(1, 7, 9), "a third chore on it: skipped again");
        Check(!m.Skip(1, 7, 10), "same run, another plant: planned");
        Check(!m.Skip(2, 7, 9), "another Sim: planned");
        Check(!m.Skip(1, 8, 9) && m.Count == 0, "another run: planned, record dropped");
        m.Failed(1, 7, 9);
        m.Reached(1, 7, 10);
        Check(m.Skip(1, 7, 9), "reaching another plant keeps the record");
        m.Reached(1, 7, 9);
        Check(!m.Skip(1, 7, 9) && m.Count == 0, "reached (our rules rescued it): forgotten");
        m.Failed(1, 7, 9);
        m.Failed(1, 7, 11);
        Check(!m.Skip(1, 7, 9) && m.Skip(1, 7, 11) && m.Count == 1, "one record per Sim: the latest failure");

        TendSkipCore b = new TendSkipCore();
        for (ulong s = 1; s <= TendSkipCore.kMaxRecs + 5; s++) b.Failed(s, 3, 4);
        Check(b.Count <= TendSkipCore.kMaxRecs, "bounded table");

        if (sFails > 0) { Console.WriteLine("tendskip selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("tendskip selftest: ok");
    }
}

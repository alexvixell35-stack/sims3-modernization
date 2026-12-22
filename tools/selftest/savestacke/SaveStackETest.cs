using System;
using System.Collections.Generic;
using Ts3Fixes;

// Group E (docs/1016 section 20): model of CpExitWait / BkRoute / OjsRhHook.WaitHook over the real cores and SaveHold.
// Compile with -define:MUT1..MUT5 to break one rule: the run must then report FAILED (run.ts checks every mutant dies).
static class T
{
    static int fails;
    static void Ok(bool c, string w) { if (!c) { fails++; Console.WriteLine("FAIL " + w); } }

    // ---- CpExitWait: the CpExit stays in the table by id, the sleeping frame keeps the id ----
    sealed class CpExit { public int Pending; public long Burst; }
    static readonly Dictionary<ulong, CpExit> sExit = new Dictionary<ulong, CpExit>();
    static CpExit Of(ulong id) { CpExit x; if (!sExit.TryGetValue(id, out x)) { x = new CpExit(); sExit[id] = x; } return x; }
    static bool Released(ulong id, long start, long now)
    {
        CpExit x = Of(id);
        if (CrowdPortCore.Burst(x.Pending, 2)) x.Burst = now;
        return CrowdPortCore.Released(x.Burst, start);
    }
    static int Leave(ulong id)
    {
        CpExit x = Of(id); x.Pending--;
#if !MUT1
        if (x.Pending <= 0) sExit.Remove(id);
#endif
        return x.Pending;
    }
    // sleeps = number of Sleep calls before the loop ends by time; clear = the table is wiped in the middle (a load)
    static int Wait(ulong id, int sleeps, bool crowd, bool clear, bool throwIn, out bool burst)
    {
        burst = false; int more = 0;
        Of(id).Pending++;
        try
        {
            for (int n = 0; n < sleeps; n++)
            {
                if (crowd && n == 1) Of(id).Pending++;  // a second Sim waits too
                if (clear && n == 1) sExit.Clear();
                if (Released(id, 1, 10 + n)) { burst = true; break; }
                if (throwIn && n == 2) throw new InvalidOperationException();
            }
        }
        finally { more = Leave(id); }
        return more;
    }

    // ---- BkRoute: BkCase in SaveHold, walk args and the rest in non-sleeping helpers ----
    sealed class BkCase { public int Part; public bool InUse; }
    static long BkT(BkCase k) { return SaveHold.Put(k); }
    static bool BkWalked(long t)
    {
        BkCase k = SaveHold.Get<BkCase>(t);
        if (k == null) return false;
        return BunkMakeBedCore.Take(k.Part >= 0, k.InUse);
    }
    static bool BkRoute(long t, bool clearDuringWalk, bool walkThrows)
    {
        if (SaveHold.Get<BkCase>(t) == null) return false;
        if (walkThrows) throw new InvalidOperationException();
        if (clearDuringWalk) SaveHold.Clear();
        return BkWalked(t);
    }
    static bool BkHook(BkCase k, bool clearDuringWalk, bool walkThrows)
    {
        long t = k == null ? 0 : BkT(k);
        if (t == 0) return true;  // EA's Route
#if MUT2
        return BkRoute(t, clearDuringWalk, walkThrows);
#else
        try { return BkRoute(t, clearDuringWalk, walkThrows); } finally { SaveHold.Drop(t); }
#endif
    }

    // ---- OjsRhHook.WaitHook: record in SaveHold; a lost record falls back to the game's wait ----
    sealed class Rh { public int Decision; public long Start; }
    static int Dec(long t) { Rh w = SaveHold.Get<Rh>(t); return w == null ? -1 : w.Decision; }
    static int Steps(long t, bool clear)
    {
        int dec = Dec(t);
        if (dec < 0) return 2;     // kGotTurn
        if (dec == 1) return 0;    // kShared
        if (clear) SaveHold.Clear();  // a load during the sleep
#if MUT3
        return SaveHold.Get<Rh>(t).Start > 0 ? 2 : 2;  // dereferences a lost record
#else
        return Dec(t) == 4 ? 3 : 2;
#endif
    }

    static int Main()
    {
        bool b; int more;
        more = Wait(7, 3, false, false, false, out b);
        Ok(!b && more == 0 && sExit.Count == 0, "alone, no burst: Pending back to 0, entry removed");
        more = Wait(7, 3, true, false, false, out b);
        Ok(b && more == 1 && sExit.Count == 1, "crowd: burst, one more Sim still waiting (entry stays)");
        sExit.Clear();
        more = Wait(8, 4, false, true, false, out b);
        Ok(!b && sExit.Count == 0, "table wiped during the wait: no throw, no stray entry after the leave");
        try { Wait(9, 5, false, false, true, out b); Ok(false, "throw must propagate"); } catch (InvalidOperationException) { }
        Ok(!sExit.ContainsKey(9), "exception path leaves the table clean");

        Ok(BkHook(new BkCase { Part = 1 }, false, false) && SaveHold.Count == 0, "bk: part free -> true, token dropped");
        Ok(!BkHook(new BkCase { Part = 1, InUse = true }, false, false) && SaveHold.Count == 0, "bk: part taken -> false, token dropped");
        Ok(!BkHook(new BkCase { Part = 1 }, true, false) && SaveHold.Count == 0, "bk: token lost during the walk -> false, no throw");
        try { BkHook(new BkCase { Part = 1 }, false, true); Ok(false, "bk throw"); } catch (InvalidOperationException) { }
        Ok(SaveHold.Count == 0, "bk: throw path drops the token");
        Ok(BkHook(null, false, false), "bk: no case -> EA's Route");

        long t = SaveHold.Put(new Rh { Decision = 1 });
        Ok(Steps(t, false) == 0, "ojs: decision go -> shared");
        long u = SaveHold.Put(new Rh { Decision = 4 });
        Ok(Steps(u, false) == 3, "ojs: keep -> our wait");
        long v = SaveHold.Put(new Rh { Decision = 4, Start = 5 });
        Ok(Steps(v, true) == 2, "ojs: record lost while asleep -> game's wait, no throw");
        Ok(Steps(12345, false) == 2, "ojs: unknown token -> game's wait");
        SaveHold.Clear();
        Console.WriteLine(fails == 0 ? "savestacke OK" : "savestacke FAILED " + fails);
        return fails == 0 ? 0 : 1;
    }
}

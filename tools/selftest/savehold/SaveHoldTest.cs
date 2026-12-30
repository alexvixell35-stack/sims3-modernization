using System;
using Ts3Fixes;

// Group C pattern (docs/1016 §20): Put -> token in the frame -> try { sleeping call } catch/finally { Get, Drop }.
// Mirrors FwBegin/FwEnd, PenStep and CtAfterHeld: a missing token falls back and never throws.
static class T
{
    sealed class Rec { public int N; }
    static int fails;
    static void Ok(bool c, string w) { if (!c) { fails++; Console.WriteLine("FAIL " + w); } }

    static long Begin(Rec r) { return SaveHold.Put(r); }
    static int End(long t) { Rec r = SaveHold.Get<Rec>(t); SaveHold.Drop(t); return r == null ? -1 : r.N; }
    static int Run(Rec r, Func<int> sleepingCall, bool clearDuring)
    {
        long t = Begin(r);
        try { sleepingCall(); if (clearDuring) SaveHold.Clear(); }
        catch { SaveHold.Drop(t); throw; }
        return End(t);
    }


    // ---- Pen pick-up hooks (PenWait.cs PenPickHook/PenWkPickHook): mirror of PenPickBegin/PenStep/Hook with the real PenWaitCore and SaveHold.
    // Game objects are replaced by flags; what is checked is the control flow: wait, EA's end, owner gone, token lost -> rebuilt from the interaction.
    sealed class PCtx { public Func<bool> Held, Owner; public int Passes; }
    static int begins, sleeps;
    static long PBegin(bool alive, Func<bool> held, Func<bool> owner)
    {
        begins++;
        if (!alive) return 0;  // PenPickBegin: no actor or pen
        return SaveHold.Put(new PCtx { Held = held, Owner = owner });
    }
    static int PStep(long t, ref long missing, long grace, long now)
    {
        PCtx c = SaveHold.Get<PCtx>(t);
        if (c == null) return -1;
        int v;
        try { v = PenWaitCore.Step(c.Held(), c.Owner(), now, grace, ref missing); } catch (Exception) { v = PenWaitCore.kWait; }
        if (v == PenWaitCore.kDone) return 1;
        if (v == PenWaitCore.kOwnerGone) return 2;
        c.Passes++;
        return 0;
    }
    // the hook body; onSleep runs where Simulator.Sleep(1) would (a save/load can happen there); returns the last step result
    static int PHook(bool alive, Func<bool> held, Func<bool> owner, long grace, Action<long> onSleep, out int rebuilt)
    {
        rebuilt = 0;
        long t = PBegin(alive, held, owner), missing = -1, now = 0;
        if (t == 0) return -2;
        int r = 0;
        try
        {
            for (;;)
            {
                r = PStep(t, ref missing, grace, now);
                if (r == -1) { rebuilt++; t = PBegin(alive, held, owner); if (t == 0) return -2; continue; }
                if (r != 0) break;
                sleeps++; now += 10; onSleep(t);
            }
        }
        finally { SaveHold.Drop(t); }
        return r;
    }

    static void PenTests()
    {
        int rb;
        int n = 0;
        bool held = true;
        // EA's end: held clears after 3 sleeps
        Ok(PHook(true, () => held, () => true, 100, t => { if (++n == 3) held = false; }, out rb) == 1 && rb == 0 && SaveHold.Count == 0, "pen: held clears -> EA's end, token dropped");
        // owner gone past the grace
        held = true;
        Ok(PHook(true, () => held, () => false, 30, t => { }, out rb) == 2 && SaveHold.Count == 0, "pen: owner gone past grace -> 2, token dropped");
        // token lost to a load during a sleep: rebuilt from the interaction, loop goes on, ends normally
        held = true; n = 0;
        Ok(PHook(true, () => held, () => true, 100, t => { if (++n == 2) SaveHold.Clear(); if (n == 4) held = false; }, out rb) == 1 && rb == 1 && SaveHold.Count == 0, "pen: lost token rebuilt once, loop ends, nothing left");
        // delegate throws: waits as EA does (no end, no exception out)
        n = 0;
        int rr = PHook(true, () => { if (++n < 3) throw new InvalidOperationException(); return false; }, () => true, 100, t => { }, out rb);
        Ok(rr == 1 && SaveHold.Count == 0, "pen: a throwing delegate counts as wait, then ends");
        // exception out of the sleep drops the token
        bool threw = false;
        try { PHook(true, () => true, () => true, 100, t => { throw new InvalidOperationException(); }, out rb); } catch (InvalidOperationException) { threw = true; }
        Ok(threw && SaveHold.Count == 0, "pen: exception out of the sleep releases the token");
        // no actor/pen: EA's body is not wanted, hook returns at once with no token
        Ok(PHook(false, () => true, () => true, 100, t => { }, out rb) == -2 && SaveHold.Count == 0, "pen: no actor or pen -> no token, no loop");
        // two toddlers on one hook, interleaved loss of only one token
        long a = PBegin(true, () => true, () => true), b = PBegin(true, () => true, () => true);
        long m1 = -1, m2 = -1;
        SaveHold.Drop(a);
        Ok(PStep(a, ref m1, 100, 0) == -1 && PStep(b, ref m2, 100, 0) == 0, "pen: one lost token does not touch the other Sim's");
        SaveHold.Drop(b);
    }

    // ---- MvfApplyKick (MoveFix.cs): the token is read in a helper, the sleeping hand-over runs with only the Sim list on the frame.
    sealed class KCtx { public bool KickOut = true, NpcLot, AutoMove; public int[] Actors = new int[] { 1, 2 }; }
    static int kicked; static bool kickBin;
    static int[] KPrep(KCtx c, out bool toBin)
    {
        toBin = false;
        if (!c.KickOut || c.NpcLot || c.Actors.Length == 0) return null;
        toBin = !c.AutoMove; return c.Actors;
    }
    static int[] KFromToken(long h, out bool toBin) { toBin = false; KCtx k = SaveHold.Get<KCtx>(h); return k != null ? KPrep(k, out toBin) : null; }
    static void KApply(long h, Action<int[]> handOver)
    {
        int[] actors = null; bool toBin = false;
        try { actors = KFromToken(h, out toBin); }
        catch (InvalidOperationException) { throw; }
        catch (Exception) { actors = null; }
        finally { SaveHold.Drop(h); }
        if (actors == null) return;
        kicked++; kickBin = toBin; handOver(actors);
    }
    static void KickTests()
    {
        kicked = 0;
        KApply(SaveHold.Put(new KCtx()), a => { });
        Ok(kicked == 1 && kickBin && SaveHold.Count == 0, "kick: hand-over called once, toBin = !AutoMove, token dropped before it");
        long h = SaveHold.Put(new KCtx { AutoMove = true });
        KApply(h, a => { Ok(SaveHold.Get<KCtx>(h) == null, "kick: token already gone while EA's hand-over runs"); });
        Ok(kicked == 2 && !kickBin, "kick: AutoMove -> not to the bin");
        KApply(SaveHold.Put(new KCtx { NpcLot = true }), a => { kicked += 100; });
        KApply(SaveHold.Put(new KCtx { KickOut = false }), a => { kicked += 100; });
        long lost = SaveHold.Put(new KCtx()); SaveHold.Clear();
        KApply(lost, a => { kicked += 100; });
        Ok(kicked == 2 && SaveHold.Count == 0, "kick: NpcLot, KickOut off and a lost token all skip the hand-over");
    }

    // Past the warn count nothing held is lost (a lost record would leave a stand-in work location in place); one log line per doubling.
    static void LimitTests()
    {
        int lines = 0; string last = null;
        SaveHold.Log = s => { lines++; last = s; throw new InvalidOperationException(); };
        int n = SaveHold.kWarn * 2 + 10, lost = 0;
        long[] t = new long[n];
        for (int i = 0; i < n; i++) t[i] = SaveHold.Put(new Rec { N = i });
        for (int i = 0; i < n; i++) { Rec r = SaveHold.Get<Rec>(t[i]); if (r == null || r.N != i) lost++; }
        Ok(lost == 0 && SaveHold.Count == n, "limit: no held record is dropped (lost " + lost + ")");
        Ok(lines == 2 && last.Contains((SaveHold.kWarn * 2).ToString()), "limit: logged at the limit and at its double, a throwing log does no harm (" + lines + ")");
        Ok(SaveHold.All<Rec>().Count == n && SaveHold.All<string>().Count == 0, "All gives every held record of one type");
        for (int i = 0; i < n; i++) SaveHold.Drop(t[i]);
        Ok(SaveHold.Count == 0, "limit: every record can be dropped");
        SaveHold.Log = null;
    }

    static int Main()
    {
        PenTests(); KickTests(); LimitTests();
        Ok(SaveHold.Put(null) == 0 && SaveHold.Get<Rec>(0) == null, "null record gives token 0, Get(0) null");
        Ok(Run(new Rec { N = 7 }, () => 0, false) == 7 && SaveHold.Count == 0, "normal path returns the record and drops the token");
        Ok(Run(new Rec { N = 7 }, () => 0, true) == -1 && SaveHold.Count == 0, "token lost to a load: Get answers null, no throw, nothing left");
        // nested calls on one hook
        int inner = 0;
        int outer = Run(new Rec { N = 1 }, () => { inner = Run(new Rec { N = 2 }, () => 0, false); return 0; }, false);
        Ok(outer == 1 && inner == 2 && SaveHold.Count == 0, "nested calls keep their own records");
        // two Sims on one hook, interleaved
        long a = Begin(new Rec { N = 10 }), b = Begin(new Rec { N = 20 });
        Ok(a != b && End(b) == 20 && End(a) == 10 && SaveHold.Count == 0, "two Sims on one hook do not collide");
        // exception path
        bool threw = false;
        try { Run(new Rec { N = 3 }, () => { throw new InvalidOperationException(); }, false); } catch (InvalidOperationException) { threw = true; }
        Ok(threw && SaveHold.Count == 0, "exception path rethrows and releases the token");
        // a stale token after Clear never names a new record
        long old = Begin(new Rec { N = 1 }); SaveHold.Clear(); long fresh = Begin(new Rec { N = 2 });
        Ok(SaveHold.Get<Rec>(old) == null && old != fresh && End(fresh) == 2, "old token does not name a new record");
        Ok(SaveHold.Get<string>(Begin(new Rec())) == null, "wrong type gives null");
        SaveHold.Clear();
        Console.WriteLine(fails == 0 ? "savehold OK" : "savehold FAILED " + fails);
        return fails == 0 ? 0 : 1;
    }
}

using System;
using Ts3Fixes;

// docs/412 §2 symptom classes on a model world, run through SaveBarrierCore.Run (the same order the game side uses).
//   yield:     background clouding work ran in a yield of our own save steps (§53 S7, §205): a re-cloud slice started and the
//              writer met a half-dropped lot
//   sidecar:   a row taken at another moment than the write (§212, b2 1208, §207): the defer row named fewer objects than saved
//   half:      a lot half-done at the write (§53 S3, §91 / §202): a pending check, or a spawn made by the drain left unsettled
// Each class is also run in the old order (steps one by one, no freeze, snapshot where the old hooks took it) and must break there.
static class SaveBarrierTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    class World
    {
        public bool Frozen, SliceInFlight, BackgroundWants = true;
        public int Deferred = 1, DeferredObjects = 38, LotObjects = 7, Checks = 1, SpawnsLeft = 1, EndlessSpawner;
        public int RowObjects = -1, WrittenObjects = -1, HalfAtWrite, ChecksAtWrite = -1, Rollbacks, Thaws;
        // a yield of our own steps: unfrozen background re-cloud starts a slice (the old §53 S7 / §205 path)
        public void Yield() { if (!Frozen && BackgroundWants) { SliceInFlight = true; BackgroundWants = false; } }
        public bool Pass()
        {
            int work = 0;
            if (SliceInFlight) { SliceInFlight = false; work++; }                                     // a. finish in-flight
            if (Deferred > 0) { LotObjects += DeferredObjects; Deferred = 0; work++; }               // b. page-in per policy
            if (Checks > 0)                                                                         // c. drain checks (yields)
            {
                Yield();
                Checks = 0; work++;
                if (SpawnsLeft > 0) { SpawnsLeft--; LotObjects++; Checks++; }                        // a kept spawn made by the drain
                if (EndlessSpawner > 0) { LotObjects++; Checks++; }
            }
            return work > 0;
        }
        public void Snapshot() { RowObjects = LotObjects; }
        public uint Write(uint r) { WrittenObjects = LotObjects; HalfAtWrite = SliceInFlight ? 1 : 0; ChecksAtWrite = Checks; return r; }
        public bool Clean() { return HalfAtWrite == 0 && ChecksAtWrite == 0 && RowObjects == WrittenObjects; }
    }

    static World Barrier(World w, uint result, bool travel, out int passes, out bool settled)
    {
        bool logged = false;
        SaveBarrierCore.Run(travel, delegate { w.Frozen = true; }, w.Pass, delegate { logged = true; }, w.Snapshot,
            delegate { return w.Write(result); }, delegate { w.Rollbacks++; }, delegate { w.Frozen = false; w.Thaws++; }, out passes, out settled);
        Check(logged == !settled, "not-settled hook runs exactly when the cap is hit");
        return w;
    }

    // the pre-barrier hooks: CslSaveStep page-in, stage taken early (the 1208w order), one flush pass with yields, no freeze
    static World OldOrder(World w, bool stageEarly, uint result)
    {
        if (stageEarly) w.Snapshot();
        if (w.Deferred > 0) { w.LotObjects += w.DeferredObjects; w.Deferred = 0; }
        w.Yield();   // our G2 page-in check passes yield with nothing frozen
        if (w.Checks > 0) { w.Checks = 0; if (w.SpawnsLeft > 0) { w.SpawnsLeft--; w.LotObjects++; w.Checks++; } }
        if (!stageEarly) w.Snapshot();
        w.Write(result);
        return w;
    }

    static void Main()
    {
        int passes; bool settled;

        // policy (3.3)
        Check(SaveBarrierCore.PageIn(false, true, false, false, false), "deferred lot pages in (manifest mode)");
        Check(SaveBarrierCore.PageIn(false, false, false, true, true), "changed re-clouded lot pages in (manifest mode)");
        Check(!SaveBarrierCore.PageIn(false, false, true, false, false), "born lot stays out (manifest mode)");
        Check(!SaveBarrierCore.PageIn(false, false, false, true, false), "unchanged re-clouded lot stays out (manifest mode)");
        Check(SaveBarrierCore.PageIn(true, false, true, false, false), "born lot pages in (complete mode)");
        Check(SaveBarrierCore.PageIn(true, false, false, true, false), "re-clouded lot pages in (complete mode)");
        Check(!SaveBarrierCore.PageIn(true, false, false, false, false), "a loaded lot is not paged again");
        Check(SaveBarrierCore.Commit(0) && !SaveBarrierCore.Commit(1) && !SaveBarrierCore.Commit(0x8000FFFF), "commit on r == 0 only");
        Check(SaveBarrierCore.ThawAfterWrite(false) && !SaveBarrierCore.ThawAfterWrite(true), "travel stays frozen");

        // fixpoint and cap
        int calls = 0;
        Check(SaveBarrierCore.Settle(delegate { calls++; return false; }, out settled) == 1 && settled && calls == 1, "nothing to do: one pass");
        calls = 0;
        Check(SaveBarrierCore.Settle(delegate { return ++calls < 3; }, out settled) == 3 && settled, "settles on the first idle pass");
        calls = 0;
        Check(SaveBarrierCore.Settle(delegate { calls++; return true; }, out settled) == SaveBarrierCore.kMaxPasses && !settled && calls == SaveBarrierCore.kMaxPasses, "cap: 4 passes, not settled");

        // class yield: old order starts a slice in our own yield, the barrier does not
        Check(!OldOrder(new World(), false, 0).Clean(), "old order: yield class breaks (half-dropped lot at the write)");
        World y = Barrier(new World(), 0, false, out passes, out settled);
        Check(y.HalfAtWrite == 0 && y.Clean(), "barrier: no slice in flight at the write");

        // class sidecar: old 1208w order staged before the page-in; the barrier's row equals the write
        World s0 = OldOrder(new World { BackgroundWants = false }, true, 0);
        Check(s0.RowObjects != s0.WrittenObjects, "old order: sidecar class breaks (row 7, written 46)");
        World s = Barrier(new World { BackgroundWants = false }, 0, false, out passes, out settled);
        Check(s.RowObjects == s.WrittenObjects && s.WrittenObjects == 46, "barrier: row equals the write");

        // class half: a spawn made by the drain leaves a pending check in the old single pass; the barrier runs it again
        World h0 = OldOrder(new World { BackgroundWants = false }, false, 0);
        Check(h0.ChecksAtWrite > 0, "old order: half class breaks (check pending at the write)");
        World h = Barrier(new World { BackgroundWants = false }, 0, false, out passes, out settled);
        Check(h.ChecksAtWrite == 0 && settled && passes == 3, "barrier: spawn settled in a second drain, idle third pass");

        // cap with an endless spawner: never blocks, the row still matches the write (snapshot after the last pass)
        World e = Barrier(new World { BackgroundWants = false, EndlessSpawner = 1 }, 0, false, out passes, out settled);
        Check(!settled && passes == SaveBarrierCore.kMaxPasses && e.WrittenObjects >= 0 && e.RowObjects == e.WrittenObjects, "cap: write goes ahead, row matches");

        // commit and thaw
        World f = Barrier(new World(), 1, false, out passes, out settled);
        Check(f.Rollbacks == 1 && f.Thaws == 1 && !f.Frozen, "failed write: snapshot rolled back, thawed");
        World ok = Barrier(new World(), 0, false, out passes, out settled);
        Check(ok.Rollbacks == 0 && ok.Thaws == 1, "good write: kept, thawed");
        World t = Barrier(new World(), 0, true, out passes, out settled);
        Check(t.Thaws == 0 && t.Frozen, "travel: stays frozen after the write");
        World thrown = new World(); bool threw = false; int rb = 0, th = 0;
        try { SaveBarrierCore.Run(false, delegate { }, thrown.Pass, delegate { }, thrown.Snapshot, delegate { throw new InvalidOperationException(); }, delegate { rb++; }, delegate { th++; }, out passes, out settled); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && rb == 1 && th == 1, "write threw: rolled back and thawed");

        for (int at = 0; at < 4; at++)   // a throw in freeze (half done), settle, not-settled or snapshot: nothing written, rolled back, thawed
        {
            int half = 0, writes = 0, back = 0, thaws = 0; bool passed = false;
            SaveBarrierCore.Act boom = delegate { throw new InvalidOperationException(); };
            try
            {
                SaveBarrierCore.Run(false, at == 0 ? delegate { half = 1; boom(); } : (SaveBarrierCore.Act)delegate { half = 1; },
                    delegate { if (at == 1) boom(); return at == 2; }, at == 2 ? boom : delegate { }, at == 3 ? boom : delegate { },
                    delegate { writes++; return 0u; }, delegate { back++; }, delegate { half = 0; thaws++; }, out passes, out settled);
            }
            catch (InvalidOperationException) { passed = true; }
            Check(passed && writes == 0 && back == 1 && thaws == 1 && half == 0, "throw at step " + at + ": rolled back and thawed, nothing written");
        }

        // one save at a time
        int t0 = int.MaxValue - 20000;   // TickCount wraps inside the test
        Check(!SaveGate.Busy(0) && !SaveGate.Busy(t0), "gate: free at the start");
        int a = SaveGate.Enter(t0);
        Check(SaveGate.Busy(unchecked(t0 + 60000)) && !SaveGate.Busy(unchecked(t0 + 60001)), "gate: busy for 60 s without a sign of life");
        SaveGate.Alive(unchecked(t0 + 50000));
        Check(SaveGate.Busy(unchecked(t0 + 110000)), "gate: a sign of life extends it");
        Check(SaveGate.Wait(unchecked(t0 + 79999), unchecked(t0 + 50000)) && !SaveGate.Wait(unchecked(t0 + 80000), unchecked(t0 + 50000)), "gate: travel waits 30 s at most");
        int b = SaveGate.Enter(unchecked(t0 + 80000));   // the travel save goes ahead
        SaveGate.Leave(a);
        Check(a != b && SaveGate.Busy(unchecked(t0 + 80000)), "gate: the older save does not free the newer one's gate");
        SaveGate.Leave(b);
        Check(!SaveGate.Busy(unchecked(t0 + 80000)) && !SaveGate.Wait(unchecked(t0 + 80000), unchecked(t0 + 80000)), "gate: left, nobody waits");
        // a travel save went ahead over a running one: whoever leaves first, the gate stays with the other
        SaveGate.Reset(); int c = SaveGate.Enter(0); int d = SaveGate.Enter(30000);
        Check(SaveGate.Shared(), "gate: two saves are in");
        SaveGate.Leave(d);
        Check(!SaveGate.Shared() && SaveGate.Busy(30000), "gate: the travel save left, the running one still holds it");
        SaveGate.Leave(c); Check(!SaveGate.Busy(30000), "gate: both left");
        int ga = SaveGate.Enter(0); int gb = SaveGate.Enter(30000); SaveGate.Leave(ga);
        Check(!SaveGate.Shared() && SaveGate.Busy(30000), "gate: the older one left, the travel save holds it");
        SaveGate.Leave(gb); Check(!SaveGate.Busy(30000), "gate: both left, other order");
        SaveGate.Alive(5); Check(!SaveGate.Busy(5), "gate: a sign of life outside a save does not take it");
        // save A runs, Save As B waits and then goes over it: each keeps its own file name and "target gone"
        for (int i = 0; i < 2; i++)
        {
            bool aGone = i == 0;
            SaveGate.Reset(); int sa = SaveGate.Enter(0, "A", aGone); int sb = SaveGate.Enter(30000, "B", !aGone);
            Check(SaveGate.Name == "B" && SaveGate.Gone == !aGone, "gate: the save on top reads its own target");
            SaveGate.Leave(sb);
            Check(SaveGate.Name == "A" && SaveGate.Gone == aGone, "gate: the save under it gets its own target back");
            SaveGate.Leave(sa);
            SaveGate.Reset(); sa = SaveGate.Enter(0, "A", aGone); sb = SaveGate.Enter(30000, "B", !aGone); SaveGate.Leave(sa);
            Check(SaveGate.Name == "B" && SaveGate.Gone == !aGone, "gate: the older one leaving does not change the newer one's target");
        }
        SaveGate.Enter(5); SaveGate.Reset(); Check(!SaveGate.Busy(5), "gate: a world quit frees it");

        Check(SaveBarrierCore.Line("save", 2, true, 12.34, 3, 0, 0) == "save-barrier: passes=2 ms=12.3 paged=3 kind=save r=0", "log line");
        Check(SaveBarrierCore.Line("travel save", 4, false, 1, 0, 1, 0).Contains(" not-settled net=1 "), "log line: not settled, net");
        Console.WriteLine(sFails == 0 ? "savebarrier selftest: PASS" : "savebarrier selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

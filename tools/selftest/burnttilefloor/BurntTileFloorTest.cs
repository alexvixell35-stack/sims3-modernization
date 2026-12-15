// Usage: node tools/selftest/burnttilefloor/run.ts  (compiles this with mods/ts3fixes/src/BurntTileFloorCore.cs)
// Offline self-check of BtMemo (docs/277 §8.5): one failure does not hide; two non-household failures at least
// kGapHours apart hide the tile from non-household Sims only; household Sims never teach and never lose a tile; expiry.
// Exit code 1 on failure.
using System;
using Ts3Fixes;

static class BurntTileFloorTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        const ulong lot = 7; const int k = 42;
        BtMemo m = new BtMemo();
        Check(m.Fail(lot, k, 10f, false) == BtMemo.kPending, "first npc failure: pending");
        Check(!m.Hide(lot, k, 10.1f, false), "one failure does not hide (npc)");
        Check(m.Fail(lot, k, 10.5f, false) == BtMemo.kPending, "second failure inside the gap: still pending (same blocked moment)");
        Check(!m.Hide(lot, k, 10.6f, false), "two failures inside the gap do not hide");
        Check(m.Fail(lot, k, 11.2f, false) == BtMemo.kLearned, "failure >= 1 sim-hour later: learned");
        Check(m.Hide(lot, k, 11.3f, false), "two failures hide for npc");
        Check(!m.Hide(lot, k, 11.3f, true), "household Sim never filtered");
        Check(!m.Hide(lot, k + 1, 11.3f, false), "other tile untouched");
        Check(!m.Hide(lot + 1, k, 11.3f, false), "other lot untouched");
        Check(m.Fail(lot, k, 12f, false) == BtMemo.kRepeat, "failure on a hidden tile: repeat");
        Check(m.Hide(lot, k, 11.2f + BtMemo.kHideHours - 0.01f, false), "still hidden just before expiry");
        Check(!m.Hide(lot, k, 11.2f + BtMemo.kHideHours, false), "expired after kHideHours");
        Check(m.Fail(lot, k, 18f, false) == BtMemo.kPending, "after expiry: starts over at pending");

        BtMemo h = new BtMemo();
        Check(h.Fail(lot, k, 1f, true) == BtMemo.kSkip && h.Fail(lot, k, 5f, true) == BtMemo.kSkip, "household failures never teach");
        Check(!h.Hide(lot, k, 6f, false) && h.Count == 0, "household failures leave nothing");

        BtMemo p = new BtMemo();
        p.Fail(lot, k, 1f, false);
        Check(p.Fail(lot, k, 1f + BtMemo.kPendHours, false) == BtMemo.kPending, "pending first failure forgotten after kPendHours");
        Check(p.Fail(lot, k, 2f + BtMemo.kPendHours, false) == BtMemo.kLearned, "then two fresh failures learn");
        p.Forget(lot);
        Check(!p.Hide(lot, k, 3f + BtMemo.kPendHours, false), "build/buy forget clears the lot");
        p.Fail(lot, k, 1f, false); p.Fail(lot, k, 3f, false);
        Check(!p.Hide(lot, k, 0.5f, false), "clock went back (load): not hidden");

        BtMemo f = new BtMemo();
        for (int i = 0; i < BtMemo.kMaxPerLot; i++) f.Fail(lot, i, 1f, false);
        Check(f.Fail(lot, BtMemo.kMaxPerLot, 1f, false) == BtMemo.kFull, "per-lot cap keeps EA's behaviour");
        f.Fail(lot + 1, k, 1f, false);
        f.Forget(0);
        Check(f.Count == 0, "forget 0 (world load) clears every lot");

        Console.WriteLine(sFails == 0 ? "burnttilefloor selftest: ok" : "burnttilefloor selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}

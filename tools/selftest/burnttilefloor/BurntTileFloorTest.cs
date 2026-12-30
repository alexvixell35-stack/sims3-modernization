// Usage: node tools/selftest/burnttilefloor/run.ts  (compiles this with mods/ts3fixes/src/BurntTileFloorCore.cs)
// Offline self-check of BtMemo (docs/277 §8.5): one failure does not hide; two non-household failures at least
// kGapHours apart hide the tile; expiry.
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
        Check(m.Fail(lot, k, 10f) == BtMemo.kPending, "first failure: pending");
        Check(!m.Hide(lot, k, 10.1f), "one failure does not hide");
        Check(m.Fail(lot, k, 10.5f) == BtMemo.kPending, "second failure inside the gap: still pending (same blocked moment)");
        Check(!m.Hide(lot, k, 10.6f), "two failures inside the gap do not hide");
        Check(m.Fail(lot, k, 11.2f) == BtMemo.kLearned, "failure >= 1 sim-hour later: learned");
        Check(m.Hide(lot, k, 11.3f), "two failures hide");
        Check(!m.Hide(lot, k + 1, 11.3f), "other tile untouched");
        Check(!m.Hide(lot + 1, k, 11.3f), "other lot untouched");
        Check(m.Fail(lot, k, 12f) == BtMemo.kRepeat, "failure on a hidden tile: repeat");
        Check(m.Hide(lot, k, 11.2f + BtMemo.kHideHours - 0.01f), "still hidden just before expiry");
        Check(!m.Hide(lot, k, 11.2f + BtMemo.kHideHours), "expired after kHideHours");
        m.Fail(lot, k + 1, 17f); m.Fail(lot, k + 1, 18.5f);  // a second tile, still live below
        m.Fail(lot, k + 2, 11f); m.Fail(lot, k + 2, 12.5f);
        Check(m.Fail(lot, k, 19f) == BtMemo.kRenewed && m.Renewed == 2, "failure on an expired tile renews the lot's expired tiles only");
        Check(m.Hide(lot, k, 19.1f) && m.Hide(lot, k + 2, 19.1f), "renewed tiles are hidden again");
        Check(!m.Hide(lot, k + 1, 18.5f + BtMemo.kHideHours), "a tile that was live at renewal keeps its own expiry");

        BtMemo p = new BtMemo();
        p.Fail(lot, k, 1f);
        Check(p.Fail(lot, k, 1f + BtMemo.kPendHours) == BtMemo.kPending, "pending first failure forgotten after kPendHours");
        Check(p.Fail(lot, k, 2f + BtMemo.kPendHours) == BtMemo.kLearned, "then two fresh failures learn");
        p.Forget(lot);
        Check(!p.Hide(lot, k, 3f + BtMemo.kPendHours), "build/buy forget clears the lot");
        p.Fail(lot, k, 1f); p.Fail(lot, k, 3f);
        Check(!p.Hide(lot, k, 0.5f), "clock went back (load): not hidden");

        BtMemo f = new BtMemo();
        for (int i = 0; i < BtMemo.kMaxPerLot; i++) f.Fail(lot, i, 1f);
        Check(f.Fail(lot, BtMemo.kMaxPerLot, 1f) == BtMemo.kFull, "per-lot cap keeps EA's behaviour");
        f.Fail(lot + 1, k, 1f);
        f.Forget(0);
        Check(f.Count == 0, "forget 0 (world load) clears every lot");

        Console.WriteLine(sFails == 0 ? "burnttilefloor selftest: ok" : "burnttilefloor selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}

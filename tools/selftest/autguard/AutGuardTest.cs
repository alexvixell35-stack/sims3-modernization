// Offline self-check of AutGuardCore (docs/938): throw memo, guard scope, buckets, tallies, histogram distance.
using System;
using System.Collections.Generic;
using System.Text;
using Ts3Fixes;

static class AutGuardTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    sealed class SameEq { public override bool Equals(object o) { return o is SameEq; } public override int GetHashCode() { return 1; } }

    static int Main()
    {
        // per-actor pair memo: one actor's throw does not drop the pair for another actor on the lot
        PairMemo pm = new PairMemo(3);
        object actor1 = new object(), actor2 = new object(), pairX = new SameEq(), pairY = new SameEq();
        Check(pm.Add(actor1, pairX) == 1, "pm add");
        Check(pm.Contains(actor1, pairX), "pm actor1 skips X");
        Check(!pm.Contains(actor2, pairX), "pm actor2 keeps X");
        Check(!pm.Contains(actor1, pairY), "pm actor1 keeps Y (reference identity, Equals says equal)");
        Check(pm.Add(actor1, pairX) == 0, "pm add again");
        Check(pm.Add(actor2, pairY) == 1 && pm.Add(actor1, pairY) == 1, "pm two more");
        Check(pm.Add(actor2, pairX) == -1, "pm cap 3");
        Check(pm.Add(null, pairX) == -1 && pm.Add(actor1, null) == -1 && !pm.Contains(null, pairX), "pm nulls");
        Check(pm.Prune(delegate (object x, object y) { return ReferenceEquals(x, actor2); }) == 1 && pm.Count == 2, "pm prune gone actor");
        Check(pm.Add(actor2, pairX) == 1, "pm room after prune");
        Check(pm.Remove(actor1, pairX) && !pm.Contains(actor1, pairX) && pm.Contains(actor2, pairX), "pm remove one actor only");
        pm.Clear();
        Check(pm.Count == 0, "pm clear");

        // scope: NPC with the switch; player Sims only with the hh switch
        Check(!AutGuardCore.PairGuarded(false, true, false), "off");
        Check(AutGuardCore.PairGuarded(true, false, false), "npc on");
        Check(!AutGuardCore.PairGuarded(true, false, true), "player not without hh");
        Check(AutGuardCore.PairGuarded(true, true, true), "player with hh");

        // buckets
        Check(AutGuardCore.Bucket(999) == 0 && AutGuardCore.Bucket(1000) == 1 && AutGuardCore.Bucket(4999) == 2 && AutGuardCore.Bucket(9999) == 3
            && AutGuardCore.Bucket(15999) == 4 && AutGuardCore.Bucket(16000) == 5 && AutGuardCore.Bucket(50000) == 6, "buckets");

        // tally: cap folds new keys into (other); dump order by sum
        AutGuardCore.Tally t = new AutGuardCore.Tally(2);
        t.Add("x", 5); t.Add("y", 50); t.Add("z", 7); t.Add("z", 1);
        Check(t.CountOf("x") == 1 && t.CountOf("(other)") == 2 && t.CountOf("z") == 0, "tally cap");
        StringBuilder sb = new StringBuilder();
        t.Dump(sb, "cost", true, 10);
        Check(sb.ToString().StartsWith("cost y 1 50\n"), "dump order: " + sb);

        // histogram distance
        Dictionary<string, long> h1 = new Dictionary<string, long>(); h1["a"] = 50; h1["b"] = 50;
        Dictionary<string, long> h2 = new Dictionary<string, long>(); h2["a"] = 5; h2["b"] = 5;
        Dictionary<string, long> h3 = new Dictionary<string, long>(); h3["c"] = 3;
        Check(Math.Abs(AutGuardCore.Tvd(h1, h2)) < 1e-9, "tvd same shape");
        Check(Math.Abs(AutGuardCore.Tvd(h1, h3) - 1) < 1e-9, "tvd disjoint");

        Console.WriteLine(sFail == 0 ? "autguard selftest: PASS" : "autguard selftest: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}

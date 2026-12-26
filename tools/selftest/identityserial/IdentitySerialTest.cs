using System;
using Ts3Fixes;

// Offline self-check of IdentitySerialCore: an instance key that cannot collide, and the three memos that use it
// (objfailmemo's attempt, paparazzicooldown's follow token, reachcache's flood key).
static class IdentitySerialTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        IdentitySerialCore s = new IdentitySerialCore();
        object a = new object(), b = new object();
        Check(s.Of(null) == 0 && s.Of(null, 5) == 0, "no instance: 0");
        int sa = s.Of(a, 7);
        Check(sa != 0 && s.Of(a, 7) == sa, "same instance: same serial");
        int sb = s.Of(b, 7);
        Check(sb != 0 && sb != sa, "another instance with the same hash: another serial");
        Check(s.Of(b, 7) == sb, "the newer instance keeps its serial");
        int sa2 = s.Of(a, 7);
        Check(sa2 != sa && sa2 != sb, "the older instance back in the bucket: a serial never used before");
        Check(s.Of(a) == s.Of(a) && s.Of(a) != s.Of(b), "real hashes: stable per instance, distinct");

        // bounded: live instances fill the table, then it is dropped; serials stay unique
        IdentitySerialCore f = new IdentitySerialCore();
        object[] keep = new object[IdentitySerialCore.kMax + 10];
        int first = 0, max = 0;
        for (int i = 0; i < keep.Length; i++)
        {
            keep[i] = new object();
            int v = f.Of(keep[i], i + 1);
            if (i == 0) first = v;
            Check(v > max, "serials only go up");
            max = v;
        }
        Check(f.Count <= IdentitySerialCore.kMax, "table bounded (" + f.Count + ")");
        Check(f.Of(keep[0], 1) != first, "after a drop a live instance reads as new, never as another");
        GC.KeepAlive(keep);

        // objfailmemo: a second instance with the first one's hash is a second attempt (the hash made it kSameAttempt)
        ObjFailMemoCore m = new ObjFailMemoCore();
        IdentitySerialCore t = new IdentitySerialCore();
        object ia1 = new object(), ia2 = new object();
        int fails;
        Check(m.Record(1, 2, false, ObjFailMemoCore.kNoPath, t.Of(ia1, 99), 0, 1000, 1000, 2, out fails) == ObjFailMemoCore.kCounted, "objfailmemo: first fail counted");
        Check(m.Record(1, 2, false, ObjFailMemoCore.kNoPath, t.Of(ia1, 99), 1, 1000, 1000, 2, out fails) == ObjFailMemoCore.kSameAttempt, "objfailmemo: same instance again: same attempt");
        Check(m.Record(1, 2, false, ObjFailMemoCore.kNoPath, t.Of(ia2, 99), 2, 1000, 1000, 2, out fails) == ObjFailMemoCore.kBlocked && fails == 2,
            "objfailmemo: a new instance with the old hash is a new attempt");

        // paparazzicooldown: a new follow with the old follow's hash starts over (EA's body runs first)
        PaparazziCooldownCore p = new PaparazziCooldownCore();
        object f1 = new object(), f2 = new object();
        bool firstStretch;
        Check(p.Callback(5, t.Of(f1, 42), 1f, true, false, 10f, out firstStretch) == PaparazziCooldownCore.kRun, "paparazzicooldown: first callback runs");
        Check(p.Callback(5, t.Of(f1, 42), 2f, true, false, 10f, out firstStretch) == PaparazziCooldownCore.kSkip, "paparazzicooldown: same follow skips");
        Check(p.Callback(5, t.Of(f2, 42), 3f, true, false, 10f, out firstStretch) == PaparazziCooldownCore.kRun,
            "paparazzicooldown: a new follow with the old hash runs EA's body first");

        if (sFails == 0) Console.WriteLine("identityserial selftest: OK");
        else { Console.WriteLine("identityserial selftest: " + sFails + " FAILED"); Environment.Exit(1); }
    }
}

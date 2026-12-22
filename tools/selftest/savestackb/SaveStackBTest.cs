using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of the SaveHold token pattern used by SwBegin/SwFinish (SyncWaitHook) and FdkPre/FdkPost (FdkJobHook.CleanHook):
// miss after a load -> game's own answer, nested calls, two Sims on one hook, exception path releases the token. Model hook, same shape as the live code.
static class SaveStackBTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    class Rec { public string Who; }
    static int sApplied;
    static int sOrigRan;

    // Model of FdkJobHook.CleanHook: Pre puts the record, Orig runs the game's cleanup (may throw / may see a load), Post applies the record if it is still there.
    static long Pre(string who) { return SaveHold.Put(new Rec { Who = who }); }
    static void Post(long h, List<string> applied)
    {
        Rec r = SaveHold.Get<Rec>(h); SaveHold.Drop(h);
        if (r == null) return;
        applied.Add(r.Who); sApplied++;
    }
    static void Hook(string who, List<string> applied, Action orig)
    {
        long h = Pre(who);
        try { orig(); } catch (Exception) { SaveHold.Drop(h); throw; }
        sOrigRan++;
        Post(h, applied);
    }

    static int Main()
    {
        SaveHold.Clear();
        List<string> a = new List<string>();
        // plain: applied once, token released
        Hook("s1", a, delegate { });
        Check(a.Count == 1 && a[0] == "s1" && SaveHold.Count == 0, "plain call applies and releases");
        // load in the middle: the record is gone, Post falls back silently, the game's part still ran
        a.Clear(); int ran0 = sOrigRan;
        Hook("s1", a, delegate { SaveHold.Clear(); });
        Check(a.Count == 0 && sOrigRan == ran0 + 1, "token missing after a load: no apply, no throw, game cleanup ran");
        // a number saved in a frame before the load never names a new record
        long old = Pre("old"); SaveHold.Clear(); long fresh = Pre("fresh");
        Check(old != fresh && SaveHold.Get<Rec>(old) == null && SaveHold.Get<Rec>(fresh) != null, "old token does not match a record made after the load");
        Check(SaveHold.Get<string>(fresh) == null, "wrong type answers null");
        SaveHold.Drop(fresh);
        // nested: inner call inside the outer one keeps its own record
        a.Clear();
        Hook("outer", a, delegate { Hook("inner", a, delegate { }); });
        Check(a.Count == 2 && a[0] == "inner" && a[1] == "outer" && SaveHold.Count == 0, "nested calls do not collide");
        // two Sims on one hook, interleaved (both inside Orig at once)
        a.Clear();
        long h1 = Pre("simA"), h2 = Pre("simB");
        Post(h2, a); Post(h1, a);
        Check(a.Count == 2 && a[0] == "simB" && a[1] == "simA" && SaveHold.Count == 0, "two Sims on one hook keep their own records");
        // exception: token released, exception rethrown, no apply
        a.Clear(); bool threw = false;
        try { Hook("boom", a, delegate { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { threw = true; }
        Check(threw && a.Count == 0 && SaveHold.Count == 0, "exception path releases the token and rethrows");
        // null object: token 0 is a miss
        Check(SaveHold.Put(null) == 0 && SaveHold.Get<Rec>(0) == null, "null object gives token 0 and a miss");
        Console.WriteLine(sFail == 0 ? "savestackb: PASS" : "savestackb: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}

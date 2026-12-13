// Offline self-check of the one-instance guard (mods/ts3fixes/src/FarInstCore.cs, FS-5 of docs/340, docs/324 §5.5):
// two concurrent requests give one build, a request during a build gets the first Sim, age-up first then queue gives no
// build, a failed build returns to none, household scope, switch off, re-entry, the wait cap, leak churn.
using System;
using Ts3Fixes;

static class FarInstTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const int Pass = FarInstCore.kPass, Exempt = FarInstCore.kExempt, Live = FarInstCore.kLive, Wait = FarInstCore.kWait,
        Build = FarInstCore.kBuild, Beside = FarInstCore.kBeside, Refuse = FarInstCore.kRefuse, NoWait = FarInstCore.kNoWait;

    static int Main()
    {
        FarInstCore g = new FarInstCore();
        const ulong id = 42; const long t1 = 1, t2 = 2;

        // two concurrent requests: the first builds, the second waits and gets the first Sim; one build
        int builds = 0;
        int a = g.Decide(id, t1, true, false, false, true, false);
        if (a == Build) { g.Begin(id, t1); builds++; }
        int b = g.Decide(id, t2, true, false, false, true, false);
        Check(a == Build && b == Wait && g.Count == 1, "second request during a build waits");
        g.End(id, t1);  // first build done: EA set CreatedSim
        Check(g.AfterWait(id, true) == Live && builds == 1 && g.Count == 0, "the waiter gets the first Sim; one build");
        Check(g.Decide(id, t2, true, false, true, true, false) == Pass && g.Decide(id, t2, true, false, true, true, true) == Live, "live: EA's first line at the choke point, no-op promotion for the queue");

        // age-up first (its own instantiate is the build), then the queue: no second build
        g.Begin(id, t1);
        Check(g.Decide(id, t2, true, false, false, true, true) == Wait, "queue waits for the age-up's build");
        g.End(id, t1);
        Check(g.AfterWait(id, true) == Live && g.Count == 0, "queue after the age-up: no-op promotion");

        // failed build: the row goes, the waiter builds
        g.Begin(id, t1);
        Check(g.Decide(id, t2, true, false, false, true, false) == Wait, "waiting on a build that will fail");
        g.End(id, t1);
        int w = g.AfterWait(id, false);
        Check(w == Build && g.Count == 0, "failed build returns to none; the waiter builds");
        g.Begin(id, t2); g.End(id, t2);

        // End by another task keeps the builder's row (a stale caller cannot clear it)
        g.Begin(id, t1); g.End(id, t2);
        Check(g.Building(id) && g.Count == 1, "End by a non-builder keeps the row");
        g.End(id, t1);

        // household, selected or unknown scope: EA's path at the choke point, refused by the queue, even beside a build
        g.Begin(id, t1);
        Check(g.Decide(id, t2, true, true, false, true, false) == Exempt && g.Decide(id, t2, true, true, false, true, true) == Refuse, "player scope on: exempt / refused");
        Check(g.Decide(id, t2, false, true, false, true, false) == Exempt && g.Decide(id, t2, false, true, true, true, true) == Refuse, "player scope off: exempt / refused");

        // switch off: no wait, counted beside; the row is still kept
        Check(g.Decide(id, t2, false, false, false, true, false) == Beside && g.Decide(id, t2, false, false, false, true, true) == Beside, "off beside a build: EA's path");
        Check(g.Decide(7, t2, false, false, false, true, false) == Build, "off, no build in progress: marked as a build");

        // re-entry on the builder's task, or a context that cannot yield: EA's path, counted
        Check(g.Decide(id, t1, true, false, false, true, false) == NoWait, "same task: no wait");
        Check(g.Decide(id, t2, true, false, false, false, false) == NoWait, "cannot yield: no wait");

        // wait cap: the row is stale, dropped; this call takes EA's path; the old builder's End is harmless
        Check(g.AfterWait(id, false) == NoWait && !g.Building(id), "cap: stale row dropped");
        g.End(id, t1);
        Check(g.Count == 0, "late End after the cap");

        // leak churn
        for (ulong i = 0; i < 1000; i++) g.Begin(i, (long)i);
        for (ulong i = 0; i < 1000; i++) g.End(i, (long)i);
        Check(g.Count == 0, "1000 builds begin and end: table empty");
        for (ulong i = 0; i < 10; i++) g.Begin(i, 1);
        g.Clear();
        Check(g.Count == 0, "Clear (world quit) empties the table");

        Console.WriteLine(fails == 0 ? "farinst selftest: PASS" : "farinst selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}

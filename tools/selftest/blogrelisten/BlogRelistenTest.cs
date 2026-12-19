using System;
using Ts3Fixes;

// Offline self-check of BlogRelistenCore (docs/2116).
static class BlogRelistenTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Decide(on, hhOn, player, hasListener, registered)
        // Nothing stale: no listener object yet (EA registers it at app open), or it is registered this session.
        Check(BlogRelistenCore.Decide(true, true, true, false, false) == BlogRelistenCore.kNone, "no listener: EA's state");
        Check(BlogRelistenCore.Decide(true, true, true, true, true) == BlogRelistenCore.kNone, "registered: never dropped (no double donations)");
        Check(BlogRelistenCore.Decide(false, false, false, true, true) == BlogRelistenCore.kNone, "registered, off: nothing");
        // Stale (the bug: saved object, nothing registered after a load).
        Check(BlogRelistenCore.Decide(false, false, true, true, false) == BlogRelistenCore.kWould, "off: would");
        Check(BlogRelistenCore.Decide(false, false, false, true, false) == BlogRelistenCore.kWould, "off, NPC: would");
        Check(BlogRelistenCore.Decide(true, false, true, true, false) == BlogRelistenCore.kExempt, "household blogger, hh off: exempt");
        Check(BlogRelistenCore.Decide(true, true, true, true, false) == BlogRelistenCore.kGo, "household blogger, hh on: go");
        Check(BlogRelistenCore.Decide(false, true, true, true, false) == BlogRelistenCore.kGo, "household blogger, only hh on: go");
        Check(BlogRelistenCore.Decide(true, false, false, true, false) == BlogRelistenCore.kGo, "NPC blogger, on: go");
        Check(BlogRelistenCore.Decide(false, true, false, true, false) == BlogRelistenCore.kWould, "NPC blogger, only hh on: would");

        Console.WriteLine(sFails == 0 ? "blogrelisten selftest: ok" : "blogrelisten selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

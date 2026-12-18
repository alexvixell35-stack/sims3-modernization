using System;
using Ts3Fixes;

// Offline self-check of LifeOppNoticeCore (docs/2085).
static class LifeOppNoticeTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(LifeOppNoticeCore.Decide(true, true) == LifeOppNoticeCore.kTest, "skill, on: EA's challenge test runs");
        Check(LifeOppNoticeCore.Decide(true, false) == LifeOppNoticeCore.kWould, "skill, off: would (EA's code only)");
        Check(LifeOppNoticeCore.Decide(false, true) == LifeOppNoticeCore.kNone, "no skill on the Sim, on: nothing");
        Check(LifeOppNoticeCore.Decide(false, false) == LifeOppNoticeCore.kNone, "no skill, off: nothing counted");
        Console.WriteLine(sFails == 0 ? "lifeoppnotice selftest: ok" : "lifeoppnotice selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

using System;
using Ts3Fixes;

// Offline self-check of the docs/978 and docs/979 rules (BeeperEndCore.End, SkipWorkStaleCore.Fire, MedAlarmNullCore.Remove).
static class Career2Test
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // beeperend. End(scope, hasSim, held, inWork)
        Check(BeeperEndCore.End(true, true, true, false) == BeeperEndCore.kWithhold, "ignored page (not in the work interaction): withheld");
        Check(BeeperEndCore.End(true, true, false, false) == BeeperEndCore.kWithhold, "job left during the call-out: withheld");
        Check(BeeperEndCore.End(true, true, false, true) == BeeperEndCore.kWithhold, "job left, at work in a new job: withheld");
        Check(BeeperEndCore.End(true, false, true, false) == BeeperEndCore.kWithhold, "no Sim object: withheld (EA would dereference it)");
        Check(BeeperEndCore.End(true, true, true, true) == BeeperEndCore.kEa, "in the call-out's work interaction: EA's body");
        Check(BeeperEndCore.End(false, true, true, false) == BeeperEndCore.kWould, "switch off: counted, EA's body runs");
        for (int m = 0; m < 8; m++)
        {
            bool s = (m & 1) != 0, h = (m & 2) != 0, w = (m & 4) != 0;
            bool ea = s && h && w;
            Check((BeeperEndCore.End(true, s, h, w) == BeeperEndCore.kEa) == ea, "on: EA's body only for a held job in its work interaction (" + m + ")");
            Check((BeeperEndCore.End(false, s, h, w) == BeeperEndCore.kEa) == ea, "off: same split (" + m + ")");
            Check(BeeperEndCore.End(false, s, h, w) != BeeperEndCore.kWithhold, "off: never withheld (" + m + ")");
        }

        // skipworkstale. Fire(on, hasOwner, held)
        Check(SkipWorkStaleCore.Fire(true, true, false) == SkipWorkStaleCore.kDrop, "left job: dropped");
        Check(SkipWorkStaleCore.Fire(true, false, false) == SkipWorkStaleCore.kDrop, "no owner: dropped");
        Check(SkipWorkStaleCore.Fire(true, true, true) == SkipWorkStaleCore.kEa, "held job: EA's body");
        Check(SkipWorkStaleCore.Fire(false, true, false) == SkipWorkStaleCore.kWould, "switch off: counted, EA's body runs");
        Check(SkipWorkStaleCore.Fire(false, true, true) == SkipWorkStaleCore.kEa, "switch off, held: EA's body");

        Check(SkipWorkStaleCore.Fire(true, false, true) == SkipWorkStaleCore.kDrop, "skipworkstale: no owner (held unknowable): dropped");
        Check(BeeperEndCore.HouseholdScope(false, false) && BeeperEndCore.HouseholdScope(true, true) && !BeeperEndCore.HouseholdScope(true, false), "beeperend: no Sim object = unknown scope = household switch (#934)");
        // medalarmnull. Remove(on, handleSet, hasSim)
        Check(MedAlarmNullCore.Remove(true, true, false) == MedAlarmNullCore.kClear, "handle set, no Sim object: cleared");
        Check(MedAlarmNullCore.Remove(true, true, true) == MedAlarmNullCore.kEa, "handle set, Sim object: EA's body");
        Check(MedAlarmNullCore.Remove(true, false, false) == MedAlarmNullCore.kEa, "no handle: EA's body (a no-op)");
        Check(MedAlarmNullCore.Remove(true, false, true) == MedAlarmNullCore.kEa, "no handle, Sim object: EA's body");
        Check(MedAlarmNullCore.Remove(false, true, false) == MedAlarmNullCore.kWould, "switch off: counted, EA's body runs");

        Console.WriteLine(sFails == 0 ? "career2 selftest ok" : "career2 selftest FAILED: " + sFails);
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

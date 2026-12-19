using System;
using Ts3Fixes;

// Offline self-check of JuicePongSlaveCore (docs/2144).
static class JuicePongSlaveTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(JuicePongSlaveCore.Remove(true, true, true, false), "partner left on the list, no partner interaction: removed");
        Check(!JuicePongSlaveCore.Remove(true, true, true, true), "partner interaction still queued or running: it cleans up itself");
        Check(!JuicePongSlaveCore.Remove(true, true, false, false), "partner already off the list: nothing");
        Check(!JuicePongSlaveCore.Remove(true, false, true, false), "the partner's own Cleanup: EA");
        Check(!JuicePongSlaveCore.Remove(false, true, true, false), "off: EA");
        Console.WriteLine(sFails == 0 ? "juicepongslave selftest: ok" : "juicepongslave selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

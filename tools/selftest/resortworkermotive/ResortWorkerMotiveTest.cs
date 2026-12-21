using System;
using Ts3Fixes;

// Offline self-check of ResortWorkerMotiveCore (docs/2584).
static class ResortWorkerMotiveTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(ResortWorkerMotiveCore.Clear(true, true, true), "shift motive left by EA: cleared");
        Check(!ResortWorkerMotiveCore.Clear(false, true, true), "off: EA");
        Check(!ResortWorkerMotiveCore.Clear(true, false, true), "no worker: nothing");
        Check(!ResortWorkerMotiveCore.Clear(true, true, false), "another motive set meanwhile: kept");
        Console.WriteLine(sFails == 0 ? "resortworkermotive selftest: ok" : "resortworkermotive selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

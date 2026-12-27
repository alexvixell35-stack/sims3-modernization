using System;
using Ts3Fixes;

// Offline self-check of GhostLifeCore (docs/5801).
static class GhostLifeTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Keep = GhostLifeCore.kKeep, Would = GhostLifeCore.kWould, Fix = GhostLifeCore.kFix;
        // CapRule(on, inResurrect, count, cap) and CapCount(act, count, cap)
        Check(GhostLifeCore.CapRule(true, false, 20, 15) == Keep, "outside a resurrect caller: EA's cap holds");
        Check(GhostLifeCore.CapRule(true, true, 3, 15) == Keep, "below the cap: nothing to do");
        Check(GhostLifeCore.CapRule(true, true, 15, 15) == Fix, "at the cap in a resurrection: lifted");
        Check(GhostLifeCore.CapRule(false, true, 15, 15) == Would, "same, off: would");
        Check(GhostLifeCore.CapCount(Fix, 22, 15) == 14, "lifted: one below EA's cap");
        Check(GhostLifeCore.CapCount(Would, 22, 15) == 22, "off: EA's count");
        Check(GhostLifeCore.CapCount(Keep, 3, 15) == 3, "keep: EA's count");
        // AgeUpRule(on, isGhost, toddler, hasGrave)
        Check(GhostLifeCore.AgeUpRule(true, true, true, false) == Fix, "ghost toddler without urn: guarded");
        Check(GhostLifeCore.AgeUpRule(false, true, true, false) == Would, "same, off: would");
        Check(GhostLifeCore.AgeUpRule(true, true, true, true) == Keep, "ghost toddler with urn: EA");
        Check(GhostLifeCore.AgeUpRule(true, false, true, false) == Keep, "living toddler: EA");
        Check(GhostLifeCore.AgeUpRule(true, true, false, false) == Keep, "ghost adult: EA never looks up the urn");
        // EventRule(on, eaWouldSend, stillGhost)
        Check(GhostLifeCore.EventRule(true, true, true) == Fix, "still a ghost: event held");
        Check(GhostLifeCore.EventRule(false, true, true) == Would, "same, off: would");
        Check(GhostLifeCore.EventRule(true, true, false) == Keep, "resurrected: event sent");
        Check(GhostLifeCore.EventRule(true, false, true) == Keep, "EA would not send: nothing");
        Console.WriteLine(sFails == 0 ? "ghostlife selftest: ok" : "ghostlife selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

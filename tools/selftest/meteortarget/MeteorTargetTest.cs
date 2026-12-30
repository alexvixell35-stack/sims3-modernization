using System;
using Ts3Agent;

static class MeteorTargetTest
{
    static void Is(bool ok, string what) { if (!ok) throw new Exception("FAIL: " + what); }

    static int Main()
    {
        // candidate filter: armed narrows to the set, disarmed is EA's own
        Is(MeteorTargetCore.FilterPass(true, true) && !MeteorTargetCore.FilterPass(true, false), "armed: only the set");
        Is(MeteorTargetCore.FilterPass(false, false) && MeteorTargetCore.FilterPass(false, true), "disarmed: any lot");
        // destroyed early: nothing left and within the deadline, well before the 3 min first lightning
        Is(MeteorTargetCore.DestroyedEarly(0, 0f) && MeteorTargetCore.DestroyedEarly(0, 0.99f), "destroyed in time");
        Is(!MeteorTargetCore.DestroyedEarly(0, 1.0f) && !MeteorTargetCore.DestroyedEarly(1, 0f) && !MeteorTargetCore.DestroyedEarly(0, -1f), "late, left over or clock went back");
        Is(MeteorTargetCore.DestroyDeadlineMin + 2f <= MeteorTargetCore.LightningMinMinutes, "at least 2 sim min of margin before lightning");
        // impact is refused
        Is(MeteorTargetCore.ImpactRefusal(true) == "blast spread unbounded" && MeteorTargetCore.ImpactRefusal(false) == "", "impact refused");
        // verdict rows: pickOk, probeLive, hookCalls, drawn, switchOn, counterRise, destroyedEarly
        Is(MeteorTargetCore.Verdict(false, true, 1, "target", true, 1, true, "") == "HOLLOW pick", "no pick");
        Is(MeteorTargetCore.Verdict(true, false, 1, "target", true, 1, true, "") == "HOLLOW filter not live", "probe not live");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", true, 1, false, "").StartsWith("FAIL"), "not destroyed early is FAIL");
        Is(MeteorTargetCore.Verdict(true, true, 1, "decoy", false, 0, false, "").StartsWith("FAIL"), "not destroyed early is FAIL on the off arm too");
        Is(MeteorTargetCore.Verdict(true, true, 0, "none", true, 1, true, "").StartsWith("HOLLOW"), "spawn call never reached our draw");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", true, 1, true, "") == "PASS", "on arm pass");
        Is(MeteorTargetCore.Verdict(true, true, 1, "decoy", true, 1, true, "").StartsWith("FAIL"), "decoy drawn with the switch on");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", true, 0, true, "") == "HOLLOW no counter rise", "no counter rise");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", true, 2, true, "") == "HOLLOW no counter rise", "counter rose twice");
        Is(MeteorTargetCore.Verdict(true, true, 1, "none", true, 1, true, "") == "HOLLOW no lot drawn", "nothing drawn");
        Is(MeteorTargetCore.Verdict(true, true, 1, "decoy", false, 0, true, "") == "PASS off arm drew a decoy", "off arm decoy shows the test can fail");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", false, 0, true, "").StartsWith("NOTE"), "off arm drew the target by chance");
        // survivors and failed restores are FAIL, first, whatever else the verdict would say
        Is(MeteorTargetCore.FailReason(0, "") == "" && MeteorTargetCore.FailReason(0, null) == "", "clean");
        Is(MeteorTargetCore.FailReason(1, "") == "meteor survived destroy (1 left)", "survivor");
        Is(MeteorTargetCore.FailReason(-1, "").StartsWith("meteor count unreadable"), "unreadable count counts as a survivor");
        Is(MeteorTargetCore.FailReason(0, "skip field") == "restore failed: skip field", "restore failure alone");
        Is(MeteorTargetCore.FailReason(2, "method") == "meteor survived destroy (2 left); restore failed: method", "both reasons");
        Is(MeteorTargetCore.Verdict(true, true, 1, "target", true, 1, true, "meteor survived destroy (1 left)") == "FAIL meteor survived destroy (1 left)", "survivor beats PASS");
        Is(MeteorTargetCore.Verdict(false, false, 0, "none", true, 0, false, "restore failed: x").StartsWith("FAIL restore failed"), "restore failure beats HOLLOW");
        Console.WriteLine("meteor target core ok");
        return 0;
    }
}

using System;
using Ts3Fixes;

static class CostLinesTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // slots: names only until the laptops pick them; a placeholder is never written
        Check(!CostLinesCore.SlotReal(CostLinesCore.kSlotTbd), "placeholder slot not real");
        Check(!CostLinesCore.SlotReal(CostLinesCore.kSlotHookACalls) && !CostLinesCore.SlotReal(CostLinesCore.kSlotRcStepMaxUs), "every slot is a placeholder");
        Check(CostLinesCore.SlotReal(0) && CostLinesCore.SlotReal(9999), "a picked slot is real");
        // saturation
        Check(CostLinesCore.Sat(5) == 5 && CostLinesCore.Sat(0) == 0, "sat keeps small values");
        Check(CostLinesCore.Sat(-3) == 0, "sat: negative -> 0");
        Check(CostLinesCore.Sat(5000000000L) == int.MaxValue, "sat: over int -> int.MaxValue");
        // stage tokens and labels
        Check(CostLinesCore.StageToken("census lot=0x0908001D21C2C960") == "census", "token: first word");
        Check(CostLinesCore.StageToken("walk-house") == "walk-house", "token: one word kept");
        Check(CostLinesCore.StageToken(null) == "-" && CostLinesCore.StageToken("") == "-", "token: none -> dash");
        Check(CostLinesCore.StageToken(" x") == "-", "token: leading space -> dash");
        Check(CostLinesCore.StepLabel("walk-house", "walk-house-end complete=True") == "walk-house..walk-house-end", "label: from..to");
        Check(CostLinesCore.StepLabel("census lot=0x1", "census lot=0x1") == "census", "label: same stage once");
        Check(CostLinesCore.StepLabel("", "begin") == "-..begin", "label: no start stage");
        // max
        Check(CostLinesCore.NewMax(10, 11) && !CostLinesCore.NewMax(10, 10) && !CostLinesCore.NewMax(10, 9), "new max strictly greater");
        // line tails: appended fields, keys exact
        Check(CostLinesCore.StepTail(140123, "census..facts", 7) == " max-step-us=140123 max-step=census..facts steps=7", "step tail");
        Check(CostLinesCore.StepTail(0, null, 0) == " max-step-us=0 max-step=- steps=0", "step tail empty");
        Check(CostLinesCore.Ms(12345) == "12.3" && CostLinesCore.Ms(0) == "0.0", "ms one decimal");
        Check(CostLinesCore.MsTail(2500) == " ms=2.5", "ms tail");
        Check(CostLinesCore.WalkTail(2, 3, 1500000) == " walks=5 walk-ms=1500.0 walks-sliced=3", "walk tail");
        Check(CostLinesCore.WalkTail(0, 0, 0) == " walks=0 walk-ms=0.0 walks-sliced=0", "walk tail empty");
        Check(CostLinesCore.HookAText(1200, 34) == "hook-a calls=1200 walked=34", "hook A text");
        Console.WriteLine(sFails == 0 ? "costlines selftest: PASS" : "costlines selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

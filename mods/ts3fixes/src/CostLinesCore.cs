namespace Ts3Fixes
{
    // docs/1056 §3 step 1 (lane T3, 2026-12-22): cost lines and counters for clouding and far-Sim, read only, no behaviour change.
    // Pure text and arithmetic for the new fields (checked offline by tools/selftest/costlines). The game side only times and counts:
    //   - house walks (RcHouseLots unsliced, RcSlicedWalk sliced): walks= walk-ms= walks-sliced= on the clouded-savecomplete pass line;
    //   - the longest single step of every re-cloud op with its stage: max-step-us= max-step= steps= on the op's "recloud stage=done" line;
    //   - the sliced rcwalk-house cost line now holds the last slice (docs/1056 §4.9 blind spot);
    //   - ms= on "cloudedsaveload: mark source=save" and on the born-second-pass summary line;
    //   - Hook A (FarHold.cs): far-Sim tests and heap walk passes, one farhold line at world quit and on the farhold read-back line;
    //   - the 1 s clouded scan: "clouded: cost scan" and "clouded: cost cleararea" 60 s summaries (CxAdd, CloudedCost.cs).
    // Counters are registered as NAMES ONLY (docs/registry.md "(no slot)" row, docs/1056 §7): the laptops pick the slots. Until then
    // every slot below is kSlotTbd and CostCounter writes nothing; the values are kept in managed fields and printed on the lines.
    public static class CostLinesCore
    {
        // PLACEHOLDER: no counter slot reserved (names only, the Alienware picks the slots). A slot < 0 is never written.
        public const int kSlotTbd = -1;
        public const int kSlotHouseWalksUnsliced = kSlotTbd;   // name: rcwalkHouseUnsliced, household reach walks run in one call (RcHouseLots)
        public const int kSlotHouseWalksSliced = kSlotTbd;     // name: rcwalkHouseSliced, household reach walks finished in slices (RcSlicedWalk)
        public const int kSlotHouseWalkMaxUs = kSlotTbd;       // name: rcwalkHouseMaxUs, longest one-call household walk (us, max)
        public const int kSlotRcStepMaxUs = kSlotTbd;          // name: recloudStepMaxUs, longest single step of any re-cloud op (us, max)
        public const int kSlotHookACalls = kSlotTbd;           // name: hookACalls, Hook A far-Sim tests (FhsAny)
        public const int kSlotHookAWalks = kSlotTbd;           // name: hookAWalks, Hook A alarm-heap walk passes (FhsLoad from FhsDue)
        public const int kSlotScanMaxUs = kSlotTbd;            // name: cloudedScanMaxUs, longest 1 s clouded scan (us, max)
        public const int kSlotClearAreaScanMaxUs = kSlotTbd;   // name: cloudedScanClearAreaMaxUs, longest per-scan ClearArea total (us, max)

        // a counter slot is written only once it is real
        // mutant: ["placeholder slot written", "return slot >= 0;", "return true;"]
        public static bool SlotReal(int slot) { return slot >= 0; }

        // a long for an int counter, saturated (never negative, never wraps)
        // mutant: ["no upper clamp", "v > int.MaxValue ? int.MaxValue : ", ""]
        // mutant: ["negative kept", "v < 0 ? 0 : ", ""]
        public static int Sat(long v) { return v < 0 ? 0 : v > int.MaxValue ? int.MaxValue : (int)v; }

        // the stage token of an RcStage name: its first word ("census lot=0x.." -> "census"); "-" when none
        // mutant: ["whole stage kept", "int sp = stage.IndexOf(' ');", "int sp = -1;"]
        // mutant: ["empty stage not dashed", "if (stage == null || stage.Length == 0) return \"-\";", "if (stage == null) return \"-\";"]
        public static string StageToken(string stage)
        {
            if (stage == null || stage.Length == 0) return "-";
            int sp = stage.IndexOf(' ');
            return sp > 0 ? stage.Substring(0, sp) : sp == 0 ? "-" : stage;
        }

        // the label of one step: the stage it began in, and the last stage it reached when that differs ("walk-house..census")
        // mutant: ["to dropped", "a == b ? a : a + \"..\" + b", "a"]
        // mutant: ["from dropped", "a == b ? a : a + \"..\" + b", "b"]
        public static string StepLabel(string from, string to)
        {
            string a = StageToken(from), b = StageToken(to);
            return a == b ? a : a + ".." + b;
        }

        // a step time beats the op's longest so far
        // mutant: ["ties replace", "return us > maxUs;", "return us >= maxUs;"]
        // mutant: ["max inverted", "return us > maxUs;", "return us < maxUs;"]
        public static bool NewMax(long maxUs, long us) { return us > maxUs; }

        // appended to the op's "recloud stage=done ms=.." line
        // mutant: ["step key renamed", "\" max-step-us=\"", "\" maxstep-us=\""]
        // mutant: ["steps dropped", "+ \" steps=\" + steps", ""]
        public static string StepTail(long maxUs, string at, int steps)
        {
            return " max-step-us=" + maxUs + " max-step=" + (at == null || at.Length == 0 ? "-" : at) + " steps=" + steps;
        }

        // ms with one decimal, as the other clouded lines
        // mutant: ["us shown as ms", "(us / 1000.0)", "(us / 1.0)"]
        public static string Ms(long us) { return (us / 1000.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture); }

        // appended to a once-per-event line (cloudedsaveload mark, born-second-pass)
        public static string MsTail(long us) { return " ms=" + Ms(us); }

        // appended to the clouded-savecomplete pass line: house walks during the pass (unsliced + sliced), their us, and the sliced share
        // mutant: ["sliced walks not counted", "walks=\" + (unsliced + sliced)", "walks=\" + unsliced"]
        // mutant: ["walk key renamed", "\" walk-ms=\"", "\" walkms=\""]
        public static string WalkTail(int unsliced, int sliced, long walkUs)
        {
            return " walks=" + (unsliced + sliced) + " walk-ms=" + Ms(walkUs) + " walks-sliced=" + sliced;
        }

        // the Hook A line (world quit, and appended to the farhold read-back line)
        // mutant: ["walks shown as calls", "\" walked=\" + walks", "\" walked=\" + calls"]
        public static string HookAText(long calls, long walks) { return "hook-a calls=" + calls + " walked=" + walks; }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Fixes
{
    // spraytanresult (tuning kSprayTanResult, default off; docs/2104). EA bug fix, every Sim.
    //
    // DaySpa+GetSprayTanInRabbitHole [verified, decompiled]: InRabbitHole charges, runs the tanning stage and sets mTanType
    // (TanningBooth.ApplyTan) only when the stage completed; it returns early without a tan when the Sim cannot pay.
    // RabbitHoleInteraction.Run calls AfterExitingRabbitHole either way, and it shows the result by mTanType alone, whose
    // default is SprayTanType.Good (value 0). So a Sim whose spray tan was cancelled (or never paid for) walks out with the
    // "looks great" notice and the admiring check-out-self animation, and no tan. The sibling TanningBooth+GetSprayTan.Run
    // shows its result only inside `if (flag2)` (stage done).
    // Fix: before EA's InRabbitHole, mTanType gets a "no tan yet" mark (a value outside the enum); ApplyTan overwrites it.
    // AfterExitingRabbitHole with the mark still there skips EA's notice and animation and returns the base class's result
    // (RabbitHoleInteraction.AfterExitingRabbitHole: true). A completed tan (good or bad) is shown exactly as EA does. When
    // the switch is turned off between the two, the mark is put back to EA's default and EA's body runs (EA's result).
    // Swaps only when the switch is on at load (two methods of one interaction, once per spa visit).
    // Counters: [10055] notices skipped (no tan), [10056] would skip (switch off when the stay ends), [10057] errors,
    // [10058] tans applied (EA's result shown). Check: SprayTanResultCheck; self-check tools/selftest/spraytanresult.
    public static partial class Fixes
    {
        static readonly FieldInfo sStTanType = typeof(DaySpa.GetSprayTanInRabbitHole).GetField("mTanType", kInstAll);
        const TanningBooth.SprayTanType kStNoTan = (TanningBooth.SprayTanType)(-1);

        static void ApplySprayTanResult()
        {
            if (!Instantiator.kSprayTanResult) return;
            if (sStTanType == null) { AppliedLog().Add("spraytanresult: DaySpa.GetSprayTanInRabbitHole.mTanType not found, not patched"); return; }
            Patch(typeof(DaySpa.GetSprayTanInRabbitHole), "InRabbitHole", typeof(StResultHook), "InHook", "InOrig");
            Patch(typeof(DaySpa.GetSprayTanInRabbitHole), "AfterExitingRabbitHole", typeof(StResultHook), "AfterHook", "AfterOrig");
        }

        // Harness check (repro spraytanresult-check): the pure decision for a cancelled tan and a completed one.
        public static object SprayTanResultCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "spraytanresult: skipped 10055=" + c[10055] + ", would 10056=" + c[10056] + ", errors 10057=" + c[10057] + ", applied 10058=" + c[10058];
            if (what == "result") return counters;
            if (what != "run") return "spraytanresult <run|result>";
            bool on = ShortcutOn("spraytanresult");
            int cancelled = SprayTanResultCore.Decide(on, true), done = SprayTanResultCore.Decide(on, false);
            bool fixedOk = cancelled == SprayTanResultCore.kSkip && done == SprayTanResultCore.kEa;
            return "spraytanresult check (switch " + (on ? "on" : "off") + "): cancelled tan -> " + (cancelled == SprayTanResultCore.kSkip ? "no notice" : "success notice")
                + ", completed tan -> " + (done == SprayTanResultCore.kEa ? "EA" : "changed") + "; verdict: " + (fixedOk ? "FIXED" : "BROKEN") + "; " + counters;
        }

        public class StResultHook
        {
            // The mark is set with the switch off too (repro-1221): EA's InRabbitHole never reads mTanType before ApplyTan, and
            // AfterHook puts EA's default back when the switch is off, so the off path counts would [10056] and runs EA's body.
            public bool InHook()
            {
                try { sStTanType.SetValue((object)this, kStNoTan); } catch (Exception) { PatchCounters()[10057]++; }
                return InOrig();
            }
            public bool InOrig() { return false; } // receives DaySpa+GetSprayTanInRabbitHole.InRabbitHole's original body

            public bool AfterHook()
            {
                int d = SprayTanResultCore.kEa;
                try
                {
                    bool marked = (TanningBooth.SprayTanType)sStTanType.GetValue((object)this) == kStNoTan;
                    d = SprayTanResultCore.Decide(ShortcutOn("spraytanresult"), marked);
                    if (d == SprayTanResultCore.kWould) sStTanType.SetValue((object)this, TanningBooth.SprayTanType.Good);  // EA's default back
                }
                catch (Exception) { PatchCounters()[10057]++; d = SprayTanResultCore.kEa; }
                if (d == SprayTanResultCore.kSkip) { PatchCounters()[10055]++; return true; }  // RabbitHoleInteraction.AfterExitingRabbitHole's result
                PatchCounters()[d == SprayTanResultCore.kWould ? 10056 : 10058]++;
                return AfterOrig();
            }
            public bool AfterOrig() { return false; } // receives DaySpa+GetSprayTanInRabbitHole.AfterExitingRabbitHole's original body
        }
    }
}

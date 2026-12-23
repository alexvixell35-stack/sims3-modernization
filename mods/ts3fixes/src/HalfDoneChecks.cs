using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // docs/12339 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HalfDoneCheck run: every hook is in, and the loaded numbers of the synthesizer upgrade.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object HalfDoneCheck(string what)
        {
            if (what == "result")
                return HfdLine("karaokeupgrade", kHfdKaraoke) + "\n" + HfdLine("paintingstuck", kHfdPaint) + "\n" + HfdLine("botstationoff", kHfdStation) + "\n" + HfdLine("routineupgrade", kHfdRoutine);
            if (what != "run") return "halfdone <run|result>";
            string gone = HfdMissing(typeof(UfaHook)) + HfdMissing(typeof(HfdPercentHook)) + HfdMissing(typeof(HfdRemainHook)) + HfdMissing(typeof(HfdNaniteHook)) + HfdMissing(typeof(HfdChipHook)) + HfdMissing(typeof(HfdRoutineHook));
            Handiness.UpgradeTuning t = KaraokeMachine.kUpgradeTuningSingingSynth;
            bool rules = HfdOtherSpeed(480f, 240f) && !HfdOtherSpeed(480f, 480f) && !HfdOtherSpeed(0f, 480f);
            return "halfdone check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; synthesizer upgrade " + t.UpgradeTime + " minutes, bad failure " + t.BadFailureChance + "; verdict: " + (gone.Length == 0 && rules && t.UpgradeTime > 0f ? "OK" : "UNEXPECTED");
        }

        static string HfdMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string HfdLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

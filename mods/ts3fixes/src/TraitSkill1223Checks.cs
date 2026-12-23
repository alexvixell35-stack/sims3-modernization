namespace Ts3Fixes
{
    // docs/12350 harness check. Changes nothing.
    public static partial class Fixes
    {
        // TraitSkill1223Check run: every hook is in, and the sums are worked out right (EA's shipped 0.1 and 0.25; 15).
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object TraitSkill1223Check(string what)
        {
            if (what == "result") return BtskLine("bandtraitskill", kBtskBand) + "\n" + BtskLine("avantgardeskill", kBtskArt);
            if (what != "run") return "traitskill <run|result>";
            string gone = BtskMissing(typeof(BtskGainHook)) + BtskMissing(typeof(BtskLoseHook)) + BtskMissing(typeof(BtskReadHook));
            const float a = 0.1f, v = 0.25f;
            bool rules = BtskIs(BtskStep(true, 0f, v, a), v) && BtskIs(BtskStep(true, a, v, a), v) && BtskStep(true, v, v, a) == 0f && BtskStep(true, a + v, v, a) == 0f
                && BtskIs(BtskStep(true, 0.7f, v, a), v) && BtskIs(BtskStep(true, float.NaN, v, a), v)
                && BtskIs(BtskStep(false, v, v, a), -v) && BtskIs(BtskStep(false, a + v, v, a), -v) && BtskStep(false, 0f, v, a) == 0f && BtskStep(false, a, v, a) == 0f && BtskIs(BtskStep(false, 0.7f, v, a), -v)
                && BtskIs(BtskRepair(0f, false, true, a, v), v) && BtskIs(BtskRepair(v, false, false, a, v), -v) && BtskIs(BtskRepair(v, true, false, a, v), a - v) && BtskRepair(a + v, true, true, a, v) == 0f
                && BtskRepair(0.7f, false, true, a, v) == 0f && BtskRepair(float.NaN, false, true, a, v) == 0f && BtskRepair(0f, false, false, a, v) == 0f
                && BtskIs(BtskPercent(14f, 15f), 0.15f) && BtskIs(BtskPercent(14.25f, 15f), 0.4f) && BtskPercent(1f, 15f) == 1f && BtskPercent(0.15f, 1.15f) == 0.15f && BtskPercent(2f, 3f) == 2f;
            return "traitskill check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string BtskMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string BtskLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2]
                + (sw == "bandtraitskill" ? ", repaired after a load " + kBtskHealed + "=" + c[kBtskHealed] : "");
            DiagLine(line);
            return line;
        }
    }
}

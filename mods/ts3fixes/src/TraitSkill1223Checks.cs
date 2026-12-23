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
            string gone = BtskMissing(typeof(BtskGainHook)) + BtskMissing(typeof(BtskLoseHook)) + BtskMissing(typeof(BtskLearnHook)) + BtskMissing(typeof(BtskReadHook));
            const float a = 0.1f, v = 0.25f;
            const float l = 0.033f;  // a level of Logic, as shipped
            bool rules = BtskHas(0f, a, v, l, -1) == 0 && BtskHas(a, a, v, l, 10) == 1 && BtskHas(v, a, v, l, 10) == 2 && BtskHas(a + v, a, v, l, 10) == 3
                && BtskHas(3 * l, a, v, l, 10) == 0 && BtskHas(v + 3 * l, a, v, l, 10) == 2 && BtskHas(v + 3 * l, a, v, l, 2) == -1 && BtskHas(0.7f, a, v, l, 10) == -1 && BtskHas(float.NaN, a, v, l, 10) == -1
                && BtskHas(v, a, v, v, 1) == -1 && BtskHas(v, v, v, l, 0) == -1 && BtskHas(1.5f, a, v, l, 10) == -1
                && BtskIs(BtskStep(true, 0, 2, v), v) && BtskIs(BtskStep(true, 1, 2, v), v) && BtskStep(true, 2, 2, v) == 0f && BtskStep(true, 3, 2, v) == 0f && BtskIs(BtskStep(true, -1, 2, v), v)
                && BtskIs(BtskStep(false, 2, 2, v), -v) && BtskIs(BtskStep(false, 3, 2, v), -v) && BtskStep(false, 0, 2, v) == 0f && BtskStep(false, 1, 2, v) == 0f && BtskIs(BtskStep(false, -1, 2, v), -v)
                && BtskIs(BtskRepair(0, 2, a, v), v) && BtskIs(BtskRepair(2, 0, a, v), -v) && BtskIs(BtskRepair(2, 1, a, v), a - v) && BtskRepair(3, 3, a, v) == 0f && BtskRepair(0, 0, a, v) == 0f && BtskRepair(-1, 2, a, v) == 0f
                && BtskIs(BtskPercent(14f, 15f), 0.15f) && BtskIs(BtskPercent(14.25f, 15f), 0.4f) && BtskPercent(1f, 15f) == 1f && BtskPercent(0.15f, 1.15f) == 0.15f && BtskPercent(2f, 3f) == 2f && BtskPercent(11f, 12f) == 11f;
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

namespace Ts3Fixes
{
    // docs/12351 harness check. Changes nothing.
    public static partial class Fixes
    {
        // TraitPlacesCheck run: every hook is in, and the pure rule.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object TraitPlacesCheck(string what)
        {
            if (what == "result") return TplqLine("suavesellershops", kTplqSuave) + "\n" + TplqLine("botsellertraits", kTplqBot) + "\n" + TplqLine("storeoventraits", kTplqBurn) + "\n" + TplqLine("storeovenquality", kTplqMeal);
            if (what != "run") return "traitplaces <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(TplqBookHook), typeof(TplqComicHook), typeof(TplqRelicHook), typeof(TplqNectarHook), typeof(TplqBotHook),
                typeof(TplqOvenBurnHook), typeof(TplqGrillBurnHook), typeof(TplqOvenMealHook), typeof(TplqGrillMealHook) })
                if (EpSwapCount(t) <= 0) gone += " " + t.Name;
            bool rules = TplqSuave(200, 1.25f) == 250 && TplqSuave(2, 1.25f) == 3 && TplqSuave(0, 1.25f) == 1
                && TplqSuave(200, 1.25f, 0) == 250 && TplqSuave(200, 1.25f, 230) == 230 && TplqSuave(200, 1.25f, 300) == 250 && TplqSuave(200, 1.25f, 150) == 200
                && TplqBotLimit(1000, 1.25f, 1500, 1f, 0f) == 1250 && TplqBotLimit(1000, 1.25f, 1500, 1f, 0.5f) == 1000 && TplqBotLimit(1000, 1.25f, 1500, 1f, 0.25f) == 1200
                && TplqBotLimit(1000, 1.25f, 1500, 2f, 0f) == 1000;
            return "traitplaces check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string TplqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // docs/12346 harness check. Changes nothing.
    public static partial class Fixes
    {
        // StoreWishCheck run: every hook is in, and the pure rule.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object StoreWishCheck(string what)
        {
            if (what == "result") return StwqLine("storecookwish", kStwqCook) + "\n" + StwqLine("djrequesttip", kStwqTip) + "\n" + StwqLine("wellangler", kStwqWell);
            if (what != "run") return "storewish <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(StwqOvenHook), typeof(StwqFryerHook), typeof(StwqLevelHook), typeof(StwqTipHook), typeof(StwqWellHook) })
                if (EpSwapCount(t) <= 0) gone += " " + t.Name;
            bool rules = StwqShorter(0f, 40f, 0.5f) == 20f && StwqShorter(20f, 60f, 0.5f) == 40f && StwqShorter(20f, 20f, 0.5f) == 20f;
            return "storewish check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string StwqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

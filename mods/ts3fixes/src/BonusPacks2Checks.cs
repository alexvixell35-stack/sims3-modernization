namespace Ts3Fixes
{
    // docs/12354 harness check. Changes nothing.
    public static partial class Fixes
    {
        // BonusPacks2Check run: every hook is in, the seven orders are found, and the pure rule.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object BonusPacks2Check(string what)
        {
            if (what == "result") return BpkLine("neatcleanpacks", kBpkNeat) + "\n" + BpkLine("routinerepairshock", kBpkShock) + "\n" + BpkLine("brushmasterdrawing", kBpkDraw);
            if (what != "run") return "bonuspacks2 <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(BpkCleanHook), typeof(BpkRepairHook), typeof(BpkSketchHook), typeof(BpkDraftHook) })
                if (EpSwapCount(t) <= 0) gone += " " + t.Name;
            int orders = 0;
            foreach (System.Type t in sBpkClean) if (t != null) orders++;
            bool rules = BpkWork(3f, true) == 6f && BpkWork(3f, false) == 3f && !BpkIsLateCleaning(typeof(BpkCleanHook));
            return "bonuspacks2 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; cleaning orders " + orders + " of 7; rules " + (rules ? "right" : "wrong")
                + "; verdict: " + (gone.Length == 0 && rules && orders == 7 ? "OK" : "UNEXPECTED");
        }

        static string BpkLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

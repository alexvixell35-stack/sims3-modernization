namespace Ts3Fixes
{
    // docs/12356 harness check. Changes nothing.
    public static partial class Fixes
    {
        // SleepResetCheck run: every hook is in, and the decisions on made-up rows.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object SleepResetCheck(string what)
        {
            if (what == "result") return SrzLine("trancesleepplaces", kSrzSleep) + "\n" + SrzLine("hypnoreset", kSrzHypno) + "\n" + SrzLine("tentwoohooreset", kSrzTent);
            if (what != "run") return "sleepreset <run|result>";
            string gone = SrzMissing(typeof(SrzTreeHook)) + SrzMissing(typeof(SrzResortHook)) + SrzMissing(typeof(SrzHypnoHook)) + SrzMissing(typeof(SrzTentHook));
            bool rules = SrzFactor(false, false, 2f, 3f) == 1f && SrzFactor(true, false, 2f, 3f) == 2f && SrzFactor(false, true, 2f, 3f) == 3f && SrzFactor(true, true, 2f, 3f) == 6f
                && SrzCutOff(true, false, true) && !SrzCutOff(false, false, true) && !SrzCutOff(true, true, true) && !SrzCutOff(true, false, false);
            return "sleepreset check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string SrzMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string SrzLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

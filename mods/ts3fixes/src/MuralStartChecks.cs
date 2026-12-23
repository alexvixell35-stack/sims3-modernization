namespace Ts3Fixes
{
    // docs/12358 harness check. Changes nothing.
    public static partial class Fixes
    {
        // MuralStartCheck run: every hook is in, and the decisions on made-up rows.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object MuralStartCheck(string what)
        {
            if (what == "result") return MsoLine("muralstartover", kMsoMural) + "\n" + MsoLine("cowplantlure", kMsoCow);
            if (what != "run") return "muralstart <run|result>";
            string gone = MsoMissing(typeof(MsoClickHook)) + MsoMissing(typeof(MsoBeginHook)) + MsoMissing(typeof(MsoCowResetHook)) + MsoMissing(typeof(MsoCowLureHook));
            bool rules = MsoKeeps(2, false, true) && MsoKeeps(0, true, true) && !MsoKeeps(0, false, true) && !MsoKeeps(2, false, false)
                && MsoBegins(true, false, 0) && !MsoBegins(true, true, 0) && !MsoBegins(true, false, 1) && !MsoBegins(false, false, 0);
            return "muralstart check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string MsoMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string MsoLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

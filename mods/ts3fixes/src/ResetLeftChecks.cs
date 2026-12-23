namespace Ts3Fixes
{
    // docs/12349 harness check. Changes nothing.
    public static partial class Fixes
    {
        // ResetLeftCheck run: every hook is in, and the two decisions on made-up rows.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object ResetLeftCheck(string what)
        {
            if (what == "result") return RsnLine("spongebathreset", kRsnBath) + "\n" + RsnLine("gymathletic", kRsnGym) + "\n" + RsnLine("fireworksreset", kRsnFire);
            if (what != "run") return "resetleft <run|result>";
            string gone = RsnMissing(typeof(RsnBathHook)) + RsnMissing(typeof(RsnGymHook)) + RsnMissing(typeof(RsnResetHook));
            bool rules = RsnCutOff(true, true, true) && !RsnCutOff(false, true, true) && !RsnCutOff(true, false, true) && !RsnCutOff(true, true, false)
                && RsnTwice(0.5f, 0f, 0.5f) == 0.5f && RsnTwice(0.75f, 0.25f, 0.5f) == 0.5f && RsnTwice(0f, 0f, 0.5f) == 0f && RsnTwice(0.25f, 0.25f, 0.5f) == 0f;
            return "resetleft check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string RsnMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string RsnLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

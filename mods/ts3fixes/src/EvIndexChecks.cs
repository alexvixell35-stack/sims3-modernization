namespace Ts3Fixes
{
    // evindex harness check (docs/3404). Read-only.
    public static partial class Fixes
    {
        //   result  "evindex result (switch on|off): would 34040=, fixed 34041=, errors 34042=, skipped 34043=, rebuilds 34044="
        //   (also to ts3native.log)
        public static object EvIndexCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("evindex");
            string line = "evindex result (switch " + (on ? "on" : "off") + "): would 34040=" + c[kEiWould] + ", fixed 34041=" + c[kEiFixed] + ", errors 34042=" + c[kEiErrors]
                + ", skipped 34043=" + c[kEiSkipped] + ", rebuilds 34044=" + c[kEiRebuilds];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // ifoffspring harness check (docs/3402). Read-only.
    public static partial class Fixes
    {
        //   result  "ifoffspring result (switch on|off): would 34020=, fixed 34021=, errors 34022=" (also to ts3native.log)
        public static object IfOffspringCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("ifoffspring");
            string line = "ifoffspring result (switch " + (on ? "on" : "off") + "): would 34020=" + c[kIfoWould] + ", fixed 34021=" + c[kIfoFixed] + ", errors 34022=" + c[kIfoErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

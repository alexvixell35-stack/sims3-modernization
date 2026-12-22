namespace Ts3Fixes
{
    // harpcomp harness check (docs/3403). Read-only.
    public static partial class Fixes
    {
        //   result  "harpcomp result (switch on|off): would 34030=, fixed 34031=, errors 34032=" (also to ts3native.log)
        public static object HarpCompCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("harpcomp");
            string line = "harpcomp result (switch " + (on ? "on" : "off") + "): would 34030=" + c[kHcWould] + ", fixed 34031=" + c[kHcFixed] + ", errors 34032=" + c[kHcErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

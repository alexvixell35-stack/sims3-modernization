namespace Ts3Fixes
{
    // malebirthrepush harness check (docs/5002). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MaleBirthRepushCheck run: the pure rows of the fix's decision.
        //   result  one line "malebirthrepush result (switch on|off): would 43621=, fixed 43620=, errors 43622=" (also to ts3native.log)
        public static object MaleBirthRepushCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("malebirthrepush");
            if (what == "result")
            {
                string line = "malebirthrepush result (switch " + (on ? "on" : "off") + "): would 43621=" + c[43621] + ", fixed 43620=" + c[43620]
                    + ", errors 43622=" + c[43622] + ", cleanup 43623=" + c[43623] + ", pass 43624=" + c[43624] + ", spent 43625=" + c[43625];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "malebirthrepush <run|result>";
            bool rows = MbrAction(true, true, true, 1f, false, 0) == 2 && MbrAction(false, true, true, 1f, false, 0) == 1 && MbrAction(true, true, true, 1f, true, 0) == 0 && MbrAction(true, true, false, 1f, false, 0) == 0 && MbrAction(true, true, true, 30f, false, 0) == 0 && MbrAction(true, false, true, 1f, false, 0) == 0 && MbrAction(true, true, true, 1f, false, kMbrRetries) == 3;
            return "malebirthrepush check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

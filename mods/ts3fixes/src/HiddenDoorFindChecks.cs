namespace Ts3Fixes
{
    // hiddendoorfind harness check (docs/4602). Read-only.
    public static partial class Fixes
    {
        //   run     pure rows (HdfCase).
        //   result  one line "hiddendoorfind result (switch on|off): would 41251=n, fixed 41250=n, no-selected would 41253=n,
        //           fixed 41252=n, errors 41254=n" (also to ts3native.log for the queue's logRequire)
        public static object HiddenDoorFindCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "hiddendoorfind result (switch " + (ShortcutOn("hiddendoorfind") ? "on" : "off") + "): would 41251=" + c[kHdfWould] + ", fixed 41250=" + c[kHdfDropped]
                    + ", no-selected would 41253=" + c[kHdfNoSelWould] + ", fixed 41252=" + c[kHdfNoSel] + ", errors 41254=" + c[kHdfErr];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hiddendoorfind <run|result>";
            bool rows = HdfCase(true, true, true) == 0 && HdfCase(false, true, true) == 1 && HdfCase(false, true, false) == 1 && HdfCase(false, false, true) == 0
                && HdfCase(false, false, false) == 2;
            return "hiddendoorfind check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

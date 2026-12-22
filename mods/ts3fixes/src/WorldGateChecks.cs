namespace Ts3Fixes
{
    // tombfogskip / scubalotskip harness check (docs/3201). Read-only.
    public static partial class Fixes
    {
        // WorldGateCheck run: the content-bit rule (a tomb table sets bit 1, a diving lot bit 2, both both, none 0) and the
        //   world state ("ready, live, dirty, content").
        //   result  one line "worldgate result (switches on|off, on|off): scans 32808=, content 32809=, tomb skipped 32810=,
        //           tomb would 32811=, tomb errors 32812=, scuba skipped 32813=, scuba would 32814=, scuba errors 32815=,
        //           wcf errors 32816=" (also to ts3native.log for the queue's logRequire)
        public static object WorldGateCheck(string what)
        {
            int[] c = PatchCounters();
            bool tf = ShortcutOn("tombfogskip"), sl = ShortcutOn("scubalotskip");
            string sw = "(switches " + (tf ? "on" : "off") + ", " + (sl ? "on" : "off") + ")";
            string counts = "scans 32808=" + c[kWcfScans] + ", content 32809=" + c[kWcfBits] + ", tomb skipped 32810=" + c[kTfSkip]
                + ", tomb would 32811=" + c[kTfSkip + 1] + ", tomb errors 32812=" + c[kTfSkip + 2] + ", scuba skipped 32813=" + c[kSlSkip]
                + ", scuba would 32814=" + c[kSlSkip + 1] + ", scuba errors 32815=" + c[kSlSkip + 2] + ", wcf errors 32816=" + c[kWcfErrors];
            if (what == "result")
            {
                string line = "worldgate result " + sw + ": " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "worldgate <run|result>";
            bool rows = WcfLotBits(false, false) == 0 && WcfLotBits(true, false) == kWcfTombs && WcfLotBits(false, true) == kWcfDiving
                && WcfLotBits(true, true) == (kWcfTombs | kWcfDiving);
            return "worldgate check " + sw + ": rows=" + rows + "; " + WcfState() + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
        }
    }
}

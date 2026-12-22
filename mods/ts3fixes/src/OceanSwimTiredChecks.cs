namespace Ts3Fixes
{
    // oceanswimtired harness check (docs/2690). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // OceanSwimTiredCheck run: the rule rows (refuse only an autonomous, not yet swimming, tired Sim whose EA test passed,
        //   switch on) plus whether the hook target exists.
        //   result  one line "oceanswimtired result (switch on|off): would 28952=, fixed 28950=, fixed hh 28951=, errors 28953="
        //           (also to ts3native.log for the queue's logRequire)
        public static object OceanSwimTiredCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "oceanswimtired result (switch " + (ShortcutOn("oceanswimtired") ? "on" : "off") + "): would " + kOstWould + "=" + c[kOstWould]
                    + ", fixed " + kOstNpc + "=" + c[kOstNpc] + ", fixed hh " + kOstHh + "=" + c[kOstHh] + ", errors " + kOstErrors + "=" + c[kOstErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oceanswimtired <run|result>";
            bool on = ShortcutOn("oceanswimtired");
            bool rows = OstRefuse(true, true, false, true, true) && !OstRefuse(false, true, false, true, true) && !OstRefuse(true, false, false, true, true)
                && !OstRefuse(true, true, true, true, true) && !OstRefuse(true, true, false, false, true) && !OstRefuse(true, true, false, true, false)
                && OstMermaid(true, true) && !OstMermaid(true, false) && !OstMermaid(false, true);
            string verdict = !rows || sOstDef == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "oceanswimtired check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", target " + (sOstDef != null ? "found" : "missing")
                + "; verdict: " + verdict + "; would " + c[kOstWould] + ", fixed " + c[kOstNpc] + ", fixed hh " + c[kOstHh] + ", errors " + c[kOstErrors];
        }
    }
}

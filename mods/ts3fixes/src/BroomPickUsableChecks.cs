using System.Collections.Generic;

namespace Ts3Fixes
{
    // broompickusable harness check (docs/2526). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BroomPickUsableCheck run: the second-pass list drops the brooms and keeps the order; no second pass for a list with
        //   no broom or only brooms.
        //   result  counters 14100 would, 13330 fixed (found), 13332 errors, 13331 none; also written to ts3native.log
        public static object BroomPickUsableCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "broompickusable: would 14100=" + c[kBpuWould] + ", found 13330=" + c[13330] + ", none 13331=" + c[13331] + ", errors 13332=" + c[13332];
            if (what == "result")
            {
                string line = "broompickusable result (switch " + (ShortcutOn("broompickusable") ? "on" : "off") + "): would " + kBpuWould + "=" + c[kBpuWould]
                    + ", fixed " + kBpuFound + "=" + c[kBpuFound] + ", errors " + kBpuErrors + "=" + c[kBpuErrors] + ", none " + kBpuNone + "=" + c[kBpuNone];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "broompickusable <run|result>";
            bool on = ShortcutOn("broompickusable");
            System.Predicate<string> b = delegate(string v) { return v.StartsWith("broom"); };
            List<string> mixed = new List<string>(new string[] { "broomkid", "car1", "broomadult", "bike" });
            List<string> rest = BpuWithoutBrooms(mixed, b);
            bool rows = rest != null && rest.Count == 2 && rest[0] == "car1" && rest[1] == "bike"
                && BpuWithoutBrooms(new List<string>(new string[] { "car1", "bike" }), b) == null
                && BpuWithoutBrooms(new List<string>(new string[] { "broomkid" }), b) == null
                && BpuWithoutBrooms<string>(null, b) == null;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "broompickusable check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

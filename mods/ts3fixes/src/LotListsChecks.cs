using System;

namespace Ts3Fixes
{
    // Harness check of LotLists.cs (docs/12575): result = the counters; first = the object searches went in before every other tuned fix, and the call box hook was accepted.
    public static partial class Fixes
    {
        public static object LotlistsCheck(string what)
        {
            if (what == "first")
            {
                // the searches it rides on, from the check of AbsentQuery.cs, and its own hook
                string q = AbsentqueryCheck("first") as string;
                string f = "lotlists first (switch " + (ShortcutOn("lotlists") ? "on" : "off") + "): searches ready " + sAbqReady + ", call box ready " + sLlsBoxReady + "; [" + q.Substring(0, q.IndexOf("; verdict", StringComparison.Ordinal))
                    + "]; verdict: " + (q.EndsWith("NOCASE", StringComparison.Ordinal) ? "NOCASE" : q.EndsWith("FIXED", StringComparison.Ordinal) && sLlsBoxReady ? "FIXED" : "BROKEN");
                DiagLine(f);
                return f;
            }
            if (what != "result") return "lotlists <result|first>";
            int[] c = PatchCounters();
            string line = "lotlists result (switch " + (ShortcutOn("lotlists") ? "on" : "off") + "): would " + kLlsSlot + "=" + c[kLlsSlot] + ", fixed " + (kLlsSlot + 1) + "=" + c[kLlsSlot + 1] + ", errors " + (kLlsSlot + 2) + "=" + c[kLlsSlot + 2]
                + ", compared " + c[kLlsSlot + 3] + ", differed " + c[kLlsSlot + 4] + ", other order " + c[kLlsSlot + 5] + ", call box " + c[kLlsSlot + 6] + ", Sims " + c[kLlsSlot + 7] + (sLlsOff ? ", STOPPED" : "");
            DiagLine(line);
            return line;
        }
    }
}

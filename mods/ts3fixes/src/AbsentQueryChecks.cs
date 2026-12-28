using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Harness check of AbsentQuery.cs (docs/12574): result = the counters; kinds = the kinds remembered as absent.
    public static partial class Fixes
    {
        public static object AbsentqueryCheck(string what)
        {
            if (what == "kinds")
            {
                List<string> l = new List<string>();
                foreach (Type k in sAbqAbsent.Keys) l.Add(k.Name);
                l.Sort(StringComparer.Ordinal);
                return "absentquery kinds " + l.Count + " of " + sAbqSeen.Count + " classes seen, none = " + sAbqNullWorld + "/" + sAbqNullLot + (sAbqOff ? ", STOPPED" : "") + ": " + string.Join(" ", l.ToArray());
            }
            if (what != "result") return "absentquery <result|kinds>";
            int[] c = PatchCounters();
            string line = "absentquery result (switch " + (ShortcutOn("absentquery") ? "on" : "off") + "): would " + kAbqSlot + "=" + c[kAbqSlot] + ", fixed " + (kAbqSlot + 1) + "=" + c[kAbqSlot + 1] + ", errors " + (kAbqSlot + 2) + "=" + c[kAbqSlot + 2]
                + ", compared " + c[kAbqSlot + 3] + ", differed " + c[kAbqSlot + 4] + ", kinds " + sAbqAbsent.Count + ", learned " + c[kAbqSlot + 6];
            DiagLine(line);
            return line;
        }
    }
}

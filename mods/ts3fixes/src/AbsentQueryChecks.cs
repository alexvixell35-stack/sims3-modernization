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
            if (what == "first")
            {
                // the order in which the hooks went in, from this start's own list
                List<object> l = AppliedLog();
                int tuned = -1, hook = -1, ok = 0;
                for (int i = 0; i < l.Count; i++)
                {
                    string s = l[i] as string;
                    if (s == null) continue;
                    if (tuned < 0 && s.StartsWith("tuned: tuning-gated patches", StringComparison.Ordinal)) tuned = i;
                    if (tuned < 0) continue;  // hooks on the engine's own class of the same name went in before
                    if (!s.StartsWith("Queries.", StringComparison.Ordinal)) continue;
                    if (hook < 0) hook = i;
                    if (i < hook + 4 && s.EndsWith(": ok", StringComparison.Ordinal)) ok++;
                }
                string f = "absentquery first (switch " + (ShortcutOn("absentquery") ? "on" : "off") + "): ready " + sAbqReady + ", searches hooked " + ok + " of 4, place after the start of the list " + (tuned < 0 || hook < 0 ? -1 : hook - tuned)
                    + "; verdict: " + (tuned < 0 ? "NOCASE" : sAbqReady && ok == 4 && hook == tuned + 1 ? "FIXED" : "BROKEN");
                DiagLine(f);
                return f;
            }
            if (what != "result") return "absentquery <result|kinds|first>";
            int[] c = PatchCounters();
            string line = "absentquery result (switch " + (ShortcutOn("absentquery") ? "on" : "off") + "): would " + kAbqSlot + "=" + c[kAbqSlot] + ", fixed " + (kAbqSlot + 1) + "=" + c[kAbqSlot + 1] + ", errors " + (kAbqSlot + 2) + "=" + c[kAbqSlot + 2]
                + ", compared " + c[kAbqSlot + 3] + ", differed " + c[kAbqSlot + 4] + ", kinds " + sAbqAbsent.Count + ", learned " + c[kAbqSlot + 6];
            DiagLine(line);
            return line;
        }
    }
}

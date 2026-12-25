namespace Ts3Fixes
{
    // uniqueobjectback / uniqueobjecthome / uniqueobjectfamily harness checks (docs/12402). Read-only.
    public static partial class Fixes
    {
        static object UqoReport(string name, string what, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            bool rows = UqoRate(true, false, true, true, false) == kUqoKeep && UqoRate(true, false, true, false, false) == kUqoOther && UqoRate(true, false, false, false, false) == kUqoKeep
                && UqoRate(false, true, false, false, false) == kUqoOther && UqoRate(false, false, false, false, false) == kUqoKeep && UqoRate(true, false, true, false, true) == kUqoKeep;
            return head + "rows " + rows + ", hooks " + (sUqoSwaps == 3) + "; verdict: " + (rows && sUqoSwaps == 3 ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object UniqueObjectBackCheck(string what)
        {
            int[] c = PatchCounters();
            return UqoReport("uniqueobjectback", what, "would 119641=" + c[kUqoBackWould] + ", fixed 119642=" + c[kUqoBackFixed] + ", errors 119643=" + c[kUqoBackErrors]);
        }

        public static object UniqueObjectHomeCheck(string what)
        {
            int[] c = PatchCounters();
            return UqoReport("uniqueobjecthome", what, "would 119651=" + c[kUqoHomeWould] + ", fixed 119652=" + c[kUqoHomeFixed] + ", errors 119653=" + c[kUqoHomeErrors]);
        }

        public static object UniqueObjectFamilyCheck(string what)
        {
            int[] c = PatchCounters();
            return UqoReport("uniqueobjectfamily", what, "would 119656=" + c[kUqoFamWould] + ", fixed 119657=" + c[kUqoFamFixed] + ", errors 119658=" + c[kUqoFamErrors]);
        }
    }
}

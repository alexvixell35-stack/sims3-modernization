namespace Ts3Fixes
{
    // Harness checks of VisitMourn.cs (docs/12564). Read-only.
    public static partial class Fixes
    {
        static string VmLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object GardenpraiseCheck(string what)
        {
            return what == "result" ? VmLine("gardenpraise", kVmGarden) : "gardenpraise <result>";
        }

        // run: the pure rows; result: the counters (also to ts3native.log)
        public static object HousematemournCheck(string what)
        {
            if (what == "result") return VmLine("housematemourn", kVmMourn);
            if (what != "run") return "housematemourn <run|result>";
            bool rows = VmMourns(false, true, true, true, false, false) && !VmMourns(true, true, true, true, false, false) && !VmMourns(false, false, true, true, false, false)
                && !VmMourns(false, true, false, true, false, false) && !VmMourns(false, true, true, false, false, false)
                && !VmMourns(false, true, true, true, true, false) && !VmMourns(false, true, true, true, false, true);
            return "housematemourn check (switch " + (ShortcutOn("housematemourn") ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("housematemourn") ? "FIXED" : "BROKEN");
        }
    }
}

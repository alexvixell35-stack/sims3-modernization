namespace Ts3Fixes
{
    // Harness check of CasPlay.cs (docs/12510).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object CasPlayCheck(string what, string sw)
        {
            int slot = sw == "casagekeep" ? kCplAge : sw == "petgearkeep" ? kCplGear : 0;
            if (what != "result" || slot == 0) return "CasPlayCheck result <casagekeep|petgearkeep>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // Harness check of FaceSurgery.cs (docs/12505).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object FaceSurgeryCheck(string what, string sw)
        {
            int slot = sw == "surgeryspecial" ? kFsgSpecial : sw == "surgeryrestore" ? kFsgRestore : 0;
            if (what != "result" || slot == 0) return "FaceSurgeryCheck result <surgeryspecial|surgeryrestore>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

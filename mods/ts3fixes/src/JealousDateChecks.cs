namespace Ts3Fixes
{
    // Harness check of JealousDate.cs (docs/12475).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object JealousDateCheck(string what, string sw)
        {
            int slot = sw == "datecallatwork" ? kJldCall : sw == "accusetraitswap" ? kJldSwap : sw == "pdaaccuse" ? kJldPda : sw == "textbreakforeign" ? kJldText : 0;
            if (what != "result" || slot == 0) return "JealousDateCheck result <datecallatwork|accusetraitswap|pdaaccuse|textbreakforeign>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // Harness check of CasBaby.cs (docs/12480).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object CasBabyCheck(string what, string sw)
        {
            int slot = sw == "petgeneticstree" ? kCbgTree : sw == "babydnasex" ? kCbgSex : sw == "babydnatest" ? kCbgTest : sw == "babydnahair" ? kCbgHair : sw == "eyesnotloaded" ? kCbgEyes : sw == "genesseed" ? kCbgSeed : 0;
            if (what != "result" || slot == 0) return "CasBabyCheck result <petgeneticstree|babydnasex|babydnatest|babydnahair|eyesnotloaded|genesseed>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

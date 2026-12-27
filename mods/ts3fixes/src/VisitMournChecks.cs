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
    }
}

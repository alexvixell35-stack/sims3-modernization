namespace Ts3Fixes
{
    // Harness checks of ShoreLife.cs (docs/12566). Read-only.
    public static partial class Fixes
    {
        static string ShoreLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object WalkshamehomeCheck(string what)
        {
            return what == "result" ? ShoreLine("walkshamehome", kWshSlot) : "walkshamehome <result>";
        }

        public static object CprwaitCheck(string what)
        {
            return what == "result" ? ShoreLine("cprwait", kCpwSlot) : "cprwait <result>";
        }
    }
}

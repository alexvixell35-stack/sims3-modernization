namespace Ts3Fixes
{
    // Harness checks of TableSlips.cs (docs/12568). "apply" puts EA's table back and changes it again as the switch says now.
    public static partial class Fixes
    {
        static string TslResult(string sw, int slot, string what)
        {
            if (what != "result") return sw + " <apply|result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object HoneyqualityCheck(string what)
        {
            if (what != "apply") return TslResult("honeyquality", kHqSlot, what);
            HqBack();
            HqApply();
            return "honeyquality applied: " + ((float[])sHqLevels.GetValue(null)).Length + " levels";
        }

        public static object BalloonnamesCheck(string what)
        {
            if (what != "apply") return TslResult("balloonnames", kBnSlot, what);
            BnBack();
            BnApply();
            return "balloonnames applied: " + sBnAdded.Count + " names added";
        }
    }
}

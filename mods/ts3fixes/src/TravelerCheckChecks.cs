namespace Ts3Fixes
{
    // Harness check of TravelerCheck.cs (docs/12573).
    public static partial class Fixes
    {
        public static object TravelercheckCheck(string what)
        {
            if (what != "result") return "travelercheck <result>";
            int[] c = PatchCounters();
            string line = "travelercheck result (switch " + (ShortcutOn("travelercheck") ? "on" : "off") + "): would " + kTvcSlot + "=" + c[kTvcSlot] + ", fixed " + (kTvcSlot + 1) + "=" + c[kTvcSlot + 1] + ", errors " + (kTvcSlot + 2) + "=" + c[kTvcSlot + 2];
            DiagLine(line);
            return line;
        }
    }
}

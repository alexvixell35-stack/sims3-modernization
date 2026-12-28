namespace Ts3Fixes
{
    // Harness check of FriendCountOrder.cs (docs/12576): result = the counters.
    public static partial class Fixes
    {
        public static object FriendcountorderCheck(string what)
        {
            if (what != "result") return "friendcountorder <result>";
            int[] c = PatchCounters();
            string line = "friendcountorder result (switch " + (ShortcutOn("friendcountorder") ? "on" : "off") + "): would " + kFcoSlot + "=" + c[kFcoSlot] + ", fixed " + (kFcoSlot + 1) + "=" + c[kFcoSlot + 1] + ", errors " + (kFcoSlot + 2) + "=" + c[kFcoSlot + 2]
                + ", compared " + c[kFcoSlot + 3] + ", differed " + c[kFcoSlot + 4] + ", look-ups left out " + c[kFcoSlot + 5] + (sFcoOff ? ", STOPPED" : "");
            DiagLine(line);
            return line;
        }
    }
}

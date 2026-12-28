namespace Ts3Fixes
{
    // Harness check of LotLists.cs (docs/12575): result = the counters.
    public static partial class Fixes
    {
        public static object LotlistsCheck(string what)
        {
            if (what != "result") return "lotlists <result>";
            int[] c = PatchCounters();
            string line = "lotlists result (switch " + (ShortcutOn("lotlists") ? "on" : "off") + "): would " + kLlsSlot + "=" + c[kLlsSlot] + ", fixed " + (kLlsSlot + 1) + "=" + c[kLlsSlot + 1] + ", errors " + (kLlsSlot + 2) + "=" + c[kLlsSlot + 2]
                + ", compared " + c[kLlsSlot + 3] + ", differed " + c[kLlsSlot + 4] + ", other order " + c[kLlsSlot + 5] + ", call box " + c[kLlsSlot + 6] + ", Sims " + c[kLlsSlot + 7] + (sLlsOff ? ", STOPPED" : "");
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of ReasonParty.cs (docs/12572).
    public static partial class Fixes
    {
        // clear = forget the waiting reason; reason = its text key, or "none"; result = the counters.
        public static object ReasonpartyCheck(string what)
        {
            if (what == "clear") { sRpyNext = null; return "cleared"; }
            if (what == "reason") return sRpyNext == null ? "none" : sRpyNext.Text;
            if (what != "result") return "reasonparty <clear|reason|result>";
            int[] c = PatchCounters();
            string line = "reasonparty result (switch " + (ShortcutOn("reasonparty") ? "on" : "off") + "): would " + kRpySlot + "=" + c[kRpySlot] + ", fixed " + (kRpySlot + 1) + "=" + c[kRpySlot + 1] + ", errors " + (kRpySlot + 2) + "=" + c[kRpySlot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // Harness check of MemoryNotice.cs (docs/12540). Read-only.
    public static partial class Fixes
    {
        // MemorynoticesimCheck run: the pure rows; result: one line "memorynoticesim result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object MemorynoticesimCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("memorynoticesim") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "memorynoticesim result " + arm + ": would " + kMnWould + "=" + c[kMnWould] + ", fixed " + (kMnWould + 1) + "=" + c[kMnWould + 1]
                    + ", errors " + (kMnWould + 2) + "=" + c[kMnWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "memorynoticesim <run|result>";
            bool rows = MnChoice(true, true, true, true) == 0 && MnChoice(true, true, false, true) == 1 && MnChoice(true, true, false, false) == 0
                && MnChoice(true, false, true, true) == 2 && MnChoice(true, false, false, true) == 2
                && MnChoice(false, false, false, true) == 1 && MnChoice(false, false, true, true) == 0 && MnChoice(false, true, false, false) == 0;
            return "memorynoticesim check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("memorynoticesim") ? "FIXED" : "BROKEN");
        }
    }
}

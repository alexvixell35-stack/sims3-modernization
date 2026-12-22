namespace Ts3Fixes
{
    // invfindref harness check (docs/3703). Read-only.
    public static partial class Fixes
    {
        // InvFindRefCheck run: switch state and counters; result: one line "invfindref result (switch on|off): would 35824=,
        // fixed 35825=, errors 35826=, checked 35827=" (also to ts3native.log for the queue's logRequire).
        public static object InvFindRefCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("invfindref");
            string counters = "would 35824=" + c[35824] + ", fixed 35825=" + c[35825] + ", errors 35826=" + c[35826] + ", checked 35827=" + c[35827];
            if (what == "result")
            {
                string line = "invfindref result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "invfindref <run|result>";
            Sims3.Gameplay.InventoryStack s;
            bool rows = IfrScan(null, null, out s) == null && s == null;
            return "invfindref check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}

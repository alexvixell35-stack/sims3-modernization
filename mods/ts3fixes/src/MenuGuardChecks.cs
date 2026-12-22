namespace Ts3Fixes
{
    // Harness checks of MenuGuard.cs and StackGuard.cs (docs/8000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MenuguardCheck(string what) { return MgdCheck("menuguard", what, kMgd); }
        public static object MixedstackfindCheck(string what) { return MgdCheck("mixedstackfind", what, kMsf); }
        public static object EmptystackCheck(string what) { return MgdCheck("emptystack", what, kStg); }
        public static object CookscanliveCheck(string what) { return MgdCheck("cookscanlive", what, kCsl); }

        // a line of the agent's seedfridge_probe for ts3native.log
        public static object MenuguardLog(string line) { return DiagLine(line); }

        // would / fixed / errors are three slots in a row
        static object MgdCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = MgdMustThrow(new System.OutOfMemoryException()) && !MgdMustThrow(new System.NullReferenceException()) && MgdKind(null) == "nothing" && MsfIs(typeof(System.ValueType), 1) && !MsfIs(typeof(string), 1) && !MsfIs(typeof(string), null)
                && StgEmpty(null) && StgEmpty(new Sims3.Gameplay.InventoryStack()) && CslDead(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of SerenadeEnd.cs (docs/12281). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SerenadeinuseCheck(string what) { return SrnCheck("serenadeinuse", what, kSrnUse); }
        public static object SerenadeputbackCheck(string what) { return SrnCheck("serenadeputback", what, kSrnBack); }
        public static object TipjarqueuedCheck(string what) { return SrnCheck("tipjarqueued", what, kSrnJar); }

        // would / fixed / errors are three slots in a row
        static object SrnCheck(string sw, string what, int would)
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
            bool rows = SrnStuck(true, false, false, false) && !SrnStuck(false, false, false, false) && !SrnStuck(true, true, false, false) && !SrnStuck(true, false, true, false) && !SrnStuck(true, false, false, true)
                && SrnOpen(true, true, true, false, false, true, true) && SrnOpen(true, true, true, false, false, false, false) && SrnOpen(true, false, false, true, false, true, true) && SrnOpen(true, false, false, true, true, false, false)
                && !SrnOpen(false, false, false, true, false, true, true) && !SrnOpen(true, true, false, true, false, true, true) && !SrnOpen(true, false, false, false, false, true, true) && !SrnOpen(true, false, false, true, false, true, false) && !SrnOpen(true, false, false, true, false, false, false)
                && SrnKeepJar(true, true) && !SrnKeepJar(true, false) && !SrnKeepJar(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

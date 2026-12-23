namespace Ts3Fixes
{
    // Harness checks of Moodlets3.cs (docs/12247). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MosquitocountCheck(string what) { return Ml3Check("mosquitocount", what, kMl3Bite); }
        public static object KelpplagueCheck(string what) { return Ml3Check("kelpplague", what, kMl3Kelp); }
        public static object PlaguehoneychiliCheck(string what) { return Ml3Check("plaguehoneychili", what, kMl3Both); }
        public static object PlagueonecureCheck(string what) { return Ml3Check("plagueonecure", what, kMl3One); }

        // would / fixed / errors are three slots in a row
        static object Ml3Check(string sw, string what, int would)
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
            bool rows = !Ml3Worse(1, 5) && !Ml3Worse(4, 5) && Ml3Worse(5, 5) && Ml3Worse(6, 5);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

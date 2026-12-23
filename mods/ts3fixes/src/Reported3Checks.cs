namespace Ts3Fixes
{
    // Harness checks of Reported3.cs (docs/12213). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DigslopeCheck(string what) { return Rp3Check("digslope", what, kRp3Dig); }
        public static object TubbrokenfxCheck(string what) { return Rp3Check("tubbrokenfx", what, kRp3Tub); }
        public static object ConsignlistnullCheck(string what) { return Rp3Check("consignlistnull", what, kRp3List); }
        public static object TreeorphanCheck(string what) { return Rp3Check("treeorphan", what, kRp3Tree); }
        public static object OppskillmaxCheck(string what) { return Rp3Check("oppskillmax", what, kRp3Skill); }

        // would / fixed / errors are three slots in a row
        static object Rp3Check(string sw, string what, int would)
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
            bool rows = Rp3Name("ep3hottubbroken") == "ep3hottubbroken" && sRp3Jig != null && sRp3Steps != null && sRp3Guid != null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

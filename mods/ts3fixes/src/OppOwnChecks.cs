namespace Ts3Fixes
{
    // Harness checks of OppOwn.cs (docs/12294). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, ..., errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OppturninownCheck(string what)
        {
            return OtxCheck("oppturninown", what, kOtxOwn, OtxOwn(true, true, true) && OtxOwn(true, true, false) && OtxOwn(false, true, false)
                && !OtxOwn(false, true, true) && !OtxOwn(false, false, true) && !OtxOwn(false, false, false), "fixed", "errors", "put back", "second copies not added");
        }

        public static object OppworkmovedCheck(string what)
        {
            return OtxCheck("oppworkmoved", what, kOtxWork, OtxMoved(false, true, true, false) && !OtxMoved(true, true, true, false) && !OtxMoved(false, false, true, false)
                && !OtxMoved(false, true, false, false) && !OtxMoved(false, true, true, true), "fixed", "errors");
        }

        public static object OppgiverbackCheck(string what)
        {
            return OtxCheck("oppgiverback", what, kOtxGiver, OtxHere(true, false, false) && OtxHere(true, true, true) && !OtxHere(true, true, false)
                && !OtxHere(false, false, false) && !OtxHere(false, true, true), "target fixed", "giver fixed", "errors");
        }

        // "would" is the first slot, `names` are the slots after it
        static object OtxCheck(string sw, string what, int would, bool rows, params string[] names)
        {
            int[] c = PatchCounters();
            string on = ShortcutOn(sw) ? "on" : "off";
            if (what == "result")
            {
                string line = sw + " result (switch " + on + "): would " + would + "=" + c[would];
                for (int i = 0; i < names.Length; i++) line += ", " + names[i] + " " + (would + 1 + i) + "=" + c[would + 1 + i];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            return sw + " check (switch " + on + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on == "on" ? "FIXED" : "BROKEN");
        }
    }
}

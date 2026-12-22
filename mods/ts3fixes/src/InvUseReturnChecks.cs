namespace Ts3Fixes
{
    // invusereturn harness check (docs/2170). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // InvUseReturnCheck run: the pure rows (lost = was in the inventory, now valid and nowhere; stranded = the same but
        //   standing in the world; anything destroyed, parented or in an inventory is left alone) and the hooked EA types.
        //   result  one line "invusereturn result (switch on|off): would 28768=, fixed 28769=, errors 28770=, ..."
        //           (also to ts3native.log for the queue's logRequire)
        public static object InvUseReturnCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("invusereturn");
            string line = "invusereturn result (switch " + (on ? "on" : "off") + "): would 28768=" + c[kIurWould] + ", fixed 28769=" + c[kIurFixed]
                + ", errors 28770=" + c[kIurErrors] + ", gem 28771=" + c[kIurGem] + ", ball 28772=" + c[kIurBall] + ", cracker 28773=" + c[kIurCracker]
                + ", brain 28774=" + c[kIurBrain] + ", items 28775=" + c[kIurItems] + ", refused 28776=" + c[kIurRefused];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "invusereturn <run|result>";
            bool rows = IurLost(true, false, false, false, false) && !IurLost(false, false, false, false, false) && !IurLost(true, true, false, false, false)
                && !IurLost(true, false, true, false, false) && !IurLost(true, false, false, true, false) && !IurLost(true, false, false, false, true)
                && IurStranded(true, false, false, false, true) && !IurStranded(true, false, false, false, false) && !IurStranded(true, false, true, false, true)
                && !IurStranded(false, false, false, false, true) && !IurStranded(true, true, false, false, true) && !IurStranded(true, false, false, true, true);
            string types = "Gem+CutWithMachine " + (sIurGemCut != null) + ", MagicFateBall+QuestionBase " + (sIurBallAsk != null);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "invusereturn check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; types: " + types + "; verdict: " + verdict + "; " + line;
        }
    }
}

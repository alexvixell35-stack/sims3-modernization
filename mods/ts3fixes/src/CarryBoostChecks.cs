namespace Ts3Fixes
{
    // carryboostexit / carryboostonce harness check (docs/4100). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CarryBoostCheck run: decision rows (exit: nothing left / remove / would; add: first add / skip / would).
        //   result  one line "carryboost result (exit on|off, once on|off): would exit 38203=, would once 38204=, fixed child 38200=,
        //           fixed pet 38201=, fixed once 38202=, errors 38205=" (also to ts3native.log for the queue's logRequire)
        public static object CarryBoostCheck(string what)
        {
            int[] c = PatchCounters();
            bool onExit = ShortcutOn("carryboostexit"), onOnce = ShortcutOn("carryboostonce");
            string counters = "would exit 38203=" + c[kCbWouldExit] + ", would once 38204=" + c[kCbWouldOnce] + ", fixed child 38200=" + c[kCbExitChild]
                + ", fixed pet 38201=" + c[kCbExitPet] + ", fixed once 38202=" + c[kCbOnce] + ", errors 38205=" + c[kCbErrors];
            string sw = "(exit " + (onExit ? "on" : "off") + ", once " + (onOnce ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "carryboost result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "carryboost <run|result>";
            bool rows = CbExitDecide(true, 0f) == 0 && CbExitDecide(true, 200f) == 1 && CbExitDecide(false, 200f) == 2 && CbExitDecide(false, 0f) == 0
                && CbOnceDecide(true, false) == 0 && CbOnceDecide(true, true) == 1 && CbOnceDecide(false, true) == 2 && CbOnceDecide(false, false) == 0;
            return "carryboost check " + sw + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : onExit && onOnce ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}

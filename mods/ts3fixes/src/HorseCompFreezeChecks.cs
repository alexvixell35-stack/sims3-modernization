using System.Collections.Generic;

namespace Ts3Fixes
{
    // horsecompfreeze harness check (docs/2197). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HorseCompFreezeCheck run: the remember rule. Rows: a kind the freeze turned off is taken; a kind already off is another
        //   owner's (counted, not taken); a kind still on is not taken; a doubled kind is taken once.
        //   result  one line "horsecompfreeze result (switch on|off, kinds on|off): would 29616=, fixed 29617=, kinds 29618=,
        //           resume per kind 29619=, other owner 29620=, errors 29623=" (also to ts3native.log for the queue's logRequire)
        public static object HorseCompFreezeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("horsecompfreeze"), kinds = ShortcutOn("horsecompfreezekinds");
            string counters = "would 29616=" + c[kHcfWould] + ", fixed 29617=" + c[kHcfFixed] + ", kinds 29618=" + c[kHcfKinds] + ", resume per kind 29619=" + c[kHcfResumeKinds]
                + ", other owner 29620=" + c[kHcfOther] + ", errors 29623=" + c[kHcfErrors];
            string sw = "switch " + (on ? "on" : "off") + ", kinds " + (kinds ? "on" : "off");
            if (what == "result")
            {
                string line = "horsecompfreeze result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "horsecompfreeze <run|result>";
            string fun = "Fun", hunger = "Hunger", social = "Social";
            List<string> before = new List<string>(new string[] { fun, social }); // decay on before the freeze
            List<string> after = new List<string>(new string[] { social });       // decay on after it
            int other;
            List<string> taken = HcfTaken(new string[] { fun, hunger, social, fun }, delegate (string k) { return before.Contains(k); }, delegate (string k) { return after.Contains(k); }, out other);
            bool rows = taken.Count == 1 && taken[0] == fun && other == 1;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "horsecompfreeze check (" + sw + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

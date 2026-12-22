using System.Collections.Generic;

namespace Ts3Fixes
{
    // storecalltomeal harness check (docs/2112). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StoreCallToMealCheck run: the list rule. Rows: a Sim in both lists stays, in the store list's order; a Sim only in
        //   the store list (the cook, a service Sim, a pet) goes; nobody from EA's list is added; a doubled Sim is kept once;
        //   an empty menu text on a dish that is not the wedding cake is a store call, a text, null or the wedding cake is not.
        //   result  one line "storecalltomeal result (switch on|off): would 27400=, fixed 27401=, dropped 27402=, errors 27403="
        //           (also to ts3native.log for the queue's logRequire)
        public static object StoreCallToMealCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("storecalltomeal");
            if (what == "result")
            {
                string line = "storecalltomeal result (switch " + (on ? "on" : "off") + "): would 27400=" + c[kSctmWould] + ", fixed 27401=" + c[kSctmFixed]
                    + ", dropped 27402=" + c[kSctmDropped] + ", errors 27403=" + c[kSctmErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "storecalltomeal <run|result>";
            string cook = "cook", kid = "kid", maid = "maid", dog = "dog", guest = "guest", late = "late";
            List<string> store = new List<string>(new string[] { maid, kid, cook, dog, guest, kid });
            List<string> ea = new List<string>(new string[] { guest, kid, late });
            int dropped;
            List<string> keep = SctmKeep(store, ea, out dropped);
            bool rows = keep.Count == 2 && keep[0] == kid && keep[1] == guest && dropped == 4
                && SctmKeep(ea, ea, out dropped).Count == 3 && dropped == 0
                && SctmStoreCall("", false) && !SctmStoreCall("", true) && !SctmStoreCall(null, false) && !SctmStoreCall("Everyone", false);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "storecalltomeal check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; would 27400=" + c[kSctmWould]
                + ", fixed 27401=" + c[kSctmFixed] + ", dropped 27402=" + c[kSctmDropped] + ", errors 27403=" + c[kSctmErrors];
        }
    }
}

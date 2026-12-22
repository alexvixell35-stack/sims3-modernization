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

        // StoreFoodShoutCheck run: EA's CallToMeal rule rows (household in, greeted non-service Sim with a household on a residential
        //   lot in, service / ungreeted / community lot / pet / non-playable ghost / no-socialise out).
        //   result  one line "storefoodshout result (switch on|off): would 29600=, fixed 29601=, kept 29602=, errors 29603=" (also to ts3native.log)
        public static object StoreFoodShoutCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("storefoodshout");
            string counters = "would 29600=" + c[kSfsWould] + ", fixed 29601=" + c[kSfsFixed] + ", kept 29602=" + c[kSfsKept] + ", errors 29603=" + c[kSfsErrors];
            if (what == "result")
            {
                string line = "storefoodshout result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "storefoodshout <run|result>";
            // args: human, ghostOk, canSocialise, sameHousehold, hasHousehold, residential, greeted, service
            bool rows = SfsEaRule(true, true, true, true, false, false, false, true)       // household member (even a service role)
                && SfsEaRule(true, true, true, false, true, true, true, false)               // greeted visitor at home
                && !SfsEaRule(true, true, true, false, true, true, true, true)              // maid / repair Sim
                && !SfsEaRule(true, true, true, false, true, true, false, false)           // ungreeted walk-by
                && !SfsEaRule(true, true, true, false, true, false, true, false)           // other household on a community lot
                && !SfsEaRule(true, true, true, false, false, true, true, false)           // no household
                && !SfsEaRule(false, true, true, true, true, true, true, false)            // pet of the household
                && !SfsEaRule(true, false, true, true, true, true, true, false)            // non-playable ghost
                && !SfsEaRule(true, true, false, true, true, true, true, false);           // imaginary friend who cannot socialise
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "storefoodshout check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }

        // WeddingCakeCallCheck run: the cake list keeps Sims in EA's list or the party, in its order, nobody added.
        //   result  one line "weddingcakecall result (switch on|off): would 29604=, fixed 29605=, dropped 29606=, errors 29607=" (also to ts3native.log)
        public static object WeddingCakeCallCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("weddingcakecall");
            string counters = "would 29604=" + c[kWccWould] + ", fixed 29605=" + c[kWccFixed] + ", dropped 29606=" + c[kWccDropped] + ", errors 29607=" + c[kWccErrors];
            if (what == "result")
            {
                string line = "weddingcakecall result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "weddingcakecall <run|result>";
            string kin = "kin", guest = "guest", caterer = "caterer", walkby = "walkby", host = "host", absent = "absent";
            List<string> cake = new List<string>(new string[] { caterer, guest, kin, walkby, host });
            int dropped;
            List<string> keep = WccKeep(cake, new List<string>(new string[] { kin, absent }), new List<string>(new string[] { guest, host }), out dropped);
            bool rows = keep.Count == 3 && keep[0] == guest && keep[1] == kin && keep[2] == host && dropped == 2;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "weddingcakecall check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

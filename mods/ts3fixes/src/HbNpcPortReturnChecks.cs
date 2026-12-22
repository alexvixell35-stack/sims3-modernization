namespace Ts3Fixes
{
    // hbnpcportreturn harness check (docs/2651). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HbNpcPortReturnCheck run: the decision rows (push only for an NPC boat at sea with a port before and after EA's
        //   callback, crew aboard and no port order queued; switch off -> would) and the counters.
        //   result  one line "hbnpcportreturn result (switch on|off): would 28711=, pushed 28710=, refused 28713=, errors 28712="
        //           (also to ts3native.log for the queue's logRequire)
        public static object HbNpcPortReturnCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = ShortcutOn("hbnpcportreturn") ? "on" : "off";
            string counters = "would 28711=" + c[kHnpWould] + ", pushed 28710=" + c[kHnpFixed] + ", refused 28713=" + c[kHnpRefused] + ", errors 28712=" + c[kHnpErrors];
            if (what == "result")
            {
                string line = "hbnpcportreturn result (switch " + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hbnpcportreturn <run|result>";
            bool rows = HnpDecide(true, true, true, true, 1, false, true) == 2 && HnpDecide(true, true, true, true, 1, false, false) == 1
                && HnpDecide(false, true, true, true, 1, false, true) == 0 && HnpDecide(true, false, true, true, 1, false, true) == 0
                && HnpDecide(true, true, false, true, 1, false, true) == 0 && HnpDecide(true, true, true, false, 1, false, true) == 0
                && HnpDecide(true, true, true, true, 0, false, true) == 0 && HnpDecide(true, true, true, true, 1, true, true) == 0;
            return "hbnpcportreturn check (switch " + sw + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : sw == "on" ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}

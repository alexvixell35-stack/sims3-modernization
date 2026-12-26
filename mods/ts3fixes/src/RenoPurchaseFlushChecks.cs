namespace Ts3Fixes
{
    // renopurchaseflush harness check (docs/4902). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RenoPurchaseFlushCheck run: state counts as left when a list is set or the delta is not zero; it is dropped only
        //   with the switch on. live: what the three statics hold now and whether the exit handler is installed.
        // result  one line "renopurchaseflush result (switch on|off): would 43020=, fixed 43021=, objects 43023=, errors 43022="
        //         (also to ts3native.log for the queue's logRequire)
        public static object RenoPurchaseFlushCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("renopurchaseflush");
            string counters = "would 43020=" + c[kRpfWould] + ", fixed 43021=" + c[kRpfFixed] + ", objects 43023=" + c[kRpfObjects] + ", errors 43022=" + c[kRpfErrors];
            if (what == "result")
            {
                string line = "renopurchaseflush result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "renopurchaseflush <run|result>";
            bool rows = RpfStale(true, false, 0f) && RpfStale(false, true, 0f) && RpfStale(false, false, -5f) && !RpfStale(false, false, 0f)
                && RpfDrop(true, true) && !RpfDrop(false, true) && !RpfDrop(true, false);
            bool picked;
            float delta;
            int n = RpfLeft(out picked, out delta);
            string verdict = !rows || sRpfNew == null || sRpfPicked == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "renopurchaseflush check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; installed " + sRpfListening + "; live: new purchases "
                + (n < 0 ? "none" : n.ToString()) + ", picked list " + picked + ", funds delta " + delta + "; verdict: " + verdict + "; " + counters;
        }
    }
}

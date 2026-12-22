namespace Ts3Fixes
{
    // consigngoneowner / consigngoneownerhh harness check (docs/3015). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ConsignGoneOwnerCheck run: the rule rows (orphan only when nobody is found and the Sim lives nowhere else; return
        //   only for a dead Sim out of any household whose urnstone names a household; everyone else kept), hooks, switches.
        //   result  one line "consigngoneowner result (switch on|off, hh on|off): would 31720=, fixed 31721=, errors 31722=,
        //           would hh 31723=, fixed hh 31724=, keys 31725=" (also to ts3native.log for the queue's logRequire)
        public static object ConsignGoneOwnerCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("consigngoneowner"), hh = ShortcutOn("consigngoneownerhh");
            string counters = "would 31720=" + c[kCgoWould] + ", fixed 31721=" + c[kCgoFixed] + ", errors 31722=" + c[kCgoErrors]
                + ", would hh 31723=" + c[kCgoWouldHh] + ", fixed hh 31724=" + c[kCgoFixedHh] + ", keys 31725=" + c[kCgoKeys];
            string sw = "(switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "consigngoneowner result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "consigngoneowner <run|result>";
            bool rows = CgoKind(false, false, false, false, false) == kCgoOrphan
                && CgoKind(false, true, false, false, false) == kCgoKeep
                && CgoKind(true, false, false, true, false) == kCgoKeep    // living Sim of any household
                && CgoKind(true, false, false, false, false) == kCgoKeep   // living, no household (EA waits)
                && CgoKind(true, false, true, true, true) == kCgoKeep      // dead but still in a household (ghost member)
                && CgoKind(true, false, true, false, false) == kCgoKeep    // dead, no household known
                && CgoKind(true, false, true, false, true) == kCgoReturn;
            int hooks = EpSwapCount(typeof(CgoHook)) + EpSwapCount(typeof(CgoStandHook));
            return "consigngoneowner check " + sw + ": rows=" + rows + ", hooks=" + hooks + "/4; " + counters;
        }
    }
}

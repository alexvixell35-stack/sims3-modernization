using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // careerhhevent harness check (docs/3400). Read-only.
    public static partial class Fixes
    {
        // CareerHhEventCheck run: the decision table of ChAct and the handled ids (no game state).
        //   result  "careerhhevent result (switch on|off): would 34000=, fixed 34001=, errors 34002=, guard 34003=, guardwould 34004="
        //           (also to ts3native.log for the queue's logRequire)
        public static object CareerHhEventCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("careerhhevent");
            if (what == "result")
            {
                string line = "careerhhevent result (switch " + (on ? "on" : "off") + "): would 34000=" + c[kChWould] + ", fixed 34001=" + c[kChFixed]
                    + ", errors 34002=" + c[kChErrors] + ", guard 34003=" + c[kChGuard] + ", guardwould 34004=" + c[kChGuardWould];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "careerhhevent <run|result>";
            bool rows =
                ChAct(true, true, true, false, false, true) == 1          // handled household event with a member: client given
                && ChAct(true, true, true, false, false, false) == 0      // the same, switch off: EA's body
                && ChAct(true, false, true, false, false, true) == 0      // a household id the switch has no case for
                && ChAct(true, true, false, false, false, true) == 0      // an empty household
                && ChAct(false, false, false, true, false, true) == 0     // a SimDescriptionEvent: EA's body
                && ChAct(false, false, false, false, true, true) == 2     // a non-Sim actor: Keep
                && ChAct(false, false, false, false, true, false) == 0    // the same, switch off
                && ChAct(false, false, false, false, false, true) == 0    // a plain Sim event
                && ChHandled(EventTypeId.kFamilyMovedToTown, false) && !ChHandled(EventTypeId.kFamilyMovedToTown, true)
                && ChHandled(EventTypeId.kHouseholdMerged, true) && ChHandled(EventTypeId.kStoryProgressionMergedHouseholds, true)
                && !ChHandled(EventTypeId.kHouseholdCreated, true) && ChMember(null) == null;
            return "careerhhevent check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would 34000=" + c[kChWould] + ", fixed 34001=" + c[kChFixed] + ", errors 34002=" + c[kChErrors];
        }
    }
}

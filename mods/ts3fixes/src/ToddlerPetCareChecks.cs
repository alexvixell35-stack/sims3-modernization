namespace Ts3Fixes
{
    // toddlerpetcare harness check (docs/2561). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ToddlerPetCareCheck run: rows of the carer rule (human of the household near -> carer; pet, other household,
        //   too far, child itself -> not) and whether the hook found its target. result: counters 13510-13511.
        public static object ToddlerPetCareCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "toddlerpetcare: pet-only care not counted 13510=" + c[13510] + ", errors 13511=" + c[13511];
            if (what == "result") return counters;
            if (what != "run") return "toddlerpetcare <run|result>";
            bool on = ShortcutOn("toddlerpetcare");
            bool rows = TpcCarer(true, true, true, true, 1f, 144f) && !TpcCarer(true, false, true, true, 1f, 144f)
                && !TpcCarer(true, true, false, true, 1f, 144f) && !TpcCarer(true, true, true, false, 1f, 144f)
                && !TpcCarer(true, true, true, true, 200f, 144f) && !TpcCarer(false, true, true, true, 1f, 144f);
            bool found = sTpcMonitor != null && sTpcDaycare != null;
            string verdict = !rows || !found ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "toddlerpetcare check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", target found=" + found + "; verdict: " + verdict + "; " + counters;
        }
    }
}

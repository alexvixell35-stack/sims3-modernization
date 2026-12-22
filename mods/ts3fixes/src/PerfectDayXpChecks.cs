namespace Ts3Fixes
{
    // perfectdayxp harness check (docs/4800). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PerfectDayXpCheck run: the pure earned rule (jobs left, household-switch path, a job finished this shift, a shift
        //   that began before the load) on fixed rows.
        //   result  counters 42400 would, 42401 fixed, 42402 errors, 42403 earned, 42404 completions, 42405 switch-path day ends;
        //           also written to ts3native.log
        public static object PerfectDayXpCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "perfectdayxp result (switch " + (ShortcutOn("perfectdayxp") ? "on" : "off") + "): would " + kPdxWould + "=" + c[kPdxWould]
                    + ", fixed " + kPdxFixed + "=" + c[kPdxFixed] + ", errors " + kPdxErrors + "=" + c[kPdxErrors] + ", earned " + kPdxEarned + "=" + c[kPdxEarned]
                    + ", completions " + kPdxDone + "=" + c[kPdxDone] + ", switchpath " + kPdxUnsel + "=" + c[kPdxUnsel];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "perfectdayxp <run|result>";
            const long day = 1000;
            bool rows = !PdxEarned(true, 1, 500, 100, 900, day, 10)      // a job left on the map
                && !PdxEarned(false, 0, 500, 100, 900, day, 10)          // household-switch path
                && PdxEarned(true, 0, 500, 100, 900, day, 0)             // a job finished this shift
                && !PdxEarned(true, 0, 50, 100, 900, day, 10)            // last completion before the last day end
                && !PdxEarned(true, 0, 500, 100, 2000, day, 10)          // completion more than a day ago
                && !PdxEarned(true, 0, 0, 100, 900, day, 10)             // whole shift in session, nothing finished
                && PdxEarned(true, 0, 0, 0, 900, day, 10)                // shift began before the load, EA's tracker shows pay
                && !PdxEarned(true, 0, 0, 0, 900, day, 0);               // ... and no pay: nothing done
            bool on = ShortcutOn("perfectdayxp");
            return "perfectdayxp check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kPdxWould] + ", fixed=" + c[kPdxFixed] + ", errors=" + c[kPdxErrors];
        }
    }
}

namespace Ts3Fixes
{
    // ghostjobload harness check (docs/4801). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GhostJobLoadCheck run: EA's load condition rows, the reflection handle on ScanForGhosts.NumberOfInstances.
        //   result  counters 42410 would, 42411 fixed, 42412 errors, 42413 quit resets; also written to ts3native.log
        public static object GhostJobLoadCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "ghostjobload result (switch " + (ShortcutOn("ghostjobload") ? "on" : "off") + "): would " + kGjlWould + "=" + c[kGjlWould]
                    + ", fixed " + kGjlFixed + "=" + c[kGjlFixed] + ", errors " + kGjlErrors + "=" + c[kGjlErrors] + ", resets " + kGjlReset + "=" + c[kGjlReset];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "ghostjobload <run|result>";
            bool rows = GjlLoadsJobs(false, false, false, false) && !GjlLoadsJobs(true, false, false, true) && !GjlLoadsJobs(false, true, false, true)
                && GjlLoadsJobs(false, true, true, true) && !GjlLoadsJobs(false, false, true, false);
            bool handle = sGjlInstances != null;
            bool on = ShortcutOn("ghostjobload");
            return "ghostjobload check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handle=" + handle + "; verdict: " + (!rows || !handle ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kGjlWould] + ", fixed=" + c[kGjlFixed] + ", errors=" + c[kGjlErrors];
        }
    }
}

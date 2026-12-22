namespace Ts3Fixes
{
    // gaspsurface harness check (docs/2159). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GaspSurfaceCheck run: rows of the pure rule (on + diving + gasping -> idle skipped; any of them false -> EA's idle),
        //   whether EndScubaDive was found and swapped, and the counters; live: Sims in ScubaDiving posture now, and how many
        //   of them are gasping or mauled.
        //   result  one line "gaspsurface result (switch on|off): would 28689=<n>, fixed 28688=<n>, not surfaced 28691=<n>,
        //           last run 28692=<n> tenths sim-min, errors 28690=<n>", also to ts3native.log
        public static object GaspSurfaceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("gaspsurface");
            if (what == "result")
            {
                string line = "gaspsurface result (switch " + (on ? "on" : "off") + "): would " + kGsWould + "=" + c[kGsWould]
                    + ", fixed " + kGsFixed + "=" + c[kGsFixed] + ", not surfaced " + kGsNoSurface + "=" + c[kGsNoSurface]
                    + ", last run " + kGsLastTenths + "=" + c[kGsLastTenths] + " tenths sim-min, errors " + kGsErrors + "=" + c[kGsErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "gaspsurface <run|result>";
            bool rows = GsArm(true, true, true) && !GsArm(false, true, true) && !GsArm(true, false, true) && !GsArm(true, true, false);
            int diving = 0, gasping = 0;
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !(s.Posture is Sims3.Gameplay.Scuba.ScubaDiving)) continue;
                diving++;
                if (GsCase(s)) gasping++;
            }
            string verdict = !rows ? "UNEXPECTED" : sGsType == null ? "NOT FOUND" : !sGsPatched ? "NOT PATCHED" : on ? "FIXED" : "BROKEN";
            return "gaspsurface check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", patched=" + sGsPatched + "; live: " + diving
                + " Sims diving, " + gasping + " gasping or mauled; verdict: " + verdict + "; would " + kGsWould + "=" + c[kGsWould]
                + ", fixed " + kGsFixed + "=" + c[kGsFixed] + ", not surfaced " + kGsNoSurface + "=" + c[kGsNoSurface] + ", errors " + kGsErrors + "=" + c[kGsErrors];
        }
    }
}

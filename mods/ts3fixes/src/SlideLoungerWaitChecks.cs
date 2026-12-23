namespace Ts3Fixes
{
    // slideloungerwait harness check (docs/2147). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SlideLoungerWaitCheck run: the rule rows (no lounger -> EA; a used lounger waits until the hard cap; an unused one
        //   ends after kSlwqIdleTicks) and the live state (pool-entry calls running now, with their wait in ticks).
        //   result  one line "slideloungerwait result (switch on|off): would 28642=<n>, fixed 28640=<n>, fixed cap 28641=<n>,
        //           waits 28644=<n>, errors 28643=<n>", also to ts3native.log
        public static object SlideLoungerWaitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("slideloungerwait");
            if (what == "result")
            {
                string line = "slideloungerwait result (switch " + (on ? "on" : "off") + "): would 28642=" + c[kSlwqWould] + ", fixed 28640=" + c[kSlwqIdle]
                    + ", fixed cap 28641=" + c[kSlwqHard] + ", waits 28644=" + c[kSlwqWaits] + ", errors 28643=" + c[kSlwqErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "slideloungerwait <run|result>";
            bool rows = SlwqDecide(false, false, 9999, 9999) == 0 && SlwqDecide(true, false, kSlwqIdleTicks - 1, 0) == 0
                && SlwqDecide(true, false, kSlwqIdleTicks, kSlwqIdleTicks) == 1 && SlwqDecide(true, true, 0, kSlwqHardTicks - 1) == 0
                && SlwqDecide(true, true, 0, kSlwqHardTicks) == 2 && SlwqDecide(true, false, kSlwqIdleTicks, kSlwqHardTicks) == 1;
            long now = Sims3.SimIFace.Simulator.TicksElapsed();
            string live = "";
            foreach (System.Collections.Generic.KeyValuePair<ulong, SlwqWait> kv in sSlwq)
                live += (live.Length > 0 ? ", " : "") + "0x" + kv.Key.ToString("X") + " waited " + (kv.Value.Start < 0 ? 0 : now - kv.Value.Start) + (kv.Value.Released ? " released" : "");
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "slideloungerwait check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sSlwq.Count + " pool-entry calls running" + (live.Length > 0 ? " (" + live + ")" : "")
                + "; verdict: " + verdict + "; ended idle 28640=" + c[kSlwqIdle] + ", ended cap 28641=" + c[kSlwqHard] + ", would 28642=" + c[kSlwqWould] + ", errors 28643=" + c[kSlwqErrors] + ", waits 28644=" + c[kSlwqWaits];
        }
    }
}

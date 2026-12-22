namespace Ts3Fixes
{
    // slideloungerwait harness check (docs/2147). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SlideLoungerWaitCheck run: the rule rows (no lounger -> EA; a used lounger waits until the hard cap; an unused one
        //   ends after kSlwIdleTicks) and the live state (pool-entry calls running now, with their wait in ticks).
        //   result  one line "slideloungerwait result (switch on|off): would 28642=<n>, fixed 28640=<n>, fixed cap 28641=<n>,
        //           waits 28644=<n>, errors 28643=<n>", also to ts3native.log
        public static object SlideLoungerWaitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("slideloungerwait");
            if (what == "result")
            {
                string line = "slideloungerwait result (switch " + (on ? "on" : "off") + "): would 28642=" + c[kSlwWould] + ", fixed 28640=" + c[kSlwIdle]
                    + ", fixed cap 28641=" + c[kSlwHard] + ", waits 28644=" + c[kSlwWaits] + ", errors 28643=" + c[kSlwErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "slideloungerwait <run|result>";
            bool rows = SlwDecide(false, false, 9999, 9999) == 0 && SlwDecide(true, false, kSlwIdleTicks - 1, 0) == 0
                && SlwDecide(true, false, kSlwIdleTicks, kSlwIdleTicks) == 1 && SlwDecide(true, true, 0, kSlwHardTicks - 1) == 0
                && SlwDecide(true, true, 0, kSlwHardTicks) == 2 && SlwDecide(true, false, kSlwIdleTicks, kSlwHardTicks) == 1;
            long now = Sims3.SimIFace.Simulator.TicksElapsed();
            string live = "";
            foreach (System.Collections.Generic.KeyValuePair<ulong, SlwWait> kv in sSlw)
                live += (live.Length > 0 ? ", " : "") + "0x" + kv.Key.ToString("X") + " waited " + (kv.Value.Start < 0 ? 0 : now - kv.Value.Start) + (kv.Value.Released ? " released" : "");
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "slideloungerwait check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sSlw.Count + " pool-entry calls running" + (live.Length > 0 ? " (" + live + ")" : "")
                + "; verdict: " + verdict + "; ended idle 28640=" + c[kSlwIdle] + ", ended cap 28641=" + c[kSlwHard] + ", would 28642=" + c[kSlwWould] + ", errors 28643=" + c[kSlwErrors] + ", waits 28644=" + c[kSlwWaits];
        }
    }
}

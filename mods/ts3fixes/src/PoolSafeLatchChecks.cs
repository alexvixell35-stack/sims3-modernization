namespace Ts3Fixes
{
    // poolsafelatch harness check (docs/2148). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PoolSafeLatchCheck run: the rule rows (a safe verdict, a verdict EA is still trying, and a latch younger than the
        //   hold time are left alone; a latched unsafe verdict held for the hold time is asked again) and the live state
        //   (unsafe latches remembered now).
        //   result  one line "poolsafelatch result (switch on|off): would 28650=<n>, fixed 28648=<n>, now safe 28649=<n>,
        //           latched 28652=<n>, errors 28651=<n>", also to ts3native.log
        public static object PoolSafeLatchCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("poolsafelatch");
            if (what == "result")
            {
                string line = "poolsafelatch result (switch " + (on ? "on" : "off") + "): would 28650=" + c[kPslWould] + ", fixed 28648=" + c[kPslReask]
                    + ", now safe 28649=" + c[kPslSafe] + ", latched 28652=" + c[kPslLatched] + ", errors 28651=" + c[kPslErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "poolsafelatch <run|result>";
            bool rows = PslReask(false, false, 100, 100) && !PslReask(false, false, 99, 100) && !PslReask(true, false, 100, 100) && !PslReask(false, true, 100, 100);
            bool found = sPslSlideDirty != null && sPslSlideTries != null && sPslBoardDirty != null && sPslBoardTries != null;
            string verdict = !rows ? "UNEXPECTED" : !found ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "poolsafelatch check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sPslLatch.Count + " unsafe latches remembered, hold " + kPslHoldMinutes
                + " sim-min; verdict: " + verdict + "; asked again 28648=" + c[kPslReask] + ", now safe 28649=" + c[kPslSafe] + ", would 28650=" + c[kPslWould] + ", errors 28651=" + c[kPslErrors] + ", latched 28652=" + c[kPslLatched];
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of PetSmallFixes.cs (docs/8900). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetbedghostCheck(string what) { return PsfCheck("petbedghost", what, kPsfBed); }
        public static object LookatsbackCheck(string what) { return PsfCheck("lookatsback", what, kPsfLook); }
        public static object ArkbuilderCheck(string what) { return PsfCheck("arkbuilder", what, kPsfArk); }
        public static object MinorpetwaitCheck(string what) { return PsfCheck("minorpetwait", what, kPsfWait); }
        public static object StallgateportalCheck(string what) { return PsfCheck("stallgateportal", what, kPsfGate); }
        public static object StallleaderCheck(string what) { return PsfCheck("stallleader", what, kPsfLeader); }
        public static object RaceplaceshownCheck(string what) { return PsfCheck("raceplaceshown", what, kPsfRace); }
        public static object JunglegymfullCheck(string what) { return PsfCheck("junglegymfull", what, kPsfGym); }
        public static object JumpfootprintCheck(string what) { return PsfCheck("jumpfootprint", what, kPsfJump); }
        public static object ExhibitionlateCheck(string what) { return PsfCheck("exhibitionlate", what, kPsfLate); }

        // would / fixed / errors are three slots in a row
        static object PsfCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = PsfGhost(true, false, false) && PsfGhost(false, false, false) && !PsfGhost(false, true, false) && !PsfGhost(false, false, true)
                && PsfRestore(false, 0, false) && !PsfRestore(true, 0, false) && !PsfRestore(false, 1, false) && !PsfRestore(false, 0, true)
                && PsfLegsRun(1) == 1 && PsfLegsRun(2) == 1 && PsfLegsRun(9) == 8;
            string live = sw == "petbedghost" ? EpLive(typeof(PsfBedHook), 1) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}

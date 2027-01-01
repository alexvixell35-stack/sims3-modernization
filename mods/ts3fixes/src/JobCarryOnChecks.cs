using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // Harness checks of JobCarryOn.cs (docs/9203). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DoctorcarryonCheck(string what) { return CryCheck("doctorcarryon", what, kCryDoctor); }
        public static object FilmcarryonCheck(string what) { return CryCheck("filmcarryon", what, kCryFilm); }
        public static object StylistcarryonCheck(string what) { return CryCheck("stylistcarryon", what, kCryStylist); }
        public static object JobfrommapCheck(string what) { return CryCheck("jobfrommap", what, kCryMap); }

        // would / fixed / errors are three slots in a row
        static object CryCheck(string sw, string what, int would)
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
            bool rows = CryMay(false, false, false, false, false) && !CryMay(true, false, false, false, false) && !CryMay(false, true, false, false, false) && !CryMay(false, false, true, false, false) && !CryMay(false, false, false, true, false) && !CryMay(false, false, false, false, true) && CryGivenUp(true, false, 2, 2, false) && !CryGivenUp(true, true, 2, 2, false) && !CryGivenUp(true, false, 2, 3, false) && !CryGivenUp(true, false, 2, 2, true) && !CryGivenUp(false, false, -1, 0, false) && UrnRows()
                // clicked / a reaction / the home button / a talk another Sim began / of his own free will
                && CryPlayers(false, true, true, false) && CryPlayers(false, true, false, false) && !CryPlayers(false, false, false, false) && CryPlayers(false, false, true, false) && !CryPlayers(false, false, true, true) && !CryPlayers(true, false, true, false)
                // pushed out by EA's queue / cancelled by the player / ended
                && CryPushedOut(true, ExitReason.HigherPriorityNext) && !CryPushedOut(true, ExitReason.UserCanceled) && !CryPushedOut(false, ExitReason.None)
                // the first, the second and the third step in a row that came to nothing
                && !CryOver(1) && !CryOver(2) && CryOver(3) && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

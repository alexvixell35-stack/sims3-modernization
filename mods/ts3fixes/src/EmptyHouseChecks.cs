namespace Ts3Fixes
{
    // Harness checks of EmptyHouse.cs (docs/12193). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StayoveraloneCheck(string what) { return EhlCheck("stayoveralone", what, kEhlStay); }
        public static object MailwaitletterCheck(string what) { return EhlCheck("mailwaitletter", what, kEhlMail); }

        // would / fixed / errors are three slots in a row
        static object EhlCheck(string sw, string what, int would)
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
            bool rows = EhlStays(0, true, true) && !EhlStays(1, true, true) && !EhlStays(0, false, true) && !EhlStays(0, true, false) && EhlEmptyBag(1, 1) && !EhlEmptyBag(0, 0) && !EhlEmptyBag(2, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of FairyTag.cs (docs/6400). Read-only: "<switch> result (switch on|off): would N=, fixed N=, errors N=", also
    // written to ts3native.log for the queue's logRequire.
    public static partial class Fixes
    {
        public static object FairyTagLinkCheck(string what) { return FtResult("fairytaglink", what, kFtlWould); }
        public static object TagJigLeakCheck(string what) { return FtResult("tagjigleak", what, kTjlWould); }
        public static object TutorJigLeakCheck(string what) { return FtResult("tutorjigleak", what, kTulWould); }
        public static object TutorJigSpotCheck(string what) { return FtResult("tutorjigspot", what, kTusWould); }

        // would / fixed / errors are three slots in a row
        static object FtResult(string sw, string what, int would)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}

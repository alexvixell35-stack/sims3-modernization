namespace Ts3Fixes
{
    // Harness checks of ServiceWork.cs (docs/9401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SvcbirthdayjobCheck(string what) { return SwkCheck("svcbirthdayjob", what, kSwkBirth); }
        public static object SitterbutlerCheck(string what) { return SwkCheck("sitterbutler", what, kSwkSitter); }
        public static object ServicereorderCheck(string what) { return SwkCheck("servicereorder", what, kSwkAgain); }
        public static object DeliveryretryCheck(string what) { return SwkCheck("deliveryretry", what, kSwkRetry); }
        public static object ServicesenterCheck(string what) { return SwkCheck("servicesenter", what, kSwkEnter); }
        public static object MailreachnoteCheck(string what) { return SwkCheck("mailreachnote", what, kSwkMail); }
        public static object MaidchecklazyCheck(string what) { return SwkCheck("maidchecklazy", what, kSwkMaid); }

        // would / fixed / errors are three slots in a row
        static object SwkCheck(string sw, string what, int would)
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
            bool rows = SwkStay(0.5f, 1, true, false) == 1 && SwkStay(0f, 1, true, false) == 2 && SwkStay(-3f, 1, true, true) == 1 && SwkStay(0f, 1, false, false) == 1 && SwkStay(-1f, 1, false, true) == 0 && SwkNeverCame("RouteToLot`2") && !SwkNeverCame("LeaveLot`1");
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

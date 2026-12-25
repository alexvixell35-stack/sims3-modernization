using System;

namespace Ts3Fixes
{
    // invitecomeover / partyanimalguest harness checks (docs/12380). Read-only.
    public static partial class Fixes
    {
        static object NvsReport(string name, string what, int would, int done, int errors)
        {
            int[] c = PatchCounters();
            string counters = "would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + errors + "=" + c[errors];
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            bool rules = NvsFriendly(false, false, -19f, -20f) && !NvsFriendly(true, false, 5f, -20f) && !NvsFriendly(false, true, -19f, -20f) && !NvsFriendly(false, false, -20f, -20f);
            bool ok = rules && sNvsSwaps == 2;
            return head + "rules " + rules + ", hooks " + sNvsSwaps + " of 2; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object InviteComeOverCheck(string what) { return NvsReport("invitecomeover", what, kNvsOverWould, kNvsOverDone, kNvsOverErrors); }
        public static object PartyAnimalGuestCheck(string what) { return NvsReport("partyanimalguest", what, kNvsPartyWould, kNvsPartyDone, kNvsPartyErrors); }
    }
}

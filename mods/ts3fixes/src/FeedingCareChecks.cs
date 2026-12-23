using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // Harness checks of FeedingCare.cs (docs/12256). Read-only, except the look of the forced repro, which works on a visit made for the test.
    public static partial class Fixes
    {
        // <Name>Check result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object SocialwarnwhoCheck(string what) { return FedCheck("socialwarnwho", what, kFedWarn, sFedWatch != null && sFedAlarm != null); }
        public static object TeenschoolstarveCheck(string what) { return FedCheck("teenschoolstarve", what, kFedSchool, !FedAtSchool(null, Sims3.Gameplay.Autonomy.CommodityKind.Hunger)); }
        public static object SocialsecondlookCheck(string what) { return FedCheck("socialsecondlook", what, kFedLook, sFedCollect != null && !FedLookAgain(null, null, null, false)); }

        // The second look of LookHook for a visit the repro has made: EA's taking itself is not started.
        public static bool FedLookForTest(SocialWorkerChildAbuseSituation v, Household h)
        {
            bool on = ShortcutOn("socialsecondlook"), free = FedLookAgain(v, h, null, on);
            if (free) PatchCounters()[on ? kFedLook + 1 : kFedLook]++;
            return free;
        }

        static object FedCheck(string sw, string what, int would, bool rows)
        {
            int[] c = PatchCounters();
            string head = " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            if (what == "run") return sw + " check" + head + "rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn(sw) ? "FIXED" : "BROKEN");
            if (what != "result") return sw + " <run|result>";
            string line = sw + " result" + head + "would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}

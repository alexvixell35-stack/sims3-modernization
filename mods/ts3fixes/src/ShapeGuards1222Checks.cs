namespace Ts3Fixes
{
    // Harness checks for docs/5403 (firefighterownjob, chefnoticenohh, careerdialogowner). Read-only.
    //   run     the decision rows and reflection handles, a verdict line
    //   result  one line "<name> result (switch on|off): would N=, fixed N=, ..., errors N=" (also to ts3native.log)
    public static partial class Fixes
    {
        static object SgLine(string name, string what, bool rows, bool members, string counters)
        {
            bool on = ShortcutOn(name);
            if (what == "result")
            {
                string line = name + " result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return name + " <run|result>";
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return name + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; verdict: " + verdict + "; " + counters;
        }

        public static object FirefighterOwnJobCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = FfoLastLeaves(true, true, 1) && !FfoLastLeaves(true, true, 2) && !FfoLastLeaves(false, true, 1) && !FfoLastLeaves(true, false, 1)
                && FfoWrong(true, false) && !FfoWrong(true, true) && !FfoWrong(false, false);
            return SgLine("firefighterownjob", what, rows, true, "would 46030=" + c[kFfoWould] + ", fixed 46031=" + c[kFfoFixed] + ", null 46033=" + c[kFfoNull] + ", errors 46032=" + c[kFfoErrors]);
        }

        public static object ChefNoticeNoHhCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = CnhThrows(true, false, true, true, false) && !CnhThrows(true, false, true, true, true) && !CnhThrows(true, true, true, true, false)
                && !CnhThrows(false, false, true, true, false) && !CnhThrows(true, false, false, true, false) && !CnhThrows(true, false, true, false, false);
            bool members = sCnhFryerShown != null && sCnhIceShown != null && sCnhFryerInRange != null && sCnhIceInRange != null && sCnhBonus != null && sCnhIceBonus != null;
            return SgLine("chefnoticenohh", what, rows, members, "would 46040=" + c[kCnhWould] + ", fixed 46041=" + c[kCnhFixed] + ", sims 46043=" + c[kCnhSims] + ", errors 46042=" + c[kCnhErrors]);
        }

        public static object CareerDialogOwnerCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = CdoClear(true, true, true) && !CdoClear(false, true, true) && !CdoClear(true, false, true) && !CdoClear(true, true, false);
            return SgLine("careerdialogowner", what, rows, true, "would 46050=" + c[kCdoWould] + ", fixed 46051=" + c[kCdoFixed] + ", errors 46052=" + c[kCdoErrors]);
        }
    }
}

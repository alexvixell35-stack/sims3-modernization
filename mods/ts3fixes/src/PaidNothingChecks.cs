namespace Ts3Fixes
{
    // docs/12326 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PaidNothingCheck run: each hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object PaidNothingCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return PdnLine(c, "synthwaiter", kPdnOldWould, kPdnOldFixed, kPdnMealErr, PdnPart(c, ", paid but not served ", kPdnPaidWould) + PdnPart(c, ", not served and not paid ", kPdnPaidFixed)
                        + PdnPart(c, ", plates cleared ", kPdnCleared) + PdnPart(c, ", free places chosen ", kPdnSeat) + PdnPart(c, ", fetched and paid ", kPdnFetched) + PdnPart(c, ", nobody brings it ", kPdnNobody))
                    + "\n" + PdnLine(c, "tattoofunds", kPdnRowWould, kPdnRowFixed, kPdnTatErr, PdnPart(c, ", unpaid but a success ", kPdnRunWould) + PdnPart(c, ", unpaid and no success ", kPdnRunFixed));
            if (what != "run") return "paidnothing <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(PdnChairHook), typeof(PdnSitHook), typeof(PdnWaitHook), typeof(PdnServeHook), typeof(PdnTattooTestHook), typeof(PdnTattooPayHook), typeof(PdnTattooEndHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            return "paidnothing check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string PdnPart(int[] c, string text, int slot) { return text + slot + "=" + c[slot]; }

        static string PdnLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + ")" + PdnPart(c, ": would ", would) + PdnPart(c, ", fixed ", done) + PdnPart(c, ", errors ", err) + more;
            DiagLine(line);
            return line;
        }
    }
}

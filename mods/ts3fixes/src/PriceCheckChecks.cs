namespace Ts3Fixes
{
    // docs/12332 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PriceCheck run: each hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object PriceCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return PrcLine(c, "venuerentprice", kPrcVenWould, kPrcVenFixed, kPrcVenErr, PrcPart(c, ", free lot, button off ", kPrcFreeWould) + PrcPart(c, ", free lot, button back ", kPrcFreeFixed))
                    + "\n" + PrcLine(c, "roundfunds", kPrcRndWould, kPrcRndFixed, kPrcRndErr, PrcPart(c, ", enough for those served ", kPrcRndEnough))
                    + "\n" + PrcLine(c, "toyovenfunds", kPrcToyWould, kPrcToyFixed, kPrcToyErr, "")
                    + "\n" + PrcLine(c, "bribeexact", kPrcBriWould, kPrcBriFixed, kPrcBriErr, "")
                    + "\n" + PrcLine(c, "boardingfunds", kPrcBrdWould, kPrcBrdFixed, kPrcBrdErr, "");
            if (what != "run") return "pricecheck <run|result>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(PrcVenueHook), typeof(PrcRoundHook), typeof(PrcToyHook), typeof(PrcBribeHook), typeof(PrcBoardHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            return "pricecheck: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string PrcPart(int[] c, string text, int slot) { return text + slot + "=" + c[slot]; }

        static string PrcLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + ")" + PrcPart(c, ": would ", would) + PrcPart(c, ", fixed ", done) + PrcPart(c, ", errors ", err) + more;
            DiagLine(line);
            return line;
        }
    }
}

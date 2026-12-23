namespace Ts3Fixes
{
    // docs/12345 harness check. Changes nothing.
    public static partial class Fixes
    {
        // GameWinsCheck run: every hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object GameWinsCheck(string what)
        {
            if (what == "result") return GmwnLine("gamewonevents", kGmwnGame) + "\n" + GmwnLine("hugheldpetwarm", kGmwnHug);
            if (what != "run") return "gamewins <run|result>";
            string gone = GmwnMissing(typeof(GmwnPoolHook)) + GmwnMissing(typeof(GmwnPongHook)) + GmwnMissing(typeof(GmwnThrowHook)) + GmwnMissing(typeof(GmwnHopHook)) + GmwnMissing(typeof(GmwnHugHook));
            return "gamewins check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string GmwnMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string GmwnLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

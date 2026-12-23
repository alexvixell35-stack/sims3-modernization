namespace Ts3Fixes
{
    // docs/12320 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SmallFindsCheck run: EA's members the hooks rest on are there and each hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object SmallFindsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return SmfLine(c, "callpetpass", kSmfPassWould, kSmfPassFixed, kSmfPassErr, "")
                    + "\n" + SmfLine(c, "tipexact", kSmfTipWould, kSmfTipFixed, -1, SmfPart(c, ", too little money, not counted ", kSmfTipPoor))
                    + "\n" + SmfLine(c, "moundtrout", kSmfTroutWould, kSmfTroutFixed, -1, "")
                    + "\n" + SmfLine(c, "moundtwo", kSmfMoundWould, kSmfMoundFixed, -1, "")
                    + "\n" + SmfLine(c, "pedestalwalk", kSmfBotWould, kSmfBotFixed, kSmfBotErr, SmfPart(c, ", no longer allowed after the walk ", kSmfBotTest));
            if (what != "run") return "smallfinds <run|result>";
            string gone = SmfMissing(typeof(SmfDoorHook)) + SmfMissing(typeof(SmfOutsideHook)) + SmfMissing(typeof(SmfPoolTipHook)) + SmfMissing(typeof(SmfMuralTipHook)) + SmfMissing(typeof(SmfFindHook)) + SmfMissing(typeof(SmfDigHook)) + SmfMissing(typeof(SmfPedestalHook));
            return "smallfinds check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string SmfMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }
        static string SmfPart(int[] c, string text, int slot) { return text + slot + "=" + c[slot]; }

        static string SmfLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + ")" + SmfPart(c, ": would ", would) + SmfPart(c, ", fixed ", done) + (err < 0 ? "" : SmfPart(c, ", errors ", err)) + more;
            DiagLine(line);
            return line;
        }
    }
}

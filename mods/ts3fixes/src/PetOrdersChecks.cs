namespace Ts3Fixes
{
    // docs/12316 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PetOrdersCheck run: EA's members the four hooks rest on are there and each hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object PetOrdersCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return PorLine(c, "borrowhorse", kPorHorseWould, kPorHorseFixed, kPorHorseErr, PorPart(c, ", swimmer would be asked ", kPorSwimWould) + PorPart(c, ", another one asked ", kPorSwimFixed) + PorPart(c, ", only swimmers ", kPorSwimOnly) + PorPart(c, ", borrow not started ", kPorNoBorrow))
                    + "\n" + PorLine(c, "guardasleep", kPorSleepWould, kPorSleepFixed, kPorSleepErr, "")
                    + "\n" + PorLine(c, "guardhouseroute", kPorDoorWould, kPorDoorFixed, kPorDoorErr, PorPart(c, ", cleared but stopped by another reason ", kPorDoorOther))
                    + "\n" + PorLine(c, "lureempty", kPorLureWould, kPorLureFixed, kPorLureErr, "");
            if (what != "run") return "petorders <run|result>";
            string gone = PorMissing(typeof(PorAskHook)) + PorMissing(typeof(PorClosestHook)) + PorMissing(typeof(PorBorrowHook)) + PorMissing(typeof(PorGuardHook)) + PorMissing(typeof(PorDoorHook)) + PorMissing(typeof(PorLureHook));
            return "petorders check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string PorMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }
        static string PorPart(int[] c, string text, int slot) { return text + slot + "=" + c[slot]; }

        static string PorLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + ")" + PorPart(c, ": would ", would) + PorPart(c, ", fixed ", done) + PorPart(c, ", errors ", err) + more;
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // docs/12338 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // NeverEndsCheck run: every hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object NeverEndsCheck(string what)
        {
            if (what == "result")
                return NvreLine("hungerstrikeleft", kNvreStrike) + "\n" + NvreLine("protestfrozen", kNvreFrozen) + "\n" + NvreLine("cleansheetsstay", kNvreSheets)
                    + "\n" + NvreLine("doingmoodlets", kNvreDoing) + "\n" + NvreLine("fireenginewish", kNvreEngine);
            if (what != "run") return "neverends <run|result>";
            string gone = NvreMissing(typeof(NvreLeaveHook)) + NvreMissing(typeof(NvreDropHook)) + NvreMissing(typeof(NvreEndHook)) + NvreMissing(typeof(NvreWakeHook)) + NvreMissing(typeof(NvrePodNapHook))
                + NvreMissing(typeof(NvreResetHook)) + NvreMissing(typeof(NvreEngineHook)) + (sNvreArrival == null ? " mChildOnArrivalCallback" : "") + (sNvreActorFun == null || sNvreTargetFun == null ? " mActorHadFunDecay/mTargetHadFunDecay" : "");
            return "neverends check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string NvreMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string NvreLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

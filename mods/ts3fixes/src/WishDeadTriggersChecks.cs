using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // wishdeadtriggers harness check (docs/2902). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WishDeadTriggersCheck
        //   "result <switch>"  one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" for wishresurrect, wishbetrayer or
        //                      wisharenawin (also to ts3native.log for the queue's logRequire)
        //   "run"              decision rows of the pure helpers: "wishdeadtriggers check: rows=True|False; <counters>"
        public static object WishDeadTriggersCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != null && what.StartsWith("result "))
            {
                string sw = what.Substring(7).Trim();
                int fix, would, err;
                if (sw == "wishresurrect") { fix = kWdtResFix; would = kWdtResWould; err = kWdtResErr; }
                else if (sw == "wishbetrayer") { fix = kWdtBetFix; would = kWdtBetWould; err = kWdtBetErr; }
                else if (sw == "wisharenawin") { fix = kWdtArenaFix; would = kWdtArenaWould; err = kWdtArenaErr; }
                else return "wishdeadtriggers: unknown switch " + sw;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fix + "=" + c[fix]
                    + ", errors " + err + "=" + c[err];
                if (sw == "wishresurrect" || sw == "wishbetrayer")
                    line += ", hook " + (EpSwapCount(sw == "wishresurrect" ? typeof(WdtResHook) : typeof(WdtBetHook)) > 0 ? "in" : "REFUSED");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wishdeadtriggers <run|result wishresurrect|result wishbetrayer|result wisharenawin>";
            bool rows = WdtArenaWinEvent(0) == EventTypeId.kWinWaterBalloonFight && WdtArenaWinEvent(1) == EventTypeId.kWinSnowballFight
                && WdtArenaWinEvent(2) == EventTypeId.kEventNone && WdtArenaMate(0, 4) == 2 && WdtArenaMate(3, 4) == 1 && WdtArenaMate(-1, 4) == -1
                && WdtArenaMate(0, 8) == -1 && WdtReadActor(false, true) && !WdtReadActor(true, true) && !WdtReadActor(false, false)
                && sWdtSlots != null && sWdtOver != null;
            return "wishdeadtriggers check: rows=" + rows + "; resurrect would " + c[kWdtResWould] + " fixed " + c[kWdtResFix] + " errors " + c[kWdtResErr]
                + "; betrayer would " + c[kWdtBetWould] + " fixed " + c[kWdtBetFix] + " errors " + c[kWdtBetErr]
                + "; arena would " + c[kWdtArenaWould] + " fixed " + c[kWdtArenaFix] + " errors " + c[kWdtArenaErr];
        }
    }
}

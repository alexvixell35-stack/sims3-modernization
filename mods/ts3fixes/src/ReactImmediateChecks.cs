using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Fixes
{
    // reactimmediate / neatimmediate harness check (docs/3200). Read-only.
    public static partial class Fixes
    {
        // ReactImmediateCheck run: the rules on EA's own definitions. Rows: PushDisgusted (immediate) on both sides needs no
        //   scoring; a non-immediate side (WashHands) on either side needs it; no side needs none. neatimmediate turns only
        //   Special_Tooltip_Dirty of an immediate definition into Pass.
        //   result  one line "reactimmediate result (switches on|off, on|off): would 32800=, fixed 32801=, errors 32802=,
        //           neat would 32803=, neat passed 32804=, neat errors 32805=" (also to ts3native.log for the queue's logRequire)
        public static object ReactImmediateCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("reactimmediate"), non = ShortcutOn("neatimmediate");
            string counts = "would 32800=" + c[kRiWould] + ", fixed 32801=" + c[kRiFixed] + ", errors 32802=" + c[kRiErrors]
                + ", neat would 32803=" + c[kNiWould] + ", neat passed 32804=" + c[kNiFixed] + ", neat errors 32805=" + c[kNiErrors];
            string sw = "(switches " + (on ? "on" : "off") + ", " + (non ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "reactimmediate result " + sw + ": " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "reactimmediate <run|result>";
            InteractionDefinition imm = Sink.PushDisgusted.Singleton, full = Sink.WashHands.Singleton;
            bool rows = !RiNeedsScoring(imm, imm) && !RiNeedsScoring(imm, null) && !RiNeedsScoring(null, null)
                && RiNeedsScoring(full, imm) && RiNeedsScoring(imm, full) && RiNeedsScoring(full, null)
                && NiPasses(InteractionTestResult.Special_Tooltip_Dirty, imm) && !NiPasses(InteractionTestResult.Special_Tooltip_Dirty, full)
                && !NiPasses(InteractionTestResult.Pass, imm) && !NiPasses(InteractionTestResult.Special_SimNotCheckedInResort, imm);
            return "reactimmediate check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
        }
    }
}

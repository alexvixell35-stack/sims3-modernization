using Sims3.SimIFace.CAS;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // docs/12341 harness check. "run" and "result" change nothing; "heal" is one of the looks that follow a load.
    public static partial class Fixes
    {
        // PairsReturnCheck run: every hook is in, and the pure rules.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        //   heal    the look for "walk" requests without an owner, now
        public static object PairsReturnCheck(string what)
        {
            if (what == "result") return PrsqLine("candyrun", kPrsqCandy) + "\n" + PrsqLine("walkerwalk", kPrsqWalker) + "\n" + PrsqLine("stagedeathautonomy", kPrsqStage);
            if (what == "heal")
            {
                int healed = 0, waiting = PrsqHeal(ref healed);
                return "pairsreturn heal: healed " + healed + ", too busy " + waiting;
            }
            if (what != "run") return "pairsreturn <run|result|heal>";
            string gone = PrsqMissing(typeof(PrsqCandyHook)) + PrsqMissing(typeof(PrsqWalkerHook)) + PrsqMissing(typeof(PrsqKillHook));
            if (sPrsqOfOrder == null || sPrsqOfSituation == null || sPrsqHeld == null) gone += " walk-request-lists";
            bool rules = PrsqAsked(2, 3) == 0 && PrsqAsked(3, 3) == 1 && PrsqAsked(6, 3) == 4 && PrsqAsked(1, 1) == 0 && PrsqAsked(4, 1) == 3
                && PrsqStray(3, 1, 0, true) == 2 && PrsqStray(1, 1, 0, true) == 0 && PrsqStray(0, 1, 0, true) == 0 && PrsqStray(3, 1, 1, true) == 0 && PrsqStray(3, 1, 0, false) == 0
                && PrsqDiedOnStage(SimDescription.DeathType.WateryGrave, false, false, true) && PrsqDiedOnStage(SimDescription.DeathType.HumanStatue, false, false, true)
                && !PrsqDiedOnStage(SimDescription.DeathType.None, false, false, true) && !PrsqDiedOnStage(SimDescription.DeathType.WateryGrave, true, false, true)
                && !PrsqDiedOnStage(SimDescription.DeathType.WateryGrave, false, true, true) && !PrsqDiedOnStage(SimDescription.DeathType.WateryGrave, false, false, false);
            return "pairsreturn check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string PrsqMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string PrsqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

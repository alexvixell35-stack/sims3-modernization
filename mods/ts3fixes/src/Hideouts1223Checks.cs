using System;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;

namespace Ts3Fixes
{
    // Checks for Hideouts1223.cs (docs/12319). 'run' tries the rules on the live game and puts everything back; 'result' reads the counters.
    public static partial class Fixes
    {
        static string HdoResult(string sw, int at)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + at + "=" + c[at] + ", fixed " + (at + 1) + "=" + c[at + 1] + ", errors " + (at + 2) + "=" + c[at + 2];
            DiagLine(line);
            return line;
        }

        // run: with a plumbob in the world, a wormhole call for a Sim who isn't active must leave it there (switch on) or hide it (off).
        public static string PlumbobKeepCheck(string op)
        {
            if (op == "result") return HdoResult("plumbobkeep", kHdoPlumb);
            if (op != "run") return "plumbobkeep <run|result>";
            string hooks = "hooks=" + (EpSwapCount(typeof(HdoHideHook)) + EpSwapCount(typeof(HdoShowHook)) + EpSwapCount(typeof(HdoWormInHook)) + EpSwapCount(typeof(HdoWormOutHook))) + "/4";
            if (!PlumbBob.IsInWorld()) return "plumbobkeep: VOID, no plumbob in the world, " + hooks;
            bool on = ShortcutOn("plumbobkeep"), kept, own;
            int[] c = PatchCounters();
            int would = c[kHdoPlumb], did = c[kHdoPlumb + 1];
            try
            {
                sHdoWormOther = true;
                PlumbBob.HidePlumbBob();
                kept = PlumbBob.IsInWorld();
                sHdoWormOther = false;
                PlumbBob.HidePlumbBob();
                own = !PlumbBob.IsInWorld();
            }
            finally
            {
                sHdoWormOther = false;
                PlumbBob.ShowPlumbBob();
                c[kHdoPlumb] = would; c[kHdoPlumb + 1] = did;
            }
            bool ok = kept == on && own && PlumbBob.IsInWorld();
            return "plumbobkeep: " + (ok ? "PASS" : "FAIL") + " switch=" + (on ? "on" : "off") + " kept-for-another-sim=" + kept + " hidden-for-the-active-sim=" + own + " back=" + PlumbBob.IsInWorld() + " " + hooks;
        }

        // run: two orders in a row; with the switch on the second one's Definition is another object than the first one's.
        public static string GemCutOwnCheck(string op)
        {
            if (op == "result") return HdoResult("gemcutown", kHdoGem);
            if (op != "run") return "gemcutown <run|result>";
            string hooks = "hooks=" + EpSwapCount(typeof(HdoCutHook)) + "/1";
            bool on = ShortcutOn("gemcutown");
            int[] c = PatchCounters();
            int would = c[kHdoGem], did = c[kHdoGem + 1];
            HdoOwnCut();
            object first = Gem.CutWithMachine.Singleton;
            HdoOwnCut();
            object second = Gem.CutWithMachine.Singleton;
            c[kHdoGem] = would; c[kHdoGem + 1] = did;
            bool ok = first != null && second != null && (first != second) == on;
            return "gemcutown: " + (ok ? "PASS" : "FAIL") + " switch=" + (on ? "on" : "off") + " own-definition=" + (first != second) + " " + hooks;
        }
    }
}

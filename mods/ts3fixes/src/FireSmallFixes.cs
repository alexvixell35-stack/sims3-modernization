using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A small EA fix around fire tiles (docs/985 §3b), off by default with a household variant.
    //
    // firegonetile / firegonetilehh (kFireGoneTile / kFireGoneTileHh). [verified, decompiled] ExtinguishBase.RemoveFire
    // tests the tile after the walk only for "someone else is using it" (UseCount != 0: go on to the next tile). A tile
    // that was destroyed during the walk (put out by another Sim, a sprinkler, rain, its lifetime) has UseCount 0, so the
    // Sim sprays the empty spot for the full Fire.TimeToExtinguish (15 sim-minutes for a full fire). Fix:
    // Fire.TimeToExtinguish answers 0 for a destroyed tile, so EA's timed loop ends on its next tick and the Sim goes on
    // to the next tile as it does for a tile in use. Not changed: EA still sends its put-out event for that tile.
    // Counters: [7180] destroyed tiles not sprayed, [7181] would (off), [7182] errors.
    //
    // FireGoneTileCheck("result") log "<sw> result (switch on|off): would n=.., fixed n=.., errors n=..; hh on|off"
    // (repro firegonetile-force).
    public static partial class Fixes
    {
        const int kFgt = 7180;

        static void ApplyFireSmallFixes()
        {
            // called from ApplyTuned: the package tuning is set there
            if (Instantiator.kFireGoneTile || Instantiator.kFireGoneTileHh)  // default off: no hook
                TunedLog("kFireGoneTile", Patch(typeof(Fire), "TimeToExtinguish", new Type[] { typeof(Sim) }, typeof(FgtTimeHook), "TimeHook", "TimeOrig"), "firegonetile hook");
        }

        public class FgtTimeHook
        {
            public float TimeHook(Sim actor)
            {
                float ea = TimeOrig(actor);
                try
                {
                    Fire f = (Fire)(object)this;
                    if (!f.HasBeenDestroyed) return ea;
                    int[] c = PatchCounters();
                    if (!ShortcutOn(IsPlayerSim(actor) ? "firegonetilehh" : "firegonetile")) { c[kFgt + 1]++; return ea; }
                    c[kFgt]++;
                    return FirePutOutCore.GoneTileTime(true, true, ea);
                }
                catch (Exception) { PatchCounters()[kFgt + 2]++; return ea; }
            }
            public float TimeOrig(Sim actor) { return 0f; } // receives Fire.TimeToExtinguish(Sim)'s original body
        }

        public static object FireSmallFixesCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FirePutOutCore.GoneTileTime(true, true, 15f) == 0f
                    && FirePutOutCore.GoneTileTime(true, false, 15f) == 15f   // control: a live tile keeps EA's time
                    && FirePutOutCore.GoneTileTime(false, true, 15f) == 15f;  // control: switch off
                return "FireSmallFixesCheck run: rules " + (ok ? "ok" : "WRONG")
                    + ", live firegonetile " + CkLive("firegonetile");
            }
            return "FireSmallFixesCheck result: gone tiles not sprayed " + c[kFgt] + ", would " + c[kFgt + 1] + ", errors " + c[kFgt + 2];
        }

        // One log line per switch per ask (queue logRequire reads ts3native.log). "run" is FireSmallFixesCheck's.
        public static object FireGoneTileCheck(string what)
        {
            if (what != "result") return FireSmallFixesCheck(what);
            int[] c = PatchCounters();
            string line = "firegonetile result (switch " + (ShortcutOn("firegonetile") ? "on" : "off") + "): would " + (kFgt + 1) + "=" + c[kFgt + 1]
                + ", fixed " + kFgt + "=" + c[kFgt] + ", errors " + (kFgt + 2) + "=" + c[kFgt + 2] + "; hh " + (ShortcutOn("firegonetilehh") ? "on" : "off");
            DiagLine(line);
            return line;
        }
    }
}

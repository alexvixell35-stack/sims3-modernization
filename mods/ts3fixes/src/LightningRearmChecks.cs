using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // lightningrearm harness check (docs/2933). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LightningRearmCheck run: rows of LmrAction (moodlet with no alarm -> arm again when on, would when off; a live alarm
        //   or no moodlet -> left alone); live: Sims in the world, how many carry one of the nine chain moodlets, how many of
        //   those moodlets have no alarm right now.
        //   result  one line "lightningrearm result (switch on|off): would 31032=, fixed reset 31030=, fixed load 31031=, errors 31033="
        //           (also to ts3native.log for the queue's logRequire)
        public static object LightningRearmCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lightningrearm");
            string counters = "would 31032=" + c[kLmrWould] + ", fixed reset 31030=" + c[kLmrReset] + ", fixed load 31031=" + c[kLmrLoad]
                + ", errors 31033=" + c[kLmrErrors];
            if (what == "result")
            {
                string line = "lightningrearm result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "lightningrearm <run|result>";
            bool rows = LmrAction(true, true, true) == 2 && LmrAction(false, true, true) == 1 && LmrAction(true, true, false) == 0
                && LmrAction(true, false, true) == 0 && LmrAction(false, false, false) == 0;
            bool members = sLmrTimers != null;
            int sims = 0, carriers = 0, noAlarm = 0;
            if (members)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                    sims++;
                    bool any = false;
                    foreach (BuffInstance b in new List<BuffInstance>(s.BuffManager.Buffs))
                    {
                        if (b == null) continue;
                        int act = LmrBuff(s, b, false);   // on = false: reads only, never arms
                        if (act == 1) noAlarm++;
                        if (act == 1 || LmrIsChain(b)) any = true;
                    }
                    if (any) carriers++;
                }
            string verdict = !rows || !members ? "UNEXPECTED" : noAlarm > 0 ? "BROKEN" : "FIXED";
            return "lightningrearm check (switch " + (on ? "on" : "off") + ", TimeTilNextBolt " + BuffLightningMagnet.TimeTilNextBolt + "): rows=" + rows
                + ", members=" + members + "; live: " + sims + " Sims, " + carriers + " with a chain moodlet, " + noAlarm
                + " moodlets with no alarm; verdict: " + verdict + "; lightningrearm: " + counters;
        }

        static bool LmrIsChain(BuffInstance b)
        {
            return b is BuffLightningMagnet.BuffInstanceLightningMagnet || b is BuffNotSoHealthyGlow.BuffInstanceNotSoHealthyGlow
                || b is BuffGiddy.BuffInstanceGiddy || b is BuffGiggleFits.BuffInstanceGiggleFits || b is BuffCottonMouth.BuffInstanceCottonMouth
                || b is BuffWretchingRainbows.BuffInstanceWretchingRainbows || b is BuffDoIEvenExist.BuffInstanceDoIEvenExist
                || b is BuffBlinkingInAndOutOfExistence.BuffInstanceBlinkingInAndOutOfExistence || b is BuffPlasmaticPlatitudes.BuffInstancePlasmaticPlatitudes;
        }
    }
}

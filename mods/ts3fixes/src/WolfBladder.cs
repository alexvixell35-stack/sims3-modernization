using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.TuningValues;

namespace Ts3Fixes
{
    // wolfbladder / wolfbladderhh (tunings kWolfBladder / kWolfBladderHh, off by default; docs/2178). EA bug fix.
    //
    // Motive.UpdateMotiveWithDecay [verified, decompiled + ilspycmd] sets num8 = TraitTuning.LycanthropyWerewolfSlowing*
    // for a werewolf's Bladder (0.75 in the shipped TraitTuning XML), Fun (1.0) and Energy (0.5), but only the Energy line
    // multiplies by it; the Bladder and Fun decay lines use num6 * num7 and drop num8. A werewolf's bladder empties at the
    // full human rate although the tuning ("Werewolf Modifier to slow bladder motive loss") says 75 %, while
    // InteractionInstance.AddMotiveDelta still slows the toilet's bladder gain by the same 0.75.
    // Fix (in motivemultonce's shared hook, Batch589Logic.cs BMmHook.DecayHook): for a werewolf (EA's
    // Motives.SimIsAWereWolf) with no motive delta for the commodity on its current interaction, the hook seeds
    // Motive.Decay with NaN and calls EA's body; when EA's decay branch ran (Decay written), the step is scaled by EA's
    // multiplier (WolfBladderCore.Scale); otherwise, or on any error, EA's result and Decay stand.
    // Counters: [11400] decay steps scaled, [11401] of them household Sims, [11402] errors (EA's result kept).
    // Check: tools/selftest/wolfbladder (WolfBladderCore).
    public static partial class Fixes
    {
        // Cheap tests first: commodity, switches, then the werewolf test and the current interaction's deltas.
        static bool WbWants(CommodityKind c, Sim sim, out bool player)
        {
            player = false;
            if (c != CommodityKind.Bladder && c != CommodityKind.Fun) return false;
            if (sim == null || sim.IsHorse) return false;
            bool on = ShortcutOn("wolfbladder"), hh = ShortcutOn("wolfbladderhh");
            if (!on && !hh) return false;
            try
            {
                if (sim.Motives == null || !sim.Motives.SimIsAWereWolf()) return false;
                player = IsPlayerSim(sim);
                if (!WolfBladderCore.Want(player, on, hh)) return false;
                InteractionInstance cur = sim.CurrentInteraction;
                if (cur != null && cur.MotiveDeltas != null)
                    foreach (MotiveDelta d in cur.MotiveDeltas) if (d.Motive == c) return false;  // EA's delta branch, no decay step
                return true;
            }
            catch (Exception) { PatchCounters()[11402]++; return false; }
        }

        static float WbMult(CommodityKind c)
        {
            return c == CommodityKind.Bladder ? TraitTuning.LycanthropyWerewolfSlowingBladderMotives : TraitTuning.LycanthropyWerewolfSlowingFunMotives;
        }

        // After EA's body: scale the decay step when EA's decay branch ran; else restore the Decay EA left alone.
        static float WbEnd(Motive m, CommodityKind c, float before, float after, float seed, bool player)
        {
            try
            {
                if (!WolfBladderCore.DecayRan(m.Decay)) { m.Decay = seed; return after; }
                float v = WolfBladderCore.Scale(before, after, WbMult(c), c == CommodityKind.Fun);
                if (v != after)
                {
                    PatchCounters()[11400]++;
                    if (player) PatchCounters()[11401]++;
                }
                return v;
            }
            catch (Exception)
            {
                PatchCounters()[11402]++;
                if (float.IsNaN(m.Decay)) m.Decay = seed;
                return after;
            }
        }
    }
}

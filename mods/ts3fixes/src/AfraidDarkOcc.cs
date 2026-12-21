using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // afraiddarkocc (tuning kAfraidDarkOcc, ON by default, restores EA intent; docs/2602). Wires up a tunable EA tuned but
    // never read.
    //
    // [verified, decompiled LunarCycleManager] kDisableAfraidOfDarkTraitList ("Tunable list of traits that prevents a sim from
    // getting the afraid of the dark buff"; shipped tuning: Brave, Daredevil, VampireHiddenTrait, LycanthropyWerewolf) is read
    // nowhere. The buff's two sources (SimUpdate's outdoor and room light checks) test only HasTrait(Coward), and
    // BuffAfraidOfTheDark.ShouldAdd tests only SomeoneToWatchOverMe / PromiseToProtect and OneWithNature, so a Coward vampire
    // or werewolf gets the moodlet in the dark.
    // Fix: after EA's ShouldAdd, refuse the buff when the Sim has a trait in EA's list (read at use). ShouldAdd is the gate
    // BuffManager.AddBuff runs before it adds or refreshes a buff, so this covers every source; a buff the Sim already has is
    // no longer refreshed and runs out on EA's timeout. Applies to all Sims (a tunable restored, docs/1024).
    //
    // Counters: [13720] buff refused for a listed trait (NPC), [13721] the same (household or selected Sim), [13722] errors,
    //   [14340] would: switch off at run time (hook in), EA let the buff onto a Sim with a listed trait (same read-only test).
    // Check: AfraidDarkOccChecks.cs.
    public static partial class Fixes
    {
        const int kAdoNpc = 13720, kAdoHh = 13721, kAdoErrors = 13722, kAdoWould = 14340;
        static FieldInfo sAdoList;  // LunarCycleManager.kDisableAfraidOfDarkTraitList (private static, [Tunable])

        static void ApplyAfraidDarkOcc()
        {
            if (!ShortcutOn("afraiddarkocc")) return;
            sAdoList = typeof(LunarCycleManager).GetField("kDisableAfraidOfDarkTraitList", BindingFlags.Static | BindingFlags.NonPublic);
            Patch(typeof(BuffAfraidOfTheDark), "ShouldAdd", null, typeof(AdoHook), "ShouldAddHook", "ShouldAddOrig");
        }

        // EA's tuned list as loaded; null when it cannot be read.
        static TraitNames[] AdoList()
        {
            return sAdoList == null ? null : sAdoList.GetValue(null) as TraitNames[];
        }

        // Pure (also used by the check): does one of the Sim's traits block the buff?
        internal static bool AdoBlocked(TraitNames[] list, Predicate<TraitNames> has)
        {
            if (list == null) return false;
            foreach (TraitNames t in list)
                if (t != TraitNames.Unknown && has(t)) return true;
            return false;
        }

        public class AdoHook
        {
            public bool ShouldAddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool r = ShouldAddOrig(bm, axisEffected, moodValue);
                if (!r) return r;
                try
                {
                    Sim a = bm != null ? bm.Actor : null;
                    if (a == null || a.TraitManager == null) return r;
                    TraitNames[] list = AdoList();
                    if (list == null) { PatchCounters()[kAdoErrors]++; return r; }
                    TraitManager tm = a.TraitManager;
                    if (!AdoBlocked(list, delegate (TraitNames t) { return tm.HasElement(t); })) return r;
                    // Read-only test above (traits, EA's list); ShouldAdd runs only when this buff is added, so no pre-filter.
                    if (!ShortcutOn("afraiddarkocc")) { PatchCounters()[kAdoWould]++; return r; }
                    PatchCounters()[IsPlayerSim(a) ? kAdoHh : kAdoNpc]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAdoErrors]++; }
                return r;
            }
            public bool ShouldAddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; } // the original
        }
    }
}

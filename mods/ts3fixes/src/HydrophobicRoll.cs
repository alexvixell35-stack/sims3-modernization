using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // hydrophobicroll (tuning kHydrophobicRoll, ON by default, restores EA intent; docs/2909).
    //
    // [verified, decompiled Trait.TraitValidForSimOccultType / ParserFunctions.ParseOccultTypes; trait XML read] A trait row's
    // OccultsTypesValidForTrait column defaults to "All" (the default row), which parses to uint.MaxValue and passes every Sim. Six rows
    // name occults: five single-occult reward traits (WerewolfAlphaDog, WitchMagicHands, FairyQueen, SuperVampire, PermaMermaid) and
    // Hydrophobic, which lists eleven occults (every one but Mermaid, Robot, TimeTraveler and ImaginaryDoll): "not for mermaids". EA's
    // test `(flag & simDes.OccultManager.CurrentOccultTypes) == 0 -> false` requires the Sim to HAVE one of the listed occults, so a Sim
    // with no occult never passes for Hydrophobic. Callers: AgingManager.GetValidTraits (age-up trait choice and random age-up traits),
    // TraitManager.AddRandomTrait, RandomizeTraitsDuringGameplay and AddReplaceTraitDuringGameplay. CAS does not call it and offers
    // Hydrophobic to every human, so EA meant the trait for normal Sims too.
    // Fix: when EA's answer is false, the trait's list names two or more occults and the Sim has no occult at all, the answer is true.
    // Single-occult reward traits, "All" traits and every Sim with an occult (mermaids included) keep EA's answer. All Sims (an EA bug fix,
    // no teleport, fake or save change).
    //
    // Counters: [30650] accepted (a no-occult Sim passed a multi-occult list), [30651] would (the same with the runtime switch off: EA's
    // false kept), [30652] errors. Check: HydrophobicRollChecks.cs.
    public static partial class Fixes
    {
        const int kHrqFixed = 30650, kHrqWould = 30651, kHrqErrors = 30652;

        static void ApplyHydrophobicRoll()
        {
            if (!ShortcutOn("hydrophobicroll")) return;
            Patch(typeof(Trait), "TraitValidForSimOccultType", new Type[] { typeof(SimDescription) }, typeof(HrqValidHook), "ValidHook", "ValidOrig");
        }

        // Pure (also used by the check): true when EA's false answer is the multi-occult bug for a Sim with no occult.
        internal static bool HrqAccept(bool eaResult, uint flag, uint simOccults)
        {
            if (eaResult || flag == uint.MaxValue || simOccults != 0) return false;
            int bits = 0;
            for (uint f = flag; f != 0 && bits < 2; f &= f - 1) bits++;
            return bits >= 2;
        }

        public class HrqValidHook
        {
            public bool ValidHook(SimDescription simDes)
            {
                bool ea = ValidOrig(simDes);
                if (ea || simDes == null || simDes.OccultManager == null) return ea;
                int[] c = PatchCounters();
                try
                {
                    Trait t = (Trait)(object)this;
                    if (!HrqAccept(false, (uint)t.OccultAvailabiltiyFlag, (uint)simDes.OccultManager.CurrentOccultTypes)) return false;
                    if (!ShortcutOn("hydrophobicroll")) { c[kHrqWould]++; return false; } // runtime switch off: EA's answer kept
                    c[kHrqFixed]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHrqErrors]++; return ea; }
            }
            public bool ValidOrig(SimDescription simDes) { return false; } // receives Trait.TraitValidForSimOccultType's original body
        }
    }
}

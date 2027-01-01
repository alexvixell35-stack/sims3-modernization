using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ltrtraitmult / ltrtraitmulthh (tunings kLtrTraitMult / kLtrTraitMultHh, on by default; docs/2184). EA bug fix.
    //
    // LongTermRelationship.UpdateLiking(float) [verified, decompiled + ilspycmd] multiplies every liking change by trait
    // multipliers. Two of them contradict EA's own tuning text:
    //  - Office Hero and Bot Fan are tested on Sim A only (A has the trait, B is the coworker / the Plumbot). A and B are
    //    whichever Sim came first when the relationship was made, so about half of an Office Hero's coworkers and of a Bot
    //    Fan's Plumbots never get the bonus ("for Office Hero sims ... whenever relationship is changed with a coworker").
    //  - Bot Fan ("relationship gain") is applied to losses too, so mean socials and the nightly decay (Relationship.DecayAll
    //    goes through UpdateLiking) hit those relationships 1.5x harder.
    // Nurturing and Super Nanny have the same slip on losses. That is ltrgainloss (SocialRel.cs, docs/2026), which hooks the
    // same method: each trait belongs to one of the two fixes, so no loss is corrected twice, whatever the order of the hooks.
    // officeheroboth (RewardFix1215.cs, docs/2056, a pull request of its own) corrects the Office Hero as Sim B in a hook on the
    // same method. Where that one is in and on for the pair, this one leaves the Office Hero to it, so the bonus is given once.
    // Fix: the hook works out what EA will multiply by and what its tuning says (LtrTraitMultCore.Factor) and scales the
    // change before EA's body runs; EA's sign test, clamps, events and state changes are untouched. Any surprise (missing
    // Sim, error, odd tuning): EA's change. Swapped only when kLtrTraitMult or kLtrTraitMultHh is True at load.
    // Counters: [11500] changes corrected, [11501] of them with an active-household Sim, [11502] errors (EA's change kept),
    // [16241] changes that would be corrected with the switch for their scope off (would-fix, EA's change kept).
    // Check: tools/selftest/ltrtraitmult (LtrTraitMultCore).
    public static partial class Fixes
    {
        static FieldInfo sLtmParent;
        static Type sLtmOther;  // officeheroboth's hook, null in a build without it
        const string kLtmOtherSw = "officeheroboth";  // a switch of another fix: only read here

        static void ApplyLtrTraitMult()
        {
            if (!Instantiator.kLtrTraitMult && !Instantiator.kLtrTraitMultHh) return;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            sLtmParent = typeof(LongTermRelationship).GetField("mParent", all);
            if (sLtmParent == null) return;  // EA's code changed: leave it alone
            sLtmOther = typeof(Fixes).GetNestedType("R15HeroHook", all);
            Patch(typeof(LongTermRelationship), "UpdateLiking", new Type[] { typeof(float) }, typeof(LtmHook), "LikeHook", "LikeOrig");
        }

        static bool LtmCoworker(SimDescription d, SimDescription other)
        {
            Occupation o = d.Occupation;
            return o != null && d.TraitManager.HasElement(TraitNames.OfficeHero) && o.Coworkers != null && o.Coworkers.Contains(other);
        }

        // officeheroboth multiplies for this pair: its hook is in and its switches, read the way it reads them, are on for both Sims.
        static bool LtmHeroDone(SimDescription a, SimDescription b)
        {
            return sLtmOther != null && LtrTraitMultCore.HeroDone(EpSwapCount(sLtmOther) > 0, ShortcutOn(kLtmOtherSw), ShortcutOn(kLtmOtherSw + "hh"), IsPlayerDesc(a) || IsPlayerDesc(b));
        }

        // 1 = EA's change. player: a Sim of the active household is in the relationship. apply: the switch for that scope is
        // on (else the factor is only counted as would-fix and EA's change is kept).
        static float LtmFactor(LongTermRelationship ltr, float change, out bool player, out bool apply)
        {
            player = false;
            apply = false;
            bool on = ShortcutOn("ltrtraitmult"), hh = ShortcutOn("ltrtraitmulthh");
            if (ltr == null || change == 0f || float.IsNaN(change)) return 1f;
            Relationship r = sLtmParent.GetValue(ltr) as Relationship;
            if (r == null) return 1f;
            SimDescription a = r.SimDescriptionA, b = r.SimDescriptionB;
            if (a == null || b == null || a.TraitManager == null || b.TraitManager == null) return 1f;
            Household act = Household.ActiveHousehold;
            player = act != null && (a.Household == act || b.Household == act);
            apply = LtrTraitMultCore.Want(player, on, hh);
            bool gain = change > 0f;
            bool aHero = LtmCoworker(a, b), bHero = LtmCoworker(b, a);
            if (bHero && !aHero && LtmHeroDone(a, b)) bHero = false;  // only the Bot Fan part is left for this fix
            bool aBot = a.TraitManager.HasElement(TraitNames.BotFan) && b.IsEP11Bot;
            bool bBot = b.TraitManager.HasElement(TraitNames.BotFan) && a.IsEP11Bot;
            if (!LtrTraitMultCore.Needed(gain, aHero, bHero, aBot, bBot)) return 1f;
            float heroMult = gain ? TraitTuning.OfficeHeroRelationshipMultiplier : TraitTuning.OfficeHeroRelationshipMultiplierLoss;
            return LtrTraitMultCore.Factor(gain, aHero, bHero, heroMult, aBot, bBot, TraitTuning.BotFanRelationshipMultiplier);
        }

        public class LtmHook
        {
            public void LikeHook(float change)
            {
                float f = 1f;
                bool player = false, apply = false;
                try { f = LtmFactor((object)this as LongTermRelationship, change, out player, out apply); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[11502]++; f = 1f; }
                if (f != 1f && f > 0f && !float.IsInfinity(f) && !float.IsNaN(f))
                {
                    if (!apply) PatchCounters()[16241]++;  // switch off for this scope: would-fix, EA's change kept
                    else
                    {
                        PatchCounters()[11500]++;
                        if (player) PatchCounters()[11501]++;
                        change *= f;
                    }
                }
                LikeOrig(change);
            }
            public void LikeOrig(float change) { }  // receives LongTermRelationship.UpdateLiking(float)'s original body
        }
    }
}

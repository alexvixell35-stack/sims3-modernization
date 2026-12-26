using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // discouragetrait (tuning kDiscourageTrait, ON by default, restores EA intent; docs/2480). Turns on
    // behavior EA tuned but never wired up.
    //
    // [verified, decompiled InteractionScorer] InteractionScorer.kDiscourageTraitScore (-50, also -50 in the shipped tuning) is
    // declared with the comment "Negative intensity value to add to the score of an interaction if it outputs to a conflicting
    // trait to one that your Sim has. For example, Slob Sims shouldn't want to autonomously choose interactions that output the
    // Neat Trait commodity." Nothing reads it. ScoreList (the output side of Tradeoff.GetScore, which only autonomy's
    // CalculateScoreForObjectInteraction calls) keeps the best trait output and the most negative one; it never checks for
    // conflicts, so a Slob scores a Neat-output interaction like a trait-neutral Sim does.
    // Fix: after EA's ScoreList, add kDiscourageTraitScore once when one of the outputs raises a trait commodity
    // (ConstantChange > 0) whose trait (EA's Trait.GetTraitFromCommodity) conflicts with one of the Sim's own traits (EA's
    // TraitManager.DoTraitsConflict, in the order EA's GetConflictingTraitsWithCurrentTraits uses). Scoring runs only for
    // autonomy (InteractionObjectPair.CalculateScore uses Autonomous priority); a player order is never scored, so it is not
    // touched. The hook goes in only when the switch is on at load (ScoreList runs for every scored interaction). It applies
    // to all Sims, household included: a scoring change is not a teleport, a fake or a save change (CLAUDE.md, docs/1024).
    //
    // Counters: [13110] penalty added (NPC), [13111] penalty added (household or selected Sim), [13112] errors, [14000] would
    // (a conflict seen with the runtime switch off: EA's score kept; the detection is read-only and runs the same way on and off).
    // Check: DiscourageTraitChecks.cs.
    public static partial class Fixes
    {
        const int kDtsNpc = 13110, kDtsHh = 13111, kDtsErrors = 13112, kDtsWould = 14000;

        static void ApplyDiscourageTrait()
        {
            if (!ShortcutOn("discouragetrait")) return;
            Patch(typeof(InteractionScorer), "ScoreList", null, typeof(DtsHook), "ScoreListHook", "ScoreListOrig");
        }

        // Pure (also used by the check): the score after EA's. The penalty goes in once, only on the output side.
        internal static float DtsScore(float ea, bool output, bool conflict, bool on, float penalty)
        {
            return on && output && conflict ? ea + penalty : ea;
        }

        // Pure: can this output make the interaction conflict at all? A trait commodity (EA's CommodityTest.IsTrait) raised.
        internal static bool DtsCandidate(CommodityKind k, float constantChange)
        {
            return constantChange > 0f && CommodityTest.IsTrait(k);
        }

        // Does one raised trait output conflict with one of the Sim's traits? Stops at the first.
        static bool DtsConflict(Sim a, List<CommodityChange> outputs)
        {
            TraitManager tm = a.TraitManager;
            if (tm == null) return false;
            foreach (CommodityChange cc in outputs)
            {
                if (cc == null || !DtsCandidate(cc.Commodity, cc.ConstantChange)) continue;
                TraitNames t = Trait.GetTraitFromCommodity(cc.Commodity);
                if (t == TraitNames.Unknown) continue;
                foreach (Trait own in tm.List)
                    if (own != null && own.Guid != t && TraitManager.DoTraitsConflict(own.Guid, t)) return true;
            }
            return false;
        }

        // Quick pre-filter without the Sim: any raised trait output at all (most tradeoffs have none).
        static bool DtsAnyCandidate(List<CommodityChange> outputs)
        {
            foreach (CommodityChange cc in outputs)
                if (cc != null && DtsCandidate(cc.Commodity, cc.ConstantChange)) return true;
            return false;
        }

        public class DtsHook
        {
            public float ScoreListHook(List<CommodityChange> commodityChangeList, TradeoffSide side, out string results, float multiplier, CommodityKind onlyAppliesToCommodity)
            {
                float r = ScoreListOrig(commodityChangeList, side, out results, multiplier, onlyAppliesToCommodity);
                if (side != TradeoffSide.kOutput || commodityChangeList == null || !DtsAnyCandidate(commodityChangeList)) return r;
                int[] c = PatchCounters();
                try
                {
                    Sim a = ((InteractionScorer)(object)this).Actor;
                    if (a == null || !DtsConflict(a, commodityChangeList)) return r;
                    if (!ShortcutOn("discouragetrait")) { c[kDtsWould]++; return r; } // switch flipped off after load: EA's score kept
                    c[IsPlayerSim(a) ? kDtsHh : kDtsNpc]++;
                    return DtsScore(r, true, true, true, InteractionScorer.kDiscourageTraitScore);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDtsErrors]++; }
                return r;
            }
            public float ScoreListOrig(List<CommodityChange> commodityChangeList, TradeoffSide side, out string results, float multiplier, CommodityKind onlyAppliesToCommodity) { results = null; return 0f; } // the original
        }
    }
}

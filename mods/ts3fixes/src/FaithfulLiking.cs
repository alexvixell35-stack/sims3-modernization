using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // faithfulliking [74150-74152] (docs/8705), ON by default: restores a part of the Generations reputations that EA tuned and never
    // connected. [verified, decompiled + tuning XML] RomanceVisibilityState has kLtrLikingMultiplerForEternallyFaithfulReputation (1.5 in
    // the game's tuning: "If sims with traits mentioned in kTraitsThatLikeEternallyFaithFulSims socialize with EternallyFaithful Reputed
    // sims, this multipler is applied to the LTR liking change") and the list of seven traits. No code reads either of them. Both are read
    // from the game here; no value is ours. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kFthLike = 74150;
        const BindingFlags kFthAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FthDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FthTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FthDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FthHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sFthParent = typeof(LongTermRelationship).GetField("mParent", kFthAll), sFthMult = typeof(RomanceVisibilityState).GetField("kLtrLikingMultiplerForEternallyFaithfulReputation", kFthAll),
            sFthTraits = typeof(RomanceVisibilityState).GetField("kTraitsThatLikeEternallyFaithFulSims", kFthAll);

        static void ApplyFaithfulLiking()
        {
            if (ShortcutOn("faithfulliking") && FthHave("faithfulliking", sFthParent, "LongTermRelationship.mParent") && FthHave("faithfulliking", sFthMult, "RomanceVisibilityState.kLtrLikingMultiplerForEternallyFaithfulReputation")
                && FthHave("faithfulliking", sFthTraits, "RomanceVisibilityState.kTraitsThatLikeEternallyFaithFulSims"))
                Patch(typeof(LongTermRelationship), "UpdateLikingFromSTC", new Type[] { typeof(ShortTermContextTypes), typeof(float) }, typeof(FthLikeHook), "LikeHook", "LikeOrig");
        }

        // Pure (also used by the check). Conversation takes the best of its multipliers (Charismatic, Just Married, small talk), not their
        // product, and so does this. A loss is never made bigger.
        internal static float FthBest(float now, float faithful, bool gain, bool applies) { return gain && applies && faithful > now ? faithful : now; }

        static bool FthLikes(SimDescription who, SimDescription faithful)
        {
            if (who == null || faithful == null || who.TraitManager == null || faithful.Reputation != Reputation.EternallyFaithful) return false;
            foreach (TraitNames t in (TraitNames[])sFthTraits.GetValue(null)) if (who.TraitManager.HasElement(t)) return true;
            return false;
        }

        public class FthLikeHook
        {
            public void LikeHook(ShortTermContextTypes shortTermContext, float multiplier)
            {
                float m = multiplier;
                try
                {
                    LongTermRelationship l = (LongTermRelationship)(object)this;
                    Relationship r = (Relationship)sFthParent.GetValue(l);
                    if (r != null && (FthLikes(r.SimDescriptionA, r.SimDescriptionB) || FthLikes(r.SimDescriptionB, r.SimDescriptionA)))
                    {
                        float best = FthBest(multiplier, (float)sFthMult.GetValue(null), STCData.GetCommodityChange(shortTermContext, l.Liking) > 0f, true);
                        if (best != multiplier && FthTry("faithfulliking", kFthLike)) { m = best; FthDone(true, kFthLike); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFthLike + 2]++; }
                LikeOrig(shortTermContext, m);
            }
            public void LikeOrig(ShortTermContextTypes shortTermContext, float multiplier) { }
        }
    }
}

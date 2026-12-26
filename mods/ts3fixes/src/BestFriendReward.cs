using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Fixes
{
    // bbfreset (docs/12533), ON. A Sim with the Charisma reward for many best friends turns a new Good Friend into a Best
    // Friend at once. LongTermRelationship.ChangeState does that with ForceChangeState, the tool that sets a pair up from
    // nothing: it keeps only HasMet and Kissed of the pair's bits and rolls the liking anew. During that one call the bits
    // the pair had are put back and the liking stays at least where it was. Create a Sim, cheats and every other caller
    // keep EA's result. ltrhistorybits (BLtHook, Batch589bLogic.cs) swaps the same two methods and keeps the three
    // friendship bits for every caller; these hooks are stacked on it and add the rest for the reward. Nothing new is saved.
    public static partial class Fixes
    {
        const int kBbf = 120456;  // would / fixed / errors
        static readonly FieldInfo sBbfLikingField = typeof(LongTermRelationship).GetField("mLiking", kInstAll);
        static readonly List<LongTermRelationship> sBbfRising = new List<LongTermRelationship>();  // pairs inside ChangeState(GoodFriend)
        static LongTermRelationship sBbfPair;  // the pair whose reward runs now
        static LongTermRelationship.InteractionBits sBbfBits;
        static float sBbfLiking;

        static void ApplyBestFriendReward()
        {
            Type[] state = { typeof(LongTermRelationshipTypes) };
            if (sLtBits == null || sBbfLikingField == null) { AppliedLog().Add("bbfreset: a field of LongTermRelationship was not found"); return; }
            Patch(typeof(LongTermRelationship), "ForceChangeState", state, typeof(BbfHook), "ForceHook", "ForceOrig");
            Patch(typeof(LongTermRelationship), "ChangeBitsForState", state, typeof(BbfHook), "BitsHook", "BitsOrig");
            Patch(typeof(LongTermRelationship), "ChangeState", state, typeof(BbfHook), "StateHook", "StateOrig");
        }

        public class BbfHook
        {
            // Only the step to Good Friend can give the reward.
            public void StateHook(LongTermRelationshipTypes newState)
            {
                if (newState != LongTermRelationshipTypes.GoodFriend) { StateOrig(newState); return; }
                LongTermRelationship me = (LongTermRelationship)(object)this;
                sBbfRising.Add(me);
                try { StateOrig(newState); }
                finally { sBbfRising.Remove(me); }
            }

            public void StateOrig(LongTermRelationshipTypes newState) { }

            public void ForceHook(LongTermRelationshipTypes newState)
            {
                LongTermRelationship me = (LongTermRelationship)(object)this;
                if (!BbfIsReward(me, newState)) { ForceOrig(newState); return; }
                sBbfPair = me;
                sBbfBits = me.LTRInteractionBits;
                sBbfLiking = me.Liking;
                try { ForceOrig(newState); }
                finally { sBbfPair = null; }
            }

            public void ForceOrig(LongTermRelationshipTypes newState) { }

            // EA has cut the bits and rolled the liking; the step to Best Friend, which reads them, comes next.
            public void BitsHook(LongTermRelationshipTypes newState)
            {
                BitsOrig(newState);
                LongTermRelationship me = (LongTermRelationship)(object)this;
                if (sBbfPair != me) return;
                sBbfPair = null;
                BbfKeep(me, sBbfBits, sBbfLiking);
            }

            public void BitsOrig(LongTermRelationshipTypes newState) { }
        }

        static bool BbfIsReward(LongTermRelationship pair, LongTermRelationshipTypes newState)
        {
            return newState == LongTermRelationshipTypes.BestFriend && pair.CurrentLTR == LongTermRelationshipTypes.GoodFriend && sBbfRising.Contains(pair);
        }

        static void BbfKeep(LongTermRelationship pair, LongTermRelationship.InteractionBits before, float liking)
        {
            try
            {
                LongTermRelationship.InteractionBits kept = pair.LTRInteractionBits | before;
                if (kept == pair.LTRInteractionBits && pair.Liking >= liking) return;
                PatchCounters()[kBbf]++;
                if (!ShortcutOn("bbfreset")) return;
                sLtBits.SetValue(pair, kept);
                if (pair.Liking < liking) sBbfLikingField.SetValue(pair, liking);
                PatchCounters()[kBbf + 1]++;
            }
            catch (Exception) { PatchCounters()[kBbf + 2]++; }
        }

        // reflect_call Ts3Fixes.Fixes.BestFriendRewardCheck: "run" = the hooks are in, "result" = the counters.
        public static object BestFriendRewardCheck(string what)
        {
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = "bbfreset result (switch " + (ShortcutOn("bbfreset") ? "on" : "off") + "): would " + kBbf + "=" + c[kBbf] + ", fixed " + (kBbf + 1) + "=" + c[kBbf + 1] + ", errors " + (kBbf + 2) + "=" + c[kBbf + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "bbfreset <run|result>";
            int hooks = EpSwapCount(typeof(BbfHook));
            bool ok = hooks == 3 && sLtBits != null && sBbfLikingField != null;
            return "bbfreset check: hooks " + hooks + " of 3; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}

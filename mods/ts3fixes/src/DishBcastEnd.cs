using System;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dishbcastend (tuning kDishBcastEnd, off by default; docs/2450). EA bug fix, all households (a dish object, no Sim scope).
    //
    // [verified, decompiled ServingContainer / PreparedFood / ReactionBroadcaster / Lot] A dirty dish starts two reaction
    // broadcasters (ServingContainer.CreateDirtyReactionBroadcaster: mDirtyBroadcaster "Complain About Dirty Dishes" and
    // mDirtyPetBroadcaster); only RemoveDirtyReactionBroadcaster disposes them, and only PreparedFood.Unspoil calls it.
    // ServingContainer.Dispose removes the dirty alarm but not these broadcasters, while PreparedFood.Dispose (its base) does
    // dispose its own mDisgustedBroadcaster. A washed or thrown-away dirty dish is destroyed with both broadcasters still on
    // Lot.mReactions; Lot.UpdateReactions drops them only on a full-lot update, so on lots that are not fully simulated they
    // stay with a destroyed broadcasting object (ErrorTrap-style finds on Plate / BowlLarge in 9-10 harness runs).
    // Fix: before EA's Dispose, a dish that still has either broadcaster gets EA's own RemoveDirtyReactionBroadcaster (the
    // broadcaster's Dispose takes itself off the lot while the dish still has its lot). Nothing else in Dispose changes.
    //
    // Counters: [13020] broadcasters ended at Dispose, [13021] left running (switch off), [13022] errors.
    // Check: DishBcastEndChecks.cs.
    public static partial class Fixes
    {
        const int kDbeEnded = 13020, kDbeSeenOff = 13021, kDbeErrors = 13022;
        static readonly FieldInfo sDbeDirty = typeof(ServingContainer).GetField("mDirtyBroadcaster", kInstAll);
        static readonly FieldInfo sDbePet = typeof(ServingContainer).GetField("mDirtyPetBroadcaster", kInstAll);

        static void ApplyDishBcastEnd()
        {
            if (sDbeDirty == null || sDbePet == null) { AppliedLog().Add("dishbcastend: not found: ServingContainer.mDirtyBroadcaster / mDirtyPetBroadcaster"); return; }
            Patch(typeof(ServingContainer), "Dispose", Type.EmptyTypes, typeof(DbeHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check): end the dish's broadcasters at Dispose?
        internal static bool DbeEnds(bool hasBroadcaster, bool on)
        {
            return on && hasBroadcaster;
        }

        static bool DbeHas(ServingContainer sc)
        {
            return sDbeDirty.GetValue(sc) != null || sDbePet.GetValue(sc) != null;
        }

        static void DbeEnd(ServingContainer sc)
        {
            int[] c = PatchCounters();
            try
            {
                if (!DbeHas(sc)) return;
                if (!DbeEnds(true, ShortcutOn("dishbcastend"))) { c[kDbeSeenOff]++; return; }
                sc.RemoveDirtyReactionBroadcaster();
                c[kDbeEnded]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDbeErrors]++; }
        }

        public class DbeHook
        {
            public void DisposeHook()
            {
                DbeEnd((ServingContainer)(object)this);
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives ServingContainer.Dispose
        }
    }
}

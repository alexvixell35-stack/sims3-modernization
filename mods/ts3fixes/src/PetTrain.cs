using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Four slips in the training of pets and in the hairball moodlet (docs/12490). Each has its own switch, all ON.
    // No tuning changed, nothing of ours is in the save, nothing already saved is rewritten.
    //
    //   praisekeeps      [120291-120293] A praise no longer takes away the trait it praises: only a move away from a trait can end it.
    //   agetraitrecord   [120294-120296] The bad trait of a neglected young pet is entered in its training record when it grows up, as after a trait choice.
    //   kittybagtrain    [120297-120299] Hiding in the kitty bag trains Skittish, as hiding under furniture does.
    //   hairballtimeout  [120300-120302] A hairball that times out leaves EA's kCountIfTimeout, not 0.
    // Counters each: found while off / done / errors.
    public static partial class Fixes
    {
        const int kPtnPraise = 120291, kPtnAge = 120294, kPtnBag = 120297, kPtnBall = 120300;

        static readonly FieldInfo sPtnRecord = typeof(PetManager).GetField("mPetReinforcementManager", kInstAll);

        static PetReinforcementManager sPtnPraised;  // the record a praise is being entered in, only during that call
        static BuffInstance sPtnTimedOut;  // the hairball that just timed out, until its removal a moment later

        static void ApplyPetTrain()
        {
            Patch(typeof(PetReinforcementManager), "ReinforceTrait", null, typeof(PtnPraiseHook), "PraiseHook", "PraiseOrig");
            Patch(typeof(PetReinforcementManager), "RemoveTraitFromOwner", null, typeof(PtnLossHook), "LossHook", "LossOrig");
            if (sPtnRecord != null) Patch(typeof(AgingManager), "AssignNewTraitsAfterAgeUp", null, typeof(PtnAgeHook), "AgeHook", "AgeOrig");
            else AppliedLog().Add("agetraitrecord: PetManager member not found, not patched");
            Type hide = typeof(KittyBag).GetNestedType("HideInKittyBag", BindingFlags.Public | BindingFlags.NonPublic);
            if (hide != null) Patch(hide, "Run", null, typeof(PtnBagHook), "BagHook", "BagOrig");
            else AppliedLog().Add("kittybagtrain: order not found, not patched");
            Patch(typeof(BuffHairball), "OnTimeout", null, typeof(PtnBallHook), "TimeoutHook", "TimeoutOrig");
            Patch(typeof(BuffHairball), "OnRemoval", null, typeof(PtnGoneHook), "GoneHook", "GoneOrig");
        }

        static void PtnError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        // Counts the case; true when the switch is on.
        static bool PtnCase(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // ---- praisekeeps: EA removes the trait whenever the number is short of the threshold, also when a praise has just raised it -------------------
        public class PtnPraiseHook
        {
            public void PraiseHook(Sim reinforcer, TraitNames traitName, bool isPraise, bool removeEvent)
            {
                PetReinforcementManager before = sPtnPraised;
                sPtnPraised = isPraise ? (PetReinforcementManager)(object)this : null;
                try { PraiseOrig(reinforcer, traitName, isPraise, removeEvent); }
                finally { sPtnPraised = before; }
            }
            public void PraiseOrig(Sim reinforcer, TraitNames traitName, bool isPraise, bool removeEvent) { }
        }

        public class PtnLossHook
        {
            // false: nothing removed. EA then stores the number the praise has reached.
            public bool LossHook(SimDescription ownerDesc, Sim ownerSim, Trait trait)
            {
                if (sPtnPraised != null && ReferenceEquals(sPtnPraised, this) && ownerDesc.HasTrait(trait.Guid) && PtnCase("praisekeeps", kPtnPraise)) return false;
                return LossOrig(ownerDesc, ownerSim, trait);
            }
            public bool LossOrig(SimDescription ownerDesc, Sim ownerSim, Trait trait) { return false; }
        }

        // ---- agetraitrecord ---------------------------------------------------------------------------------------------------------------------------
        public class PtnAgeHook
        {
            public void AgeHook(SimDescription simDescription, StateMachineClient ageTransitionStateMachine)
            {
                List<TraitNames> had = null;
                // Without a record there is nothing to correct: EA makes one later from the traits the pet then has.
                if (simDescription != null && simDescription.IsPet && simDescription.Age == CASAgeGenderFlags.Adult && simDescription.PetManager != null && sPtnRecord.GetValue(simDescription.PetManager) != null)
                {
                    had = new List<TraitNames>();
                    foreach (Trait t in simDescription.TraitManager.List) had.Add(t.Guid);
                }
                AgeOrig(simDescription, ageTransitionStateMachine);
                if (had == null) return;
                try
                {
                    foreach (Trait t in new List<Trait>(simDescription.TraitManager.List))
                        if (!had.Contains(t.Guid) && t.ReinforcementAxis != TraitReinforcementAxis.Undefined && PtnCase("agetraitrecord", kPtnAge))
                            PetReinforcementManager.AddedOrRemovedTraitWithPicker(simDescription, t, true);
                }
                catch (Exception e) { PtnError(kPtnAge, "agetraitrecord", e); }
            }
            public void AgeOrig(SimDescription simDescription, StateMachineClient ageTransitionStateMachine) { }
        }

        // ---- kittybagtrain ----------------------------------------------------------------------------------------------------------------------------
        // Only the outputs meant for training, by EA's own begin and end. Fun and the others stay as they are.
        internal static void PtnTrained(InteractionInstance hide)
        {
            try
            {
                InteractionTuning tuning = hide.InteractionObjectPair.Tuning;
                if (tuning == null || tuning.mTradeoff == null) return;
                bool? on = null;
                foreach (CommodityChange c in tuning.mTradeoff.mOutputs)
                {
                    if (!c.CommodityIsMeantForReinforcement) continue;
                    if (on == null) on = PtnCase("kittybagtrain", kPtnBag);
                    if (on == false) return;
                    hide.BeginCommodityUpdate(c, 1f, tuning.mTradeoff.AllowPraiseAutonomousReinforcement, tuning.mTradeoff.AllowScoldAutonomousReinforcement);
                    hide.EndCommodityUpdate(c.Commodity, true);
                }
            }
            catch (Exception e) { PtnError(kPtnBag, "kittybagtrain", e); }
        }

        public class PtnBagHook
        {
            public bool BagHook()
            {
                bool hidden = BagOrig();
                if (hidden) PtnTrained((InteractionInstance)(object)this);
                return hidden;
            }
            public bool BagOrig() { return false; }
        }

        // ---- hairballtimeout: EA's timeout sets the count, the removal right after it sets 0 -----------------------------------------------------------
        public class PtnBallHook
        {
            public void TimeoutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                TimeoutOrig(bm, bi, reason);
                sPtnTimedOut = bi;
            }
            public void TimeoutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }
        }

        public class PtnGoneHook
        {
            public void GoneHook(BuffManager bm, BuffInstance bi)
            {
                bool timedOut = bi != null && ReferenceEquals(bi, sPtnTimedOut);
                sPtnTimedOut = null;
                GoneOrig(bm, bi);
                if (!timedOut) return;
                try
                {
                    CatManager cat = bm.Actor.SimDescription.PetManager as CatManager;
                    if (cat != null && PtnCase("hairballtimeout", kPtnBall)) cat.SetHairballCount(BuffHairball.kCountIfTimeout);
                }
                catch (Exception e) { PtnError(kPtnBall, "hairballtimeout", e); }
            }
            public void GoneOrig(BuffManager bm, BuffInstance bi) { }
        }
    }
}

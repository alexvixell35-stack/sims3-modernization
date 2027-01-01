using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // teenbff (docs/12627), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // On the birthday from teen to young adult AgeUp ends the teen's best friendship: it takes the first relationship with the BFF bit and stops.
    // A pet's best friend carries the same bit, so a teen can lose the pet instead, and the friend from school stays.
    // LongTermRelationship.FindAndRemoveBFF keeps the two apart; so do we. AgeUp.RunNonPersistable is too large to replace, so the removal is caught.
    public static partial class Fixes
    {
        const int kTbfdlrWould = 121080;  // pets a birthday drops (off) / kept (on) / errors
        static readonly FieldInfo fTbfParent = typeof(LongTermRelationship).GetField("mParent", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyTeenBff()
        {
            Patch(typeof(LongTermRelationship), "RemoveInteractionBit", new Type[] { typeof(LongTermRelationship.InteractionBits) }, typeof(TbfdlrHook), "RemoveHook", "RemoveOrig");
            AppliedLog().Add("teenbff: a teen's birthday does not end the best friendship with a pet (docs/12627)");
        }

        public class TbfdlrHook
        {
            public void RemoveHook(LongTermRelationship.InteractionBits bit)
            {
                if (bit == LongTermRelationship.InteractionBits.BFF && TbfdlrKeep((LongTermRelationship)(object)this)) return;
                RemoveOrig(bit);
            }
            public void RemoveOrig(LongTermRelationship.InteractionBits bit) { }
        }

        // true = the pet stays; the human best friend, whom the game means, is dropped instead
        static bool TbfdlrKeep(LongTermRelationship ltr)
        {
            try
            {
                Relationship rel = fTbfParent.GetValue(ltr) as Relationship;
                if (rel == null || !rel.IsPetToHumanRelationship || !ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) return false;
                SimDescription teen = rel.SimDescriptionA.IsHuman ? rel.SimDescriptionA : rel.SimDescriptionB;
                Sim sim = teen.CreatedSim;
                if (!teen.Teen || sim == null || !(sim.CurrentInteraction is AgeUp)) return false;
                bool on = ShortcutOn("teenbff");
                PatchCounters()[on ? kTbfdlrWould + 1 : kTbfdlrWould]++;
                if (!on) return false;
                Relationship friend = null;
                foreach (Relationship r in Relationship.Get(teen))
                    if (!r.IsPetRel && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) { friend = r; break; }
                if (friend != null)
                {
                    friend.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    friend.GetOtherSimDescription(teen).HasBFF = false;
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTbfdlrWould + 2]++; return false; }
        }
    }
}

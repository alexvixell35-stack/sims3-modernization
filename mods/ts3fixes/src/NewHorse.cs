using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Three things that end another way than their sisters (docs/12769), all ON by default (EA bugs). No tuning change, nothing of our own in a save.
    //   newhorse     [125400-125402] A horse bought at the equestrian center is announced as a new pet (kNewPet) once to each human child or older of the home, as
    //                the adoption does (PetAdoption.PetAdoptionEndEventHandle). Not kPetAdoption: buying is not adopting. Told when the game reports the purchase
    //                (kBuyHorse, sent there alone, with the horse in the home), not after the 20 minutes: a reset or a load in that time would lose it.
    //   clonedpet    [125410-125412] The same for a pet cloned with the voucher, and its parent animal gets kNewOffspringPet, as after a birth.
    //   textdivorce  [125420-125422] A break-up by text in the same town: a marriage ends as Ex-spouse, the WooHoo and friendship marks stay, kBreakUp is sent once.
    // The text is recognised inside ForceChangeState and not by a hook on SendBreakUpText.OnCallFinished: textbreakforeign (docs/12475) compares that body with
    // EA's own and would stand down behind another hook.
    public static partial class Fixes
    {
        const int kNwhHorse = 125400, kNwhClone = 125410, kNwhText = 125420;  // each: missing (off) / put right (on) / errors
        const LongTermRelationship.InteractionBits kNwhPast = LongTermRelationship.InteractionBits.WooHoo | LongTermRelationship.InteractionBits.HaveBeenFriends | LongTermRelationship.InteractionBits.HaveBeenBestFriends;
        static readonly FieldInfo sNwhPair = typeof(LongTermRelationship).GetField("mParent", kInstAll), sNwhBits = typeof(LongTermRelationship).GetField("mInteraction", kInstAll);
        static EventListener sNwhEar;  // made anew after every load: the game drops all listeners then, and saves none

        // The check answers the picker for its own buyer. Nobody else sets these, and the hook on the picker does nothing else.
        static Sim sNwhPickFor;
        static SimDescription sNwhPick;

        static void ApplyNewHorse()
        {
            Patch(typeof(PetAdoption), "BuyHorse", typeof(NwhPickHook), "BuyHook", "BuyOrig");
            World.OnWorldLoadFinishedEventHandler -= NwhLoaded;
            World.OnWorldLoadFinishedEventHandler += NwhLoaded;
            if (EventTracker.Instance != null) NwhLoaded(null, null);  // the tuning came late: this runs inside the first load, whose round no longer calls it
            Patch(typeof(ScienceLab.CreateCloneOfPet), "InRabbitHole", Type.EmptyTypes, typeof(NwhCloneHook), "InHook", "InOrig");
            if (sNwhPair == null || sNwhBits == null) { AppliedLog().Add("textdivorce: not found: a field of LongTermRelationship"); return; }
            Patch(typeof(LongTermRelationship), "ForceChangeState", new Type[] { typeof(LongTermRelationshipTypes) }, typeof(NwhTextHook), "ForceHook", "ForceOrig");
        }

        static void NwhError(int slot, string name, Exception e)
        {
            PatchCounters()[slot + 2]++;
            DiagLine(name + ": " + e.GetType().Name + " " + e.Message);
        }

        // ---- newhorse, clonedpet -----------------------------------------------------------------------------------------
        // The list is copied: what an event sets off may change the household.
        static void NwhAnnounce(Household home, Sim pet)
        {
            foreach (Sim s in new List<Sim>(home.Sims))
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.ChildOrAbove) EventTracker.SendEvent(EventTypeId.kNewPet, s, pet);
        }

        static void NwhLoaded(object sender, EventArgs e)
        {
            try
            {
                if (sNwhEar != null) EventTracker.RemoveListener(sNwhEar);
                sNwhEar = EventTracker.AddListener(EventTypeId.kBuyHorse, NwhBought);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { NwhError(kNwhHorse, "newhorse", ex); }
        }

        // Actor: the buyer, target: the horse.
        static ListenerAction NwhBought(Event e)
        {
            try
            {
                Sim buyer = e.Actor as Sim, horse = e.TargetObject as Sim;
                if (buyer == null || horse == null || horse.Household == null || !object.ReferenceEquals(horse.Household, buyer.Household)) return ListenerAction.Keep;
                if (!ShortcutOn("newhorse")) { PatchCounters()[kNwhHorse]++; return ListenerAction.Keep; }
                NwhAnnounce(horse.Household, horse);
                PatchCounters()[kNwhHorse + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { NwhError(kNwhHorse, "newhorse", ex); }
            return ListenerAction.Keep;
        }

        public class NwhPickHook
        {
            public static bool BuyHook(Sim owner, GameObject obj, out SimDescription horseToBuy, out int horseCost)
            {
                if (sNwhPick == null || owner == null || !object.ReferenceEquals(owner, sNwhPickFor)) return BuyOrig(owner, obj, out horseToBuy, out horseCost);
                horseToBuy = sNwhPick;
                horseCost = 0;
                return true;
            }
            public static bool BuyOrig(Sim owner, GameObject obj, out SimDescription horseToBuy, out int horseCost) { horseToBuy = null; horseCost = 0; return false; }  // receives PetAdoption.BuyHorse
        }

        static ulong[] NwhPets(Sim s)
        {
            if (s == null || s.Household == null) return new ulong[0];
            List<SimDescription> pets = s.Household.CurrentMembers.PetSimDescriptionList;
            ulong[] ids = new ulong[pets.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = pets[i].SimDescriptionId;
            return ids;
        }

        // The clone is the one animal that is new in the home and a child of this one.
        static SimDescription NwhClone(Sim parent, ulong[] before)
        {
            foreach (SimDescription d in parent.Household.CurrentMembers.PetSimDescriptionList)
                if (Array.IndexOf(before, d.SimDescriptionId) < 0 && d.CreatedSim != null && d.Genealogy != null && parent.Genealogy.Children != null && parent.Genealogy.Children.Contains(d.Genealogy)) return d;
            return null;
        }

        static void NwhAfterClone(Sim parent, ulong[] before)
        {
            try
            {
                if (parent == null || parent.Household == null || parent.Genealogy == null) return;
                SimDescription clone = NwhClone(parent, before);
                if (clone == null) return;
                if (!ShortcutOn("clonedpet")) { PatchCounters()[kNwhClone]++; return; }
                EventTracker.SendEvent(EventTypeId.kNewOffspringPet, parent, clone.CreatedSim);
                NwhAnnounce(parent.Household, clone.CreatedSim);
                PatchCounters()[kNwhClone + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwhError(kNwhClone, "clonedpet", e); }
        }

        public class NwhCloneHook
        {
            public bool InHook()
            {
                ulong[] before = NwhPets(((InteractionInstance)(object)this).InstanceActor);
                bool r = InOrig();
                if (r) NwhAfterClone(((InteractionInstance)(object)this).InstanceActor, before);
                return r;
            }
            public bool InOrig() { return false; }
        }

        // ---- textdivorce -------------------------------------------------------------------------------------------------
        static bool NwhTexts(SimDescription from, SimDescription to)
        {
            if (from == null || to == null || from.CreatedSim == null) return false;
            Phone.SendBreakUpText text = from.CreatedSim.CurrentInteraction as Phone.SendBreakUpText;
            return text != null && object.ReferenceEquals(text.mOtherSimDesc, to);
        }

        // The pair whose break-up text is just being sent, with the sender first in out from. Null for every other change.
        static Relationship NwhTextPair(LongTermRelationship ltr, out SimDescription from, out SimDescription to)
        {
            from = to = null;
            try
            {
                Relationship pair = Phone.SendBreakUpText.PartnerOrHigher(ltr.CurrentLTR) ? sNwhPair.GetValue(ltr) as Relationship : null;
                if (pair == null) return null;
                if (NwhTexts(pair.SimDescriptionA, pair.SimDescriptionB)) { from = pair.SimDescriptionA; to = pair.SimDescriptionB; }
                else if (NwhTexts(pair.SimDescriptionB, pair.SimDescriptionA)) { from = pair.SimDescriptionB; to = pair.SimDescriptionA; }
                else return null;
                return pair;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwhError(kNwhText, "textdivorce", e); return null; }
        }

        // The marks go back into the field: AddInteractionBit would count the friend once more.
        static void NwhTextAfter(LongTermRelationship ltr, LongTermRelationship.InteractionBits past, SimDescription from, SimDescription to)
        {
            try
            {
                sNwhBits.SetValue(ltr, ltr.LTRInteractionBits | past);
                if (from.CreatedSim != null && to.CreatedSim != null) EventTracker.SendEvent(EventTypeId.kBreakUp, from.CreatedSim, to.CreatedSim);
                PatchCounters()[kNwhText + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NwhError(kNwhText, "textdivorce", e); }
        }

        public class NwhTextHook
        {
            public void ForceHook(LongTermRelationshipTypes newState)
            {
                LongTermRelationship me = (LongTermRelationship)(object)this;
                SimDescription from = null, to = null;
                if (newState != LongTermRelationshipTypes.Ex || NwhTextPair(me, out from, out to) == null) { ForceOrig(newState); return; }
                if (!ShortcutOn("textdivorce")) { PatchCounters()[kNwhText]++; ForceOrig(newState); return; }
                LongTermRelationship.InteractionBits past = me.LTRInteractionBits & kNwhPast;
                if (me.CurrentLTR == LongTermRelationshipTypes.Spouse) ForceOrig(LongTermRelationshipTypes.ExSpouse);
                if (Phone.SendBreakUpText.PartnerOrHigher(me.CurrentLTR)) ForceOrig(newState);  // not married, or the game refused Ex-spouse for this pair
                if (!Phone.SendBreakUpText.PartnerOrHigher(me.CurrentLTR)) NwhTextAfter(me, past, from, to);
            }
            public void ForceOrig(LongTermRelationshipTypes newState) { }
        }
    }
}

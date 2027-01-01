using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Four bugs of the game where two packs (or two rules of one pack) meet (docs/12738). All on by default; would / done / errors in the first three slots of ten.
    //   mascotspot    [124340-124342] an outfit from the special list stays at its place when the player picks it at a dresser
    //   skatecoat     [124350-124352] skating clothes and the clothes for afterwards are taken again when the Sim changed on the way to the rink
    //   resortcurfew  [124360-124363] a teen or child who is a guest of this resort is no runaway at curfew ([124363] children left alone)
    //   caselots      [124370-124373] the extra lots of a private eye case are places one can go to ([124373] lots left out of a draw)
    public static partial class Fixes
    {
        const int kPkmMascot = 124340, kPkmSkate = 124350, kPkmResort = 124360, kPkmCase = 124370;
        const BindingFlags kPkmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sPkmClothesTime = typeof(Sim).GetField("mLastPlayerDirectedClothingChange", kPkmAll);
        static readonly FieldInfo sPkmSkateIndex = typeof(SkatingRink.Skate).GetField("mSkateOutfitIndex", kPkmAll),
            sPkmWasCategory = typeof(SkatingRink.Skate).GetField("mPreviousOutfitCategory", kPkmAll), sPkmWasIndex = typeof(SkatingRink.Skate).GetField("mPreviousOutfitIndex", kPkmAll);

        static void ApplyPackMix3()
        {
            if (sPkmClothesTime == null) AppliedLog().Add("mascotspot: not found: Sim.mLastPlayerDirectedClothingChange");
            else Patch(typeof(Sim), "MarkUserDirectedClothingChange", Type.EmptyTypes, typeof(PkmMascotHook), "MarkHook", "MarkOrig");
            if (sPkmSkateIndex == null || sPkmWasCategory == null || sPkmWasIndex == null) AppliedLog().Add("skatecoat: not found: SkatingRink.Skate.mSkateOutfitIndex / mPreviousOutfitCategory / mPreviousOutfitIndex");
            else Patch(typeof(SkatingRink.Skate), "ApproachRink", Type.EmptyTypes, typeof(PkmSkateHook), "ApproachHook", "ApproachOrig");
            Patch(typeof(Sim), "IsSupervised", Type.EmptyTypes, typeof(PkmGuestHook), "SupervisedHook", "SupervisedOrig");
            Patch(typeof(Sim), "EnforceChildCurfew", Type.EmptyTypes, typeof(PkmGuestHook), "ChildHook", "ChildOrig");
            Patch(typeof(OpportunityManager), "FindValidTargets", typeof(PkmCaseHook), "FindHook", "FindOrig");
        }

        static void PkmError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 3) DiagLine(sw + " error: " + e.GetType().Name + " " + e.Message);
        }

        // ---- mascotspot. EA moves the outfit the player picked to the first place of its category. The special outfits (mermaid tail, diving gear, mascot...) are
        // looked up by place, and that table is not moved along: two of them swap their names.

        public class PkmMascotHook
        {
            public void MarkHook()
            {
                try
                {
                    Sim sim = (Sim)(object)this;
                    if (sim.CurrentOutfitCategory == OutfitCategories.Special && sim.CurrentOutfitIndex != 0 && !sim.SimDescription.IsSupernaturalForm)
                    {
                        if (ShortcutOn("mascotspot"))
                        {
                            sPkmClothesTime.SetValue(sim, SimClock.CurrentTime());  // EA's other half: the choice of the player holds for some hours
                            PatchCounters()[kPkmMascot + 1]++;
                            return;
                        }
                        PatchCounters()[kPkmMascot]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("mascotspot", kPkmMascot, e); }
                MarkOrig();
            }
            public void MarkOrig() { }  // Sim.MarkUserDirectedClothingChange
        }

        // ---- skatecoat. EA copies the clothes for the ice, and notes what to put on afterwards, before the walk; the coat comes on during the walk.

        static void PkmSkateAgain(SkatingRink.Skate skate)
        {
            Sim sim = skate.Actor;
            int had = (int)sPkmSkateIndex.GetValue(skate);
            if (had == -1 || sim == null || sim.HasBeenDestroyed) return;  // skates as he is
            if (sim.CurrentOutfitCategory == (OutfitCategories)sPkmWasCategory.GetValue(skate) && sim.CurrentOutfitIndex == (int)sPkmWasIndex.GetValue(skate)) return;
            if (sim.SimDescription.IsSupernaturalForm || SkatingRink.Skate.CalculateIfActorIsOccultSkater(sim)) return;  // another shape came over him on the way: EA's way
            if (!ShortcutOn("skatecoat")) { PatchCounters()[kPkmSkate]++; return; }
            sim.SimDescription.RemoveSpecialOutfit("SkatingOutfit");  // else EA takes the old copy again
            if (sim.CurrentOutfitCategory == OutfitCategories.Special) sim.UpdateOutfitInfo();  // the places behind it have moved up
            sPkmSkateIndex.SetValue(skate, -1);
            sPkmWasCategory.SetValue(skate, sim.CurrentOutfitCategory);
            sPkmWasIndex.SetValue(skate, sim.CurrentOutfitIndex);
            int made = -1;
            if (SkatingRink.Skate.CreateSkateOutfit(sim, skate.Target.IsIceRink, ref made)) sPkmSkateIndex.SetValue(skate, made);
            PatchCounters()[kPkmSkate + 1]++;
        }

        public class PkmSkateHook
        {
            public bool ApproachHook()
            {
                if (!ApproachOrig()) return false;
                try { PkmSkateAgain((SkatingRink.Skate)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("skatecoat", kPkmSkate, e); }
                return true;
            }
            public bool ApproachOrig() { return false; }  // SkatingRink.Skate.ApproachRink
        }

        // ---- resortcurfew. EA knows the home and a sleepover. The guest list itself: Lot.IsCheckedInResort also says yes to the owner of the resort.

        static bool PkmGuest(Sim sim)
        {
            if (sim == null || sim.SimDescription == null || !(sim.SimDescription.Teen || sim.SimDescription.Child)) return false;
            Lot lot = sim.LotCurrent;
            return lot != null && lot != sim.LotHome && lot.ResortManager != null && lot.ResortManager.IsCheckedIn(sim);
        }

        public class PkmGuestHook
        {
            // teens: moodlet, going home, police; children: only the warning an hour before asks here
            public bool SupervisedHook()
            {
                if (SupervisedOrig()) return true;
                try
                {
                    if (!PkmGuest((object)this as Sim)) return false;
                    if (!ShortcutOn("resortcurfew")) { PatchCounters()[kPkmResort]++; return false; }
                    PatchCounters()[kPkmResort + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("resortcurfew", kPkmResort, e); return false; }
            }
            public bool SupervisedOrig() { return false; }  // Sim.IsSupervised

            public void ChildHook()
            {
                try
                {
                    if (PkmGuest((object)this as Sim))
                    {
                        if (ShortcutOn("resortcurfew")) { PatchCounters()[kPkmResort + 1]++; PatchCounters()[kPkmResort + 3]++; return; }
                        PatchCounters()[kPkmResort]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("resortcurfew", kPkmResort, e); }
                ChildOrig();
            }
            public void ChildOrig() { }  // Sim.EnforceChildCurfew
        }

        // ---- caselots. EA fills up the lots of a case from every lot of the world.

        static bool PkmKindOk(CommercialLotSubType kind)
        {
            switch (kind)
            {
                case CommercialLotSubType.kEP10_Diving:
                case CommercialLotSubType.kEP10_Port:
                case CommercialLotSubType.kEP1_HiddenTomb:
                case CommercialLotSubType.kEP1_BaseCamp:
                case CommercialLotSubType.kEP11_BaseCampFuture:
                    return false;
            }
            return true;
        }

        static bool PkmLotOk(Lot l)
        {
            if (l.IsWorldLot || l.IsHouseboatLot() || UnchartedIslandMarker.IsUnchartedIsland(l)) return false;
            return !l.IsCommunityLot || PkmKindOk(l.CommercialLotSubType);
        }

        // Loops of the hook below, kept out of it: EA's method can sleep, and a loop variable of a sleeping method can end up in a save.
        static void PkmPut(List<Lot> picks, List<IGameObject> targets, bool behind)
        {
            foreach (Lot l in picks) { if (behind) targets.Remove(l); targets.Add(l); }  // behind the real target, as EA has it
            if (behind) PatchCounters()[kPkmCase + 1]++;
        }

        static void PkmCountBad(Opportunity toAdd, List<IGameObject> targets)
        {
            foreach (IGameObject o in targets)
            {
                Lot l = o as Lot;
                if (l == null || l == toAdd.TargetObject || PkmLotOk(l)) continue;
                PatchCounters()[kPkmCase]++;
                break;
            }
        }

        // The lots to put in beforehand; null or empty = EA's own draw. The lots EA puts in for certain (the target, its home, its building's lot) are counted, not taken.
        static List<Lot> PkmCasePick(Sim actor, Opportunity opp, Opportunity.OpportunitySharedData.InteractionCompleteEventInfo what, int wanted, List<IGameObject> targets, bool lotsOnly)
        {
            if (!lotsOnly || what.mAnyTargetValid) return null;
            Type def = what.mInteractionDefinitionType;
            List<Lot> sure = new List<Lot>();
            int given = targets.Count;
            if (Opportunity.OpportunitySharedData.InteractionCompleteEventInfo.IsObjectOfTypeForInteraction(def, opp.TargetObject)) { given++; sure.Add(opp.TargetObject as Lot); }
            if (given >= wanted) return null;
            Sim sim = opp.TargetObject as Sim;
            if (sim != null && Opportunity.OpportunitySharedData.InteractionCompleteEventInfo.IsObjectOfTypeForInteraction(def, sim.LotHome)) { given++; sure.Add(sim.LotHome); }
            if (opp.TargetObject is RabbitHole && Opportunity.OpportunitySharedData.InteractionCompleteEventInfo.IsObjectOfTypeForInteraction(def, opp.TargetObject.LotCurrent)) { given++; sure.Add(opp.TargetObject.LotCurrent); }
            if (given >= wanted) return null;

            bool snoop = def == PrivateEyeInteractions.SnoopForClues.Singleton.GetType();
            List<Lot> open = new List<Lot>(), shut = new List<Lot>();  // shut: a good place, only not at this hour
            int bad = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                // EA's own conditions
                if (l.IsWorldLot || l.LotType == LotType.Tutorial || actor.LotHome == l || sim != null && sim.LotHome == l || snoop && l.IsResidentialLot) continue;
                if (sure.Contains(l) || targets.Contains(l) || !Opportunity.OpportunitySharedData.InteractionCompleteEventInfo.IsObjectOfTypeForInteraction(def, l)) continue;
                if (!PkmLotOk(l)) bad++;
                else if (!l.IsCommunityLot || l.IsOpenVenue()) open.Add(l);
                else shut.Add(l);
            }
            if (bad == 0 || open.Count + shut.Count == 0) return null;
            if (!ShortcutOn("caselots")) return null;
            List<Lot> picks = new List<Lot>();
            while (given + picks.Count < wanted && open.Count + shut.Count > 0)
            {
                List<Lot> from = open.Count > 0 ? open : shut;
                Lot l = RandomUtil.GetRandomObjectFromList(from);
                from.Remove(l);
                picks.Add(l);
            }
            PatchCounters()[kPkmCase + 3] += bad;
            return picks;
        }

        public class PkmCaseHook
        {
            public static void FindHook(Sim actor, Opportunity toAdd, Opportunity.OpportunitySharedData.InteractionCompleteEventInfo intei, int numTimesRequired, List<IGameObject> targets, bool lotsOnly)
            {
                List<Lot> picks = null;
                try
                {
                    picks = PkmCasePick(actor, toAdd, intei, numTimesRequired, targets, lotsOnly);
                    if (picks != null) PkmPut(picks, targets, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("caselots", kPkmCase, e); }
                FindOrig(actor, toAdd, intei, numTimesRequired, targets, lotsOnly);
                try
                {
                    if (picks != null && picks.Count > 0) PkmPut(picks, targets, true);
                    else if (lotsOnly && !intei.mAnyTargetValid && !ShortcutOn("caselots")) PkmCountBad(toAdd, targets);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PkmError("caselots", kPkmCase, e); }
            }
            public static void FindOrig(Sim actor, Opportunity toAdd, Opportunity.OpportunitySharedData.InteractionCompleteEventInfo intei, int numTimesRequired, List<IGameObject> targets, bool lotsOnly) { }  // OpportunityManager.FindValidTargets
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12765: ownchildren, ON by default. Three kinds of own child are never properly announced to the game.
    //
    // [verified, decompiled] Pregnancy.CreateNewborns sends kNewBaby (once a birth), and for each child kNewOffspring and kParentAdded per parent and
    //   kChildBornOrAdopted. Hospital (Create Baby With) does the same; adoption and the clone send the last three, without kNewBaby. Three makers do not:
    //     AlienUtils.MaleHaveBabyHome.GetNewBorns              the alien baby a man keeps (only kHadBaby comes, later, which is another event)
    //     ForbiddenFruitTree.HarvestPlantSim.GetNewBorn        the PlantSim baby (only kBornFromTheSoil)
    //     TimeMachine.TryForBabyAlarm.AlarmCallback            the teen, young adult or elder who steps out of the time machine (nothing of its own)
    //   Genealogy.AddChild sends kChildBornOrAdopted (and kGotChildAndAgeTransition) as soon as the PARENT has a Sim. Here the child's Sim is made afterwards, so
    //   that event names no child: the wishes that look at the child (boy, girl, grandparent, aunt, uncle, sibling) ignore it, only "N grandchildren", which
    //   counts the family, comes true by it. An ordinary birth has the same empty event, followed by the one with the child.
    // Fix: once the child has its Sim and its household, the events are sent with the child: kNewBaby for the two babies only (its listener LifeEventRewards
    //   pays every parent), the other three for all. An alien baby counts only when it stays in the father's household.
    //
    // Where: the alien birth is told in AcquirePregnancyStateMachine, EA's next step after GetNewBorns. Another fix of ours (alienbabyquiet, docs/12705)
    //   answers GetNewBorns itself for fathers who are not played, and the birth in front of a hook there would be missed.
    // AlarmCallback may sleep (GiveOutfit): its hook keeps nothing but the numbers of the children the parents had before.
    //
    // Counters: [125270] children not announced (off) / [125271] announced (on) / [125272] errors.
    public static partial class Fixes
    {
        const int kOcn = 125270;

        static readonly Type sOcnAlarm = typeof(TimeMachine).GetNestedType("TryForBabyAlarm", kInstAll);
        static readonly FieldInfo sOcnDad = sOcnAlarm == null ? null : sOcnAlarm.GetField("mFatherID", kInstAll), sOcnMom = sOcnAlarm == null ? null : sOcnAlarm.GetField("mMotherID", kInstAll);
        static readonly List<ulong> sOcnTold = new List<ulong>();  // the last children told, so that none is told twice

        static void ApplyOwnChildren()
        {
            Patch(typeof(AlienUtils.MaleHaveBabyHome), "AcquirePregnancyStateMachine", Type.EmptyTypes, typeof(OcnAlienHook), "NextHook", "NextOrig");
            Patch(typeof(ForbiddenFruitTree.HarvestPlantSim), "GetNewBorn", Type.EmptyTypes, typeof(OcnPlantHook), "BornHook", "BornOrig");
            if (sOcnDad == null || sOcnMom == null) AppliedLog().Add("ownchildren: not found: TimeMachine.TryForBabyAlarm or its parents");
            else Patch(sOcnAlarm, "AlarmCallback", Type.EmptyTypes, typeof(OcnMachineHook), "BornHook", "BornOrig");
        }

        static void OcnError(Exception e)
        {
            if (PatchCounters()[kOcn + 2]++ < 5) DiagLine("ownchildren: error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void OcnTell(Sim child, bool baby)
        {
            SimDescription d = child == null || child.HasBeenDestroyed ? null : child.SimDescription;
            if (d == null || d.Genealogy == null || d.Household == null || sOcnTold.Contains(d.SimDescriptionId)) return;
            sOcnTold.Add(d.SimDescriptionId);
            if (sOcnTold.Count > 16) sOcnTold.RemoveAt(0);
            if (!ShortcutOn("ownchildren")) { PatchCounters()[kOcn]++; return; }
            if (baby) EventTracker.SendEvent(new SimDescriptionEvent(EventTypeId.kNewBaby, d));
            foreach (Genealogy g in new List<Genealogy>(d.Genealogy.Parents))
            {
                Sim parent = g == null || g.SimDescription == null ? null : g.SimDescription.CreatedSim;
                if (parent == null) continue;
                EventTracker.SendEvent(EventTypeId.kNewOffspring, parent, child);
                EventTracker.SendEvent(EventTypeId.kParentAdded, child, parent);
            }
            EventTracker.SendEvent(EventTypeId.kChildBornOrAdopted, null, child);
            PatchCounters()[kOcn + 1]++;
        }

        static void OcnAlien(object self)
        {
            try
            {
                AlienUtils.MaleHaveBabyHome b = self as AlienUtils.MaleHaveBabyHome;
                if (b == null || b.Actor == null || b.Actor.Household == null || b.mNewborns == null) return;
                foreach (Sim s in new List<Sim>(b.mNewborns))
                    if (s != null && s.Household == b.Actor.Household) OcnTell(s, true);  // not kept = with the aliens, who fetch it at once
            }
            catch (ResetException) { throw; }
            catch (Exception e) { OcnError(e); }
        }

        static Sim OcnPlant(Sim child)
        {
            try { OcnTell(child, true); }
            catch (ResetException) { throw; }
            catch (Exception e) { OcnError(e); }
            return child;
        }

        static SimDescription OcnParent(object alarm, FieldInfo who) { return SimDescription.Find((ulong)who.GetValue(alarm)); }

        // The children the mother has now. Null = not known, then nobody is told.
        static ulong[] OcnBefore(object alarm)
        {
            try
            {
                SimDescription mom = OcnParent(alarm, sOcnMom);
                if (mom == null || mom.Genealogy == null) return null;
                List<ulong> ids = new List<ulong>();
                foreach (Genealogy g in mom.Genealogy.Children) if (g.SimDescription != null) ids.Add(g.SimDescription.SimDescriptionId);
                return ids.ToArray();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { OcnError(e); return null; }
        }

        // A new child of both, grown, with a Sim and at home with the mother: EA takes it away again when it finds no place.
        static void OcnAfter(object alarm, ulong[] before)
        {
            if (before == null) return;
            try
            {
                SimDescription mom = OcnParent(alarm, sOcnMom), dad = OcnParent(alarm, sOcnDad);
                if (mom == null || dad == null || mom.Household == null) return;
                foreach (Genealogy g in new List<Genealogy>(mom.Genealogy.Children))
                {
                    SimDescription d = g.SimDescription;
                    if (d != null && d.TeenOrAbove && d.CreatedSim != null && d.Household == mom.Household
                        && Array.IndexOf(before, d.SimDescriptionId) < 0 && dad.Genealogy.Children.Contains(g)) OcnTell(d.CreatedSim, false);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { OcnError(e); }
        }

        public class OcnAlienHook
        {
            protected void NextHook()
            {
                OcnAlien(this);
                NextOrig();
            }
            protected void NextOrig() { } // receives AlienUtils.MaleHaveBabyHome.AcquirePregnancyStateMachine
        }

        public class OcnPlantHook
        {
            private Sim BornHook() { return OcnPlant(BornOrig()); }
            private Sim BornOrig() { return null; } // receives ForbiddenFruitTree.HarvestPlantSim.GetNewBorn
        }

        public class OcnMachineHook
        {
            private void BornHook()
            {
                ulong[] before = OcnBefore(this);
                BornOrig();
                OcnAfter(this, before);
            }
            private void BornOrig() { } // receives TimeMachine.TryForBabyAlarm.AlarmCallback
        }
    }
}

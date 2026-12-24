using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12221: what is lost when a family ends (the last Sim dies, or the social worker takes the children).
    public static partial class Fixes
    {
        const int kUrkLast = 112700, kUrkSw = 112703, kUrkHome = 112706, kUrkAbsent = 112709, kUrkKin = 112712;
        const int kUrkMaxFamily = 8;  // EA's own limit in MoveSimDescriptionToNewHousehold (seven invented Sims and the child)

        delegate void UrkMoveFn(SimDescription sim);
        delegate void UrkVoidFn();

        const BindingFlags kUrkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). UrkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool UrkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void UrkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool UrkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sUrkGhostHouse = typeof(Urnstone.ReturnToGrave).GetField("mHousehold", kUrkAll);
        static readonly MethodInfo sUrkMoveKid = typeof(SocialWorkerChildAbuseSituation).GetMethod("MoveSimDescriptionToNewHousehold", kUrkAll);
        static readonly MethodInfo sUrkGather = typeof(SocialWorkerChildAbuseSituation).GetMethod("GatherPlaceholderKids", kUrkAll);
        static readonly FieldInfo sUrkTakeKids = typeof(SocialWorkerChildAbuseSituation).GetField("mTakeHousholdKids", kUrkAll);
        static readonly MethodInfo sUrkLook = typeof(Urnstone).GetMethod("UpdateVisualStates", kUrkAll);
        static Lot sUrkDeathLot, sUrkHomeLot;     // set while EA's LastSimCleanup runs
        static SimDescription sUrkKid;            // the child EA is about to invent a family for
        static ulong sUrkKinFrom, sUrkKinTo;      // household ids: brothers and sisters from the first go to the second

        static void ApplyLastSimUrns()
        {
            bool last = ShortcutOn("lasturnkeep"), sw = ShortcutOn("swurnkeep"), home = ShortcutOn("lastsimhomelot"), kin = ShortcutOn("swkin");
            // for lasturnkeep
            if (last || home) Patch(typeof(GrimReaperSituation), "LastSimCleanup", new Type[] { typeof(GrimReaperSituation) }, typeof(UrkLastHook), "LastHook", "LastOrig");
            if (last)
            {
                Patch(typeof(Household), "HandleLastSimsDeath", Type.EmptyTypes, typeof(UrkHouseHook), "EndHook", "EndOrig");
                if (UrkHave("lasturnkeep", sUrkGhostHouse, "ReturnToGrave.mHousehold")) Patch(typeof(Urnstone.ReturnToGrave), "DestroyGhost", Type.EmptyTypes, typeof(UrkGhostHook), "GhostHook", "GhostOrig");
            }
            // for lastsimhomelot
            if (home) Patch(typeof(MovingSituation), "CleanUpLotForMoveOut", new Type[] { typeof(Lot) }, typeof(UrkCleanHook), "CleanHook", "CleanOrig");
            // for swurnkeep
            if (sw || kin) Patch(typeof(SocialWorkerChildAbuseSituation), "MoveSimDescriptionToNewHousehold", new Type[] { typeof(SimDescription) }, typeof(UrkKidHook), "KidHook", "KidOrig");
            // for swkin
            if (kin) Patch(typeof(SimUtils.HouseholdCreationSpec), "Instantiate", Type.EmptyTypes, typeof(UrkSpecHook), "SpecHook", "SpecOrig");
            // for swabsentkids
            if (ShortcutOn("swabsentkids") && UrkHave("swabsentkids", sUrkMoveKid, "MoveSimDescriptionToNewHousehold") && UrkHave("swabsentkids", sUrkGather, "GatherPlaceholderKids") && UrkHave("swabsentkids", sUrkTakeKids, "mTakeHousholdKids"))
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ShiftKidsToNewHouseholds", new Type[] { typeof(List<Sim>), typeof(bool) }, typeof(UrkShiftHook), "ShiftHook", "ShiftOrig");
        }

        // ---- urns

        static Vector3 UrkSpot(Lot lot, Vector3 other)
        {
            if (lot == null || lot.IsWorldLot) return other;
            Mailbox box = lot.FindMailbox();
            return box != null ? box.Position : lot.EntryPoint();
        }

        // Every urn with a dead Sim in this inventory: to "keep" (a family that goes on), else to the graveyard, else on the ground at pos.
        // One bad urn does not stop the others. The same object is moved, no copy is made.
        static void UrkSave(string sw, int would, Inventory from, Inventory keep, Vector3 pos)
        {
            if (from == null) return;
            foreach (Urnstone u in from.FindAll<Urnstone>(false))
            {
                if (u == null || u.HasBeenDestroyed || u.DeadSimsDescription == null) continue;
                if (!UrkTry(sw, would)) continue;
                try { UrkMove(u, from, keep, pos); }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine(sw + ": " + e.GetType().Name); }
                UrkDone(UrkSafe(u, from), would);
            }
        }

        static bool UrkSafe(Urnstone u, Inventory from)
        {
            if (u.HasBeenDestroyed) return false;
            return u.InInventory ? u.ItemComp.InventoryParent != from : u.InWorld;
        }

        static void UrkMove(Urnstone u, Inventory from, Inventory keep, Vector3 pos)
        {
            if (from.GetInUse(u)) from.SetNotInUse(u);
            if (!from.TryToRemove(u)) from.RemoveByForce(u);
            try
            {
                if (keep != null) keep.TryToAdd(u);
                if (!u.InInventory) GrimReaperSituation.AddGraveToRandomMausoleum(u);
            }
            finally { if (!u.InInventory) UrkGround(u, pos); }
        }

        // The way EA takes an urn out of a pocket (ReturnToGrave.RunFromInventory), but never destroyed when no good place is found.
        static void UrkGround(Urnstone u, Vector3 pos)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(u, new World.FindGoodLocationParams(pos), false)) u.SetPosition(pos);
            World.AddObjectToScene(u.ObjectId);
            u.AddToWorld();
            u.SetOpacity(1f, 0f);
            if (sUrkLook != null) ((UrkVoidFn)Bind(typeof(UrkVoidFn), u, sUrkLook))();  // urn or gravestone, as the place asks
        }

        static Inventory UrkStock(Household h) { return h == null || h.SharedFamilyInventory == null ? null : h.SharedFamilyInventory.Inventory; }

        public class UrkLastHook
        {
            public static void LastHook(GrimReaperSituation situation)
            {
                Sim s = situation.LastSimOfHousehold;
                if (s == null) { LastOrig(situation); return; }
                bool trip = GameUtils.IsAnyTravelBasedWorld();
                Lot home = trip ? null : s.LotHome;  // read before EA empties the household
                try
                {
                    Vector3 pos = UrkSpot(home, situation.LastGraveCreated != null && situation.LastGraveCreated.InWorld ? situation.LastGraveCreated.Position : s.Position);
                    UrkSave("lasturnkeep", kUrkLast, s.Inventory, null, pos);
                    if (home != null && home != situation.Lot && UrkTry("lastsimhomelot", kUrkHome)) { sUrkDeathLot = situation.Lot; sUrkHomeLot = home; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkLast + 2]++; }
                try { LastOrig(situation); }
                finally { sUrkDeathLot = null; sUrkHomeLot = null; }
            }
            public static void LastOrig(GrimReaperSituation situation) { }
        }

        public class UrkCleanHook
        {
            public static void CleanHook(Lot lot)
            {
                Lot home = sUrkHomeLot;
                if (home == null || lot != sUrkDeathLot) { CleanOrig(lot); return; }
                sUrkDeathLot = null; sUrkHomeLot = null;
                CleanOrig(home);
                UrkDone(home.Household == null, kUrkHome);
            }
            public static void CleanOrig(Lot lot) { }
        }

        // A household without anyone is destroyed with its family inventory: the end of every family, whoever was last.
        // After a marriage or a merge the inner hook of marrymoveinventory hands that inventory to the other household: the urns go
        // along. Only what it leaves behind is saved afterwards: EA's Destroy only asks for the end, the things live a tick longer.
        public class UrkHouseHook
        {
            public void EndHook()
            {
                Household h = (Household)(object)this;
                Inventory left = null;
                Vector3 pos = Vector3.Zero;
                try
                {
                    if (!GameStates.IsTravelling && !GameStates.IsEditTownState && UrkStock(h) != null)
                    {
                        Lot home = h.LotHome;
                        pos = UrkSpot(home, home != null ? home.Position : Vector3.Zero);
                        if (MvfHeir(sMvfCtx, h) != null) left = UrkStock(h);
                        else UrkSave("lasturnkeep", kUrkLast, UrkStock(h), null, pos);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkLast + 2]++; }
                EndOrig();
                if (left == null) return;
                try { UrkSave("lasturnkeep", kUrkLast, left, null, pos); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkLast + 2]++; }
            }
            public void EndOrig() { }
        }

        // A playable ghost who goes back to his grave: EA hands his things to the family; with nobody left they die with his object.
        public class UrkGhostHook
        {
            public void GhostHook()
            {
                try
                {
                    Urnstone.ReturnToGrave i = (Urnstone.ReturnToGrave)(object)this;
                    Household h = sUrkGhostHouse.GetValue(i) as Household;
                    if (h != null && h.NumMembers == 0 && i.Actor != null && !i.Actor.HasBeenDestroyed && i.Target != null)
                        UrkSave("lasturnkeep", kUrkLast, i.Actor.Inventory, null, i.Target.Position);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkLast + 2]++; }
                GhostOrig();
            }
            public void GhostOrig() { }
        }

        // ---- social worker

        static bool UrkFamilyStays(Household h, SimDescription kid)
        {
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d != kid && d.IsHuman && d.TeenOrAbove) return true;
            return false;
        }

        static List<SimDescription> UrkKids(Household h)
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.IsHuman && d.ChildOrBelow && d.IsValidDescription) l.Add(d);
            return l;
        }

        public class UrkKidHook
        {
            public void KidHook(SimDescription sim)
            {
                Household old = null;
                try
                {
                    old = sim == null || !sim.IsValidDescription ? null : sim.Household;
                    Sim s = old == null ? null : sim.CreatedSim;
                    if (old != null)
                    {
                        bool stays = UrkFamilyStays(old, sim);
                        Vector3 pos = UrkSpot(old.LotHome, s != null ? s.Position : Vector3.Zero);
                        if (s != null) UrkSave("swurnkeep", kUrkSw, s.Inventory, stays ? UrkStock(old) : null, pos);
                        if (old.NumMembers == 1) UrkSave("swurnkeep", kUrkSw, UrkStock(old), null, pos);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkSw + 2]++; }
                ulong from = old == null ? 0 : old.HouseholdId;
                bool second = old != null && sim.IsHuman && from == sUrkKinFrom && Household.Find(sUrkKinTo) != null;
                sUrkKid = old != null && sim.IsHuman ? sim : null;
                try { KidOrig(sim); }
                finally { sUrkKid = null; }
                if (old == null || !sim.IsHuman || sim.Household == null) return;
                if (second && UrkTry("swkin", kUrkKin)) UrkDone(sim.Household.HouseholdId == sUrkKinTo, kUrkKin);
                sUrkKinFrom = from; sUrkKinTo = sim.Household.HouseholdId;
            }
            public void KidOrig(SimDescription sim) { }
        }

        // The invented family: the one the brother or sister got, or a new one with room for all of them. EA's method calls this
        // first, before anything can yield, so the note is used up here.
        public class UrkSpecHook
        {
            public Household SpecHook()
            {
                SimDescription kid = sUrkKid;
                sUrkKid = null;
                if (kid != null && kid.Household != null && ShortcutOn("swkin"))
                {
                    if (kid.Household.HouseholdId == sUrkKinFrom)
                    {
                        Household h = Household.Find(sUrkKinTo);
                        if (h != null && h.NumMembers > 0 && h.NumMembers < kUrkMaxFamily) return h;
                    }
                    SimUtils.HouseholdCreationSpec spec = (SimUtils.HouseholdCreationSpec)(object)this;
                    int kids = UrkKids(kid.Household).Count;
                    while (spec.Sims.Count > 1 && spec.Sims.Count + kids > kUrkMaxFamily) spec.Sims.RemoveAt(RandomUtil.GetInt(1, spec.Sims.Count - 1));
                }
                return SpecOrig();
            }
            public Household SpecOrig() { return null; }
        }

        // The end of a family without an adult: the children who have no Sim in the world go too, the way EA takes placeholders.
        public class UrkShiftHook
        {
            public void ShiftHook(List<Sim> listOfKidsInHousehold, bool adultsOnLot)
            {
                SocialWorkerChildAbuseSituation p = ((SocialWorkerChildAbuseSituation.RouteToLot)(object)this).Parent;
                Household h = p == null || p.Lot == null ? null : p.Lot.EffectiveHousehold;  // read before EA empties the lot
                ShiftOrig(listOfKidsInHousehold, adultsOnLot);
                if (adultsOnLot || h == null) return;
                try { UrkFetch(p, h); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUrkAbsent + 2]++; }
            }
            public void ShiftOrig(List<Sim> listOfKidsInHousehold, bool adultsOnLot) { }
        }

        static void UrkFetch(SocialWorkerChildAbuseSituation p, Household h)
        {
            if (!(bool)sUrkTakeKids.GetValue(p) || UrkFamilyStays(h, null)) return;
            List<SimDescription> left = UrkKids(h);
            if (left.Count == 0) return;
            if (!UrkTry("swabsentkids", kUrkAbsent)) return;
            ((UrkVoidFn)Bind(typeof(UrkVoidFn), p, sUrkGather))();
            UrkMoveFn move = (UrkMoveFn)Bind(typeof(UrkMoveFn), p, sUrkMoveKid);
            foreach (SimDescription d in left)
            {
                if (d.Household != h) continue;  // gathered as a placeholder
                if (d.IsEnrolledInBoardingSchool()) d.BoardingSchool.OnRemovedFromSchool();
                move(d);
            }
            foreach (SimDescription d in left) UrkDone(d.Household != null && d.Household != h, kUrkAbsent);
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Families split and merged in Edit Town, and every move that empties a household (docs/11600). Three switches, all ON by default.
    // No tuning value changes and nothing of ours goes into the save. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   binsplitpockets [103000-103002] a family split or merged from the clipboard keeps what every Sim carries
    //   mergeproperties [103003-103005] a household that is emptied by a move hands its properties to the household it joins
    //   mergeguard      [103006-103008] an Edit Town move that breaks off half way is closed properly
    public static partial class Fixes
    {
        const int kEtmPockets = 103000, kEtmProps = 103003, kEtmGuard = 103006;

        const BindingFlags kEtmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). EtmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool EtmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void EtmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool EtmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sEtmBin = typeof(Bin).GetField("mHouseholds", kEtmAll), sEtmList = typeof(RealEstateManager).GetField("mAllProperties", kEtmAll), sEtmOwner = typeof(PropertyData).GetField("mOwner", kEtmAll),
            sEtmDays = typeof(ResortManager).GetField("mDaysSinceUpdatePerHousehold", kEtmAll);

        static readonly MethodInfo sEtmDirty = typeof(Bin).Assembly.GetType("Sims3.Gameplay.EditTownModel").GetMethod("DirtyWorldBins", kEtmAll);  // an internal class
        delegate void EtmVoidFn();

        static void ApplyEditTownMoves()
        {
            if (ShortcutOn("binsplitpockets") && EtmHave("binsplitpockets", sEtmBin, "Bin.mHouseholds"))
                Patch(typeof(Bin), "CreateSimInventoryFromHousehold", new Type[] { typeof(SimDescription), typeof(Household) }, typeof(EtmPocketHook), "PocketHook", "PocketOrig");
            bool props = ShortcutOn("mergeproperties") && EtmHave("mergeproperties", sEtmList, "RealEstateManager.mAllProperties") && EtmHave("mergeproperties", sEtmOwner, "PropertyData.mOwner");
            // mergeproperties also needs Household.HandleLastSimsDeath and GameplayMovingModel.Apply: MoveFix.cs has swapped both and calls EtmLast / EtmPaid
            if (props || ShortcutOn("mergeguard"))
                Patch(typeof(GameEntryMovingModel), "Apply", Type.EmptyTypes, typeof(EtmApplyHook), "ApplyHook", "EtmOrig");  // for mergeguard
            World.OnWorldQuitEventHandler += delegate { sEtmA = sEtmB = sEtmTo = null; sEtmPay = 0; };
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the empty pocket at this place put a later Sim on the wrong entry? The last two entries are the fridge and the family inventory.
        internal static bool EtmShifts(ulong[] pockets, int at)
        {
            if (at < 0 || at >= pockets.Length - 2 || pockets[at] != 0) return false;
            for (int i = at + 1; i < pockets.Length - 2; i++) if (pockets[i] != 0) return true;
            return false;
        }

        // One property owned by both sides: which one stays? The whole building beats a share.
        internal static bool EtmTakeTheirs(bool theirsWhole, bool oursWhole) { return theirsWhole && !oursWhole; }

        // Did EA's move end early? At its end it forgets the source household; it returns before the start when there is no one to move to.
        internal static bool EtmBrokeOff(bool started, bool sourceKept) { return started && sourceKept; }

        // ---- binsplitpockets --------------------------------------------------------------------------------------------

        static HouseholdContents EtmContents(Household h)
        {
            if (h != null && Bin.Singleton != null)
                foreach (HouseholdContents c in (IEnumerable)sEtmBin.GetValue(Bin.Singleton)) if (c != null && c.Household != null && c.Household.HouseholdId == h.HouseholdId) return c;
            return null;
        }

        public class EtmPocketHook
        {
            public void PocketHook(SimDescription simDesc, Household household)
            {
                HouseholdContents box = null;
                int at = -1, was = 0;
                bool hit = false;
                try
                {
                    box = EtmContents(household);
                    if (box != null && box.Inventories != null && simDesc != null)
                    {
                        at = household.CurrentMembers.AllSimDescriptionList.IndexOf(simDesc);
                        was = box.Inventories.Length;
                        hit = EtmShifts(box.Inventories, at);
                        if (at >= 0 && at < was - 2 && box.Inventories[at] != 0) at = -1;  // EA takes this one out itself
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmPockets + 2]++; }
                PocketOrig(simDesc, household);
                try
                {
                    // the Sim leaves the member list next, so his empty entry leaves the pocket list as a full one does
                    if (box == null || at < 0 || at >= was - 2 || box.Inventories.Length != was || box.Inventories[at] != 0) return;
                    if (!ShortcutOn("binsplitpockets")) { if (hit) PatchCounters()[kEtmPockets]++; return; }
                    box.RemoveInventoryIndex(at);
                    if (hit) EtmDone(box.Inventories.Length == was - 1, kEtmPockets);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmPockets + 2]++; }
            }
            public void PocketOrig(SimDescription simDesc, Household household) { }
        }

        // ---- mergeproperties --------------------------------------------------------------------------------------------

        static Household sEtmA, sEtmB;   // the two households of the Edit Town move that runs
        static Household sEtmTo;         // who got properties in the move that runs
        static int sEtmPay;              // the worth of a property both had: paid when EA has set the funds

        // Called before Household.HandleLastSimsDeath (MoveFix.cs): `emptied` is destroyed next. A death or a removal outside a move has no other household.
        static void EtmLast(Household emptied)
        {
            Household other = emptied == null ? null : emptied == sEtmA ? sEtmB : emptied == sEtmB ? sEtmA : null;
            MvfCtx c = sMvfCtx;
            if (other == null && c != null) other = MoveFixCore.OtherHousehold(emptied, c.Src, c.Pre, c.Recv);
            if (other == null || other == emptied || other.IsSpecialHousehold || emptied.RealEstateManager == null || other.RealEstateManager == null || sEtmList == null || sEtmOwner == null) return;
            List<PropertyData> theirs = (List<PropertyData>)sEtmList.GetValue(emptied.RealEstateManager), ours = (List<PropertyData>)sEtmList.GetValue(other.RealEstateManager);
            List<PropertyData> go = new List<PropertyData>();
            foreach (PropertyData p in theirs)
                if (p != null && !(emptied.LotHome != null && p.World == GameUtils.GetCurrentWorld() && p.LotId == emptied.LotHome.LotId)) go.Add(p);  // the home itself: EA has put its worth into the funds
            if (go.Count == 0 || !EtmTry("mergeproperties", kEtmProps)) return;
            int before = EtmWorth(go) + EtmWorth(ours), pay = 0;
            foreach (PropertyData p in go)
            {
                PropertyData mine = ours.Find(delegate(PropertyData q) { return q.World == p.World && q.LotId == p.LotId && q.ObjectId == p.ObjectId; });
                if (mine != null)
                {
                    PropertyData sold = EtmTakeTheirs(p.IsFullOwner, mine.IsFullOwner) ? mine : p;
                    pay += sold.TotalValue;
                    if (sold == p) { sold.CurrentCollectibleFunds = 0; continue; }  // stays behind, EA disposes of it with the household
                    ours.Remove(mine);
                    sEtmOwner.SetValue(mine, emptied.RealEstateManager);
                    theirs.Add(mine);
                }
                theirs.Remove(p);
                sEtmOwner.SetValue(p, other.RealEstateManager);
                ours.Add(p);
                EtmResort(p, other);
                RealEstateModel.FirePropertyBought(p);  // map tags of the played household; no "bought" event for wishes: nobody bought it
            }
            if (emptied.RealEstateManager.WasGivenFiveStarResortAwards) other.RealEstateManager.WasGivenFiveStarResortAwards = true;
            sEtmTo = other;
            sEtmPay += pay;
            EtmDone(EtmWorth(ours) + pay == before, kEtmProps);  // nothing lost, nothing doubled
        }

        static int EtmWorth(List<PropertyData> l) { int n = 0; foreach (PropertyData p in l) n += p.TotalValue; return n; }

        // ResortManager.PurchaseLot without its question for a new name: the owner's household is known to the resort.
        static void EtmResort(PropertyData p, Household owner)
        {
            if (p.PropertyType != RealEstatePropertyType.Resort || p.World != GameUtils.GetCurrentWorld()) return;
            Lot lot = LotManager.GetLot(p.LotId);
            IDictionary days = lot != null && lot.ResortManager != null && sEtmDays != null ? sEtmDays.GetValue(lot.ResortManager) as IDictionary : null;
            if (days != null && !days.Contains(owner)) days.Add(owner, Activator.CreateInstance(sEtmDays.FieldType.GetGenericArguments()[1], true));
        }

        // Called when EA's move is over and the funds are set (here and in MoveFix.cs).
        static void EtmPaid()
        {
            Household h = sEtmTo;
            int pay = sEtmPay;
            sEtmTo = null; sEtmPay = 0;
            if (h == null || h.HasBeenDestroyed) return;
            if (pay != 0) h.ModifyFamilyFunds(pay);
            foreach (Sim s in h.AllActors) if (s.MapTagManager != null) s.ResetMapTagManager();
        }

        // ---- mergeguard -------------------------------------------------------------------------------------------------

        public class EtmApplyHook : GameEntryMovingModel
        {
            public void ApplyHook()
            {
                Household src = mSourceHousehold, dst = mTargetLot != null ? mTargetLot.Household : null, was = Household.ActiveHousehold;
                bool started = src != null && (mTargetLot == null ? mTargetSimList.Count > 0 : dst != null);
                int srcFunds = 0, dstFunds = 0;
                SimDescription chosen = PlumbBob.SelectedActor != null ? PlumbBob.SelectedActor.SimDescription : null;
                try { if (started) { srcFunds = GetHouseholdFunds(true); dstFunds = GetHouseholdFunds(false); } }  // as EA, before anybody moves
                catch (ResetException) { throw; }
                catch (Exception) { started = false; }
                sEtmA = src; sEtmB = dst;
                try { EtmOrig(); }
                finally { sEtmA = null; sEtmB = null; }
                try
                {
                    if (!EtmBrokeOff(started, mSourceHousehold != null) || !EtmTry("mergeguard", kEtmGuard)) return;
                    if (dst == null) foreach (ISimDescription d in mTargetSimList.Keys) { SimDescription sd = d as SimDescription; if (sd != null && sd.Household != null && sd.Household != src) dst = sd.Household; }
                    bool all = EtmIn(mSourceSimList.Keys, src) && EtmIn(mTargetSimList.Keys, dst);
                    AppliedLog().Add("mergeguard: an Edit Town move broke off; every Sim in place " + all);
                    if (all)
                    {
                        if (!src.HasBeenDestroyed) EtmClose(src, srcFunds, mSourceHouseholdDescription, mSourceHouseholdName);
                        if (dst != null && !dst.HasBeenDestroyed) EtmClose(dst, dstFunds, mTargetHouseholdDescription, mTargetHouseholdName);
                    }
                    if (mTargetLot == null && dst != null && !dst.HasBeenDestroyed && dst.CurrentMembers.Count > 0 && EtmContents(dst) == null) Bin.Singleton.StoreHousehold(dst);  // a new family without a lot lives in the clipboard only
                    if (PlumbBob.SelectedActor == null && chosen != null)
                    {
                        Sim s = chosen.CreatedSim;
                        if (s == null || s.HasBeenDestroyed || s.LotHome == null) s = was != null && !was.HasBeenDestroyed && was.LotHome != null ? was.GetRandomNonRoommateSim() : null;
                        if (s != null) PlumbBob.ForceSelectActor(s);
                    }
                    object town = Sims3.UI.Responder.Instance.EditTownModel;
                    if (town != null && sEtmDirty != null) ((EtmVoidFn)Fixes.Bind(typeof(EtmVoidFn), town, sEtmDirty))();
                    Bin.Singleton.FireContentsChanged();
                    EtmDone(true, kEtmGuard);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmGuard + 2]++; }
                finally
                {
                    try { EtmPaid(); }  // last: the funds are set now, by EA or above
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kEtmProps + 2]++; }
                }
            }
            public void EtmOrig() { }
        }

        static bool EtmIn(ICollection<ISimDescription> l, Household h)
        {
            foreach (ISimDescription d in l) { SimDescription sd = d as SimDescription; if (sd != null && (h == null || sd.Household != h)) return false; }
            return true;
        }

        static void EtmClose(Household h, int funds, string bio, string name)
        {
            if (h.CurrentMembers.Count == 0) return;
            h.SetFamilyFunds(funds);
            h.BioText = bio;
            h.Name = name;
            h.MarkSimsAsProtected();
        }
    }
}

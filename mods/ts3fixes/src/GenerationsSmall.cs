using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Smaller Generations fixes (docs/8704). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   memorypicturefree [74120-74122] the picture of a memory that is never shown is deleted from the save folder
    //   toyboxrefill      [74123-74125] a toy box that already has toys gets no starter toys on a move or a copy
    //   walkerdrag        [74126-74128] a baby walker is free again after a failed "Put in"
    //   toastretry        [74129-74131] a toast that was cancelled before the speech can be made later
    //   strollershare     [74132-74134] a parent at home can take the stroller the other one carries
    //   seesawcallwait    [74135-74137] a call to the seesaw that comes too late no longer leaves the second Sim waiting for ever
    //   slidepets         [74138-74140] pets are not offered as guests for the slip slide
    //   washerdrag        [74141-74143] clothes dragged into the washing machine are used up, as in the hamper
    public static partial class Fixes
    {
        const int kGsmPicture = 74120, kGsmToys = 74123, kGsmWalker = 74126, kGsmToast = 74129, kGsmStroller = 74132, kGsmSeesaw = 74135, kGsmSlide = 74138, kGsmWasher = 74141;
        const BindingFlags kGsmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GsmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GsmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GsmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GsmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sGsmEvent = typeof(LifeEventManager).GetNestedType("LifeEvent", kGsmAll), sGsmPutIn = typeof(WalkerClassic).GetNestedType("PutCarriedChildInWalker", kGsmAll);
        static readonly FieldInfo sGsmAllEvents = typeof(LifeEventManager).GetField("mLifeEvents", kGsmAll), sGsmGroup = typeof(LifeEventManager).GetField("mLifeEventsBeingProcessed", kGsmAll), sGsmLater = typeof(LifeEventManager).GetField("mLifeEventsBeingDelayed", kGsmAll),
            sGsmOwner = typeof(LifeEventManager).GetField("mOwnerDescription", kGsmAll), sGsmKey = sGsmEvent != null ? sGsmEvent.GetField("mSnapshot", kGsmAll) : null, sGsmSeen = sGsmEvent != null ? sGsmEvent.GetField("mIsVisible", kGsmAll) : null,
            sGsmBusy = typeof(WalkerClassic).GetField("mNoDragging", kGsmAll), sGsmMade = typeof(BachelorParty).GetField("mHasToastBeenMade", kGsmAll);

        static readonly MethodInfo sGsmMay = typeof(Stroller).GetMethod("CanBeUsedRightNowBy", kGsmAll, null, new Type[] { typeof(Sim) }, null);
        static readonly Type sGsmTeeter = typeof(Seesaw).GetNestedType("Teeter", kGsmAll), sGsmAsk = typeof(SlippySlide).GetNestedType("AskToJoinSlippySlide", kGsmAll), sGsmAskSlide = sGsmAsk != null ? sGsmAsk.GetNestedType("Definition", kGsmAll) : null;
        static readonly FieldInfo sGsmCalled = typeof(Seesaw).GetField("mCallingOverSim", kGsmAll);
        static readonly Type sGsmToastRun = typeof(BachelorParty).GetNestedType("MakeToast", kGsmAll);
        delegate bool GsmMayFn(Sim s);

        static void ApplyGenerationsSmall()
        {
            if (ShortcutOn("memorypicturefree") && GsmHave("memorypicturefree", sGsmKey, "LifeEvent.mSnapshot") && GsmHave("memorypicturefree", sGsmSeen, "LifeEvent.mIsVisible") && GsmHave("memorypicturefree", sGsmAllEvents, "LifeEventManager.mLifeEvents")
                && GsmHave("memorypicturefree", sGsmGroup, "LifeEventManager.mLifeEventsBeingProcessed") && GsmHave("memorypicturefree", sGsmLater, "LifeEventManager.mLifeEventsBeingDelayed") && GsmHave("memorypicturefree", sGsmOwner, "LifeEventManager.mOwnerDescription"))
            {
                Patch(typeof(LifeEventManager), "ProcessPendingLifeEvents", new Type[] { typeof(bool) }, typeof(GsmGroupHook), "GroupHook", "GroupOrig");
                Patch(typeof(LifeEventManager), "Purge", Type.EmptyTypes, typeof(GsmPurgeHook), "PurgeHook", "PurgeOrig");
            }
            if (ShortcutOn("toyboxrefill"))
                Patch(typeof(ToyBox), "PopulateInventoryWithToys", Type.EmptyTypes, typeof(GsmToyHook), "FillHook", "FillOrig");
            if (ShortcutOn("walkerdrag") && GsmHave("walkerdrag", sGsmPutIn, "WalkerClassic.PutCarriedChildInWalker") && GsmHave("walkerdrag", sGsmBusy, "WalkerClassic.mNoDragging"))
                Patch(sGsmPutIn, "Run", Type.EmptyTypes, typeof(GsmWalkerHook), "RunHook", "RunOrig");
            if (ShortcutOn("toastretry") && GsmHave("toastretry", sGsmToastRun, "BachelorParty.MakeToast") && GsmHave("toastretry", sGsmMade, "BachelorParty.mHasToastBeenMade"))
                Patch(sGsmToastRun, "Run", Type.EmptyTypes, typeof(GsmToastHook), "RunHook", "RunOrig");
            if (ShortcutOn("strollershare") && GsmHave("strollershare", sGsmMay, "Stroller.CanBeUsedRightNowBy"))
                Patch(typeof(Stroller), "GetStroller", new Type[] { typeof(Sim), typeof(Lot) }, typeof(GsmStrollerHook), "GetHook", "GetOrig");
            ApplyGenerationsSmallMore();
        }

        static void ApplyGenerationsSmallMore()
        {
            if (ShortcutOn("seesawcallwait") && GsmHave("seesawcallwait", sGsmTeeter, "Seesaw.Teeter") && GsmHave("seesawcallwait", sGsmCalled, "Seesaw.mCallingOverSim"))
                Patch(sGsmTeeter, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(GsmTeeterHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("slidepets") && GsmHave("slidepets", sGsmAskSlide, "SlippySlide.AskToJoinSlippySlide.Definition"))
                Patch(sGsmAskSlide, "CanSlide", new Type[] { typeof(Sim), typeof(Sim), typeof(SlippySlide) }, typeof(GsmSlideHook), "MayHook", "MayOrig");
            if (ShortcutOn("washerdrag"))
                Patch(typeof(WashingMachine), "OnHandToolDragDrop", Type.EmptyTypes, typeof(GsmWasherHook), "DropHook", "DropOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Can the picture go? A memory still waiting in a group or for its day may become visible; one that lost never does.
        internal static bool GsmLost(bool picture, bool visible, bool waiting) { return picture && !visible && !waiting; }

        // ---- memorypicturefree -------------------------------------------------------------------------------------------

        static bool GsmIn(object pairs, object e)
        {
            System.Collections.IEnumerable l = pairs as System.Collections.IEnumerable;
            if (l == null) return false;
            foreach (object p in l) if (p.GetType().GetField("First").GetValue(p) == e) return true;
            return false;
        }

        // Is the same picture used by a memory of another Sim of the family? (one prom picture serves both)
        static bool GsmShared(object key, object mine, SimDescription d)
        {
            if (d == null || d.Household == null) return false;
            foreach (SimDescription o in d.Household.AllSimDescriptions)
            {
                object m = o != null ? o.LifeEventManager : null;
                System.Collections.IDictionary all = m != null ? sGsmAllEvents.GetValue(m) as System.Collections.IDictionary : null;
                if (all == null) continue;
                foreach (object l in all.Values) foreach (object e in (System.Collections.IEnumerable)l) if (e != mine && key.Equals(sGsmKey.GetValue(e))) return true;
            }
            return false;
        }

        static void GsmFree(object self, bool all)
        {
            try
            {
                System.Collections.IDictionary events = sGsmAllEvents.GetValue(self) as System.Collections.IDictionary;
                if (events == null) return;
                object group = sGsmGroup.GetValue(self), later = sGsmLater.GetValue(self);
                List<object> lost = new List<object>();
                foreach (object l in events.Values)
                    foreach (object e in (System.Collections.IEnumerable)l)
                        if (GsmLost((ResourceKey)sGsmKey.GetValue(e) != ResourceKey.kInvalidResourceKey, (bool)sGsmSeen.GetValue(e), !all && (GsmIn(group, e) || GsmIn(later, e)))) lost.Add(e);
                if (lost.Count == 0 || !GsmTry("memorypicturefree", kGsmPicture)) return;
                foreach (object e in lost)
                {
                    ResourceKey key = (ResourceKey)sGsmKey.GetValue(e);
                    if (!GsmShared(key, e, sGsmOwner.GetValue(self) as SimDescription)) World.DeleteTravelDBResource(key);  // LifeEvent.Forget does the same
                    sGsmKey.SetValue(e, ResourceKey.kInvalidResourceKey);
                    GsmDone((ResourceKey)sGsmKey.GetValue(e) == ResourceKey.kInvalidResourceKey, kGsmPicture);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGsmPicture + 2]++; }
        }

        public class GsmGroupHook
        {
            public void GroupHook(bool forceProcess)
            {
                bool any = forceProcess;
                try { System.Collections.ICollection g = sGsmGroup.GetValue(this) as System.Collections.ICollection; any |= g != null && g.Count > 0; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmPicture + 2]++; }
                GroupOrig(forceProcess);
                if (any) GsmFree(this, false);  // also cleans up what earlier groups left in an older save
            }
            public void GroupOrig(bool forceProcess) { }
        }

        public class GsmPurgeHook
        {
            public void PurgeHook()
            {
                GsmFree(this, true);  // EA forgets the visible ones and then clears the whole list
                PurgeOrig();
            }
            public void PurgeOrig() { }
        }

        // ---- toyboxrefill ------------------------------------------------------------------------------------------------

        public class GsmToyHook
        {
            public void FillHook()
            {
                try
                {
                    ToyBox b = (ToyBox)(object)this;
                    if (b.Inventory != null && !b.Inventory.IsEmpty && GsmTry("toyboxrefill", kGsmToys)) { GsmDone(true, kGsmToys); return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmToys + 2]++; }
                FillOrig();
            }
            public void FillOrig() { }
        }

        // ---- walkerdrag --------------------------------------------------------------------------------------------------

        public class GsmWalkerHook
        {
            public bool RunHook()
            {
                WalkerClassic w = ((Interaction<Sim, WalkerClassic>)(object)this).Target;
                bool was = w == null || (bool)sGsmBusy.GetValue(w);
                try { return RunOrig(); }
                finally { if (!was) GsmDrag(w); }  // also after a reset
            }
            public bool RunOrig() { return false; }
        }

        static void GsmDrag(WalkerClassic w)
        {
            try
            {
                if (w.HasBeenDestroyed || !(bool)sGsmBusy.GetValue(w) || !GsmTry("walkerdrag", kGsmWalker)) return;
                sGsmBusy.SetValue(w, false);
                GsmDone(!(bool)sGsmBusy.GetValue(w), kGsmWalker);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGsmWalker + 2]++; }
        }

        // ---- toastretry --------------------------------------------------------------------------------------------------

        public class GsmToastHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    Interaction<Sim, Sim> i = (Interaction<Sim, Sim>)(object)this;
                    if (r || i.StandardEntryCalled || i.Actor == null) return r;  // the speech began
                    BachelorParty p = i.Actor.GetSituationOfType<BachelorParty>();
                    if (p == null || !p.HasToastBeenMade || !GsmTry("toastretry", kGsmToast)) return r;
                    sGsmMade.SetValue(p, false);
                    GsmDone(!p.HasToastBeenMade, kGsmToast);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmToast + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- strollershare -----------------------------------------------------------------------------------------------

        public class GsmStrollerHook
        {
            public static Stroller GetHook(Sim sim, Lot lot)
            {
                Stroller s = GetOrig(sim, lot);
                if (s != null || sim == null || sim.Household == null || sim.LotHome == null) return s;
                try
                {
                    if (lot != sim.LotHome) return s;
                    foreach (Sim o in sim.Household.Sims)
                    {
                        if (o == null || o == sim || o.HasBeenDestroyed || o.Inventory == null || o.LotCurrent != lot) continue;
                        Stroller t = o.Inventory.Find<Stroller>();
                        if (t == null || t.InUse || !((GsmMayFn)Bind(typeof(GsmMayFn), t, sGsmMay))(sim)) continue;
                        if (!GsmTry("strollershare", kGsmStroller)) return s;
                        GsmDone(true, kGsmStroller);
                        return t;  // getting in takes it out of whatever pocket it is in, as with his own
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmStroller + 2]++; }
                return s;
            }
            public static Stroller GetOrig(Sim sim, Lot lot) { return null; }
        }

        // ---- seesawcallwait ----------------------------------------------------------------------------------------------

        public class GsmTeeterHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                try
                {
                    // The first Sim teeters already, so nobody will make this call any more; the second one waits in Join until it is gone.
                    Seesaw s = ((Interaction<Sim, GameObject>)(object)this).Target as Seesaw;
                    if (s != null && sGsmCalled.GetValue(s) != null && GsmTry("seesawcallwait", kGsmSeesaw))
                    {
                        sGsmCalled.SetValue(s, null);
                        GsmDone(sGsmCalled.GetValue(s) == null, kGsmSeesaw);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmSeesaw + 2]++; }
                LoopOrig(smc, loopData);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- slidepets ---------------------------------------------------------------------------------------------------

        public class GsmSlideHook
        {
            public bool MayHook(Sim s, Sim actor, SlippySlide target)
            {
                bool r = MayOrig(s, actor, target);
                try
                {
                    if (!r || s == null || s.IsHuman || !GsmTry("slidepets", kGsmSlide)) return r;
                    GsmDone(true, kGsmSlide);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmSlide + 2]++; }
                return r;
            }
            public bool MayOrig(Sim s, Sim actor, SlippySlide target) { return false; }
        }

        // ---- washerdrag --------------------------------------------------------------------------------------------------

        public class GsmWasherHook
        {
            public void DropHook()
            {
                ClothingPileDry p = null;
                try { p = Sims3.Gameplay.UI.LiveDragHelperModel.Singleton.TopDraggedObject as ClothingPileDry; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmWasher + 2]++; }
                DropOrig();
                try
                {
                    if (p == null || p.HasBeenDestroyed || p.InWorld || p.InInventory || !GsmTry("washerdrag", kGsmWasher)) return;
                    p.Destroy();  // Hamper.OnHandToolDragDrop does the same
                    GsmDone(true, kGsmWasher);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGsmWasher + 2]++; }
            }
            public void DropOrig() { }
        }
    }
}

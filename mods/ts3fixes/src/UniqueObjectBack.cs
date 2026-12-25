using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // uniqueobjectback, uniqueobjecthome, uniqueobjectfamily (EA bug fixes, all ON; tunings kUniqueObjectBack, ...Home, ...Family); docs/12402.
    // Pangu's Axe and the two Eyes of Horus: a household gets each once, Household.UniqueObjectsObtained remembers it.
    //
    // uniqueobjectback [verified, decompiled UniqueObject.Destroy, UniqueObjectSpawner.CheckSpawnedObject]: EA takes the mark back
    // only when the claimant's Sim exists and has a household at that moment. Otherwise the object is gone, the mark stays, and
    // every spawner (tomb or buydebug) stays empty and invisible for good. Now: a minute after a home world has loaded, and on
    // leaving build/buy mode before EA asks its spawners, a mark of the active household without any object is taken back.
    // In any doubt the mark stays.
    //
    // uniqueobjecthome [verified, decompiled UniqueObject.MoveToInventory, ReturnHome.Run, Inventory.AddInternal]: at the end of a
    // trip EA puts an object that lies in the world or in the family inventory into its claimant's inventory. A claimant who left the trip early has no household:
    // the add destroys the object, and the mark stays. A claimant without a Sim throws, which stops the whole trip home. Now a
    // member who is still there gets it.
    //
    // uniqueobjectfamily [verified, decompiled GameStates.ImportTravellingHousehold, UniqueObject.ItemComp_OnAddToInventoryEvent]:
    // on a second trip to the same world EA takes the travellers out of the household, unpacks the family inventory, and only
    // then puts them back. An object unpacked into the inventory of a household without Sims loses its owner, and an object
    // without an owner is left out when the household is packed for the trip home: gone, with the mark set. Now it keeps its owner.
    //
    // Counters: back [119641] would, [119642] marks taken back, [119643] errors; home [119651] would, [119652] saved, [119653] errors;
    // family [119656] would, [119657] owners kept, [119658] errors.
    public static partial class Fixes
    {
        const int kUqoBackWould = 119641, kUqoBackFixed = 119642, kUqoBackErrors = 119643;
        const int kUqoHomeWould = 119651, kUqoHomeFixed = 119652, kUqoHomeErrors = 119653;
        const int kUqoFamWould = 119656, kUqoFamFixed = 119657, kUqoFamErrors = 119658;
        static readonly FieldInfo sUqoClaimant = typeof(UniqueObject).GetField("mClaimantId", BindingFlags.Instance | BindingFlags.NonPublic);
        static int sUqoSwaps;

        static void ApplyUniqueObjectBack()
        {
            if (sUqoClaimant == null) { AppliedLog().Add("uniqueobjectback: UniqueObject.mClaimantId not found"); return; }
            if (Patch(typeof(Route), "OnExitBuildBuy", Type.EmptyTypes, typeof(UqoExitHook), "ExitHook", "ExitOrig")) sUqoSwaps++;
            if (Patch(typeof(UniqueObject), "MoveToInventory", Type.EmptyTypes, typeof(UqoMoveHook), "MoveHook", "MoveOrig")) sUqoSwaps++;
            if (Patch(typeof(UniqueObject), "ItemComp_OnAddToInventoryEvent", new Type[] { typeof(IGameObject), typeof(Inventory) }, typeof(UqoAddHook), "AddHook", "AddOrig")) sUqoSwaps++;
            World.OnWorldLoadFinishedEventHandler -= UqoWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += UqoWorldLoaded;
        }

        // ---- uniqueobjectback ----

        static void UqoWorldLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, UqoLoadCheck, "Ts3Fixes.UniqueObjectBack", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kUqoBackErrors]++; }
        }

        static void UqoLoadCheck()
        {
            try
            {
                if (UqoTakeBack() == UniqueObjectKey.None || LotManager.sIsBuildBuyModeOn) return;
                // EA's own question to each spawner, as on leaving build/buy mode
                foreach (IUniqueObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<IUniqueObjectSpawner>())
                {
                    IBuildBuyListener l = s as IBuildBuyListener;
                    if (l != null) l.OnExitBuildBuyMode();
                }
            }
            catch (Exception) { PatchCounters()[kUqoBackErrors]++; }
        }

        // Pure: may the household's mark for this object go? owner = household of the claimant.
        internal const int kUqoOther = 0, kUqoKeep = 1;
        internal static int UqoRate(bool claimed, bool hasSpawner, bool ownerKnown, bool ownerIsOurs, bool heldByUs)
        {
            if (heldByUs) return kUqoKeep;
            if (!claimed) return hasSpawner ? kUqoOther : kUqoKeep;  // the one a spawner shows is nobody's yet; any other unclaimed one is a doubt
            return ownerKnown && !ownerIsOurs ? kUqoOther : kUqoKeep;
        }

        // Is every member here, in a home world, with nothing under way?
        static bool UqoCertain(Household h)
        {
            if (h == null || h.LotHome == null || GameStates.IsTravelling || GameStates.IsMovingWorlds || GameUtils.IsAnyTravelBasedWorld() || GameUtils.IsFutureWorld()) return false;
            if (h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null || h.AllSimDescriptions.Count == 0) return false;
            foreach (SimDescription d in h.AllSimDescriptions)
                if (d.CreatedSim == null || d.CreatedSim.HasBeenDestroyed || d.CreatedSim.Inventory == null) return false;
            return true;
        }

        static UniqueObjectKey UqoStale(Household h)
        {
            UniqueObjectKey left = h.UniqueObjectsObtained;
            // Read from the inventories themselves: the engine's object list leaves out an object made in the same tick.
            foreach (SimDescription d in h.AllSimDescriptions) left &= ~UqoIn(d.CreatedSim.Inventory);
            left &= ~UqoIn(h.SharedFamilyInventory.Inventory);
            foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
            {
                if (o == null || o.HasBeenDestroyed || (left & o.SpawnedObjectKey) == 0) continue;
                SimDescription d = SimDescription.Find((ulong)sUqoClaimant.GetValue(o));
                Household owner = d == null ? null : d.Household;
                if (UqoRate(o.Claimed, o.Spawner != null, owner != null, owner == h, UqoHolder(o) == h) == kUqoKeep) left &= ~o.SpawnedObjectKey;
            }
            return left & (UniqueObjectKey.LeftEyeOfHorus | UniqueObjectKey.RightEyeOfHorus | UniqueObjectKey.PanguAxe);
        }

        static UniqueObjectKey UqoIn(Inventory inventory)
        {
            UniqueObjectKey keys = UniqueObjectKey.None;
            foreach (UniqueObject o in inventory.FindAll<UniqueObject>(false)) keys |= o.SpawnedObjectKey;
            return keys;
        }

        // Household in whose Sim's or family inventory the object is.
        static Household UqoHolder(UniqueObject o)
        {
            if (!o.InInventory || o.ItemComp == null || o.ItemComp.InventoryParent == null) return null;
            object owner = o.ItemComp.InventoryParent.Owner;
            Sim s = owner as Sim;
            if (s != null) return s.Household;
            SharedFamilyInventory f = owner as SharedFamilyInventory;
            return f == null ? null : f.OwnerHousehold;
        }

        static UniqueObjectKey UqoTakeBack()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.UniqueObjectsObtained == UniqueObjectKey.None || !UqoCertain(h)) return UniqueObjectKey.None;
            UniqueObjectKey stale = UqoStale(h);
            if (stale == UniqueObjectKey.None) return stale;
            if (!ShortcutOn("uniqueobjectback")) { PatchCounters()[kUqoBackWould]++; return UniqueObjectKey.None; }
            h.UniqueObjectsObtained &= ~stale;
            PatchCounters()[kUqoBackFixed]++;
            return stale;
        }

        public class UqoExitHook
        {
            // Called by EA on leaving build/buy mode, before it asks the spawners of the lot.
            public static void ExitHook()
            {
                ExitOrig();
                try { UqoTakeBack(); }
                catch (Exception) { PatchCounters()[kUqoBackErrors]++; }
            }
            public static void ExitOrig() { } // receives Route.OnExitBuildBuy's original body
        }

        // ---- uniqueobjecthome ----

        // True = the claimant cannot take it (EA would destroy it or throw), and we have dealt with it.
        static bool UqoMoved(UniqueObject o)
        {
            Household h = Household.ActiveHousehold;
            if (h == null || o.HasBeenDestroyed || o.Unclaimed || !h.HasObtained(o.SpawnedObjectKey)) return false;
            SimDescription d = SimDescription.Find((ulong)sUqoClaimant.GetValue(o));
            if (d != null && d.Household != null && (d.Household != h || d.CreatedSim != null)) return false;  // EA's way works, or it is another family's
            if (o.InInventory && o.ItemComp != null && o.ItemComp.InventoryParent != null)
            {
                Sim holder = o.ItemComp.InventoryParent.Owner as Sim;
                if (holder != null && holder.Household == null && d != null && d.CreatedSim != null) return false;  // held by the Sim who left early: EA leaves it there, it travels along
            }
            if (!ShortcutOn("uniqueobjecthome")) { PatchCounters()[kUqoHomeWould]++; return false; }
            if (UqoHolder(o) == h) { PatchCounters()[kUqoHomeFixed]++; return true; }  // already in our family's inventory: safe there
            foreach (Sim s in h.Sims)
                if (s.IsSelectable && s.Inventory != null && s.Inventory.TryToMove(o)) { PatchCounters()[kUqoHomeFixed]++; return true; }
            return false;
        }

        public class UqoMoveHook
        {
            public void MoveHook()
            {
                bool done = false;
                try { done = UqoMoved((UniqueObject)(object)this); }
                catch (Exception) { PatchCounters()[kUqoHomeErrors]++; }
                if (!done) MoveOrig();
            }
            public void MoveOrig() { } // receives UniqueObject.MoveToInventory's original body
        }

        // ---- uniqueobjectfamily ----

        static ulong UqoClaimantOf(object o) { return sUqoClaimant == null ? 0uL : (ulong)sUqoClaimant.GetValue(o); }

        public class UqoAddHook
        {
            public void AddHook(IGameObject objAdded, Inventory inventory)
            {
                ulong was = 0uL;
                try { if (GameStates.IsTravelling && inventory.Owner is SharedFamilyInventory) was = UqoClaimantOf(this); }
                catch (Exception) { PatchCounters()[kUqoFamErrors]++; }
                AddOrig(objAdded, inventory);
                if (was == 0uL) return;
                try
                {
                    if (UqoClaimantOf(this) != 0uL) return;  // EA found an owner
                    if (!ShortcutOn("uniqueobjectfamily")) { PatchCounters()[kUqoFamWould]++; return; }
                    sUqoClaimant.SetValue(this, was);
                    PatchCounters()[kUqoFamFixed]++;
                }
                catch (Exception) { PatchCounters()[kUqoFamErrors]++; }
            }
            public void AddOrig(IGameObject objAdded, Inventory inventory) { } // receives UniqueObject.ItemComp_OnAddToInventoryEvent's original body
        }
    }
}

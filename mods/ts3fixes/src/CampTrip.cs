using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The family's things at a base camp (docs/10700). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   campfridge [94000-94002] the 3:00 cleaning of community lots leaves the travelling family's fridge alone
    //   camprepair [94003-94005] that cleaning also repairs and dries the base camp the family stays at
    //   packcamp   [94006-94008] tents come home from the future and from university too, sleeping bags from every trip
    //
    // EaSpread.cs (easpreadlots) runs the same cleaning in small steps and had both faults; it asks CtrKeepFridge and CtrNotHome.
    public static partial class Fixes
    {
        const int kCtrFridge = 94000, kCtrRepair = 94003, kCtrPack = 94006;

        const BindingFlags kCtrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CtrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CtrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CtrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CtrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCtrPlacer = typeof(SleepingBag).GetField("mSimDescriptionIdOfPlacer", kCtrAll);

        static void ApplyCampTrip()
        {
            if (ShortcutOn("campfridge"))
                Patch(typeof(Inventory), "DestroyItems", new Type[] { typeof(bool) }, typeof(CtrFridgeHook), "DestroyHook", "DestroyOrig");
            if (ShortcutOn("camprepair"))
            {
                Patch(typeof(Lot), "MagicallyCleanUp", new Type[] { typeof(bool), typeof(bool) }, typeof(CtrCleanHook), "CleanHook", "CleanOrig");
                Patch(typeof(Lot), "RepairAllObjects", Type.EmptyTypes, typeof(CtrRepairHook), "RepairHook", "RepairOrig");
            }
            if (ShortcutOn("packcamp"))
            {
                Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(CtrReturnHook), "ReturnHook", "ReturnOrig");
                Patch(typeof(RealEstateManager), "SavePropertyNamesForTravel", Type.EmptyTypes, typeof(CtrPackHook), "SaveHook", "SaveOrig");
                Patch(typeof(Tent), "IsTentOwnedByHousehold", new Type[] { typeof(Household) }, typeof(CtrTentHook), "OwnedHook", "OwnedOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this the family's home only because they stay at the camp?
        internal static bool CtrCamp(bool isCamp, bool isLotHome) { return isCamp && isLotHome; }

        // Goes this thing into a bag now? placed: it stands in the world. ours: a tent of the family by EA's own test, or a sleeping
        // bag a traveller put down. kept: it stands at a holiday home of the family (a sleeping bag stays there).
        internal static bool CtrPacks(bool placed, bool ours, bool kept) { return placed && ours && !kept; }

        // ---- campfridge -------------------------------------------------------------------------------------------------

        static bool CtrFamilyCamp(Lot lot)
        {
            Sim s = Sim.ActiveActor;
            return lot != null && s != null && CtrCamp(lot.IsBaseCampLotType, lot == s.LotHome);
        }

        static int CtrLoose(Inventory inv)
        {
            int n = 0;
            if (inv != null) foreach (GameObject o in inv.FindAll<GameObject>(true)) if (o != null) n++;  // true: what is in use is not destroyed anyway
            return n;
        }

        // Also asked by EaSpread's cleaning, before it empties the fridge of the lot's household. True: leave it alone.
        internal static bool CtrKeepFridge(Household h)
        {
            try
            {
                if (h == null || h != Household.ActiveHousehold || !CtrFamilyCamp(h.LotHome) || h.SharedFridgeInventory == null) return false;
                if (CtrLoose(h.SharedFridgeInventory.Inventory) == 0 || !CtrTry("campfridge", kCtrFridge)) return false;
                CtrDone(true, kCtrFridge);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCtrFridge + 2]++; }
            return false;
        }

        // The cleaning is the only caller that spares what is in use (false); moving out and the bin pass true.
        public class CtrFridgeHook
        {
            public void DestroyHook(bool bIgnoreInUse)
            {
                if (!bIgnoreInUse)
                {
                    Household h = Household.ActiveHousehold;
                    if (h != null && h.SharedFridgeInventory != null && ReferenceEquals(h.SharedFridgeInventory.Inventory, this) && CtrKeepFridge(h)) return;
                }
                DestroyOrig(bIgnoreInUse);
            }
            public void DestroyOrig(bool bIgnoreInUse) { }
        }

        // ---- camprepair -------------------------------------------------------------------------------------------------

        // Also asked by EaSpread's cleaning: this lot counts as the family's home only because they camp on it.
        internal static bool CtrNotHome(Lot lot)
        {
            try { return CtrFamilyCamp(lot) && ShortcutOn("camprepair"); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCtrRepair + 2]++; }
            return false;
        }

        // Puddles and burnt floor that EA leaves at the camp (it leaves those in a tomb room everywhere).
        static int CtrDirt(Lot lot)
        {
            int n = 0;
            foreach (LotLocation l in World.GetPuddles(lot.LotId, LotLocation.Invalid)) if (CtrLeft(lot, l)) n++;
            foreach (LotLocation l in World.GetBurntTiles(lot.LotId, LotLocation.Invalid)) if (CtrLeft(lot, l)) n++;
            return n;
        }

        static bool CtrLeft(Lot lot, LotLocation l) { return !lot.LotLocationIsPublicResidential(l) && (lot.TombRoomManager == null || !lot.TombRoomManager.IsObjectInATombRoom(l)); }

        static int CtrBroken(Lot lot)
        {
            int n = 0;
            foreach (GameObject o in lot.GetObjects<GameObject>())
                if (!o.InUse && o.InWorld && (o.Charred || (o.Repairable != null && o.Repairable.Broken))) n++;
            return n;
        }

        public class CtrCleanHook
        {
            public void CleanHook(bool bAlsoRepair, bool checkLots)
            {
                int dirt = 0;
                Lot lot = (Lot)(object)this;
                try
                {
                    if (checkLots && CtrFamilyCamp(lot) && (dirt = CtrDirt(lot)) > 0)
                    {
                        if (CtrTry("camprepair", kCtrRepair)) checkLots = false;  // EA's own flag for "clean although it is home"
                        else dirt = 0;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCtrRepair + 2]++; }
                CleanOrig(bAlsoRepair, checkLots);
                try { if (dirt > 0 && !checkLots) CtrDone(CtrDirt(lot) < dirt, kCtrRepair); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCtrRepair + 2]++; }
            }
            public void CleanOrig(bool bAlsoRepair, bool checkLots) { }
        }

        public class CtrRepairHook
        {
            public void RepairHook()
            {
                RepairOrig();
                try
                {
                    Lot lot = (Lot)(object)this;
                    int broken = CtrFamilyCamp(lot) ? CtrBroken(lot) : 0;
                    if (broken == 0 || !CtrTry("camprepair", kCtrRepair)) return;
                    foreach (GameObject o in lot.GetObjects<GameObject>()) RepairObject(o, false, false);  // EA's body per object, without "not at home" (EaSpread.cs)
                    CtrDone(CtrBroken(lot) < broken, kCtrRepair);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCtrRepair + 2]++; }
            }
            public void RepairOrig() { }
        }

        // ---- packcamp ---------------------------------------------------------------------------------------------------

        static bool sCtrReturning;   // EA's return home runs and has not packed yet
        static bool sCtrCarried;     // EA's own tent step runs: a tent a traveller carries stays with that Sim

        public class CtrReturnHook
        {
            public static void ReturnHook()
            {
                sCtrReturning = true;
                sCtrCarried = false;
                try { ReturnOrig(); }
                finally { sCtrReturning = false; sCtrCarried = false; }
            }
            public static void ReturnOrig() { }
        }

        // EA's return packs its tents right after this call, with everyone back in the household: the same moment for ours.
        public class CtrPackHook
        {
            public void SaveHook()
            {
                SaveOrig();
                if (!sCtrReturning) return;
                sCtrReturning = false;
                CtrPack(Household.ActiveHousehold, GameStates.ReturningFromWorld);
                sCtrCarried = true;
            }
            public void SaveOrig() { }
        }

        public class CtrTentHook
        {
            public bool OwnedHook(Household household)
            {
                bool ours = OwnedOrig(household);
                if (!ours || !sCtrCarried || !ShortcutOn("packcamp")) return ours;
                try
                {
                    Tent tent = (Tent)(object)this;
                    if (!tent.InInventory) return true;
                    foreach (Sim s in household.Sims) if (s.Inventory != null && s.Inventory.Contains(tent)) return false;  // it travels in that Sim's own bag
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCtrPack + 2]++; }
                return true;
            }
            public bool OwnedOrig(Household household) { return false; }
        }

        // Who takes it: the Sim that put it down, else EA's choice, the first of the family. Never a roommate or another Sim the
        // player does not control: he stays behind, and Inventory.TryToAdd destroys what such a Sim gets.
        static Sim CtrCarrier(Household h, ulong placer)
        {
            Sim first = null;
            foreach (Sim s in h.Sims)
            {
                if (s.IsNPC || s.Inventory == null) continue;
                if (s.SimDescription.SimDescriptionId == placer) return s;
                if (first == null) first = s;
            }
            return first;
        }

        static void CtrPack(Household h, WorldType from)
        {
            if (h == null || h.Sims.Count == 0) return;
            if (from != WorldType.Vacation)  // EA packs the tents of a World Adventures trip itself
                foreach (Tent t in Sims3.Gameplay.Queries.GetObjects<Tent>())
                {
                    try { if (CtrPacks(!t.InInventory && t.InWorld, t.IsTentOwnedByHousehold(h), false)) CtrTake(CtrCarrier(h, 0), t); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kCtrPack + 2]++; }
                }
            if (sCtrPlacer == null) return;
            foreach (SleepingBag b in Sims3.Gameplay.Queries.GetObjects<SleepingBag>())
            {
                try
                {
                    ulong placer = (ulong)sCtrPlacer.GetValue(b);
                    bool ours = false;
                    if (placer != 0) foreach (Sim s in h.Sims) if (s.SimDescription.SimDescriptionId == placer) ours = true;
                    if (CtrPacks(!b.InInventory && b.InWorld, ours, b.LotCurrent != null && h.RealEstateManager != null && h.RealEstateManager.FindProperty(b.LotCurrent) != null)) CtrTake(CtrCarrier(h, placer), b);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCtrPack + 2]++; }
            }
        }

        static void CtrTake(Sim s, GameObject o)
        {
            // The thing itself moves, no copy is made; what lies in an inventory already is never taken, so no second time either.
            if (s == null || o.InInventory || !o.InWorld || !CtrTry("packcamp", kCtrPack)) return;
            CtrDone(s.Inventory.TryToAdd(o) && s.Inventory.Contains(o), kCtrPack);  // refused: it stays where it is, as today
        }
    }
}

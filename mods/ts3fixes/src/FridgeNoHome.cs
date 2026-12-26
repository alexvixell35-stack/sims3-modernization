using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fridgemultnohome (tuning kFridgeMultNoHome, ON by default; docs/5101). A household fridge inventory whose household has
    // no home lot crashes its spoil callbacks and keeps a spoilage multiplier of 0.
    //
    // [verified, decompiled SharedFridgeInventory] every household gets a fridge inventory in Household.Init, with
    // mFridgeSpoilageMultiplier = 0 until UpdateFridgeSpoilageMultiplier runs; that method returns at once when
    // mHousehold.LotHome is null, and Lot.MoveOut calls it right after SetLot(null), so a household that moves out keeps its
    // food and its old multiplier, and a never-housed one keeps 0.
    // [verified] InventoryEventCallback (a spoiled plate added, or the last spoiled plate removed) and FoodSpoiledCallback
    // (PreparedFood.ForceSpoil of a plate in the fridge inventory, first spoiled plate) read OwnerHousehold.LotHome.GetObjects
    // with no null check (RemoveSpoiledFood has one). With no home lot they throw: the spoil alarm of every plate left in a
    // moved-out household's fridge inventory throws at its first stage (and at every later stage, ForceSpoil re-arms first),
    // and the plate never reaches SpoiledFood, so "Clean Out Bad Food" misses it after the household moves in again.
    // [verified] with the multiplier still 0, a plate put in that inventory (Lot.GetSharedFridgeInventory(sim) hands a
    // selectable Sim its household's inventory on a lot it owns) gets UpdateSpoilageTime(true, 0): its alarm goes to 0 h and
    // it spoils on the next tick; taking it out divides by 0. EA's unused CleanupFridgeRecipeCaches re-derives inventories
    // whose multiplier is exactly 0 or 1, so EA knew the 0 case.
    // Fix (only when the household has no home lot; with a home lot EA's code runs unchanged): the fridges come from the lot
    // the fridge in use stands on (the opened fridge, else the plate's own lot), the multiplier from EA's own rule over them
    // (highest, -1 wins, none -> 1), and a 0 multiplier is derived before it is used. Object data only: all households.
    //
    // Counters: [44210] calls guarded or given a derived multiplier with no home lot, [44211] would (switch off: a call that
    // throws or uses a 0 multiplier), [44212] errors, [44213] multipliers derived from a fallback lot.
    // Check: FridgeNoHomeCheck (run | result | force).
    public static partial class Fixes
    {
        const int kFnhFixed = 44210, kFnhWould = 44211, kFnhErrors = 44212, kFnhMult = 44213;
        static readonly FieldInfo sFnhMult = typeof(SharedFridgeInventory).GetField("mFridgeSpoilageMultiplier", kInstAll);
        static readonly FieldInfo sFnhSpoiled = typeof(SharedFridgeInventory).GetField("SpoiledFood", kInstAll);
        static readonly FieldInfo sFnhCurr = typeof(SharedFridgeInventory).GetField("mCurrOpenedFridge", kInstAll);
        static readonly FieldInfo sFnhLast = typeof(SharedFridgeInventory).GetField("mLastOpenedFridge", kInstAll);

        static void ApplyFridgeMultNoHome()
        {
            if (!ShortcutOn("fridgemultnohome")) return;
            if (sFnhMult == null || sFnhSpoiled == null) { AppliedLog().Add("fridgemultnohome: not found: SharedFridgeInventory fields"); return; }
            Patch(typeof(SharedFridgeInventory), "InventoryEventCallback", null, typeof(FnhHook), "EventHook", "EventOrig");
            Patch(typeof(SharedFridgeInventory), "FoodSpoiledCallback", null, typeof(FnhHook), "SpoiledHook", "SpoiledOrig");
            Patch(typeof(SharedFridgeInventory), "UpdateFridgeSpoilageMultiplier", null, typeof(FnhHook), "MultHook", "MultOrig");
        }

        // Pure: EA's multiplier rule (UpdateFridgeSpoilageMultiplier): the highest fridge value, -1 ("never spoils") wins at
        // once, no fridge (0) gives 1.
        internal static float FnhRule(float[] fridges)
        {
            float m = 0f;
            if (fridges != null)
                foreach (float f in fridges)
                    if (f > m || f == -1f) { m = f; if (m == -1f) break; }
            return m == 0f ? 1f : m;
        }

        static bool FnhNoHome(SharedFridgeInventory inv)
        {
            Household h = inv.OwnerHousehold;
            return h == null || h.LotHome == null;
        }

        // The lot whose fridges stand in for the home lot: the fridge opened from this inventory, else the object's own lot.
        static Lot FnhLot(SharedFridgeInventory inv, GameObject obj)
        {
            GameObject f = inv.CurrOpenedFridge ?? inv.LastOpenedFridge;
            if (f != null && !f.HasBeenDestroyed && f.LotCurrent != null && !f.LotCurrent.IsWorldLot) return f.LotCurrent;
            if (obj != null && !obj.HasBeenDestroyed && obj.LotCurrent != null && !obj.LotCurrent.IsWorldLot) return obj.LotCurrent;
            return null;
        }

        static IFridge[] FnhFridges(Lot lot) { return lot != null ? lot.GetObjects<IFridge>() : new IFridge[0]; }

        static float FnhDerive(Lot lot, IFridge ignore)
        {
            List<float> v = new List<float>();
            foreach (IFridge f in FnhFridges(lot)) if (f != null && f != ignore) v.Add(f.SpoilageMultiplier);
            return FnhRule(v.ToArray());
        }

        // Would EA's InventoryEventCallback dereference the missing home lot for this event?
        static bool FnhEventThrows(SharedFridgeInventory inv, ISpoilable sp, bool added, List<ISpoilable> spoiled)
        {
            if (!sp.IsSpoiled) return false;
            bool has = spoiled.Contains(sp);
            return added ? !has : spoiled.Count - (has ? 1 : 0) == 0;
        }

        public class FnhHook
        {
            public void EventHook(uint stackNumber, InventoryEvent inventoryEvent, IGameObject obj)
            {
                bool added = inventoryEvent == InventoryEvent.kStackAddedTo || inventoryEvent == InventoryEvent.kStackCreated;
                bool removed = inventoryEvent == InventoryEvent.kStackRemovedFrom || inventoryEvent == InventoryEvent.kStackDeleted;
                ISpoilable sp = obj as ISpoilable;
                SharedFridgeInventory inv = (SharedFridgeInventory)(object)this;
                if ((!added && !removed) || sp == null || !FnhNoHome(inv)) { EventOrig(stackNumber, inventoryEvent, obj); return; }
                int[] c = PatchCounters();
                bool hit = false;
                float m = 1f;
                List<ISpoilable> spoiled = null;
                try
                {
                    m = (float)sFnhMult.GetValue(inv);
                    spoiled = sFnhSpoiled.GetValue(inv) as List<ISpoilable>;
                    hit = spoiled != null && (m == 0f || FnhEventThrows(inv, sp, added, spoiled));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFnhErrors]++; }
                if (!hit) { EventOrig(stackNumber, inventoryEvent, obj); return; }
                if (!ShortcutOn("fridgemultnohome")) { c[kFnhWould]++; EventOrig(stackNumber, inventoryEvent, obj); return; }
                try
                {
                    Lot lot = FnhLot(inv, obj as GameObject);
                    if (m == 0f) { m = FnhDerive(lot, null); sFnhMult.SetValue(inv, m); c[kFnhMult]++; }
                    if (added)
                    {
                        if (sp.IsSpoiled && !spoiled.Contains(sp))
                        {
                            spoiled.Add(sp);
                            foreach (IFridge f in FnhFridges(lot)) f.StartFridgeFrontStinkVFX();
                        }
                        sp.UpdateSpoilageTime(true, m);
                    }
                    else
                    {
                        spoiled.Remove(sp);
                        sp.UpdateSpoilageTime(false, m);
                        if (sp.IsSpoiled && !inv.HasSpoiledFood()) foreach (IFridge f in FnhFridges(lot)) f.StopFridgeFrontStinkVFX();
                    }
                    c[kFnhFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFnhErrors]++; }
            }
            public void EventOrig(uint stackNumber, InventoryEvent inventoryEvent, IGameObject obj) { } // SharedFridgeInventory.InventoryEventCallback

            public void SpoiledHook(ISpoilable container)
            {
                SharedFridgeInventory inv = (SharedFridgeInventory)(object)this;
                if (!FnhNoHome(inv) || inv.HasSpoiledFood()) { SpoiledOrig(container); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("fridgemultnohome")) { c[kFnhWould]++; SpoiledOrig(container); return; }
                try
                {
                    foreach (IFridge f in FnhFridges(FnhLot(inv, container as GameObject))) f.StartFridgeFrontStinkVFX();
                    List<ISpoilable> spoiled = sFnhSpoiled.GetValue(inv) as List<ISpoilable>;
                    if (container != null && spoiled != null && !spoiled.Contains(container)) spoiled.Add(container);
                    c[kFnhFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFnhErrors]++; }
            }
            public void SpoiledOrig(ISpoilable container) { } // SharedFridgeInventory.FoodSpoiledCallback

            public void MultHook(IFridge fridgeToIgnore)
            {
                SharedFridgeInventory inv = (SharedFridgeInventory)(object)this;
                Household h = inv.OwnerHousehold;
                if (h == null || h.LotHome != null) { MultOrig(fridgeToIgnore); return; }
                int[] c = PatchCounters();
                try
                {
                    float old = (float)sFnhMult.GetValue(inv);
                    Lot lot = FnhLot(inv, null);
                    if (lot == null && old != 0f) { MultOrig(fridgeToIgnore); return; }  // EA keeps the last value: nothing better known
                    if (!ShortcutOn("fridgemultnohome")) { c[kFnhWould]++; MultOrig(fridgeToIgnore); return; }
                    float prev = old == 0f ? 1f : old;  // EA's own start value
                    float now = lot != null ? FnhDerive(lot, fridgeToIgnore) : 1f;
                    sFnhMult.SetValue(inv, now);
                    c[kFnhMult]++;
                    c[kFnhFixed]++;
                    if (prev != now)
                    {
                        List<ISpoilable> food = inv.Inventory.FindAll<ISpoilable>(true);  // by index: no enumerator in a frame that can be saved asleep
                        for (int i = 0; i < food.Count; i++) food[i].UpdateSpoilageTimeFromFridge(prev, now);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFnhErrors]++; }
            }
            public void MultOrig(IFridge fridgeToIgnore) { } // SharedFridgeInventory.UpdateFridgeSpoilageMultiplier
        }

        // FridgeNoHomeCheck run     EA's multiplier rule rows
        //                   force   a household with no home lot (a townie or service household; its fridge inventory has no
        //                           spoiled food): (1) FoodSpoiledCallback, as a spoil alarm calls it (EA throws on the
        //                           missing home lot); (2) UpdateFridgeSpoilageMultiplier with a fridge in the world as the
        //                           opened fridge (EA leaves 0). The multiplier and the opened-fridge fields are put back.
        //                           "fridgemultnohome force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                   result  "fridgemultnohome result (switch on|off): would 44211=<n>, fixed 44210=<n>, ..., errors 44212=<n>"
        public static object FridgeNoHomeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("fridgemultnohome");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "fridgemultnohome result " + sw + ": would 44211=" + c[kFnhWould] + ", fixed 44210=" + c[kFnhFixed] + ", derived 44213=" + c[kFnhMult]
                    + ", errors 44212=" + c[kFnhErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = FnhRule(new float[0]) == 1f && FnhRule(new float[] { 7f, 21f, 12f }) == 21f && FnhRule(new float[] { 21f, -1f, 7f }) == -1f
                    && FnhRule(new float[] { 0f }) == 1f;
                return "fridgemultnohome check " + sw + ": rows=" + rows + ", fields " + (sFnhMult != null && sFnhSpoiled != null) + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "fridgemultnohome <run|result|force>";
            if (sFnhMult == null || sFnhCurr == null || sFnhLast == null) return "fridgemultnohome force " + sw + ": fields not found; verdict: NOBUG";
            SharedFridgeInventory inv = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h.LotHome == null && !h.IsActive && h.SharedFridgeInventory != null && !h.SharedFridgeInventory.HasSpoiledFood()) { inv = h.SharedFridgeInventory; break; }
            if (inv == null) return "fridgemultnohome force " + sw + ": no household without a home lot; verdict: NOBUG";
            GameObject fridge = null;
            foreach (IFridge f in Sims3.Gameplay.Queries.GetObjects<IFridge>())
            {
                GameObject g = f as GameObject;
                if (g != null && !g.HasBeenDestroyed && g.LotCurrent != null && !g.LotCurrent.IsWorldLot) { fridge = g; break; }
            }
            int f0 = c[kFnhFixed], w0 = c[kFnhWould], e0 = c[kFnhErrors];
            string crash, mult;
            object oldMult = sFnhMult.GetValue(inv), oldCurr = sFnhCurr.GetValue(inv), oldLast = sFnhLast.GetValue(inv);
            try { inv.FoodSpoiledCallback(null); crash = "no throw"; }
            catch (ResetException) { throw; }
            catch (Exception e) { crash = "threw " + e.GetType().Name; }
            try
            {
                sFnhMult.SetValue(inv, 0f);
                sFnhCurr.SetValue(inv, fridge);
                inv.UpdateFridgeSpoilageMultiplier(null);
                mult = fridge == null ? "no fridge in the world" : "0 -> " + inv.FridgeSpoilageMultiplier;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { mult = "threw " + e.GetType().Name; }
            finally { sFnhMult.SetValue(inv, oldMult); sFnhCurr.SetValue(inv, oldCurr); sFnhLast.SetValue(inv, oldLast); }
            int fixd = c[kFnhFixed] - f0, would = c[kFnhWould] - w0, err = c[kFnhErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            Household oh = inv.OwnerHousehold;
            string line2 = "fridgemultnohome force " + sw + ": household " + (oh != null ? oh.Name : "?") + " (no home lot): spoil callback " + crash + "; multiplier " + mult
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}

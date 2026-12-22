using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // lemonstock (tuning kLemonStock, ON by default; docs/5100). Lemonade Stand "Stock" leaves each stocked ingredient
    // half-removed.
    //
    // [verified, decompiled LemonadeStand.Stock.Run] after the stock animation, each matching ingredient of the Sim is moved
    // with `stand.Inventory.TryToAdd(item); sim.Inventory.TryToRemove(item);`. [verified, Inventory.AddInternal /
    // RemoveInternal / ItemCompRemoval] the add puts the item in the stand's stack and sets InventoryParent = stand; the
    // removal from the Sim then clears the item's InInventory flag, adds it back to the scene and sets InventoryParent = null.
    // The item stays in the stand's stack list: in the stand, but not flagged as in an inventory and with no parent. Selling
    // still works (RemoveByForce walks the list); anything that trusts the flag or the parent does not (ItemComponent.Dispose,
    // load validation). The add result is ignored: a full stand (NumSpacesAvailable 0) leaves the item out of both
    // inventories, dropped into the scene. EA's own Inventory.TryToMove does the move in the safe order: remove from the
    // old inventory, add to the new one, put it back on failure.
    // Fix: our copy of Stock.Run (EA's route, animations and Tend continuation unchanged) moves each item with EA's
    // TryToMove. Same switch: Stock's Test runs FindAll<Ingredient> twice (two full copies); it now uses EA's Inventory.Find
    // with the same test, which stops at the first hit (same answer). Object state only, no Sim scope: all households.
    //
    // Counters: [44200] items moved by TryToMove, [44201] would (switch off: items left half-removed by EA's Run, measured),
    // [44202] errors, [44203] items kept by the Sim (stand full: put back), [44204] Tests answered by the early-exit scan.
    // Check: LemonStockCheck (run | result | force).
    public static partial class Fixes
    {
        const int kLsFixed = 44200, kLsWould = 44201, kLsErrors = 44202, kLsBack = 44203, kLsTest = 44204;
        static readonly Type sLsStock = typeof(LemonadeStand).GetNestedType("Stock", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sLsDefType = sLsStock != null ? sLsStock.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic) : null;
        static InteractionDefinition sLsTendDef;

        static void ApplyLemonStock()
        {
            if (!ShortcutOn("lemonstock")) return;
            if (sLsStock == null || sLsDefType == null) { AppliedLog().Add("lemonstock: not found: LemonadeStand.Stock"); return; }
            Patch(sLsStock, "Run", Type.EmptyTypes, typeof(LsStockHook), "RunHook", "RunOrig");
            Patch(sLsDefType, "Test", null, typeof(LsTestHook), "TestHook", "TestOrig");
        }

        // Pure: where one stocked item ends up. EA (off): 0 = in the stand's list but half-removed. Fix (on, TryToMove order):
        // 1 = moved into the stand, 2 = put back with the Sim (stand full), 3 = left with the Sim (could not be removed).
        internal static int LsOutcome(bool on, bool removed, bool added)
        {
            if (!on) return 0;
            if (!removed) return 3;
            return added ? 1 : 2;
        }

        // Is this ingredient one a stand drink needs? (EA's test in Stock.Run and Stock.Definition.Test)
        static bool LsWanted(IGameObject o, object unused)
        {
            Ingredient i = o as Ingredient;
            if (i == null || i.Data == null) return false;
            List<LemonadeStand.LSDrinkInfo> infos = LemonadeStand.LSDrinkInfos;
            if (infos == null) return false;
            foreach (LemonadeStand.LSDrinkInfo d in infos)
                if (d != null && i.Data.Key == d.mRequiredIngredient) return true;
            return false;
        }

        static readonly ItemTestFunction sLsWantedFn = LsWanted;

        // Items in the stand's lists that the stand does not own (what EA's add-then-remove leaves behind).
        static int LsHalfRemoved(LemonadeStand stand)
        {
            Inventory inv = stand != null ? stand.Inventory : null;
            if (inv == null) return 0;
            int n = 0;
            foreach (Ingredient i in inv.FindAll<Ingredient>(false))
                if (i != null && (i.ItemComp == null || i.ItemComp.InventoryParent != inv)) n++;
            return n;
        }

        // The fixed move: every wanted, not-in-use ingredient of the Sim, with EA's TryToMove (remove, add, put back).
        static void LsMoveAll(Inventory from, Inventory to, int[] c)
        {
            foreach (Ingredient i in from.FindAll<Ingredient>(true))
            {
                if (!LsWanted(i, null)) continue;
                if (to.TryToMove(i)) c[kLsFixed]++;
                else c[kLsBack]++;
            }
        }

        static InteractionDefinition LsTendDef()
        {
            if (sLsTendDef != null) return sLsTendDef;
            Type t = typeof(LemonadeStand).GetNestedType("Tend", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = t != null ? t.GetField("Singleton", BindingFlags.Public | BindingFlags.Static) : null;
            sLsTendDef = f != null ? f.GetValue(null) as InteractionDefinition : null;
            return sLsTendDef;
        }

        public abstract class LsStockHook : Interaction<Sim, LemonadeStand>
        {
            public bool RunHook()
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("lemonstock"))
                {
                    int before = 0;
                    try { before = LsHalfRemoved(Target); } catch (ResetException) { throw; } catch (Exception) { c[kLsErrors]++; }
                    bool r = RunOrig();
                    try { int after = LsHalfRemoved(Target); if (after > before) c[kLsWould] += after - before; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kLsErrors]++; }
                    return r;
                }
                // EA's Run up to the move, unchanged
                if (!Actor.RouteToSlot(Target, Slot.RoutingSlot_3)) return false;
                StandardEntry();
                BeginCommodityUpdates();
                EnterStateMachine("lemonadestand_store", "TendStart", "x", "LemonadeStand");
                AnimateSim("Stock");
                AnimateSim("TendExit");
                EndCommodityUpdates(true);
                StandardExit();
                try { if (Actor.Inventory != null && Target.Inventory != null) LsMoveAll(Actor.Inventory, Target.Inventory, c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsErrors]++; }
                if (Actor.SimDescription.Child)
                {
                    InteractionDefinition tend = LsTendDef();
                    if (tend != null) Actor.InteractionQueue.PushAsContinuation(tend, Target, false);
                }
                return false;
            }
            public bool RunOrig() { return false; } // LemonadeStand.Stock.Run
        }

        public class LsTestHook
        {
            public bool TestHook(Sim a, LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!ShortcutOn("lemonstock") || a == null || a.Inventory == null) return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                PatchCounters()[kLsTest]++;
                // EA: no ingredient at all -> "CantStockEmpty"; else true when one of them is wanted. Find stops at the first hit.
                // (EA's own Test sets that tooltip; with no ingredient its scan is empty and cheap)
                if (a.Inventory.Find<Ingredient>(true) == null) return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                return a.Inventory.Find<Ingredient>(sLsWantedFn, null, true) != null;
            }
            public bool TestOrig(Sim a, LemonadeStand target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // LemonadeStand.Stock.Definition.Test
        }

        // LemonStockCheck run     pure rows
        //                 force   gives a Sim (the active one, else any human) one stand ingredient and moves it as Stock does:
        //                         switch off: EA's add-then-remove; on: the fix's TryToMove. Target: a Lemonade Stand in the
        //                         world, else the Sim household's fridge inventory as a stand-in (same Inventory code). Reads
        //                         where the item ended up, then removes and destroys it.
        //                         "lemonstock force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                 result  "lemonstock result (switch on|off): would 44201=<n>, fixed 44200=<n>, ..., errors 44202=<n>"
        public static object LemonStockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lemonstock");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "lemonstock result " + sw + ": would 44201=" + c[kLsWould] + ", fixed 44200=" + c[kLsFixed] + ", kept 44203=" + c[kLsBack]
                    + ", tests 44204=" + c[kLsTest] + ", errors 44202=" + c[kLsErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = LsOutcome(false, true, true) == 0 && LsOutcome(true, true, true) == 1 && LsOutcome(true, true, false) == 2 && LsOutcome(true, false, false) == 3;
                return "lemonstock check " + sw + ": rows=" + rows + ", hook types " + (sLsStock != null && sLsDefType != null) + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "lemonstock <run|result|force>";
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Inventory == null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.Inventory != null) { sim = s; break; }
            if (sim == null) return "lemonstock force " + sw + ": no Sim with an inventory; verdict: NOBUG";
            LemonadeStand stand = null;
            foreach (LemonadeStand l in Sims3.Gameplay.Queries.GetObjects<LemonadeStand>())
                if (l != null && !l.HasBeenDestroyed && l.Inventory != null) { stand = l; break; }
            Inventory to = stand != null ? stand.Inventory : (sim.Household != null && sim.Household.SharedFridgeInventory != null ? sim.Household.SharedFridgeInventory.Inventory : null);
            if (to == null) return "lemonstock force " + sw + ": no stand and no fridge inventory; verdict: NOBUG";
            IngredientData data = null;
            List<LemonadeStand.LSDrinkInfo> infos = LemonadeStand.LSDrinkInfos;
            if (infos != null)
                foreach (LemonadeStand.LSDrinkInfo d in infos)
                    if (d != null && d.mRequiredIngredient != null && IngredientData.NameToDataMap.TryGetValue(d.mRequiredIngredient, out data) && data != null && !data.IsAbstract) break;
                    else data = null;
            if (data == null) return "lemonstock force " + sw + ": no stand ingredient data; verdict: NOBUG";
            int f0 = c[kLsFixed], w0 = c[kLsWould], b0 = c[kLsBack], e0 = c[kLsErrors];
            Ingredient item = null;
            string where = "?";
            try
            {
                item = Ingredient.Create(data);
                if (item == null || !sim.Inventory.TryToAdd(item)) return "lemonstock force " + sw + ": could not give " + sim.FullName + " a " + data.Key + "; verdict: NOBUG";
                if (on) { if (to.TryToMove(item)) c[kLsFixed]++; else c[kLsBack]++; }  // the fix's move, for the created item only
                else
                {
                    // EA's two calls, in EA's order
                    to.TryToAdd(item);
                    sim.Inventory.TryToRemove(item);
                    if (item.ItemComp != null && item.ItemComp.InventoryParent != to && to.Contains(item)) c[kLsWould]++;
                }
                bool inTo = to.Contains(item), inSim = sim.Inventory.Contains(item);
                bool parentOk = item.ItemComp != null && item.ItemComp.InventoryParent == to;
                where = "in target list " + inTo + ", parent is target " + parentOk + ", InInventory flag " + item.InInventory + ", still with the Sim " + inSim;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kLsErrors]++; where = "threw " + e.GetType().Name; }
            finally
            {
                if (item != null && !item.HasBeenDestroyed)
                {
                    try { if (to.Contains(item)) to.RemoveByForce(item); if (sim.Inventory.Contains(item)) sim.Inventory.RemoveByForce(item); item.Destroy(); }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            int fixd = c[kLsFixed] - f0, would = c[kLsWould] - w0, back = c[kLsBack] - b0, err = c[kLsErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "lemonstock force " + sw + ": " + sim.FullName + ", " + data.Key + " -> " + (stand != null ? "lemonade stand" : "fridge inventory (stand-in, no stand in the world)")
                + ": " + where + "; would +" + would + ", fixed +" + fixd + ", kept +" + back + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}

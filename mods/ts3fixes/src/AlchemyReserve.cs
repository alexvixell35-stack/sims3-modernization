using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // alchemyreserve (tuning kAlchemyReserve, ON by default: an EA bug fix; docs/3700).
    //
    // [verified, decompiled Sims3GameplayObjects AlchemyStation+MixPotion.Run / ShowMixPotionDialog] the recipe dialog asks
    // AlchemyStation.FindAlchemyIngredient once per recipe line, each line on its own, and marks the recipe craftable when every
    // line finds some item. Run asks again line by line, removes each found item, and when a line finds nothing it goes on:
    // the potion is brewed with that ingredient missing.
    // [verified, AlchemyRecipe parser + recipe data] Mushroom lines always parse to "Any" mushroom, and five recipes pair such a
    // line (or an "Any" ingredient line) with a named ingredient the "Any" line also takes (PotentSleepPotion: Mushroom + Red
    // Toadstools). With one Red Toadstool and no other mushroom both lines find the same item, the dialog offers the recipe,
    // the "Any" line takes the toadstool and the named line finds nothing: one item makes the potion.
    // [verified, Inventory.FindAlchemyIngredient] the "Any" and Mushroom branches skip only an in-use stack, never an in-use
    // item (the named branch does), and the station nulls a result that is on a use list even when a free copy exists.
    //
    // Fix (three swaps, all only when the switch is on at load):
    //  - AlchemyStation.FindAlchemyIngredient(Sim, info): the lines of the info's recipe are filled together, named lines first
    //    and "Any" / Mushroom lines after them, each from items no earlier line took (Sim inventory, then the family inventory,
    //    as EA), skipping items on a use list instead of giving up on them. The answer for the asked line is returned. The
    //    assignment is made when the recipe's first line is asked (the dialog and Run both ask in recipe order) and reused for
    //    its later lines, so Run, which removes each item before it asks the next line, gets the items of one assignment.
    //  - Inventory.FindAlchemyIngredient(info, checkInUse): EA's rules per branch, plus the in-use item test in every branch.
    //  - MixPotion.ShowMixPotionDialog: a picked recipe whose lines cannot all be filled is answered "Invalid" (EA's own cancel
    //    value: Run exits before it takes anything), the backstop for any way the dialog's state goes stale.
    // Scope: all Sims (the player picks the recipe; nothing is blocked that EA's rules allow); no teleport, fake or save change.
    //
    // Counters: [35800] would (switch off: every line finds an item alone but the lines cannot all be filled), [35801] fixed
    // (switch on: the same case, the short line now reported missing), [35802] dialog picks refused (Run exits), [35803] in-use
    // items skipped by the inventory finder, [35804] errors, [35805] joint checks run. Check: AlchemyReserveChecks.cs.
    public static partial class Fixes
    {
        const int kAlrWould = 35800, kAlrFixed = 35801, kAlrRefused = 35802, kAlrInUse = 35803, kAlrErrors = 35804, kAlrRuns = 35805;

        static readonly Type sAlrMix = typeof(AlchemyStation).GetNestedType("MixPotion", BindingFlags.Public | BindingFlags.NonPublic);
        static FieldInfo sAlrRequire;

        static void ApplyAlchemyReserve()
        {
            if (!ShortcutOn("alchemyreserve")) return;
            Patch(typeof(Inventory), "FindAlchemyIngredient", new Type[] { typeof(AlchemyRecipe.AlchemyIngredientInfo), typeof(bool) }, typeof(AlrInvHook), "FindHook", "FindOrig");
            Patch(typeof(AlchemyStation), "FindAlchemyIngredient", new Type[] { typeof(Sim), typeof(AlchemyRecipe.AlchemyIngredientInfo) }, typeof(AlrStationHook), "FindHook", "FindOrig");
            if (sAlrMix == null) { AppliedLog().Add("alchemyreserve: not found: AlchemyStation.MixPotion"); return; }
            sAlrRequire = sAlrMix.GetField("mRequireIngredients", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Patch(sAlrMix, "ShowMixPotionDialog", new Type[] { typeof(SpellcraftSkill) }, typeof(AlrDialogHook), "DialogHook", "DialogOrig");
        }

        // Pure (also used by the check): the order lines are filled in. Named lines first (they accept only one kind of item),
        // then "Any" lines (Mushroom lines always parse to "Any"); empty lines are left out. Indexes into the recipe's lines.
        internal static List<int> AlrOrder(string[] names)
        {
            List<int> named = new List<int>(), any = new List<int>();
            for (int i = 0; i < names.Length; i++)
            {
                if (string.IsNullOrEmpty(names[i])) continue;
                (names[i] == "Any" ? any : named).Add(i);
            }
            named.AddRange(any);
            return named;
        }

        // Pure: the counter a recipe check feeds. 0 none (the lines fill, or a line finds nothing even alone), 1 would (switch
        // off), 2 fixed (switch on).
        internal static int AlrVerdict(bool everyLineAlone, bool jointFills, bool on)
        {
            if (!everyLineAlone || jointFills) return 0;
            return on ? 2 : 1;
        }

        static bool AlrFree(InventoryItem it, bool checkInUse, Dictionary<IGameObject, bool> taken, bool skipUseList)
        {
            if (it == null || it.Object == null) return false;
            if (checkInUse && it.InUse) return false;
            if (taken != null && taken.ContainsKey(it.Object)) return false;
            return !(skipUseList && it.Object.InUse);
        }

        // EA's Inventory.FindAlchemyIngredient rules (stack top decides the branch; Mushroom: cheapest mushroom; Any: cheapest
        // item of the line's type; named: first item of that name, Gem cut / smelted Metal when the line asks), plus: an in-use
        // item is skipped in every branch, items in `taken` are skipped, and with skipUseList items on a use list are skipped.
        // countInUse: the in-use items skipped that EA's Any / Mushroom branch would have returned count into [35803].
        internal static IGameObject AlrPick(Inventory inv, AlchemyRecipe.AlchemyIngredientInfo info, bool checkInUse, Dictionary<IGameObject, bool> taken, bool skipUseList, bool countInUse)
        {
            if (inv == null || info == null || inv.InventoryItems == null) return null;
            bool any = info.mIngredientName == "Any";
            IGameObject best = null;
            int bestCost = int.MaxValue, skipped = 0;
            foreach (InventoryStack s in inv.InventoryItems.Values)
            {
                if (s == null || s.List == null || s.List.Count == 0 || s.List[0] == null) continue;
                if (checkInUse && s.InUse) continue;
                IGameObject top = s.List[0].Object;
                if (info.mIngredientType == AlchemyRecipe.AlchemyIngredientType.Mushroom && top is Ingredient)
                {
                    foreach (InventoryItem it in s.List)
                    {
                        Ingredient ing = it == null ? null : it.Object as Ingredient;
                        IAlchemyIngredient ai = it == null ? null : it.Object as IAlchemyIngredient;
                        if (ing == null || ing.Data == null || ai == null || !ing.Data.IsMushrooms || ai.Cost >= bestCost) continue;
                        if (!AlrFree(it, checkInUse, taken, skipUseList)) { if (checkInUse && it.InUse) skipped++; continue; }
                        bestCost = ai.Cost; best = it.Object;
                    }
                    continue;
                }
                IAlchemyIngredient topAi = top as IAlchemyIngredient;
                if (topAi == null || info.mIngredientType != topAi.AlchemyIngredientType) continue;
                if (any)
                {
                    foreach (InventoryItem it in s.List)
                    {
                        IAlchemyIngredient ai = it == null ? null : it.Object as IAlchemyIngredient;
                        if (ai == null || ai.Cost >= bestCost) continue;
                        if (!AlrFree(it, checkInUse, taken, skipUseList)) { if (checkInUse && it.InUse) skipped++; continue; }
                        bestCost = ai.Cost; best = it.Object;
                    }
                    continue;
                }
                if (topAi.IngredientTypeName != info.mIngredientName) continue;
                foreach (InventoryItem it in s.List)
                {
                    IAlchemyIngredient ai = it == null ? null : it.Object as IAlchemyIngredient;
                    if (ai == null || !AlrFree(it, checkInUse, taken, skipUseList)) continue;
                    if (info.mIngredientType == AlchemyRecipe.AlchemyIngredientType.Gem)
                    {
                        if (string.IsNullOrEmpty(info.mData1) || ai.IsMatchingCut(info.mData1)) return it.Object;
                        continue;
                    }
                    if (info.mIngredientType == AlchemyRecipe.AlchemyIngredientType.Metal)
                    {
                        if (!info.mBoolData1 || ai.IsMatchingCut("smelted")) return it.Object;
                        continue;
                    }
                    return it.Object;
                }
            }
            if (countInUse && skipped > 0) PatchCounters()[kAlrInUse] += skipped;
            return any ? best : null;
        }

        static Inventory AlrFamily(Sim a)
        {
            return a != null && a.Household != null && a.Household.SharedFamilyInventory != null ? a.Household.SharedFamilyInventory.Inventory : null;
        }

        // One line for a Sim, as the station looks: Sim inventory first, then the family inventory.
        static IGameObject AlrPickFor(Sim a, AlchemyRecipe.AlchemyIngredientInfo info, Dictionary<IGameObject, bool> taken)
        {
            IGameObject o = AlrPick(a.Inventory, info, true, taken, true, false);
            return o ?? AlrPick(AlrFamily(a), info, true, taken, true, false);
        }

        static readonly Dictionary<AlchemyRecipe.AlchemyIngredientInfo, AlchemyRecipe> sAlrRecipeOf = new Dictionary<AlchemyRecipe.AlchemyIngredientInfo, AlchemyRecipe>();

        internal static AlchemyRecipe AlrRecipeOf(AlchemyRecipe.AlchemyIngredientInfo info)
        {
            AlchemyRecipe r;
            if (sAlrRecipeOf.TryGetValue(info, out r)) return r;
            r = null;
            foreach (AlchemyRecipe rec in AlchemyRecipe.AlchemyRecipes)
            {
                AlchemyRecipe.AlchemyIngredientInfo[] lines = rec == null ? null : rec.IngredientInfo;
                if (lines == null) continue;
                foreach (AlchemyRecipe.AlchemyIngredientInfo l in lines) if (l == info) { r = rec; break; }
                if (r != null) break;
            }
            sAlrRecipeOf[info] = r;  // a null answer is kept too: an info of no recipe is asked as one line from then on
            return r;
        }

        // The recipe's lines filled together (named first), one object per line (null = the line cannot be filled).
        internal static IGameObject[] AlrAssign(Sim a, AlchemyRecipe rec)
        {
            AlchemyRecipe.AlchemyIngredientInfo[] lines = rec.IngredientInfo;
            string[] names = new string[lines.Length];
            for (int i = 0; i < lines.Length; i++) names[i] = lines[i] == null ? null : lines[i].mIngredientName;
            IGameObject[] got = new IGameObject[lines.Length];
            Dictionary<IGameObject, bool> taken = new Dictionary<IGameObject, bool>();
            foreach (int i in AlrOrder(names))
            {
                got[i] = AlrPickFor(a, lines[i], taken);
                if (got[i] != null) taken[got[i]] = true;
            }
            return got;
        }

        static int AlrFirstLine(AlchemyRecipe rec)
        {
            AlchemyRecipe.AlchemyIngredientInfo[] lines = rec.IngredientInfo;
            for (int i = 0; i < lines.Length; i++) if (lines[i] != null && !string.IsNullOrEmpty(lines[i].mIngredientName)) return i;
            return -1;
        }

        static bool AlrFills(AlchemyRecipe rec, IGameObject[] got)
        {
            AlchemyRecipe.AlchemyIngredientInfo[] lines = rec.IngredientInfo;
            for (int i = 0; i < lines.Length; i++) if (lines[i] != null && !string.IsNullOrEmpty(lines[i].mIngredientName) && got[i] == null) return false;
            return true;
        }

        // The last assignment (one actor and recipe at a time: the dialog and Run ask a recipe's lines one after the other).
        static Sim sAlrSim;
        static AlchemyRecipe sAlrRec;
        static IGameObject[] sAlrGot;

        public class AlrInvHook
        {
            public IGameObject FindHook(AlchemyRecipe.AlchemyIngredientInfo info, bool checkInUse)
            {
                if (!ShortcutOn("alchemyreserve")) return FindOrig(info, checkInUse);
                try { return AlrPick((Inventory)(object)this, info, checkInUse, null, false, true); }
                catch (Exception) { PatchCounters()[kAlrErrors]++; return FindOrig(info, checkInUse); }
            }
            public IGameObject FindOrig(AlchemyRecipe.AlchemyIngredientInfo info, bool checkInUse) { return null; }  // the original
        }

        public class AlrStationHook
        {
            public IGameObject FindHook(Sim actor, AlchemyRecipe.AlchemyIngredientInfo info)
            {
                AlchemyRecipe rec = null;
                int line = -1;
                try
                {
                    if (actor != null && info != null && actor.Inventory != null) rec = AlrRecipeOf(info);
                    if (rec != null) line = Array.IndexOf(rec.IngredientInfo, info);
                }
                catch (Exception) { PatchCounters()[kAlrErrors]++; rec = null; }
                if (rec == null || line < 0) return FindOrig(actor, info);
                bool on = ShortcutOn("alchemyreserve");
                try
                {
                    bool first = line == AlrFirstLine(rec);
                    if (first || sAlrSim != actor || sAlrRec != rec || sAlrGot == null)
                    {
                        sAlrSim = actor; sAlrRec = rec; sAlrGot = AlrAssign(actor, rec);
                        int[] c = PatchCounters();
                        c[kAlrRuns]++;
                        if (first && !AlrFills(rec, sAlrGot))
                        {
                            bool alone = true;
                            foreach (AlchemyRecipe.AlchemyIngredientInfo l in rec.IngredientInfo)
                                if (l != null && !string.IsNullOrEmpty(l.mIngredientName) && FindOrig(actor, l) == null) { alone = false; break; }
                            int v = AlrVerdict(alone, false, on);
                            if (v == 1) c[kAlrWould]++; else if (v == 2) c[kAlrFixed]++;
                        }
                    }
                    if (!on) return FindOrig(actor, info);
                    IGameObject o = sAlrGot[line];
                    return o != null && !o.HasBeenDestroyed ? o : null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAlrErrors]++; sAlrGot = null; return FindOrig(actor, info); }
            }
            public IGameObject FindOrig(Sim actor, AlchemyRecipe.AlchemyIngredientInfo info) { return null; }  // the original
        }

        public class AlrDialogHook
        {
            public string DialogHook(SpellcraftSkill skill)
            {
                string text = DialogOrig(skill);
                try
                {
                    if (text == null || text == "Invalid" || !ShortcutOn("alchemyreserve")) return text;
                    if (sAlrRequire != null && !(bool)sAlrRequire.GetValue(this)) return text;
                    Sim a = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    AlchemyRecipe rec = AlchemyRecipe.GetAlchemyRecipe(text);
                    if (a == null || rec == null) return text;
                    IGameObject[] got = AlrAssign(a, rec);
                    if (AlrFills(rec, got)) return text;
                    PatchCounters()[kAlrRefused]++;
                    return "Invalid";  // EA's own cancel value: Run calls StandardExit and returns before it takes anything
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAlrErrors]++; return text; }
            }
            public string DialogOrig(SpellcraftSkill skill) { return null; }  // the original
        }
    }
}

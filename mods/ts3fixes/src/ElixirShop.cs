using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Elixir and bot consignment shops, and the Gatherer's space rocks (docs/6803), each behind its own switch. No tuning value
    // changes. Counters: would / fixed / errors. [verified, decompiled] each.
    //   shopstockorphan [57060-57062] ON. The stock list of the elixir and the bot shop is a static that is not saved, but its objects
    //     are. After a load the shop makes new stock and the old 15 to 20 objects stay in the save for good. When a shop finds no
    //     living stock, the leftover stock objects of earlier sessions are destroyed first.
    //   potionfeecut    [57063-57065] ON. The consignment money challenge cuts the shop's fee to 85%, but the elixir shop multiplies it by
    //     another 1.2 in the same place, so the reward raises the fee by 2%. The second factor is not applied.
    //   gathererrocks   [57066-57068] OFF. GathererTraitSpaceRocksAnalyzeBetter (10) only picks the text of the notice. With the switch
    //     on it multiplies the rock's value. OFF because EA's factor makes the rocks ten times as valuable.
    public static partial class Fixes
    {
        const int kEshStock = 57060, kEshFee = 57063, kEshRock = 57066;
        const BindingFlags kEshAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sEshPotions = typeof(PotionShopConsignmentRegister).GetField("mObjectsForSale", kEshAll);
        static readonly FieldInfo sEshBots = typeof(BotShopRegister).GetField("mObjectsForSale", kEshAll);
        static readonly FieldInfo sEshAmbitions = typeof(ConsignmentRegister).GetField("mObjectsForSale", kEshAll);
        static readonly FieldInfo[] sEshConsigned = {
            typeof(ConsignmentRegister).GetField("sConsignedObjects", kEshAll),
            typeof(PotionShopConsignmentRegister).GetField("sConsignedObjects", kEshAll),
            typeof(BotShopRegister).GetField("sConsignedObjects", kEshAll) };
        static readonly FieldInfo sEshBonus = typeof(PotionShopConsignmentRegister).GetField("kBonusForPotionsEtcMultiplier", kEshAll);
        static readonly FieldInfo sEshMade = typeof(Consignment).GetField("mTotalAmountOfMoneyMade", kEshAll);
        static readonly FieldInfo sEshCost = typeof(RockGemMetalBase).GetField("mStoredCost", kEshAll);

        // One would / fixed count; true when the switch is on.
        static bool EshOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyElixirShop()
        {
            if (ShortcutOn("shopstockorphan"))
            {
                if (sEshPotions == null || sEshBots == null || sEshAmbitions == null || Array.IndexOf(sEshConsigned, null) >= 0) AppliedLog().Add("shopstockorphan: not found: a stock or consignment list");
                else
                {
                    Patch(typeof(PotionShopConsignmentRegister), "ItemDictionary", new Type[] { typeof(Sim) }, typeof(EshPotionHook), "DictHook", "DictOrig");
                    Patch(typeof(BotShopRegister), "ItemDictionary", new Type[] { typeof(Sim) }, typeof(EshBotHook), "DictHook", "DictOrig");
                }
            }
            if (ShortcutOn("potionfeecut"))
            {
                if (sEshBonus == null || sEshMade == null || sEshConsigned[1] == null) AppliedLog().Add("potionfeecut: not found: PotionShopConsignmentRegister.kBonusForPotionsEtcMultiplier / Consignment.mTotalAmountOfMoneyMade");
                else Patch(typeof(PotionShopConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(EshFeeHook), "DailyHook", "DailyOrig");
            }
            if (ShortcutOn("gathererrocks"))
            {
                if (sEshCost == null) AppliedLog().Add("gathererrocks: not found: RockGemMetalBase.mStoredCost");
                else Patch(typeof(Rock), "AnalyzeMe", new Type[] { typeof(Sim) }, typeof(EshRockHook), "AnalyzeHook", "AnalyzeOrig");
            }
        }

        // ---- shopstockorphan ----
        // The object of a stock entry or a consigned item (every register's private classes name it mObject)
        static GameObject EshObject(object entry)
        {
            FieldInfo f = entry == null ? null : entry.GetType().GetField("mObject", kEshAll);
            return f == null ? null : f.GetValue(entry) as GameObject;
        }

        static void EshHold(Dictionary<GameObject, bool> held, IEnumerable list)
        {
            if (list == null) return;
            foreach (object e in list) { GameObject g = EshObject(e); if (g != null) held[g] = true; }
        }

        static void EshHoldAll(Dictionary<GameObject, bool> held, IDictionary bySim)
        {
            if (bySim == null) return;
            foreach (object list in bySim.Values) EshHold(held, list as IEnumerable);
        }

        // Pure: a shop object that no shop and no seller knows? EA switches the interactions of stock and consigned objects off, and its
        // own load-time clean-up of out-of-world objects (LotManager) spares them for that reason.
        internal static bool EshOrphan(bool alive, bool inWorld, bool inInventory, bool parented, bool interactionsOff, bool inUse, bool held)
        {
            return alive && !inWorld && !inInventory && !parented && interactionsOff && !inUse && !held;
        }

        static void EshCollect<T>(List<GameObject> all) where T : GameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null) all.Add(o);
        }

        // Before EA fills a shop: with no living stock in the list, this is the shop's first use since a load.
        static void EshClean(FieldInfo stock)
        {
            try
            {
                IList list = stock.GetValue(null) as IList;
                if (list != null)
                {
                    foreach (object e in list) { GameObject g = EshObject(e); if (g != null && !g.HasBeenDestroyed) return; }
                    if (list.Count > 0 && ShortcutOn("shopstockorphan")) list.Clear();  // entries of another world: their objects are gone
                }
                Dictionary<GameObject, bool> held = new Dictionary<GameObject, bool>();
                EshHold(held, sEshPotions.GetValue(null) as IEnumerable);
                EshHold(held, sEshBots.GetValue(null) as IEnumerable);
                foreach (ConsignmentRegister r in Sims3.Gameplay.Queries.GetObjects<ConsignmentRegister>()) EshHold(held, sEshAmbitions.GetValue(r) as IEnumerable);
                foreach (FVShoppingRegister r in Sims3.Gameplay.Queries.GetObjects<FVShoppingRegister>()) { EshHold(held, r.mObjectsForSale); EshHoldAll(held, r.mConsignedObjects); }
                foreach (FieldInfo f in sEshConsigned) EshHoldAll(held, f.GetValue(null) as IDictionary);
                // every class the two shops' data can make
                List<GameObject> all = new List<GameObject>();
                EshCollect<AlchemyPotion>(all); EshCollect<Book>(all); EshCollect<Ingredient>(all); EshCollect<Gem>(all); EshCollect<Metal>(all);
                EshCollect<NectarBottle>(all); EshCollect<TraitChip>(all); EshCollect<Terrarium>(all); EshCollect<PlantableNonIngredient>(all);
                foreach (GameObject g in all)
                    if (EshOrphan(!g.HasBeenDestroyed, g.InWorld, g.InInventory || (g.ItemComp != null && g.ItemComp.InventoryParent != null), g.Parent != null, g.InteractionsDisabled, g.InUse, held.ContainsKey(g))
                        && EshOn("shopstockorphan", kEshStock)) g.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEshStock + 2]++; }
        }

        public class EshPotionHook
        {
            public Dictionary<string, List<StoreItem>> DictHook(Sim sim) { EshClean(sEshPotions); return DictOrig(sim); }
            public Dictionary<string, List<StoreItem>> DictOrig(Sim sim) { return null; } // PotionShopConsignmentRegister.ItemDictionary
        }

        public class EshBotHook
        {
            public Dictionary<string, List<StoreItem>> DictHook(Sim sim) { EshClean(sEshBots); return DictOrig(sim); }
            public Dictionary<string, List<StoreItem>> DictOrig(Sim sim) { return null; } // BotShopRegister.ItemDictionary
        }

        // ---- potionfeecut ----
        public class EshFeeHook
        {
            // money made so far, per seller who has done the money challenge
            static Dictionary<Consignment, int> Sellers()
            {
                Dictionary<Consignment, int> r = new Dictionary<Consignment, int>();
                try
                {
                    IDictionary all = sEshConsigned[1].GetValue(null) as IDictionary;
                    if (all != null)
                        foreach (ulong id in all.Keys)
                        {
                            SimDescription d = SimDescription.Find(id);
                            Consignment k = d == null || d.CreatedSim == null || d.SkillManager == null ? null : d.SkillManager.GetElement(SkillNames.Consignment) as Consignment;
                            if (k != null) r[k] = (int)sEshMade.GetValue(k);
                        }
                }
                catch (Exception) { PatchCounters()[kEshFee + 2]++; }
                return r;
            }

            public static void DailyHook()
            {
                Dictionary<Consignment, int> before = Sellers();
                float bonus = (float)sEshBonus.GetValue(null);
                bool on = ShortcutOn("potionfeecut");
                // EA reads the factor at this one place only, inside the challenge's own branch
                if (on) sEshBonus.SetValue(null, 1f);
                try { DailyOrig(); }
                finally { if (on) sEshBonus.SetValue(null, bonus); }
                try
                {
                    foreach (KeyValuePair<Consignment, int> k in before)
                        if ((int)sEshMade.GetValue(k.Key) > k.Value && k.Key.OppMoneyMadeLifetimeOpportunityCompleted) EshOn("potionfeecut", kEshFee);
                }
                catch (Exception) { PatchCounters()[kEshFee + 2]++; }
            }
            public static void DailyOrig() { } // PotionShopConsignmentRegister.OnDailyAlarm
        }

        // ---- gathererrocks ----
        public class EshRockHook
        {
            public bool AnalyzeHook(Sim analyzer)
            {
                bool r = AnalyzeOrig(analyzer);
                try
                {
                    if (r && analyzer != null && analyzer.TraitManager != null && analyzer.TraitManager.HasElement(TraitNames.GathererTrait) && EshOn("gathererrocks", kEshRock))
                    {
                        Rock k = (Rock)(object)this;
                        sEshCost.SetValue(k, (int)((int)sEshCost.GetValue(k) * TraitTuning.GathererTraitSpaceRocksAnalyzeBetter));  // EA just stored cost * rock type
                        if (k.InInventory && analyzer.Inventory != null) analyzer.Inventory.StackStateChanged(k);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEshRock + 2]++; }
                return r;
            }
            public bool AnalyzeOrig(Sim analyzer) { return false; } // Rock.AnalyzeMe
        }
    }
}

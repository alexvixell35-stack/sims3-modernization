using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // consigngoneowner (tuning kConsignGoneOwner, ON) and consigngoneownerhh (kConsignGoneOwnerHh, off); docs/3015.
    //
    // [verified, decompiled] Consigning removes the item from the Sim's inventory (ConsignableUIItem) and keeps it, out of
    // the world and with its interactions disabled, only in the register's list sConsignedObjects (a [PersistableStatic]
    // Dictionary<SimDescriptionId, List<ConsignedObject>>; the store FruitVeggieStand keeps a per-stand mConsignedObjects).
    // The daily alarm (OnDailyAlarm, the same in ConsignmentRegister, PotionShopConsignmentRegister, BotShopRegister and
    // FruitVeggieStand) skips every key whose SimDescription.Find is null, whose Sim is not instantiated or not in the
    // active household. For a deleted Sim (no household, no urnstone) and a dead one (an urnstone, no household) the key
    // never matches again: the items never sell, never come back, and the entry and its objects stay in the save for good.
    // EA's own OnPreReturnHome already destroys the items of a key whose SimDescription it cannot find.
    // Fix, before EA's alarm body runs (EA's loop is not touched; a key is only removed before EA iterates):
    //   consigngoneowner (ON): a key with no SimDescription, no early-departure or travelling Sim and no mini description
    //     homed in another world is an orphan: its objects are destroyed (an object found in the world or in an inventory
    //     is only released, interactions back on), and the key is dropped. Nothing can reach these entries any more.
    //   consigngoneownerhh (off; it moves items into a family's inventory, a save change for a household): a dead Sim with
    //     no household whose urnstone names the household it died in (Urnstone.OriginalHousehold, EA's resurrect target):
    //     the items go to that household's family inventory with interactions back on, as EA's own expiry return does.
    // Living Sims (any household, instantiated or not) and dead Sims still in a household are left as EA leaves them.
    // Not the consignmentlastday (GetValueOfSale / GetChanceOfSale), consignmentstockleak (ItemDictionary /
    // OnMagicHourAlarm) or consignreturnhh (OnPreReturnHome) hooks: different methods.
    // Counters: [31720] would (orphan objects, consigngoneowner off at run time), [31721] fixed (orphan objects destroyed or
    // released), [31722] errors, [31723] would hh (dead Sim's objects, consigngoneownerhh off), [31724] fixed hh (returned),
    // [31725] keys dropped. Check: ConsignGoneOwnerChecks.cs.
    public static partial class Fixes
    {
        const int kCgoWould = 31720, kCgoFixed = 31721, kCgoErrors = 31722, kCgoWouldHh = 31723, kCgoFixedHh = 31724, kCgoKeys = 31725;
        internal const int kCgoKeep = 0, kCgoOrphan = 1, kCgoReturn = 2;

        static void ApplyConsignGoneOwner()
        {
            if (!ShortcutOn("consigngoneowner") && !ShortcutOn("consigngoneownerhh")) return;
            Patch(typeof(ConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(CgoHook), "CrHook", "CrOrig");
            Patch(typeof(PotionShopConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(CgoHook), "PsHook", "PsOrig");
            Patch(typeof(BotShopRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(CgoHook), "BsHook", "BsOrig");
            Patch(typeof(FruitVeggieStand), "OnDailyAlarm", Type.EmptyTypes, typeof(CgoStandHook), "FvHook", "FvOrig");
        }

        // Pure rule (also used by the check). found: SimDescription.Find hit; elsewhere: the Sim lives on outside this world
        // (travelling, or a mini description homed in another world); dead / inHousehold: of the found description;
        // homeKnown: a dead Sim's urnstone names a household that still exists.
        internal static int CgoKind(bool found, bool elsewhere, bool dead, bool inHousehold, bool homeKnown)
        {
            if (!found) return elsewhere ? kCgoKeep : kCgoOrphan;
            return dead && !inHousehold && homeKnown ? kCgoReturn : kCgoKeep;
        }

        static Household CgoHome(SimDescription sd)
        {
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && u.DeadSimsDescription == sd) return u.OriginalHousehold;
            return null;
        }

        // The gone-owner pass over one consignment list. owner: null for the static lists.
        static void CgoPass(Type t, object owner, string field)
        {
            int[] c = PatchCounters();
            try
            {
                if (GameStates.IsTravelling) return;
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                FieldInfo f = null;
                for (Type k = t; k != null && f == null; k = k.BaseType) f = k.GetField(field, all);
                IDictionary d = f != null ? f.GetValue(owner) as IDictionary : null;
                if (d == null || d.Count == 0) return;
                bool on = ShortcutOn("consigngoneowner"), hh = ShortcutOn("consigngoneownerhh");
                WorldName here = GameUtils.GetCurrentWorld();
                List<object> drop = new List<object>();
                foreach (DictionaryEntry e in d)
                {
                    try
                    {
                        ulong id = (ulong)e.Key;
                        IList items = e.Value as IList;
                        SimDescription sd = SimDescription.Find(id);
                        bool elsewhere = false;
                        Household home = null;
                        if (sd == null)
                        {
                            MiniSimDescription msd = MiniSimDescription.Find(id);
                            elsewhere = GameStates.IsIdTravelling(id) || (msd != null && msd.HomeWorld != here);
                        }
                        else if (sd.IsDead && sd.Household == null) home = CgoHome(sd);
                        bool homeKnown = home != null && !home.IsSpecialHousehold && home.SharedFamilyInventory != null;
                        int kind = CgoKind(sd != null, elsewhere, sd != null && sd.IsDead, sd != null && sd.Household != null, homeKnown);
                        if (kind == kCgoKeep) continue;
                        bool act = kind == kCgoOrphan ? on : hh;
                        if (!act) { c[kind == kCgoOrphan ? kCgoWould : kCgoWouldHh] += Math.Max(1, items != null ? items.Count : 0); continue; }
                        if (CgoClear(items, kind == kCgoOrphan ? null : home.SharedFamilyInventory.Inventory, c)) drop.Add(e.Key);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCgoErrors]++; }
                }
                foreach (object k in drop) { d.Remove(k); c[kCgoKeys]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCgoErrors]++; }
        }

        // Empties one gone owner's list: inv null = orphan (destroy, or release an object that is somewhere live), else return
        // into inv. True when the list is empty afterwards (the key can go); an item inv refuses stays listed.
        static bool CgoClear(IList items, Inventory inv, int[] c)
        {
            if (items == null) return true;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                object co = items[i];
                PropertyInfo p = co != null ? co.GetType().GetProperty("Object", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
                GameObject g = p != null ? p.GetValue(co, null) as GameObject : null;
                bool live = g != null && !g.HasBeenDestroyed, placed = live && (g.InWorld || g.InInventory);
                if (inv == null)
                {
                    if (live && !placed) g.Destroy();
                    else if (live) g.EnableInteractions();
                    c[kCgoFixed]++;
                }
                else if (live && !placed)
                {
                    if (!inv.TryToAdd(g)) continue;
                    g.EnableInteractions();
                    c[kCgoFixedHh]++;
                }
                else if (live) { g.EnableInteractions(); c[kCgoFixedHh]++; }
                items.RemoveAt(i);
            }
            return items.Count == 0;
        }

        // Swapped onto the static OnDailyAlarm of the three gameplay registers.
        public class CgoHook
        {
            public static void CrHook() { CgoPass(typeof(ConsignmentRegister), null, "sConsignedObjects"); CrOrig(); }
            public static void CrOrig() { } // receives ConsignmentRegister.OnDailyAlarm
            public static void PsHook() { CgoPass(typeof(PotionShopConsignmentRegister), null, "sConsignedObjects"); PsOrig(); }
            public static void PsOrig() { } // receives PotionShopConsignmentRegister.OnDailyAlarm
            public static void BsHook() { CgoPass(typeof(BotShopRegister), null, "sConsignedObjects"); BsOrig(); }
            public static void BsOrig() { } // receives BotShopRegister.OnDailyAlarm
        }

        // Swapped onto FruitVeggieStand.OnDailyAlarm: `this` is EA's stand (list FVShoppingRegister.mConsignedObjects).
        public class CgoStandHook
        {
            public void FvHook() { CgoPass(typeof(FruitVeggieStand), (object)this, "mConsignedObjects"); FvOrig(); }
            public void FvOrig() { } // receives FruitVeggieStand.OnDailyAlarm
        }
    }
}

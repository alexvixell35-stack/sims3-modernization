using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Register;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // consignreturnhh (tuning kConsignReturnHh, default off; docs/2099). EA bug fix, household-visible.
    //
    // Consigning an item calls obj.DisableInteractions() (OnConsignedItem) [verified, decompiled]. Every way back out of the
    // consignment list undoes it: Cancel Consigned Items and an unsold item past kConsignmentLifespan both call
    // EnableInteractions(). The one exception is OnPreReturnHome (GameStates.PreReturnHome, the trip home from a travel world):
    // it moves every still-consigned item back into its Sim's (or the family) inventory and drops the list, without
    // EnableInteractions. The item keeps its InteractionsDisabledComponent (count 1, saved with the object), so every interaction
    // test on it fails (Special_InteractionsDisabled): back home it shows no menu at all and can no longer be used, sold or
    // consigned. Same code in all four consignment registers: ConsignmentRegister (Ambitions), PotionShopConsignmentRegister
    // (Supernatural), BotShopRegister (Into the Future) and the store FruitVeggieStand (instance list, mConsignedObjects).
    // Fix: the items listed before EA's handler runs get one EnableInteractions() after it, when they still exist (EA destroys
    // those whose Sim it cannot find) and are still disabled: the consign's own disable is undone, exactly as on the other paths.
    // Swaps at every load (four handlers, each runs once per trip home); with the switch off they only list and count. Not the consignmentlastday
    // fix (EpBatch2Logic.cs), which hooks the daily sale roll.
    // Counters: [10042] items re-enabled, [10043] would (switch off at run time), [10044] errors, [10045] handler runs with items.
    public static partial class Fixes
    {
        static void ApplyConsignReturn()
        {
            // swapped whatever the switch at load (repro-1221): with it off the hooks only read the list and count would
            Patch(typeof(ConsignmentRegister), "OnPreReturnHome", typeof(CnrHook), "CrHook", "CrOrig");
            Patch(typeof(PotionShopConsignmentRegister), "OnPreReturnHome", typeof(CnrHook), "PsHook", "PsOrig");
            Patch(typeof(BotShopRegister), "OnPreReturnHome", typeof(CnrHook), "BsHook", "BsOrig");
            Patch(typeof(FruitVeggieStand), "OnPreReturnHome", typeof(CnrStandHook), "FvHook", "FvOrig");
        }

        // The objects of a consignment list (Dictionary<ulong, List<ConsignedObject>>, ConsignedObject.Object) before EA's
        // handler empties it. owner: null for the static lists. null on a reflection miss.
        // EA's list itself (EarlyConsign.cs uses it too). null on a reflection miss, and when EA has none.
        static IDictionary CnrList(Type t, object owner, string field)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            FieldInfo f = null;
            for (Type k = t; k != null && f == null; k = k.BaseType) f = k.GetField(field, all);
            return f != null ? f.GetValue(owner) as IDictionary : null;
        }

        static List<IGameObject> CnrHeld(Type t, object owner, string field)
        {
            try
            {
                IDictionary d = CnrList(t, owner, field);
                if (d == null || d.Count == 0) return null;
                List<IGameObject> held = new List<IGameObject>();
                foreach (object v in d.Values)
                {
                    IEnumerable items = v as IEnumerable;
                    if (items == null) continue;
                    foreach (object co in items)
                    {
                        if (co == null) continue;
                        PropertyInfo p = co.GetType().GetProperty("Object", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        IGameObject o = p != null ? p.GetValue(co, null) as IGameObject : null;
                        if (o != null) held.Add(o);
                    }
                }
                return held;
            }
            catch (Exception) { PatchCounters()[10044]++; return null; }
        }

        static void CnrAfter(List<IGameObject> held)
        {
            if (held == null || held.Count == 0) return;
            int[] c = PatchCounters();
            c[10045]++;
            bool on = ShortcutOn("consignreturnhh");
            foreach (IGameObject o in held)
            {
                try
                {
                    GameObject g = o as GameObject;
                    bool gone = g == null || g.HasBeenDestroyed;
                    int v = ConsignReturnCore.Decide(on, gone, !gone && g.InteractionsAreDisabled(InteractionsDisabledType.All));
                    if (v == ConsignReturnCore.kEnable) { g.EnableInteractions(); c[10042]++; }
                    else if (v == ConsignReturnCore.kWould) c[10043]++;
                }
                catch (Exception) { c[10044]++; }
            }
        }

        // Agent check: hooks in place, switch and counters. The live case needs an item consigned in a travel world and a trip
        // home before it sells or expires (docs/2099 §3).
        public static string ConsignReturnCheck(string what)
        {
            int[] c = PatchCounters();
            return "consignreturnhh " + what + ": hooks=" + (EpSwapCount(typeof(CnrHook)) + EpSwapCount(typeof(CnrStandHook))) + "/4 switch=" + (ShortcutOn("consignreturnhh") ? 1 : 0)
                + " enabled=" + c[10042] + " would=" + c[10043] + " errors=" + c[10044] + " runs=" + c[10045];
        }

        // Swapped onto the static OnPreReturnHome of the three gameplay registers.
        public class CnrHook
        {
            public static void CrHook() { List<IGameObject> h = CnrHeld(typeof(ConsignmentRegister), null, "sConsignedObjects"); EcnBefore(typeof(ConsignmentRegister), null, "sConsignedObjects"); CrOrig(); CnrAfter(h); }
            public static void CrOrig() { } // receives ConsignmentRegister.OnPreReturnHome
            public static void PsHook() { List<IGameObject> h = CnrHeld(typeof(PotionShopConsignmentRegister), null, "sConsignedObjects"); EcnBefore(typeof(PotionShopConsignmentRegister), null, "sConsignedObjects"); PsOrig(); CnrAfter(h); }
            public static void PsOrig() { } // receives PotionShopConsignmentRegister.OnPreReturnHome
            public static void BsHook() { List<IGameObject> h = CnrHeld(typeof(BotShopRegister), null, "sConsignedObjects"); EcnBefore(typeof(BotShopRegister), null, "sConsignedObjects"); BsOrig(); CnrAfter(h); }
            public static void BsOrig() { } // receives BotShopRegister.OnPreReturnHome
        }

        // Swapped onto FruitVeggieStand.OnPreReturnHome: `this` is EA's stand (list FVShoppingRegister.mConsignedObjects).
        public class CnrStandHook
        {
            public void FvHook() { List<IGameObject> h = CnrHeld(typeof(FruitVeggieStand), (object)this, "mConsignedObjects"); EcnBefore(typeof(FruitVeggieStand), (object)this, "mConsignedObjects"); FvOrig(); CnrAfter(h); }
            public void FvOrig() { } // receives FruitVeggieStand.OnPreReturnHome
        }
    }
}

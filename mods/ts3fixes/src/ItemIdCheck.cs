// Test only, called by reflect_call from the repro itemid-saveload-bp (docs/12392 section 14); no switch, nothing calls it in play.
//   put    three tomatoes (a stack), a goldfish and an emerald into the empty shared inventory of one non-household family, then list
//   print  read-only: list the ids again and compare them with the put. The control is three objects in the object list of the
//          active household's lot, which keep their ids over a load (docs/344).
// Statics live across the reload (as in CloudedCarry.cs).
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static ulong sIiHouse, sIiLot;
        static int sIiLoads;
        static List<ulong> sIiIds = new List<ulong>(), sIiCtlIds = new List<ulong>();
        static List<string> sIiClasses = new List<string>(), sIiCtlClasses = new List<string>();
        static WeakReference sIiSeen;   // a control object of the last listing: the same managed object again = no load in between

        public static string ItemIdCheck(string mode)
        {
            string r = mode == "put" ? IiPut() : mode == "print" ? IiPrint() : "refused: mode " + mode;
            DiagLine("itemid: " + r);
            return "itemid: " + r;
        }

        static Inventory IiInventory(Household h) { return h == null || h.SharedFamilyInventory == null ? null : h.SharedFamilyInventory.Inventory; }

        // a Sim we cannot read counts as household
        static bool IiMayUse(Household h)
        {
            if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold || h.LotHome == null || h.AllSimDescriptions.Count == 0) return false;
            foreach (SimDescription d in h.AllSimDescriptions) if (d == null || d.CreatedSim != null && UdPlayer(d.CreatedSim)) return false;
            Inventory inv = IiInventory(h);
            return inv != null && inv.InventoryItems.Count == 0;
        }

        static string IiPut()
        {
            Household house = null;
            if (Household.ActiveHousehold == null || Household.ActiveHousehold.LotHome == null) return "refused: no active household at home";
            foreach (Household h in Household.sHouseholdList) if (IiMayUse(h)) { house = h; break; }
            if (house == null) return "refused: no other family with an empty shared inventory";
            Inventory inv = IiInventory(house);
            IngredientData tomato;
            if (!IngredientData.NameToDataMap.TryGetValue("Tomato", out tomato)) return "refused: no tomato data";
            for (int i = 0; i < 5; i++)
            {
                IGameObject o = i < 3 ? Ingredient.Create(tomato) : i == 3 ? (IGameObject)Fish.MakeFish(FishType.Goldfish, false) : RockGemMetalBase.Make(RockGemMetal.Emerald, false);
                if (o == null) return "refused: item " + i + " not made";
                if (!inv.TryToAdd(o)) { o.Destroy(); return "refused: item " + i + " not taken"; }
            }
            sIiHouse = house.HouseholdId; sIiLot = Household.ActiveHousehold.LotHome.LotId; sIiLoads = 0;
            sIiIds.Clear(); sIiClasses.Clear(); sIiCtlIds.Clear(); sIiCtlClasses.Clear();
            IiItems(inv, sIiIds, sIiClasses);
            List<GameObject> ctl = IiPickControl(Household.ActiveHousehold.LotHome);
            foreach (GameObject g in ctl) { sIiCtlIds.Add(g.ObjectId.Value); sIiCtlClasses.Add(g.GetType().FullName); }
            sIiSeen = ctl.Count == 0 ? null : new WeakReference(ctl[0]);
            IiLines("put", sIiIds, sIiClasses, sIiCtlIds, sIiCtlClasses);
            return "put items=" + sIiIds.Count + " control=" + sIiCtlIds.Count + " household=0x" + sIiHouse.ToString("X");
        }

        static string IiPrint()
        {
            List<ulong> ids = new List<ulong>(), ctlIds = new List<ulong>();
            List<string> classes = new List<string>(), ctlClasses = new List<string>();
            sIiLoads++;
            Inventory inv = null;
            foreach (Household h in Household.sHouseholdList) if (h != null && h.HouseholdId == sIiHouse) inv = IiInventory(h);
            if (inv != null) IiItems(inv, ids, classes);
            Lot lot = LotManager.GetLot(sIiLot);
            bool reloaded = false;
            if (lot != null)
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || !sIiCtlIds.Contains(g.ObjectId.Value)) continue;
                    ctlIds.Add(g.ObjectId.Value); ctlClasses.Add(g.GetType().FullName);
                    if (g.ObjectId.Value != sIiCtlIds[0]) continue;
                    reloaded = sIiSeen != null && !ReferenceEquals(sIiSeen.Target, g);
                    sIiSeen = new WeakReference(g);
                }
            IiLines("load" + sIiLoads, ids, classes, ctlIds, ctlClasses);
            int kept, fresh, ctl, none;
            ItemIdCore.Compare(sIiIds, sIiClasses, ids, classes, out kept, out fresh);
            ItemIdCore.Compare(sIiCtlIds, sIiCtlClasses, ctlIds, ctlClasses, out ctl, out none);
            return "result load=" + sIiLoads + " items=" + sIiIds.Count + " kept=" + kept + " lost=" + (sIiIds.Count - kept) + " new=" + fresh + " control=" + ctl + "/" + ItemIdCore.kControl
                + " reloaded=" + (reloaded ? "yes" : "no") + ": " + ItemIdCore.Verdict(sIiIds.Count, kept, fresh, ctl, reloaded);
        }

        static void IiItems(Inventory inv, List<ulong> ids, List<string> classes)
        {
            foreach (InventoryStack s in inv.InventoryItems.Values)
                if (s != null && s.List != null)
                    foreach (InventoryItem it in s.List)
                        if (it != null && it.Object != null) { ids.Add(it.Object.ObjectId.Value); classes.Add(it.Object.GetType().FullName); }
        }

        // doors first: a chair or a plate may be moved or cleaned away before the save
        static List<GameObject> IiPickControl(Lot lot)
        {
            List<GameObject> r = new List<GameObject>();
            GameObject[] all = lot.GetObjects<GameObject>();
            for (int pass = 0; pass < 2; pass++)
                foreach (GameObject g in all)
                    if (r.Count < ItemIdCore.kControl && g != null && !(g is Sim) && g.InWorld && g is Door == (pass == 0)) r.Add(g);
            return r;
        }

        static void IiLines(string phase, List<ulong> ids, List<string> classes, List<ulong> ctlIds, List<string> ctlClasses)
        {
            for (int i = 0; i < ids.Count; i++)
                DiagLine("itemid: item phase=" + phase + " id=0x" + ids[i].ToString("X") + " class=" + classes[i] + " household=0x" + sIiHouse.ToString("X"));
            for (int i = 0; i < ctlIds.Count; i++)
                DiagLine("itemid: control phase=" + phase + " id=0x" + ctlIds[i].ToString("X") + " class=" + ctlClasses[i] + " lot=0x" + sIiLot.ToString("X"));
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // chipkeep (docs/2988, on). TraitChip.NukeZombieTraitChips destroys at every load each trait chip without an owner. Only a
    // chip that lies in a Sim's own inventory gets an owner first (SimDescription.Fixup). A chip in the family inventory, where
    // the game puts unsold chips and the things of a dead Sim, and a chip that a register has for sale are lost. The hook gives
    // those an owner, as Fixup does; a chip that nobody holds is destroyed as before.
    public static partial class Fixes
    {
        static void ApplyChipKeep()
        {
            Patch(typeof(TraitChip), "NukeZombieTraitChips", typeof(ChipKeepHook), "NukeHook", "NukeOrig");
        }

        public class ChipKeepHook
        {
            public static void NukeHook()
            {
                if (ShortcutOn("chipkeep"))
                {
                    try { ChipKeepRun(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { DiagLine("chipkeep: " + e); }
                }
                NukeOrig();
            }
            public static void NukeOrig() { } // receives TraitChip.NukeZombieTraitChips's original header
        }

        static void ChipKeepRun()
        {
            int held = 0, sold = 0;
            foreach (TraitChip chip in Sims3.Gameplay.Queries.GetObjects<TraitChip>())
            {
                if (chip.Owner != null || chip.ItemComp == null || chip.ItemComp.InventoryParent == null) continue;
                SimDescription d = ChipKeepHolder(chip.ItemComp.InventoryParent.Owner);
                if (d != null) { chip.SetOwner(d); held++; }
            }
            foreach (Type register in new Type[] { typeof(ConsignmentRegister), typeof(BotShopRegister) })
            {
                IDictionary all = register.GetField("sConsignedObjects", kInstAll | BindingFlags.Static).GetValue(null) as IDictionary;
                if (all == null) continue;
                foreach (DictionaryEntry e in all)
                {
                    SimDescription seller = SimDescription.Find((ulong)e.Key);
                    if (seller == null) continue;
                    foreach (object item in (IEnumerable)e.Value)
                    {
                        TraitChip chip = item.GetType().GetField("mObject", kInstAll).GetValue(item) as TraitChip;
                        if (chip != null && chip.Owner == null) { chip.SetOwner(seller); sold++; }
                    }
                }
            }
            if (held + sold > 0) DiagLine("chipkeep: " + held + " trait chips in inventories and " + sold + " for sale kept");
        }

        static SimDescription ChipKeepHolder(IGameObject inventory)
        {
            Sim sim = inventory as Sim;
            if (sim != null) return sim.SimDescription;
            Household h = null;
            if (inventory is SharedFamilyInventory)
            {
                foreach (Household x in Household.sHouseholdList) if (x != null && x.SharedFamilyInventory == inventory) h = x;
            }
            else if (inventory != null && inventory.LotCurrent != null) h = inventory.LotCurrent.Household;
            return h == null || h.AllSimDescriptions.Count == 0 ? null : h.AllSimDescriptions[0];
        }

        // Repro check (tools/harness/repros.json chipkeep-force). "make": a new chip in the family inventory, one consigned at each
        // register, one that nobody holds. "load": the game's NukeZombieTraitChips. "after": which are left; clears up.
        static readonly TraitChip[] sChipTest = new TraitChip[4];
        public static string ChipKeepCheck(string what)
        {
            Household h = Household.ActiveHousehold; Sim s = h == null ? null : h.Sims[0];
            if (s == null) throw new InvalidOperationException("chipkeep: no active household");
            if (what == "make")
            {
                for (int i = 0; i < 4; i++) sChipTest[i] = TraitChipManager.CreateTraitChip(TraitChipName.CapacityToLove);
                if (!h.SharedFamilyInventory.Inventory.TryToAdd(sChipTest[0])) throw new InvalidOperationException("chipkeep: the family inventory refused the chip");
                Type[] t = { typeof(ConsignmentRegister), typeof(BotShopRegister) };
                for (int i = 0; i < 2; i++)
                    t[i].GetMethod("OnConsignedItem", kInstAll | BindingFlags.Static, null, new Type[] { typeof(Sim), typeof(IGameObject) }, null).Invoke(null, new object[] { s, sChipTest[i + 1] });
                return "four chips made";
            }
            if (what == "load") { TraitChip.NukeZombieTraitChips(); return "load clean-up run"; }  // its own step: GetObjects lists a new object one tick later
            bool[] left = new bool[4];
            for (int i = 0; i < 4; i++) left[i] = sChipTest[i] != null && !sChipTest[i].HasBeenDestroyed;
            foreach (Type register in new Type[] { typeof(ConsignmentRegister), typeof(BotShopRegister) })
            {
                IDictionary all = (IDictionary)register.GetField("sConsignedObjects", kInstAll | BindingFlags.Static).GetValue(null);
                if (all.Contains(s.SimDescription.SimDescriptionId)) ((IList)all[s.SimDescription.SimDescriptionId]).Clear();
            }
            for (int i = 0; i < 4; i++) if (left[i]) sChipTest[i].Destroy();
            return "left after the clean-up: family inventory " + left[0] + ", consigned " + left[1] + ", for sale at the bot shop " + left[2] + ", held by nobody " + left[3]
                + " (switch " + (ShortcutOn("chipkeep") ? "on" : "off") + ") verdict: " + (left[0] && left[1] && left[2] && !left[3] ? "FIXED" : "BROKEN");
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // invpickhide / invpickhidehh (docs/2175), default off. EA bug, verified in the decompile and with ilspycmd.
    //  CarrySystem.PickUpFromSimInventory(Sim, ICarryable, bool) and PetCarrySystem.PickUpFromSimInventory(Sim, IPetCarryable, bool)
    //  take the object out of the Sim's inventory, AddToWorld it (at Vector3.OutOfWorld), SetHiddenFlags(Everything), acquire the
    //  carry machine and play "PickUp"; only after that clip do they SetHiddenFlags(Nothing). SetHiddenFlags also writes the
    //  object's saved FlagField bits (HiddenFlagsModel / Footprint), and every later AddToWorld applies them again. A Sim reset
    //  during the clip (ResetException at its yield) or a throw in the carry setup skips the Nothing:
    //   - object already in the hand: EA's reset (ResetParentingHierarchy) puts it back in the inventory with the hidden bits kept;
    //     placed from the inventory later it stays invisible (only another PickUpFromSimInventory clears the bits);
    //   - object not yet in the hand: it is in no inventory and parented to nothing, at OutOfWorld: the item is gone for the player.
    //  Fix, switch on, only when EA's method threw: the object's hidden bits go back to what they were before the call, and an
    //  object out of the inventory and out of the hand goes back into the Sim's inventory (EA's own TryToAdd). The exception is
    //  rethrown, so EA's reset runs as before. A normal return is EA's alone. hh: a household or selected Sim needs invpickhidehh too.
    // Counters (fixes-11350): [11350] pick-ups put right after a throw, [11351] seen with the switch off (or hh off),
    // [11352] errors, [11353] of [11350] objects put back into the inventory.
    public static partial class Fixes
    {
        static readonly FieldInfo sIphFlags = typeof(GameObject).GetField("mFlags", kInstAll);

        static void ApplyInvPickHide()
        {
            if (sIphFlags == null) { AppliedLog().Add("GameObject.mFlags: not found, invpickhide skipped"); return; }
            Patch(typeof(CarrySystem), "PickUpFromSimInventory", new Type[] { typeof(Sim), typeof(ICarryable), typeof(bool) }, typeof(InvPickHideHook), "PickHook", "PickOrig");
            Patch(typeof(PetCarrySystem), "PickUpFromSimInventory", new Type[] { typeof(Sim), typeof(IPetCarryable), typeof(bool) }, typeof(InvPickHideHook), "PetPickHook", "PetPickOrig");
        }

        public static class InvPickHideHook
        {
            public static bool PickHook(Sim a, ICarryable target, bool removeFromInventory)
            {
                int before = IphBits(target);
                bool inInv = IphInSimInventory(a, target);
                try { return PickOrig(a, target, removeFromInventory); }
                catch (Exception) { IphAfterThrow(a, target, before, inInv); throw; }
            }
            public static bool PickOrig(Sim a, ICarryable target, bool removeFromInventory) { return false; } // receives CarrySystem.PickUpFromSimInventory(Sim, ICarryable, bool)'s original body

            public static bool PetPickHook(Sim a, IPetCarryable target, bool removeFromInventory)
            {
                int before = IphBits(target);
                bool inInv = IphInSimInventory(a, target);
                try { return PetPickOrig(a, target, removeFromInventory); }
                catch (Exception) { IphAfterThrow(a, target, before, inInv); throw; }
            }
            public static bool PetPickOrig(Sim a, IPetCarryable target, bool removeFromInventory) { return false; } // receives PetCarrySystem.PickUpFromSimInventory(Sim, IPetCarryable, bool)'s original body
        }

        // The object's saved FlagField bits, -1 when unknown (no game object or no field): the hook then never acts.
        static int IphBits(IGameObject target)
        {
            try
            {
                GameObject o = target as GameObject;
                return o == null || sIphFlags == null ? -1 : Convert.ToInt32(sIphFlags.GetValue(o));
            }
            catch (Exception) { return -1; }
        }

        static bool IphInSimInventory(Sim a, IGameObject target)
        {
            try { return a != null && target != null && target.ItemComp != null && a.Inventory != null && target.ItemComp.InventoryParent == a.Inventory; }
            catch (Exception) { return false; }
        }

        // Runs while EA's exception unwinds; never yields, never throws.
        static void IphAfterThrow(Sim a, IGameObject target, int before, bool wasInInventory)
        {
            try
            {
                GameObject o = target as GameObject;
                if (o == null || before < 0) return;
                bool destroyed = o.HasBeenDestroyed;
                int now = destroyed ? before : IphBits(o);
                bool hidden = now >= 0 && InvPickHideCore.HiddenAdded(before, now);
                bool lost = InvPickHideCore.Lost(wasInInventory, o.InInventory || (o.ItemComp != null && o.ItemComp.InventoryParent != null), o.Parent != null, destroyed);
                int act = InvPickHideCore.Decide(true, hidden, lost, ShortcutOn("invpickhide"), ShortcutOn("invpickhidehh"), IsPlayerSim(a));
                int[] c = PatchCounters();
                if (act == InvPickHideCore.kSeen) { c[11351]++; return; }
                if (act != InvPickHideCore.kFix) return;
                if (hidden) o.SetHiddenFlags((HiddenFlags)InvPickHideCore.ToHiddenFlags(before));
                if (lost && a.Inventory != null && a.Inventory.TryToAdd(o)) c[11353]++;
                c[11350]++;
            }
            catch (Exception) { PatchCounters()[11352]++; }
        }
    }
}

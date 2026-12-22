using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // alienufoonce (tuning kAlienUfoOnce, ON by default, restores EA intent; docs/2661). An NPC alien gets one UFO, not one
    // more at every birthday; a witch child's hidden training broom is destroyed when EA takes it away.
    //
    // [verified, decompiled AgingState.AgeTransitionCompleted, Sim.SeedNPCInventory, Sim.GrantUFOsToAliens] Every age-up of a
    // Sim that is not selectable calls SeedNPCInventory(bIsAgeUp: true), whose last call is GrantUFOsToAliens: for an alien
    // it makes a "carUfo" and adds it to the inventory, with no age-up test and no "already has one" test. Its neighbours
    // all guard (umbrellas !isAgeUp, vampire fruit counts what is there, trait objects and books take bIsAgeUp). A Vehicle is
    // INonPurgeableFromNPCInventory, so the extras are never purged; CarOwnable.CanAddToInventory lets teens and older hold
    // one, so an alien NPC holds one more UFO after each birthday from teen on.
    // [verified, Sim.GrantWitchTraitBroom, Inventory.TryToRemove] For a teen or older EA removes the HiddenChildBroom from the
    // inventory with TryToRemove(obj), which puts the object in the scene, and never destroys it: one hidden broom object
    // per witch child that grows up stays in the world for good.
    // Fix: GrantUFOsToAliens is skipped when the inventory already holds a CarUFO. After GrantWitchTraitBroom a child broom it
    // took out of the inventory is destroyed. World load: an alien NPC's inventory keeps one generated UFO (the reserved one
    // first); the extra generated ones that are not in use are destroyed. Household Sims' inventories are never swept.
    //
    // Counters: [29540] UFO grants skipped, [29541] would (switch off: a second UFO was granted), [29542] child brooms
    // destroyed, [29543] would (switch off: a removed child broom left in the scene), [29544] errors, [29545] extra NPC
    // UFOs destroyed at load.
    // Check: AlienUfoOnceChecks.cs.
    public static partial class Fixes
    {
        const int kAuoSkipped = 29540, kAuoWould = 29541, kAuoBroom = 29542, kAuoBroomWould = 29543, kAuoErrors = 29544, kAuoSwept = 29545;

        static void ApplyAlienUfoOnce()
        {
            if (!ShortcutOn("alienufoonce")) return;
            bool a = Patch(typeof(Sim), "GrantUFOsToAliens", Type.EmptyTypes, typeof(AuoUfoHook), "GrantHook", "GrantOrig");
            bool b = Patch(typeof(Sim), "GrantWitchTraitBroom", new Type[] { typeof(bool) }, typeof(AuoBroomHook), "GrantHook", "GrantOrig");
            AppliedLog().Add("tuned: kAlienUfoOnce on: Sim.GrantUFOsToAliens/GrantWitchTraitBroom " + (a && b ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): is EA's grant skipped?
        internal static bool AuoSkip(bool hasInventory, int ufosHeld) { return hasInventory && ufosHeld > 0; }

        // Pure: which of an NPC's UFOs go at load. kept = index of the one that stays (the reserved one, else the first);
        // an extra goes only when it is a generated one that is not in use.
        internal static bool AuoSweepOne(int index, int kept, bool generated, bool inUse) { return index != kept && generated && !inUse; }

        static bool AuoHasUfo(Sim s)
        {
            return AuoSkip(s != null && s.Inventory != null, s != null && s.Inventory != null ? s.Inventory.AmountIn<CarUFO>() : 0);
        }

        // Called on every world load (Instantiator).
        public static void AlienUfoOnceWorldLoad()
        {
            if (!ShortcutOn("alienufoonce")) return;
            int[] c = PatchCounters();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Inventory == null || IsPlayerSim(s) || !s.SimDescription.IsAlien) continue;
                    List<CarUFO> ufos = s.Inventory.FindAll<CarUFO>(false);
                    if (ufos == null || ufos.Count < 2) continue;
                    Vehicle reserved = s.GetReservedVehicle();
                    int kept = 0;
                    for (int i = 0; i < ufos.Count; i++) if (ufos[i] == reserved) kept = i;
                    for (int i = 0; i < ufos.Count; i++)
                    {
                        CarUFO u = ufos[i];
                        if (u == null || u.HasBeenDestroyed || !AuoSweepOne(i, kept, u.GeneratedOwnableForNpc, u.InUse)) continue;
                        u.Destroy();
                        c[kAuoSwept]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAuoErrors]++; }
            }
        }

        public class AuoUfoHook
        {
            public void GrantHook()
            {
                int[] c = PatchCounters();
                bool has = false;
                try { has = AuoHasUfo((Sim)(object)this); }
                catch (Exception) { c[kAuoErrors]++; }
                if (has)
                {
                    if (ShortcutOn("alienufoonce")) { c[kAuoSkipped]++; return; }
                    Sim s = (Sim)(object)this;
                    int before = s.Inventory.AmountIn<CarUFO>();
                    GrantOrig();
                    try { if (s.Inventory != null && s.Inventory.AmountIn<CarUFO>() > before) c[kAuoWould]++; }
                    catch (Exception) { c[kAuoErrors]++; }
                    return;
                }
                GrantOrig();
            }
            public void GrantOrig() { } // the original
        }

        public class AuoBroomHook
        {
            public void GrantHook(bool bForce)
            {
                int[] c = PatchCounters();
                GameObject child = null;
                try
                {
                    Sim s = (Sim)(object)this;
                    if (s.SimDescription != null && s.SimDescription.TeenOrAbove && s.Inventory != null) child = s.Inventory.Find<HiddenChildBroom>();
                }
                catch (Exception) { c[kAuoErrors]++; }
                GrantOrig(bForce);
                if (child == null) return;
                try
                {
                    // EA took it out of the inventory (TryToRemove puts it in the scene) and dropped the reference
                    if (child.HasBeenDestroyed || child.InInventory) return;
                    if (!ShortcutOn("alienufoonce")) { c[kAuoBroomWould]++; return; }
                    child.Destroy();
                    c[kAuoBroom]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAuoErrors]++; }
            }
            public void GrantOrig(bool bForce) { } // the original
        }
    }
}

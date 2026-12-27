using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // seedidrestack (tuning kSeedIdRestack, ON by default: an EA bug fix; docs/2174).
    //
    // [verified, decompiled Sims3StoreObjects GardenStation+IdentifySeeds.DoIdentifySeeds] Identify Seeds sets
    // PlayerKnowledgeOfPlantableType = Exposed on every seed in the Sim's inventory and leaves each one in the stack it is in.
    // [verified, PlantHelper.ShouldStack / Ingredient.StacksWith] concealed seeds stack by rarity only; exposed ones stack only
    // with the same IngredientKey. So a stack of unknown seeds of different plants becomes one stack of exposed seeds that no
    // longer "stack with" its top item.
    // [verified, Inventory.FindItem / FindItemStack] both look only inside stacks whose top item stacks with the object, so
    // every seed whose plant differs from the top seed's can no longer be found by object: TryToRemove, SetInUse / SetNotInUse,
    // GetStackNumber and Contains all miss it. DoPlant.UnreservePlantablePlantingSucceeded ignores TryToRemove's result, so
    // planting such a seed makes the plant and keeps the seed (it can be planted again).
    // EA's only other in-place stack key change (Rock analyze) calls Inventory.StackStateChanged; Identify Seeds does not.
    // StackStateChanged itself cannot repair this state: it starts with FindItem, which returns null for exactly these items.
    //
    // Fix: after EA's DoIdentifySeeds, each stack of the actor's inventory that holds a seed its top item no longer stacks
    // with is taken apart with EA's Inventory.TryToRemoveStack (a walk over the stack's own list, no key lookup) and every item
    // is added again with EA's TryToAddTemporary (the add without the NPC purge), which files it under its new key. A stack
    // with an item in use is left alone (EA's TryToRemoveStack refuses it). Nothing else changes: stacks that still hold
    // together are not touched, and the hook goes in only when the switch is on at load.
    // Scope: all Sims (the interaction's own actor); an inventory repair, no teleport, fake or save-format change.
    //
    // Counters: [28784] would (mixed seed stacks left as EA left them, runtime switch off), [28785] stacks restacked,
    // [28786] items added again, [28787] errors, [28788] stacks left alone because an item is in use. Check: SeedIdRestackChecks.cs.
    public static partial class Fixes
    {
        const int kSirWould = 28784, kSirStacks = 28785, kSirItems = 28786, kSirErrors = 28787, kSirInUse = 28788;

        static readonly Type sSirIdentify = typeof(GardenStation).GetNestedType("IdentifySeeds", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplySeedIdRestack()
        {
            if (!ShortcutOn("seedidrestack")) return;
            if (sSirIdentify == null) { AppliedLog().Add("seedidrestack: not found: GardenStation.IdentifySeeds"); return; }
            Patch(sSirIdentify, "DoIdentifySeeds", Type.EmptyTypes, typeof(SirHook), "DoIdentifySeedsHook", "DoIdentifySeedsOrig");
        }

        // Pure (also used by the check). 0 = leave (the stack holds together), 1 = would (switch off), 2 = left alone, an item
        // is in use, 3 = restack.
        internal static int SirPlan(bool mixed, bool inUse, bool on)
        {
            if (!mixed) return 0;
            if (!on) return 1;
            return inUse ? 2 : 3;
        }

        // A stack that holds a seed its top item no longer stacks with (EA's Inventory.CanStack test for a Sim's inventory).
        internal static bool SirMixed(InventoryStack s)
        {
            if (s == null || s.List == null || s.List.Count < 2) return false;
            InventoryItem top = s.List[0];
            if (top == null || top.Object == null) return false;
            for (int i = 1; i < s.List.Count; i++)
            {
                InventoryItem it = s.List[i];
                if (it == null || it.Object == null || it.Object == top.Object) continue;
                if (PlantHelper.IsSeed(it.Object) && !top.Object.StacksWith(it.Object)) return true;
            }
            return false;
        }

        static bool SirInUse(InventoryStack s)
        {
            if (s.InUse) return true;
            foreach (InventoryItem it in s.List) if (it != null && it.InUse) return true;
            return false;
        }

        // Restacks every mixed seed stack of inv (switch on) or counts it (off). Returns the number of mixed stacks seen.
        internal static int SirRestack(Inventory inv, bool on)
        {
            int[] c = PatchCounters();
            if (inv == null || inv.InventoryItems == null) return 0;
            List<uint> keys = null;
            foreach (KeyValuePair<uint, InventoryStack> e in inv.InventoryItems)
                if (SirMixed(e.Value)) { if (keys == null) keys = new List<uint>(); keys.Add(e.Key); }
            if (keys == null) return 0;
            foreach (uint key in keys)
            {
                InventoryStack s;
                if (!inv.InventoryItems.TryGetValue(key, out s) || !SirMixed(s)) continue;  // an earlier re-add changed it
                int plan = SirPlan(true, SirInUse(s), on);
                if (plan == 1) { c[kSirWould]++; continue; }
                if (plan == 2) { c[kSirInUse]++; continue; }
                List<IGameObject> objs = new List<IGameObject>(s.List.Count);
                foreach (InventoryItem it in s.List) if (it != null && it.Object != null) objs.Add(it.Object);
                if (!inv.TryToRemoveStack(key)) { c[kSirErrors]++; continue; }
                foreach (IGameObject o in objs)
                {
                    if (o.HasBeenDestroyed) continue;
                    if (inv.TryToAddTemporary(o)) c[kSirItems]++;
                    else { c[kSirErrors]++; inv.ForceAdd(o); }  // never leave it in no inventory: EA's add-or-place-near-the-owner
                }
                c[kSirStacks]++;
            }
            return keys.Count;
        }

        public class SirHook
        {
            public void DoIdentifySeedsHook()
            {
                DoIdentifySeedsOrig();
                try
                {
                    Sim a = ((InteractionInstance<Sim, GardenStation>)(object)this).Actor;  // the field DoIdentifySeeds itself reads
                    if (a != null && a.Inventory != null) SirRestack(a.Inventory, ShortcutOn("seedidrestack"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSirErrors]++; }
            }
            public void DoIdentifySeedsOrig() { }  // the original
        }
    }
}

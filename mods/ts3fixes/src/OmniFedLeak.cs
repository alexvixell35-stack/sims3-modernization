using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // omnifedleak (tuning kOmniFedLeak, ON by default: it only finishes EA's own cleanup of an item the plant has taken;
    // docs/2115).
    //
    // [verified, decompiled OmniPlant / HarvestPlant / Plant] An Omni Plant keeps the item it was fed in OmniPlant.FedObject:
    // DoFeed.Run takes the item out of the Sim's inventory, sets it as FedObject and removes it from the world. Only
    // PostHarvest destroys it.
    //  (a) Re-Feed: Feed is offered on a living Mature plant whether or not it is already fed (its name turns to "ReFeed").
    //      DoFeed.Run then overwrites FedObject; the first item is neither destroyed nor given back. It stays out of the
    //      world, in no inventory, saved with the game, and the player has lost it.
    //  (b) Plant removed: OmniPlant has no Dispose of its own; HarvestPlant.Dispose and Plant.Dispose destroy the soil and
    //      the seed but not FedObject. A fed plant that dies and is disposed of, is sold, deleted or bulldozed leaves its
    //      fed item behind the same way.
    // Fix: (a) after DoFeed.Run, a FedObject this run replaced goes back to the Sim's inventory with EA's
    // Inventory.TryToAdd, and is destroyed only when the inventory refuses it; the new item is never touched. (b) before
    // HarvestPlant.Dispose on an OmniPlant, a FedObject that is out of the world and in no inventory is destroyed, as
    // EA's PostHarvest does. Nothing is blocked or redirected: the feed the player ordered runs exactly as EA wrote it.
    // Not built: "a fed toy destroyed by the load pass still counts as fed". EA keeps the fed item at the plant's position
    // (DoFeed.Run and InternalOnSetRoomAndLevel), so LotManager's out-of-world position test for
    // IDeletedIfOutOfWorldOnLoad is not shown to hit it; not confirmed from code, left alone.
    // The hooks go in only when the switch is on at load. All Sims and lots, household included: an item cleanup is not a
    // teleport, a fake or a route change.
    //
    // Counters: [27412] would (a leak seen with the runtime switch off, either site), [27413] re-feed: old item given back
    // or destroyed, [27414] plant disposed: fed item destroyed, [27415] errors. Check: OmniFedLeakChecks.cs.
    public static partial class Fixes
    {
        const int kOflWould = 27412, kOflRefeed = 27413, kOflDispose = 27414, kOflErrors = 27415;

        static void ApplyOmniFedLeak()
        {
            if (!ShortcutOn("omnifedleak")) return;
            if (typeof(OmniPlant).GetNestedType("DoFeed", BindingFlags.Public | BindingFlags.NonPublic) == null) { AppliedLog().Add("omnifedleak: OmniPlant+DoFeed not found, not patched"); return; }
            Patch(typeof(OmniPlant).GetNestedType("DoFeed", BindingFlags.Public | BindingFlags.NonPublic), "Run", typeof(OflFeedHook), "RunHook", "RunOrig");
            Patch(typeof(HarvestPlant), "Dispose", typeof(OflDisposeHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check). An item the plant held that is now nobody's: it exists, is not in the world and
        // not in an inventory.
        internal static bool OflOrphan(bool exists, bool destroyed, bool inWorld, bool inInventory)
        {
            return exists && !destroyed && !inWorld && !inInventory;
        }

        // Pure: what to do with the item a feed replaced. 0 nothing, 1 would (switch off), 2 give back or destroy.
        internal static int OflRefeedAction(bool on, bool replaced, bool oldOrphan)
        {
            if (!replaced || !oldOrphan) return 0;
            return on ? 2 : 1;
        }

        // Pure: what to do with the fed item of a plant being disposed of. 0 nothing, 1 would (switch off), 2 destroy.
        internal static int OflDisposeAction(bool on, bool isOmni, bool fedOrphan)
        {
            if (!isOmni || !fedOrphan) return 0;
            return on ? 2 : 1;
        }

        static bool OflIsOrphan(IGameObject o)
        {
            GameObject g = o as GameObject;
            return g != null && OflOrphan(true, g.HasBeenDestroyed, g.InWorld, g.InInventory);
        }

        static void OflAfterFeed(Sim actor, OmniPlant plant, IOmniPlantFeedable old)
        {
            if (plant == null || old == null) return;
            int act = OflRefeedAction(ShortcutOn("omnifedleak"), !object.ReferenceEquals(plant.FedObject, old), OflIsOrphan(old));
            if (act == 0) return;
            int[] c = PatchCounters();
            if (act == 1) { c[kOflWould]++; return; }
            bool back = false;
            try { back = actor != null && !actor.HasBeenDestroyed && actor.Inventory != null && actor.Inventory.TryToAdd(old); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOflErrors]++; }
            if (!back && !old.HasBeenDestroyed) old.Destroy();
            c[kOflRefeed]++;
        }

        static void OflBeforeDispose(OmniPlant plant)
        {
            if (plant == null) return;
            IOmniPlantFeedable fed = plant.FedObject;
            int act = OflDisposeAction(ShortcutOn("omnifedleak"), true, OflIsOrphan(fed));
            if (act == 0) return;
            int[] c = PatchCounters();
            if (act == 1) { c[kOflWould]++; return; }
            plant.FedObject = null;
            fed.Destroy();
            c[kOflDispose]++;
        }

        public class OflFeedHook
        {
            public bool RunHook()
            {
                Interaction<Sim, OmniPlant> ia = (object)this as Interaction<Sim, OmniPlant>;
                OmniPlant plant = null;
                IOmniPlantFeedable old = null;
                Sim actor = null;
                try { if (ia != null) { plant = ia.Target; actor = ia.Actor; if (plant != null) old = plant.FedObject; } }
                catch (Exception) { PatchCounters()[kOflErrors]++; }
                try { return RunOrig(); }
                finally
                {
                    // Also after a reset mid-animation: EA has replaced FedObject by then, and nothing here yields.
                    if (old != null)
                    {
                        try { OflAfterFeed(actor, plant, old); }
                        catch (Exception) { PatchCounters()[kOflErrors]++; }
                    }
                }
            }
            public bool RunOrig() { return false; } // receives OmniPlant+DoFeed.Run's original body
        }

        public class OflDisposeHook
        {
            public void DisposeHook()
            {
                try { OflBeforeDispose((object)this as OmniPlant); }
                catch (Exception) { PatchCounters()[kOflErrors]++; }
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives HarvestPlant.Dispose's original body
        }
    }
}

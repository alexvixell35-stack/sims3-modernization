using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // guestfoodleak (tuning kGuestFoodLeak, off by default; docs/2543). An object leak EA's own fail path never reaches.
    //
    // [verified, decompiled HouseParty.PushComeToParty, TakeFoodToLot] A party guest who brings food gets the group meal made
    // at push time (Recipe.CreateRandomFood: a finished food out of the world) and stored in a TakeFoodToLot.Definition.
    // TakeFoodToLot.Run is the only place that disposes of it: it puts it down on the party lot, or ends with
    // DestroyObject(foodContainer). The interaction has no Cleanup of its own. When the trip is removed before Run ends with
    // the food - cancelled in the queue (AllHostsHaveLeft's go-home push, the player, a Test failure, a re-push after a route
    // failure) or a Sim reset - InteractionQueue removes the instance and calls Cleanup only, so the meal stays out of the
    // world with nothing pointing at it, for good.
    // Fix: after InteractionInstance.Cleanup (the cleanupvfx swap, shared, no second one) of a TakeFoodToLot, destroy its
    // FoodToBring with EA's own DestroyObject - the end Run gives food it did not deliver - when the food still exists, is
    // not placed in the world (GflPlaced: InWorld alone is true for it, only its position says Vector3.OutOfWorld), not in an inventory and not parented (carried), and no other queued interaction of the Sim uses the
    // same definition. Delivered or dropped food is in the world and is never touched. A suspended interaction gets no
    // Cleanup (EA), so a trip that can resume keeps its food. Every Sim; nothing is moved or skipped.
    // Counters: [13425] undelivered food destroyed, [13426] kept (definition still queued), [13427] errors, [14180] would
    // destroy (switch off at run time, hook in from load: the same read-only detection, EA's end kept).
    // Check: Fixes.GuestFoodLeakCheck run|result (GuestFoodLeakChecks.cs).
    public static partial class Fixes
    {
        const int kGflDestroyed = 13425, kGflKept = 13426, kGflErrors = 13427, kGflWould = 14180;
        static bool sGflOn;

        static void ApplyGuestFoodLeak()
        {
            sGflOn = ShortcutOn("guestfoodleak");
            if (sGflOn && !sSwapsByHook.ContainsKey(typeof(B12CvHook))) AppliedLog().Add("guestfoodleak: the InteractionInstance.Cleanup swap (cleanupvfx) is not in, so this fix does nothing");
        }

        // Pure (also used by the check): is the object somewhere in the world? [verified, decompiled GameObject.mFlags] InWorld is
        // set on every new object and only RemoveFromWorld clears it, so a meal made at Vector3.OutOfWorld still says InWorld;
        // EA asks both (Bill, Cabinetry: InWorld && Position == Vector3.OutOfWorld).
        internal static bool GflPlaced(bool inWorldFlag, Vector3 p)
        {
            return inWorldFlag && (Math.Abs(p.x - Vector3.OutOfWorld.x) > 1f || Math.Abs(p.z - Vector3.OutOfWorld.z) > 1f);
        }

        // Pure (also used by the check): does an ended TakeFoodToLot leave its food orphaned?
        internal static bool GflOrphan(bool exists, bool placed, bool inInventory, bool parented, bool definitionQueued)
        {
            return exists && !placed && !inInventory && !parented && !definitionQueued;
        }

        static void GflOnCleanup(InteractionInstance ii, bool on)
        {
            TakeFoodToLot t = ii as TakeFoodToLot;
            if (t == null) return;
            int[] c = PatchCounters();
            try
            {
                TakeFoodToLot.Definition d = t.InteractionDefinition as TakeFoodToLot.Definition;
                GameObject food = d == null ? null : d.FoodToBring as GameObject;
                if (food == null || food.HasBeenDestroyed) return;
                bool queued = false;
                if (t.InstanceActor != null && t.InstanceActor.InteractionQueue != null)
                    foreach (InteractionInstance o in t.InstanceActor.InteractionQueue.InteractionList)
                        if (o != null && o != ii && o.InteractionDefinition == d) { queued = true; break; }
                if (!GflOrphan(true, GflPlaced(food.InWorld, food.Position), food.InInventory, food.Parent != null, queued))
                {
                    if (queued) c[kGflKept]++;
                    return;
                }
                if (!on) { c[kGflWould]++; return; }  // off at run time: EA's end, the food stays out of the world
                ii.DestroyObject(food);
                c[kGflDestroyed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGflErrors]++; }
        }
    }
}

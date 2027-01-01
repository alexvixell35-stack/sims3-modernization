using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A scan, a bed and a ride that end wrongly (docs/12732). Three switches, all ON by default (EA bugs). No tuning change, nothing new in a save.
    // [verified, decompiled] each.
    //
    //   scandone    Into the Future: RobotScan.Run cancels the order "Be Scanned" of the other Sim when it fails, but not when it played to its end.
    //               The two orders are not linked, so that Sim waits in DoLoop(Default) for nothing.
    //   petnewbed   Pets: PetManager.FavoriteSleepingSpotPosition is used whenever the animal is at home; nothing asks whether the spot is there too.
    //   freerein    Pets: a horse's idea that returns false after StartMountedSync is still linked to the rider's Give Free Rein, and
    //               InteractionQueue.CleanupInteraction cancels the linked order with CanceledByScript. After a good idea it says Finished, and free rein goes on.
    public static partial class Fixes
    {
        const int kRtks = 124160;  // Sims left waiting after a scan (off) / set free (on) / errors
        const int kRtkb = 124170;  // lie-downs with a far spot still stored, EA uses it in 40 % of them (off) / spots forgotten (on) / errors
        const int kRtkr = 124180;  // free rein ended by a failed idea (off) / kept (on) / errors

        static readonly FieldInfo sRtksJig = typeof(Sim.RobotScan).GetField("mJig", kInstAll);
        static readonly Type[] kRtkClean = new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) };

        static void ApplyRestSpots()
        {
            if (sRtksJig == null) AppliedLog().Add("scandone: not found: RobotScan.mJig");
            else Patch(typeof(Sim.RobotScan), "Cleanup", Type.EmptyTypes, typeof(RtksHook), "CleanHook", "CleanOrig");

            Patch(typeof(Sim.HorseNap), "Run", Type.EmptyTypes, typeof(RtkbNapHook), "RunHook", "RunOrig");
            Patch(typeof(PetSurfacePosture.LayDownHere), "CreateAndRouteToJig", new Type[] { typeof(Vector3) }, typeof(RtkbLieHook), "JigHook", "JigOrig");

            Patch(typeof(InteractionQueue), "CleanupInteraction", kRtkClean, typeof(RtkrQueueHook), "CleanHook", "CleanOrig");
        }

        static void RtkError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- scandone ----------------------------------------------------------------------------------------------------

        // The order of the scanned Sim that belongs to this scan: both hold the same jig.
        static InteractionInstance RtksOrder(Sim target, object jig)
        {
            if (jig == null || target == null || target.HasBeenDestroyed || target.InteractionQueue == null) return null;
            foreach (InteractionInstance i in target.InteractionQueue.InteractionList)
            {
                Sim.BeRobotScanned b = i as Sim.BeRobotScanned;
                if (b != null && b.Jig == jig) return b;
            }
            return null;
        }

        public class RtksHook
        {
            // The queue calls Cleanup after every end of the scan, a reset of the Plumbot too. Where EA has ended the other order already, it has an exit reason.
            public void CleanHook()
            {
                try
                {
                    Sim.RobotScan scan = (Sim.RobotScan)(object)this;
                    Sim target = scan.Target;
                    InteractionInstance order = RtksOrder(target, sRtksJig.GetValue(scan));
                    if (order != null && !(target.InteractionQueue.GetHeadInteraction() == order && target.HasExitReason(ExitReason.Default)))
                    {
                        if (!ShortcutOn("scandone")) PatchCounters()[kRtks]++;
                        else
                        {
                            target.InteractionQueue.RemoveInteractionByRef(order);  // as EA's two failure ways do
                            PatchCounters()[kRtks + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RtkError("scandone", kRtks, e); }
                CleanOrig();
            }
            public void CleanOrig() { }
        }

        // ---- petnewbed ---------------------------------------------------------------------------------------------------

        // Pure: the spot is somewhere else. When the lot question does not even find the animal at home, it says nothing about the spot.
        internal static bool RtkbAway(bool spotHome, bool petHome) { return !spotHome && petHome; }

        // Right before EA reads the spot. A move, another family and a houseboat that sailed all look the same here.
        static void RtkbForget(Sim pet)
        {
            try
            {
                if (pet == null || pet.SimDescription == null || pet.SimDescription.PetManager == null) return;
                PetManager pm = pet.SimDescription.PetManager;
                Lot home = pet.LotHome;
                if (pm.FavoriteSleepingSpotPosition == Vector3.Invalid || home == null || pet.LotCurrent != home) return;  // EA uses it at home only
                if (!RtkbAway(LotManager.GetLotAtPoint(pm.FavoriteSleepingSpotPosition) == home, LotManager.GetLotAtPoint(pet.Position) == home)) return;
                if (!ShortcutOn("petnewbed")) { PatchCounters()[kRtkb]++; return; }
                pm.FavoriteSleepingSpotPosition = Vector3.Invalid;
                PatchCounters()[kRtkb + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RtkError("petnewbed", kRtkb, e); }
        }

        // EA reads the spot for a nap outside a stall and off the hitching post, and for a lie-down of the animal's own free will. No locals in the hooks: they wait.
        static void RtkbNap(InteractionInstance i)
        {
            Sim horse = i.InstanceActor;
            if (horse != null && !(horse.Posture is IInBoxStallPosture) && !(horse.Posture is TiedToPost)) RtkbForget(horse);
        }

        static void RtkbLie(InteractionInstance i) { if (i.Autonomous) RtkbForget(i.InstanceActor); }

        public class RtkbNapHook
        {
            public bool RunHook()
            {
                RtkbNap((InteractionInstance)(object)this);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class RtkbLieHook
        {
            public PetSurfacePosture.PetSurfaceFloorJig JigHook(Vector3 layDownPosition)
            {
                if (layDownPosition == Vector3.Invalid) RtkbLie((InteractionInstance)(object)this);
                return JigOrig(layDownPosition);
            }
            public PetSurfacePosture.PetSurfaceFloorJig JigOrig(Vector3 layDownPosition) { return null; }
        }

        // ---- freerein ----------------------------------------------------------------------------------------------------

        // Pure: the horse's own order failed by itself, and nothing else ends the ride.
        internal static bool RtkrFailed(bool succeeded, bool stopNow, bool horseCancelled, bool riderCancelled, bool mounted)
        {
            return !succeeded && !stopNow && !horseCancelled && !riderCancelled && mounted;
        }

        static bool RtkrMounted(Sim rider, Sim horse)
        {
            RidingPosture p = rider.Posture as RidingPosture;
            return p != null && p.Container == horse && !p.HasBeenCanceled;
        }

        // Before EA cleans up a horse's order that is linked to free rein. Returns the rider when the sync is over in a good way.
        static Sim RtkrBefore(InteractionInstance idea, bool stopNow, bool succeeded)
        {
            Sim.GiveFreeRein rein = idea.LinkedInteractionInstance as Sim.GiveFreeRein;
            if (rein == null) return null;
            Sim rider = rein.InstanceActor, horse = idea.InstanceActor;
            if (rider == null || horse == null || rider == horse || rider.HasBeenDestroyed || horse.HasBeenDestroyed) return null;
            if (succeeded) return ShortcutOn("freerein") ? rider : null;
            if (!RtkrFailed(succeeded, stopNow, horse.HasExitReason(ExitReason.Canceled), rein.Cancelled || rider.HasExitReason(ExitReason.Canceled), RtkrMounted(rider, horse))) return null;
            if (!ShortcutOn("freerein")) { PatchCounters()[kRtkr]++; return null; }
            // As after a good idea: the link is cut and the rider's loop hears Finished, not CanceledByScript. When he has not joined yet, cutting the link is enough: he goes on.
            bool inLoop = rider.SynchronizationLevel == Sim.SyncLevel.Started && rider.SynchronizationTarget == horse;
            idea.LinkedInteractionInstance = null;
            if (inLoop) rider.AddExitReason(ExitReason.Finished);
            PatchCounters()[kRtkr + 1]++;
            return rider;
        }

        public class RtkrQueueHook
        {
            public void CleanHook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                Sim rider = null;
                try { if (i != null && i.LinkedInteractionInstance is Sim.GiveFreeRein) rider = RtkrBefore(i, stopImmediately, succeeded); }
                catch (ResetException) { throw; }
                catch (Exception e) { RtkError("freerein", kRtkr, e); }
                CleanOrig(i, stopImmediately, succeeded);
                // EA cuts the link first, so the rider's WaitForSyncComplete leaves its level at Started. RtkrBefore would read that, at the next idea, as
                // "the rider is in the loop" and tell Finished to a rider who is not: free rein would end. The next idea does not wait for it, in EA's code neither.
                if (rider != null) rider.SynchronizationLevel = Sim.SyncLevel.Completed;
            }
            public void CleanOrig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }
    }
}

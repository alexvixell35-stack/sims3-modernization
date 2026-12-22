using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boatdriverhandoff (tuning kBoatDriverHandoff, ON by default, improvement under the water / boats rule of 12-22; docs/2644).
    // A boat driver who swam ashore hands the helm to a passenger instead of dumping every passenger into the sea.
    //
    // [verified, decompiled SwimmingInPool.OnExitPosture, Boat.BoardBoat.Run, Boat.WaterskiDriverSki.Run, Boat.BecomeDriver]
    // When a Sim leaves the ocean swim posture while it is still its boat's "driver in the water" (it jumped off its own
    // multi-seat boat and swam to shore), OnExitPosture pushes EA's Get Out Into Water on every passenger (CriticalNPCBehavior,
    // not cancellable by the player), waits up to kWaitTimeForBoatDriverToWaitForBoatOnOceanExit x 30 ticks for the boat to
    // empty, then parks the boat at the driver's home lot; passengers that could not get out stay in a driverless boat whose
    // water claims EA clears. EA only wants the boat not to be orphaned. Its own take-over-as-driver path (BoardBoat with
    // IsTakeOverAsDriver, for a Sim of the boat's home lot) and the waterski handover (WaterskiDriverSki: end the passenger's
    // interaction, then BecomeDriver) show the other way: a passenger takes the helm.
    // Fix: before EA's OnExitPosture runs, for that exact case (ocean, the Sim's reserved boat is a multi-seat boat with no
    // driver, the boat's driver-in-the-water is this Sim, the Sim is not re-boarding it) pick the first able passenger: human,
    // teen or older (EA's ValidAgeToUse for these boats), seated in this boat, of the boat's home lot (BoardBoat's own rule),
    // not leaving the boat already, and with no player-ordered (non-autonomous) interaction queued. End its current
    // interaction (EA's CancelAndWaitForInteractionToFinish shape, at most 31 waits), call EA's BecomeDriver for it, and when it
    // is the driver clear the swimmer's claim the way BoardBoat's take-over does (DriverInTheWaterSimId 0, the swimmer's
    // reserved boat null). EA's OnExitPosture then finds no reserved boat and leaves the boat where it is, with its driver.
    // A driver who starts a dive or windsurfing leaves the same posture (ScubaDive.Run sets Posture = null, WindSurfboard's PutInDriver
    // seats him on the board) but comes back up next to his boat: he keeps the helm's claim and nothing is handed over (counted in
    // [29156]). What EA then does with the passengers is diveboatwait's business (docs/11100, own branch): there the boat waits.
    // No able passenger, a passenger with a player order only, a failed handover, or no yielding context: EA's code runs
    // unchanged. No tuning, no route, no walk teleport (BecomeDriver's seat change is EA's own fade-out / fade-in swap).
    // Applies to all Sims: a household passenger gets the helm instead of a forced swim (EA's own seat change, no fake, no
    // save change). The hook goes in only when the switch is on at load; flipped off at runtime it counts "would" (an able
    // passenger was there) and runs EA's code.
    //
    // Counters: [29150] fixed: a passenger took the helm, the boat stays; [29151] EA's path, no able passenger aboard;
    // [29152] would (runtime switch off, an able passenger was aboard); [29153] errors (EA's code ran);
    // [29154] handover tried but failed (passenger still busy or not seated afterwards; EA's code ran);
    // [29155] passengers passed over for a player-ordered interaction; [29156] the driver only dives or windsurfs, no handover.
    // 29157-29159 spare. Check: BoatDriverHandoffChecks.cs.
    public static partial class Fixes
    {
        const int kBdhFixed = 29150, kBdhNone = 29151, kBdhWould = 29152, kBdhErrors = 29153, kBdhFailed = 29154, kBdhOrders = 29155, kBdhBack = 29156;
        static FieldInfo sBdhSim;

        static void ApplyBoatDriverHandoff()
        {
            if (!ShortcutOn("boatdriverhandoff")) return;
            sBdhSim = typeof(SwimmingInPool).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sBdhSim == null) return;
            Patch(typeof(SwimmingInPool), "OnExitPosture", Type.EmptyTypes, typeof(BdhHook), "OnExitPostureHook", "OnExitPostureOrig");
        }

        // Pure (also used by the check): can this passenger take the helm? playerOrder = a non-autonomous interaction queued.
        internal static bool BdhAble(bool human, bool teenOrAbove, bool seatedHere, bool homeLot, bool leaving, bool playerOrder)
        {
            return human && teenOrAbove && seatedHere && homeLot && !leaving && !playerOrder;
        }

        // Pure: does EA's ocean-exit branch run its "passengers into the water" part for this boat?
        internal static bool BdhCase(bool ocean, bool multiSeat, bool driverNull, bool claimIsMe, bool reboarding, int passengers)
        {
            return ocean && multiSeat && driverNull && claimIsMe && !reboarding && passengers > 0;
        }

        // Does this action bring the swimmer back up to his boat? A dive and windsurfing do; the boat is not his to give away then.
        static bool BdhComesBack(InteractionInstance i) { return i is ScubaDive || i is WindSurfboard.GoWindsurfing; }

        static bool BdhHasPlayerOrder(Sim p)
        {
            foreach (InteractionInstance i in p.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous) return true;
            return false;
        }

        // EA's CancelAndWaitForInteractionToFinish shape: an exit reason, then up to 31 waits of 30 ticks.
        static bool BdhEndCurrent(Sim p)
        {
            if (p.CurrentInteraction == null) return true;
            p.AddExitReason(ExitReason.CanceledByScript);
            for (int n = 0; p.CurrentInteraction != null; n++)
            {
                if (n > 30) return false;
                Simulator.Sleep(30u);
            }
            return true;
        }

        static void BdhBefore(SwimmingInPool sip, int[] c)
        {
            if (!(sip.Container is Ocean)) return;
            Sim s = sBdhSim.GetValue(sip) as Sim;
            if (s == null || s.SimDescription == null) return;
            BoatOwnable boat = s.GetReservedBoat() as BoatOwnable;
            if (boat == null || boat.HasBeenDestroyed) return;
            Boat.BoardBoat bb = s.CurrentInteraction as Boat.BoardBoat;
            Sim[] ps = boat.Passengers;
            if (!BdhCase(true, boat is BoatMultipleOccupancy, boat.Driver == null, boat.DriverInTheWaterSimId == s.SimDescription.SimDescriptionId,
                bb != null && bb.Target == boat, ps == null ? 0 : ps.Length)) return;
            if (BdhComesBack(s.CurrentInteraction)) { c[kBdhBack]++; return; }
            Sim pick = null;
            foreach (Sim p in ps)
            {
                if (p == null || p.HasBeenDestroyed || p.SimDescription == null) continue;
                SittingInBoat sib = p.Posture as SittingInBoat;
                bool order = BdhHasPlayerOrder(p);
                if (order) c[kBdhOrders]++;
                if (BdhAble(p.SimDescription.IsHuman, p.SimDescription.TeenOrAbove, sib != null && sib.Container == boat,
                    p.LotHome != null && p.LotHome == boat.GetOwnerLot(), p.CurrentInteraction is Boat.GetOutOfBoat, order)) { pick = p; break; }
            }
            if (pick == null) { c[kBdhNone]++; return; }
            if (!ShortcutOn("boatdriverhandoff")) { c[kBdhWould]++; return; }  // switch flipped off after load: EA's code runs
            if (!Simulator.CheckYieldingContext(false) || !BdhEndCurrent(pick)) { c[kBdhFailed]++; return; }
            SittingInBoat now = pick.Posture as SittingInBoat;
            if (now == null || now.Container != boat || boat.Driver != null) { c[kBdhFailed]++; return; }
            boat.BecomeDriver(pick);  // EA's seat swap (yields)
            if (boat.Driver != pick) { c[kBdhFailed]++; return; }
            boat.DriverInTheWaterSimId = 0uL;  // BoardBoat's take-over bookkeeping: the swimmer gives the boat up
            s.SetReservedBoat(null);
            c[kBdhFixed]++;
        }

        public class BdhHook
        {
            public void OnExitPostureHook()
            {
                int[] c = PatchCounters();
                try { BdhBefore((SwimmingInPool)(object)this, c); }
                catch (ResetException) { throw; }  // BecomeDriver and the waits yield: a task reset passes through
                catch (Exception) { c[kBdhErrors]++; }
                OnExitPostureOrig();
            }
            public void OnExitPostureOrig() { } // receives SwimmingInPool.OnExitPosture's original header
        }
    }
}

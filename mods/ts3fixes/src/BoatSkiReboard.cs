using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boatskireboard (tuning kBoatSkiReboard, ON by default, EA bug fix; docs/2643). A failed re-board after waterskiing
    // no longer strips the boat's driver.
    //
    // [verified, decompiled Boat.BoardBoat.Run, Boat.BecomeDriver, Boat.WaterskiSki.Run, BoatMultipleOccupancy.ReleaseSimRef]
    // WaterskiSki.Run ends by pushing a BoardBoat (RequiredNPCBehavior, not cancellable) whose ShouldReplaceDriverAfterBoarding
    // is set when the skier started from the water (the driver who handed the helm over in WaterskiDriverSki). BoardBoat.Run
    // calls BecomeDriver(Actor) after RouteToAndGetIn whether that worked or not. BecomeDriver first cancels the current
    // driver's interaction, fades it out, stops its animation, releases it (Driver = null) and detaches it from the seat; only
    // then does it check that the new driver sits in the boat, and returns when it does not. The re-seat block at its end is
    // skipped by that return, and its finally only fades the NEW driver in. So when the skier could not get back aboard
    // (route failure, boat moved, a cancel), the stand-in driver stays invisible, detached, in a SittingInBoat posture of a
    // boat that no longer lists it, and the boat has no driver; only a reset repairs it.
    // A second shape of the same call: when the skier got in as the driver itself (nobody was at the helm), BecomeDriver gets
    // the current driver as the new one; it then waits for the caller's own interaction to end (it cannot) and gives up, or,
    // with no current interaction, seats the Sim as driver and again as a passenger.
    // Fix: before EA's BecomeDriver runs, check what it checks too late. A new driver that is null, or does not sit in THIS
    // boat while the boat has a driver: nothing happens (the driver keeps the helm). A new driver that already is the driver:
    // nothing happens. Every other call (the valid swap in BoardBoat, WaterskiDriverSki's handover to a seated passenger, a
    // call with no driver aboard) runs EA's code unchanged. No route, no teleport, no player order touched; applies to all
    // Sims (a state repair of EA's own path). The hook goes in only when the switch is on at load; flipped off at runtime it
    // counts "would" and runs EA's code.
    //
    // Counters: [29140] fixed: swap skipped, the new driver was not seated in this boat (driver kept); [29141] fixed: swap
    // skipped, the new driver already was the driver; [29142] would (bug state seen, runtime switch off, EA's code ran);
    // [29143] errors (EA's code ran). 29144-29149 spare. Check: BoatSkiReboardChecks.cs.
    public static partial class Fixes
    {
        const int kBsrFixed = 29140, kBsrFixedSelf = 29141, kBsrWould = 29142, kBsrErrors = 29143;

        static void ApplyBoatSkiReboard()
        {
            if (!ShortcutOn("boatskireboard")) return;
            Patch(typeof(Boat), "BecomeDriver", new Type[] { typeof(Sim) }, typeof(BsrHook), "BecomeDriverHook", "BecomeDriverOrig");
        }

        // Pure (also used by the check): 0 = EA's swap runs; 1 = skip, the new driver is missing or not seated in this boat
        // while the boat has a driver (EA would strip that driver); 2 = skip, the new driver already is the driver.
        // No driver aboard and a new driver not seated: EA's code only fades that Sim in, so it runs unchanged.
        internal static int BsrCase(bool newNull, bool seatedHere, bool isDriver, bool hasDriver)
        {
            if (newNull) return 1;
            if (!seatedHere) return hasDriver ? 1 : 0;
            return isDriver ? 2 : 0;
        }

        internal static int BsrCaseOf(Boat b, Sim newDriver)
        {
            if (newDriver == null) return BsrCase(true, false, false, b.Driver != null);
            SittingInBoat sib = newDriver.Posture as SittingInBoat;
            return BsrCase(false, sib != null && sib.Container == b, b.Driver == newDriver, b.Driver != null);
        }

        public class BsrHook
        {
            public void BecomeDriverHook(Sim newDriver)
            {
                int k = 0;
                int[] c = PatchCounters();
                try { k = BsrCaseOf((Boat)(object)this, newDriver); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBsrErrors]++; k = 0; }
                if (k != 0)
                {
                    if (!ShortcutOn("boatskireboard")) c[kBsrWould]++;  // switch flipped off after load: EA's code runs
                    else { c[k == 1 ? kBsrFixed : kBsrFixedSelf]++; return; }
                }
                BecomeDriverOrig(newDriver);  // yields (fades, idle waits): a task reset passes through
            }
            public void BecomeDriverOrig(Sim newDriver) { } // receives Boat.BecomeDriver's original header
        }
    }
}

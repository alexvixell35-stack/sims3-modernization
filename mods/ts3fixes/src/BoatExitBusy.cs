using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boatexitbusy (local 2026-12-03, tuning kBoatExitBusy, default off).
    // [verified, decompiled, and the script error of an Isla Paradiso natural run 2026-12-01] At the end of a boat trip
    // with passengers, BoatMultipleOccupancy.OnRouteFinished calls Boat.GetOut(Sim[]) on the route leader's task. For each
    // Sim, Boat.GetOutOntoLand plays the exit clip with
    // SittingInBoat.CurrentStateMachine.RequestState(yield: true, "x", "ExitSim"). When HandleEventsAsynchronously is false
    // on that machine, StateMachineClient.RequestState marks it aborted and throws SacsErrorException("") from the leader's
    // task. The leader's trip interaction ends in the error path, the Sims after this one in the loop are not taken out,
    // and the request in flight on the machine is aborted too. In the error's stack the frame in
    // GetOut(Sim[], bool, bool, bool) is the loop's call for a Sim that is not the task's own, and the Sim argument is not
    // the task's Sim: the leader was taking a passenger out.
    // [inferred] The machine is busy: the passenger's own task is inside a yielding request on it (SittingInBoat.Idle calls
    // GetSimIntoIdleForSpecificBoat with yield true). A disposed machine fails the same way, but SittingInBoat.OnReset sets
    // the field to null after Dispose, so that case should be rare. Counters [108000] and [108001] tell the two apart.
    // Fix: in front of EA's GetOutOntoLand, when its request is certain to throw (EA's own test: not on reset, a usable
    // position, a machine with HandleEventsAsynchronously false, and a disposed machine or a caller on a task), the
    // posture's CurrentStateMachine is null for the length of that one call and restored after it. EA then runs its own
    // no-machine path: no ExitSim request, the Sim is placed on land, the loop goes on. Every other call runs EA's code
    // unchanged. Nothing yields inside GetOutOntoLand once the request is skipped, so no other task sees the null field
    // [inferred for GameObject.SetPosition].
    // Household: an EA bug fix for every Sim, as bridgeguard: results change only where EA throws. The Sim leaves the
    // boat without the exit clip, which EA does not play on that path either.
    // Not covered: the houseboat branch of Boat.GetOut makes the same request inline after a yielding fade, where a hook
    // on GetOut cannot test the machine at the right time; and the water path
    // (DoSpecificBoatStateMachineBehaviorOnGetOutIntoWater).
    // Counters [108000] exit requests skipped on a busy machine, [108001] skipped on a disposed machine, [108002]
    // certain-to-throw requests seen with the switch off (EA throws), [108003] errors in the guard (EA then runs as before).
    public static partial class Fixes
    {
        const int cBxb = 108000;

        static void ApplyBoatExitBusy()
        {
            Patch(typeof(Boat), "GetOutOntoLand", new Type[] { typeof(Sim), typeof(Vector3), typeof(bool) }, typeof(BoatExitBusyHook), "GetOutOntoLandHook", "GetOutOntoLandOrig");
        }

        // RequestState's own throw test for GetOutOntoLand's yielding request. 0: EA can play it (or makes no request);
        // 1: busy machine; 2: disposed machine
        internal static int BxbDoomed(bool request, bool machine, bool handlesAsync, bool disposed, bool onTask)
        {
            if (!request || !machine || handlesAsync) return 0;
            return disposed ? 2 : onTask ? 1 : 0;
        }

        public class BoatExitBusyHook
        {
            public bool GetOutOntoLandHook(Sim a, Vector3 position, bool onReset)
            {
                SittingInBoat sib = null;
                StateMachineClient smc = null;
                int k = 0;
                try
                {
                    sib = a != null ? a.Posture as SittingInBoat : null;
                    smc = sib != null ? sib.CurrentStateMachine : null;
                    // EA requests only then: not on reset, with a usable position
                    bool request = !onReset && position != Vector3.Invalid && position != Vector3.Zero && position != Vector3.OutOfWorld;
                    if (smc != null) k = BxbDoomed(request, true, smc.HandleEventsAsynchronously, BgDisposed(smc), Simulator.CurrentTask != ObjectGuid.InvalidObjectGuid);
                }
                catch (Exception) { k = 0; PatchCounters()[cBxb + 3]++; }
                if (k == 0) return GetOutOntoLandOrig(a, position, onReset);
                if (!ShortcutOn("boatexitbusy")) { PatchCounters()[cBxb + 2]++; return GetOutOntoLandOrig(a, position, onReset); }
                PatchCounters()[cBxb + k - 1]++;
                sib.CurrentStateMachine = null;  // EA's own no-machine path: no ExitSim request, the Sim is placed
                try { return GetOutOntoLandOrig(a, position, onReset); }
                finally { sib.CurrentStateMachine = smc; }
            }
            public bool GetOutOntoLandOrig(Sim a, Vector3 position, bool onReset) { return false; } // receives Boat.GetOutOntoLand's original body
        }

        // repro boatexitbusy-check: the decision with controls (read-only), the hook's live path, and the counters
        public static object BoatExitBusyCheck(string what)
        {
            bool f = false, c = false;
            try
            {
                f = BxbDoomed(true, true, false, false, true) == 1 && BxbDoomed(true, true, false, true, false) == 2;
                c = BxbDoomed(true, true, true, false, true) == 0 && BxbDoomed(false, true, false, false, true) == 0
                    && BxbDoomed(true, false, false, false, true) == 0 && BxbDoomed(true, true, false, false, false) == 0;
            }
            catch (Exception) { }
            return B12Check(what, "boatexitbusy", cBxb, new string[] { "skipped (busy machine)", "skipped (disposed machine)", "certain to throw (switch off)", "guard errors" },
                CkLive("boatexitbusy"), "busy or disposed seat machine: no exit request", f, "free machine, a reset, no machine, or no task: EA's request", c);
        }
    }
}

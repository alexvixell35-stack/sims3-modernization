using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carseatbridge (local 2026-12-02, default off).
    // [verified, decompiled] SittingInVehicle.Idle(bool) (Vehicle.PutIn, e.g. GetInCarPassenger in a GoHereWith car trip)
    // clears the Sim's BridgeOrigin (the exit state of the last state machine the Sim played in) and calls
    // MakeRequest(false) on it. When that state machine was already disposed, StateMachineClient.Dispose has set its
    // driver handle to 0 and HandleEventsAsynchronously to false, so RequestState throws SacsErrorException("") ("Another
    // thread interrupted this request") from the Sim's own task, or the kProxyInvalid pending error. The passenger's task
    // ends in the error path and the Sim is reset. Seen in every Isla Paradiso natural run since 2026-11-30 (NPC car
    // passengers under VisitCommunityLot / Meet Up; 3 in one 60 min run on 12-02, #814 error 4).
    // Fix: before Idle runs, a bridge (or a PreviousOrigin link) whose state machine was disposed is dropped, so EA's own
    // no-bridge path seats the Sim. A disposed machine can play nothing: any request on it throws. A bridge on a live
    // machine that another task is driving (HandleEventsAsynchronously false, handle not 0) is only counted; EA throws as
    // before. Counters [2016] disposed bridges dropped, [2017] disposed bridge with the switch off (EA throws), [2018]
    // bridge on a busy live machine (counted only), [2019] errors in the guard (Idle then runs as in EA).
    public static partial class Fixes
    {
        static readonly FieldInfo sCsbSim = typeof(SittingInVehicle).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCsbDriver = typeof(StateMachineClient).GetField("mDriver", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCsbHandle = sCsbDriver == null ? null : sCsbDriver.FieldType.GetField("mHandle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public class CarSeatBridgeHook
        {
            public BridgeOrigin IdleHook(bool yield)
            {
                SittingInVehicle p = (SittingInVehicle)(object)this;
                Sim sim = sCsbSim == null ? null : sCsbSim.GetValue(p) as Sim;
                // only when Idle will consume the bridge: a Sim already parented to the car returns early in EA's Idle
                if (sim != null && sim.BridgeOrigin != null && sim.Parent != p.Container) CsbCheck(sim, ShortcutOn("carseatbridge"));
                return IdleOrig(yield);
            }
            public BridgeOrigin IdleOrig(bool yield) { return null; } // receives SittingInVehicle.Idle(bool)'s original body
        }

        static void CsbCheck(Sim sim, bool on)
        {
            try
            {
                BridgeOrigin bo = sim.BridgeOrigin;
                if (CsbDisposed(bo.StateMachineClient))
                {
                    if (!on) { PatchCounters()[2017]++; CsbLog("seen (switch off, EA throws)", sim, bo); return; }
                    sim.BridgeOrigin = null;
                    PatchCounters()[2016]++;
                    CsbLog("dropped", sim, bo);
                    return;
                }
                for (BridgeOrigin b = bo; b.PreviousOrigin != null; )
                {
                    if (!CsbDisposed(b.PreviousOrigin.StateMachineClient)) { b = b.PreviousOrigin; continue; }
                    if (!on) { PatchCounters()[2017]++; CsbLog("seen in the chain (switch off, EA throws)", sim, b.PreviousOrigin); return; }
                    CsbLog("dropped from the chain", sim, b.PreviousOrigin);
                    b.PreviousOrigin = b.PreviousOrigin.PreviousOrigin;  // MakeRequest plays the chain first: unlink the dead one
                    PatchCounters()[2016]++;
                }
                if (bo.StateMachineClient != null && !bo.StateMachineClient.HandleEventsAsynchronously) { PatchCounters()[2018]++; CsbLog("busy live machine (counted only, EA throws)", sim, bo); }
            }
            catch (Exception) { PatchCounters()[2019]++; }
        }

        static int sCsbMinute = -1, sCsbLogged;

        // "carseatbridge: dropped|seen|busy <Sim> (household|npc) <machine>", capped at 10 a minute
        static void CsbLog(string what, Sim sim, BridgeOrigin bo)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sCsbMinute) { sCsbMinute = minute; sCsbLogged = 0; }
            if (sCsbLogged++ >= 10) return;
            DiagLine("carseatbridge: " + what + ": " + sim.FullName + (sim.IsInActiveHousehold ? " (household)" : " (npc)") + ", bridge " + bo);
        }

        // disposed: StateMachineClient.Dispose zeroes the driver handle (Acquire never returns a client with handle 0)
        static bool CsbDisposed(StateMachineClient smc)
        {
            if (smc == null || sCsbDriver == null || sCsbHandle == null) return false;
            return (uint)sCsbHandle.GetValue(sCsbDriver.GetValue(smc)) == 0u;
        }

        // Harness check (repro carseatbridge-check; reflect_call_async Ts3Fixes.Fixes.CarSeatBridgeCheck "", then
        // reflect_call Ts3Fixes.Fixes.CarSeatBridgeResult). No Sim is touched: a service car made out of world gets a state
        // machine, which is disposed. The detector must see the disposed machine and not a live one, and EA's own
        // MakeRequest(false) on a bridge to the disposed machine must throw SacsErrorException (the error the hook avoids).
        public static string sCsbResult = "not run";

        public static object CarSeatBridgeResult()
        {
            if (!sCsbResult.StartsWith("as expected")) throw new InvalidOperationException("carseatbridge check: " + sCsbResult);
            return sCsbResult;
        }

        public static void CarSeatBridgeCheck(string what)
        {
            sCsbResult = "running";
            // reflect_call runs this through runtime_invoke, whose frame cannot yield (docs/119 §11.2): run on our own task
            Simulator.AddObject(new LoopTask(delegate { CarSeatBridgeRun(); }));
        }

        static void CarSeatBridgeRun()
        {
            Sims3.Gameplay.Abstracts.GameObject host = null;
            try
            {
                host = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("CarServiceSedan", ProductVersion.BaseGame, null, null) as Sims3.Gameplay.Abstracts.GameObject;
                if (host == null) { sCsbResult = "CarServiceSedan not created"; return; }
                host.AddToWorld();
                StateMachineClient smc = StateMachineClient.Acquire(host.ObjectId, "elevator");
                if (smc == null) { sCsbResult = "elevator state machine not acquired"; return; }
                bool liveSeen = CsbDisposed(smc);
                smc.Dispose();
                bool deadSeen = CsbDisposed(smc);
                string eaThrows = "no exception";
                // the same bridge EA's Idle makes (useInterrupt true), so the same RequestState path as in play
                try { new BridgeOrigin(smc, "x", true, "Standing").MakeRequest(false); }
                catch (SacsErrorException e) { eaThrows = "SacsErrorException '" + e.Message + "'"; }
                catch (Exception e) { eaThrows = e.GetType().Name + " '" + e.Message + "'"; }
                bool ok = !liveSeen && deadSeen && eaThrows.StartsWith("SacsErrorException");
                sCsbResult = (ok ? "as expected (" : "WRONG (") + "live seen disposed " + liveSeen + ", disposed seen " + deadSeen
                    + ", EA MakeRequest on the disposed bridge: " + eaThrows + "); switch " + ShortcutOn("carseatbridge");
            }
            catch (ResetException) { sCsbResult = "check task reset"; throw; }
            catch (Exception e) { sCsbResult = "error " + e.GetType().Name + ": " + e.Message; }
            finally { if (host != null) host.Destroy(); }
        }
    }
}

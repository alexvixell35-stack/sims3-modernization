using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.SACS;

namespace Ts3Fixes
{
    // bridgeguard (local 2026-12-02, default ON since the 2026-12-03 import; first built as carseatbridge).
    // [verified, decompiled] A Sim's BridgeOrigin is the exit state of the last state machine the Sim played in. Three EA paths
    // play it on that old machine before the next animation:
    //  - SittingInVehicle.Idle(bool) (Vehicle.PutIn, e.g. GetInCarPassenger in a GoHereWith car trip) clears the bridge and
    //    calls MakeRequest(false) on it;
    //  - SocialComponent.GoToStance(bool, stance) calls SmcSocialStance.RequestState("x", stance), which takes the Sim's bridge
    //    (UseActorBridgeOrigins) and plays it through BridgeOrigin.BridgeTo (yield false);
    //  - Sim.LoopIdle clears the bridge and calls MakeRequest(), a yielding request.
    // All reach StateMachineClient.RequestState on the old machine with the bridge's own flags (GetRequestFlags). When
    // HandleEventsAsynchronously is false there (the machine was disposed: Dispose zeroes the driver handle and clears it; or
    // another task is inside a yielding request on it) and the request yields or its flags carry kClearQueue or kInterrupt,
    // RequestState marks the old machine aborted and throws SacsErrorException("") ("Another thread interrupted this request")
    // from the Sim's own task. The Sim's interaction ends in the error path and the Sim is reset; on a busy machine the other
    // task's request is aborted too. Natural runs 2026-11-30..12-02 (#814): SittingInVehicle.Idle in 5 of 10 Isla Paradiso runs
    // (8 errors, up to 3 in one 60 min run; error 4), GoToStance in 3 of 10 (error 2), Sim.LoopIdle 4 times in Twinbrook and
    // Isla Paradiso (error 3; loopidlebridge only handles the kProxyInvalid error of a reset host).
    // Fix: just before those paths, a bridge (or a PreviousOrigin link) that RequestState is certain to throw on is dropped, so
    // EA's own no-bridge path runs. Certain = a disposed machine (any request on it fails), or HandleEventsAsynchronously false
    // on the Sim's own task with a yielding request or kClearQueue or kInterrupt in the bridge's flags (EA's own throw test).
    // Any other bridge is left alone. An EA bug fix: applies to every Sim, like loopidlebridge (EA's alternative is the reset).
    // Counters [2016] bridges on a disposed machine dropped, [2017] certain-to-throw bridges seen with the switch off (EA
    // throws), [2018] bridges on a busy machine dropped, [2019] errors in the guard (EA then runs as before).
    public static partial class Fixes
    {
        static readonly FieldInfo sBgSim = typeof(SittingInVehicle).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgStance = typeof(SocialComponent).GetField("mStance", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBgDriver = typeof(StateMachineClient).GetField("mDriver", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBgHandle = sBgDriver == null ? null : sBgDriver.FieldType.GetField("mHandle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        public class BridgeGuardHook
        {
            public BridgeOrigin IdleHook(bool yield)
            {
                SittingInVehicle p = (SittingInVehicle)(object)this;
                Sim sim = sBgSim == null ? null : sBgSim.GetValue(p) as Sim;
                // only when Idle will consume the bridge: a Sim already parented to the car returns early in EA's Idle
                if (sim != null && sim.BridgeOrigin != null && sim.Parent != p.Container) BgCheck(sim, ShortcutOn("bridgeguard"), "car seat", false);
                return IdleOrig(yield);
            }
            public BridgeOrigin IdleOrig(bool yield) { return null; } // receives SittingInVehicle.Idle(bool)'s original body
        }

        public class BridgeGuardStanceHook
        {
            public bool GoToStanceHook(bool useBridgeOrigin, string stance)
            {
                if (!string.IsNullOrEmpty(stance)) BgStance((SocialComponent)(object)this, stance, ShortcutOn("bridgeguard"));
                return GoToStanceOrig(useBridgeOrigin, stance);
            }
            public bool GoToStanceOrig(bool useBridgeOrigin, string stance) { return false; } // receives SocialComponent.GoToStance(bool, string)
        }

        // the same tests as EA's GoToStance: a stance change on the Sim's social stance machine, which takes the bridge
        static void BgStance(SocialComponent c, string stance, bool on)
        {
            try
            {
                Sim sim = sCtSim == null ? null : sCtSim.GetValue(c) as Sim;
                if (sim == null || sim.BridgeOrigin == null) return;
                Sim.SocializingPosture sp = sim.Posture as Sim.SocializingPosture;
                if (sp == null || sp.SmcSocialStance == null || !sp.SmcSocialStance.UseActorBridgeOrigins) return;
                // a bridge on the same machine is played by MakeRequest(yield) instead: another throw test, left to EA
                if (sim.BridgeOrigin.StateMachineClient == sp.SmcSocialStance) return;
                if (sBgStance != null && stance == sBgStance.GetValue(c) as string) return;  // no stance change: EA requests nothing
                BgCheck(sim, on, "social stance", false);  // BridgeTo requests with yield false
            }
            catch (Exception) { PatchCounters()[2019]++; }
        }

        static void BgCheck(Sim sim, bool on, string via, bool yield)
        {
            try
            {
                BridgeOrigin bo = sim.BridgeOrigin;
                int k = BgDoomed(bo, yield);
                if (k != 0)
                {
                    if (!on) { PatchCounters()[2017]++; BgLog("seen (switch off, EA throws)", sim, bo, k, via); return; }
                    sim.BridgeOrigin = null;
                    PatchCounters()[k == 1 ? 2016 : 2018]++;
                    BgLog("dropped", sim, bo, k, via);
                    return;
                }
                for (BridgeOrigin b = bo; b.PreviousOrigin != null; )
                {
                    k = BgDoomed(b.PreviousOrigin, yield);  // MakeRequest passes its yield down the chain
                    if (k == 0) { b = b.PreviousOrigin; continue; }
                    if (!on) { PatchCounters()[2017]++; BgLog("seen in the chain (switch off, EA throws)", sim, b.PreviousOrigin, k, via); return; }
                    BgLog("dropped from the chain", sim, b.PreviousOrigin, k, via);
                    b.PreviousOrigin = b.PreviousOrigin.PreviousOrigin;  // the chain plays first: unlink the doomed link
                    PatchCounters()[k == 1 ? 2016 : 2018]++;
                }
            }
            catch (Exception) { PatchCounters()[2019]++; }
        }

        // 0: EA can play it; 1: disposed machine; 2: busy machine and a yielding request or interrupt flags (RequestState's own
        // throw test)
        static int BgDoomed(BridgeOrigin b, bool yield)
        {
            StateMachineClient smc = b.StateMachineClient;
            // Dispose clears HandleEventsAsynchronously, so a machine with it set is neither disposed nor busy (LoopIdle's cost)
            if (smc == null || smc.HandleEventsAsynchronously) return 0;
            if (BgDisposed(smc)) return 1;
            if (Simulator.CurrentTask != ObjectGuid.InvalidObjectGuid
                && (yield || (b.GetRequestFlags() & (DriverRequestFlags.kClearQueue | DriverRequestFlags.kInterrupt)) != DriverRequestFlags.kNone)) return 2;
            return 0;
        }

        // LoopIdleBridgeHook (LoopIdleBridge.cs), before Sim.LoopIdle: the same tests as EA's LoopIdle (the Sim's own task, not
        // idling yet), which plays the bridge with MakeRequest(), a yielding request
        static void BgLoopIdle(Sim sim, bool on)
        {
            try
            {
                if (LmOn() && LmBridgeFine(sim.BridgeOrigin)) { PatchCounters()[kLmSlot + 4]++; return; } // docs/12587: nothing to find, so the field is not read
                if (Simulator.CurrentTask != sim.ObjectId || sLiIdling == null || (bool)sLiIdling.GetValue(sim)) return;
                BgCheck(sim, on, "loop idle", true);
            }
            catch (Exception) { PatchCounters()[2019]++; }
        }

        // disposed: StateMachineClient.Dispose zeroes the driver handle (Acquire never returns a client with handle 0)
        static bool BgDisposed(StateMachineClient smc)
        {
            if (sBgDriver == null || sBgHandle == null) return false;
            return (uint)sBgHandle.GetValue(sBgDriver.GetValue(smc)) == 0u;
        }

        static int sBgMinute = -1, sBgLogged;

        // "bridgeguard: dropped|seen (disposed|busy machine) via car seat|social stance: <Sim> (household|npc), bridge <bo>",
        // capped at 10 a minute
        static void BgLog(string what, Sim sim, BridgeOrigin bo, int kind, string via)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sBgMinute) { sBgMinute = minute; sBgLogged = 0; }
            if (sBgLogged++ >= 10) return;
            DiagLine("bridgeguard: " + what + " (" + (kind == 1 ? "disposed" : "busy") + " machine) via " + via + ": " + sim.FullName
                + (sim.IsInActiveHousehold ? " (household)" : " (npc)") + ", bridge " + bo);
        }

        // Harness check (repro bridgeguard-check; reflect_call_async Ts3Fixes.Fixes.BridgeGuardCheck "", then
        // reflect_call Ts3Fixes.Fixes.BridgeGuardResult). No Sim is touched: a service car made out of world gets two state
        // machines. One is made busy as a yielding request of another task leaves it (HandleEventsAsynchronously false), the
        // other is disposed. The test must call the live one playable and the other two certain to throw, and EA's own
        // MakeRequest(false) on a bridge to each of those two must throw SacsErrorException (the error the guard avoids).
        public static string sBgResult = "not run";

        public static object BridgeGuardResult()
        {
            if (!sBgResult.StartsWith("as expected")) throw new InvalidOperationException("bridgeguard check: " + sBgResult);
            return sBgResult;
        }

        public static void BridgeGuardCheck(string what)
        {
            sBgResult = "running";
            // reflect_call runs this through runtime_invoke, whose frame cannot yield (docs/119 §11.2): run on our own task
            Simulator.AddObject(new LoopTask(delegate { BridgeGuardRun(); }));
        }

        static string BgEaTry(BridgeOrigin b)
        {
            // the same bridge request EA's SittingInVehicle.Idle makes
            try { b.MakeRequest(false); return "no exception"; }
            catch (SacsErrorException e) { return "SacsErrorException '" + e.Message + "'"; }
            catch (Exception e) { return e.GetType().Name + " '" + e.Message + "'"; }
        }

        static void BridgeGuardRun()
        {
            Sims3.Gameplay.Abstracts.GameObject host = null;
            try
            {
                host = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("CarServiceSedan", ProductVersion.BaseGame, null, null) as Sims3.Gameplay.Abstracts.GameObject;
                if (host == null) { sBgResult = "CarServiceSedan not created"; return; }
                host.AddToWorld();
                StateMachineClient busy = StateMachineClient.Acquire(host.ObjectId, "elevator");
                StateMachineClient dead = StateMachineClient.Acquire(host.ObjectId, "elevator");
                if (busy == null || dead == null) { sBgResult = "elevator state machines not acquired"; return; }
                // useInterrupt true, as the bridges EA's own exits leave
                BridgeOrigin bBusy = new BridgeOrigin(busy, "x", true, "Standing"), bDead = new BridgeOrigin(dead, "x", true, "Standing");
                int live = BgDoomed(bBusy, false) + BgDoomed(bBusy, true);  // both 0
                busy.HandleEventsAsynchronously = false;
                int busyK = BgDoomed(bBusy, false), busyY = BgDoomed(bBusy, true);
                string eaBusy = BgEaTry(bBusy);
                busy.HandleEventsAsynchronously = true;
                busy.Dispose();
                dead.Dispose();
                int deadK = BgDoomed(bDead, false);
                string eaDead = BgEaTry(bDead);
                string hooks = CkLive("bridgeguard");  // the three swaps in place and their reflection handles usable
                bool ok = hooks == "" && live == 0 && busyK == 2 && busyY == 2 && deadK == 1 && eaBusy.StartsWith("SacsErrorException") && eaDead.StartsWith("SacsErrorException");
                sBgResult = (ok ? "as expected (" : "WRONG (") + "live " + live + ", busy " + busyK + "/" + busyY + " (yield), disposed " + deadK
                    + "; flags " + bBusy.GetRequestFlags() + "; EA MakeRequest on busy: " + eaBusy + ", on disposed: " + eaDead
                    + "; hooks " + (hooks == "" ? "live" : hooks) + "); switch " + ShortcutOn("bridgeguard");
            }
            catch (ResetException) { sBgResult = "check task reset"; throw; }
            catch (Exception e) { sBgResult = "error " + e.GetType().Name + ": " + e.Message; }
            finally { if (host != null) host.Destroy(); }
        }
    }
}

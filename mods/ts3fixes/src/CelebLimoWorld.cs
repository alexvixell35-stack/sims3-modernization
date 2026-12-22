using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // celeblimoworld (tuning kCelebLimoWorld, ON by default: EA-intent rule 2026-12-21 and the user's 12-22 decision for
    // car / taxi fixes; docs/2740). EA bug, household Sims on vacation or at University.
    //
    // [verified, decompiled Sim.GetVehicle, Sim.GetNpcVehicle, Vehicle.CreateTaxi] A Sim with no vehicle of its own gets
    // one of two things on the player path of Sim.GetVehicle: Vehicle.CreateTaxi() below kMinCelebrityLevelForLimo, a limo
    // with a driver (CarNpcManager.CreateNpcCarWithDriver(Limo)) from that level up. Vehicle.CreateTaxi is the only place
    // on that path that asks Vehicle.WorldHasSpecialCarRules (China and University: taxi bicycle; Egypt and France: taxi
    // scooter); the limo branch does not. The NPC path (GetNpcVehicle) asks the world rule BEFORE the celebrity test, and
    // Car.IsPermittedForNPCUseInCurrentWorld is false in those four worlds. So a household Sim of limo level rides a limo
    // with a driver in a world where EA lets nobody else use a car.
    // Fix: while Sim.GetVehicle runs for a non-NPC Sim in a world with special car rules, the limo request made from it is
    // answered with null (no car and no driver Sim are built), and GetVehicle's null result is replaced by
    // Vehicle.CreateTaxi(): the same call EA makes for a Sim below limo level, which builds the world's taxi bicycle or
    // scooter. An own vehicle, a vehicle picked by the interaction and the child bicycle are EA's, untouched. No tuning
    // value is read or changed; no route, lock or player order is involved.
    // The limo request is seen on EA's own hook point (CarNpcManager.CreateNpcCarWithDriver); the GetVehicle side rides
    // VlGetVehicleHook (VehicleLeaks.cs), which is always installed.
    //
    // Counters: [29900] limos replaced by the world's taxi; [29901] limos given in a special-rules world, switch off
    // (would); [29902] errors; [29903] GetVehicle calls of non-NPC Sims in a special-rules world. Check: CelebLimoWorldChecks.cs.
    public static partial class Fixes
    {
        const int kLmwFixed = 29900, kLmwWould = 29901, kLmwErrors = 29902, kLmwSeen = 29903;
        static bool sLmwArmed;     // a non-NPC Sim's GetVehicle is running in a special-rules world
        static int sLmwSuppressed; // limo requests answered with null inside that call

        static void ApplyCelebLimoWorld()
        {
            Patch(typeof(CarNpcManager), "CreateNpcCarWithDriver", new Type[] { typeof(CarNpcManager.NpcCars) }, typeof(LmwLimoHook), "CreateHook", "CreateOrig");
        }

        // Pure (also used by the check): the rule applies to the player path of GetVehicle in a special-rules world.
        internal static bool LmwApplies(bool isNpc, bool specialWorld) { return !isNpc && specialWorld; }

        // Pure: what the limo request gets. 0 = EA's limo, 1 = EA's limo and count "would", 2 = null (the taxi follows).
        internal static int LmwLimoAnswer(bool armed, bool isLimo, bool on) { return !armed || !isLimo ? 0 : on ? 2 : 1; }

        // Pure: GetVehicle's result is replaced by the world's taxi only when a limo was held back and EA has nothing else.
        internal static bool LmwNeedsTaxi(int suppressed, bool haveVehicle) { return suppressed > 0 && !haveVehicle; }

        // VlGetVehicleHook, before EA's body. True when the rule applies to this call.
        internal static bool LmwEnter(Sim s)
        {
            try
            {
                if (s == null || !LmwApplies(s.IsNPC, Vehicle.WorldHasSpecialCarRules(GameUtils.GetCurrentWorld()))) return false;
                PatchCounters()[kLmwSeen]++;
                sLmwArmed = true;
                sLmwSuppressed = 0;
                return true;
            }
            catch (Exception) { PatchCounters()[kLmwErrors]++; return false; }
        }

        // VlGetVehicleHook, after EA's body of a call LmwEnter said yes to (also when EA threw: v is null then).
        internal static Vehicle LmwLeave(Vehicle v, bool completed)
        {
            int n = sLmwSuppressed;
            sLmwArmed = false;
            sLmwSuppressed = 0;
            if (!completed) return v;
            try
            {
                if (!LmwNeedsTaxi(n, v != null && !v.HasBeenDestroyed)) return v;
                Vehicle taxi = Vehicle.CreateTaxi();
                if (taxi != null) PatchCounters()[kLmwFixed]++;
                else PatchCounters()[kLmwErrors]++;
                return taxi;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLmwErrors]++; return v; }
        }

        public class LmwLimoHook
        {
            public CarNpcWithNpcDriver CreateHook(CarNpcManager.NpcCars car)
            {
                int a = LmwLimoAnswer(sLmwArmed, car == CarNpcManager.NpcCars.Limo, sLmwArmed && ShortcutOn("celeblimoworld"));
                if (a == 2) { sLmwSuppressed++; return null; }
                if (a == 1) PatchCounters()[kLmwWould]++;
                return CreateOrig(car);
            }
            public CarNpcWithNpcDriver CreateOrig(CarNpcManager.NpcCars car) { return null; } // receives CarNpcManager.CreateNpcCarWithDriver's original header
        }
    }
}

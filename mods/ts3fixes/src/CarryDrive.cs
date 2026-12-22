using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // carrydrive (tuning kCarryDrive, ON by default: the user's 2026-12-22 decision for car / taxi logic improvements;
    // docs/2744). Logic improvement, household Sims only.
    //
    // [verified, decompiled Sim.GetVehicle] `if (IsNPC || GetObjectInRightHand() == null) vehicle =
    // GetOwnedAndUsableVehicle(...)`: a household Sim with anything in the right hand skips every vehicle it owns and is
    // given a taxi (or a limo). NPCs that carry something do use their cars.
    // [verified, decompiled GetInVehicleRouteAction.PerformAction, Vehicle.PutIn, Vehicle.GetOut] The car path already
    // handles a carried object for every Sim: after PutInDriver / PutInPassenger the route action hides any right-hand
    // object that is not a Sim (the taxi ride of today goes through exactly this), PutIn hides the driver's, and
    // GetOut(Sim) gives it back through RestoreItemsInHand. GetVehicle also holds two empty
    // `if (GetObjectInRightHand() != null && vehicle is Car) { }` blocks: the case was started and left.
    // Rule: before EA's body, for a non-NPC Sim whose right-hand object is not a Sim and whose running interaction did not
    // select a vehicle, EA's own GetOwnedAndUsableVehicle(lot, bAddPending: true, bAllowBikes: false, bIgnoreCanDrive:
    // false, allowUFO) is asked, and a Car it returns is used. Everything else is EA's body: no car, a carried child (EA's
    // taxi: the driver pose would hold the child at the wheel), and bicycles, brooms and motorcycles (bAllowBikes false:
    // EA has no carry handling on the broom and motorcycle paths, so only cars are taken). NPCs never reach the rule.
    // One switch: the rule can only ever apply to household Sims, so there is no NPC side to split from.
    // Rides VlGetVehicleHook (VehicleLeaks.cs), always installed; no new swap.
    //
    // Counters: [29940] own car used by a carrying Sim; [29941] carrying household Sims given a hired car, switch off
    // (would: an upper bound, EA's own-vehicle search is not run on the off path because it marks the vehicle pending);
    // [29942] errors; [29943] carrying household Sims seen; [29944] rule on, no usable car (EA's taxi follows).
    // Check: CarryDriveChecks.cs.
    public static partial class Fixes
    {
        const int kCydFixed = 29940, kCydWould = 29941, kCydErrors = 29942, kCydSeen = 29943, kCydNoCar = 29944;

        // Pure (also used by the check): the rule looks at this call.
        internal static bool CydApplies(bool isNpc, bool carries, bool carriesSim, bool interactionVehicle)
        {
            return !isNpc && carries && !carriesSim && !interactionVehicle;
        }

        // Pure: 0 = EA's body, 1 = EA's body and count "would" when it hires a car, 2 = ask for the own car first.
        internal static int CydPlan(bool applies, bool on) { return !applies ? 0 : on ? 2 : 1; }

        // VlGetVehicleHook, before EA's body. 2 with `own` set = use it and skip EA's body.
        internal static int CydBefore(Sim s, Lot lot, bool allowUFO, out Vehicle own)
        {
            own = null;
            try
            {
                if (s == null || s.IsNPC) return 0;
                GameObject held = s.GetObjectInRightHand();
                if (held == null) return 0;
                Sim.ISelectVehicleInteraction sel = s.CurrentInteraction as Sim.ISelectVehicleInteraction;
                if (!CydApplies(false, true, held is Sim, sel != null && sel.SelectedVehicle != null)) return 0;
                int[] c = PatchCounters();
                c[kCydSeen]++;
                int plan = CydPlan(true, ShortcutOn("carrydrive"));
                if (plan != 2) return plan;
                Vehicle v = s.GetOwnedAndUsableVehicle(lot, true, false, false, allowUFO);
                if (v is Car && !v.HasBeenDestroyed) { own = v; c[kCydFixed]++; return 2; }
                IOwnableVehicle o = v as IOwnableVehicle;
                if (o != null) o.PendingUse = false;  // not a car: EA's body decides, the vehicle is not left marked
                c[kCydNoCar]++;
                return 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCydErrors]++; own = null; return 0; }
        }

        // VlGetVehicleHook, after EA's body on the off path.
        internal static void CydWould(Vehicle v)
        {
            if (v is CarNpcWithNpcDriver) PatchCounters()[kCydWould]++;
        }
    }
}

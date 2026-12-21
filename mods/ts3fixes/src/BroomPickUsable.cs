using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // broompickusable (tuning kBroomPickUsable, ON by default, restores EA intent; docs/2526). One unusable broom no longer hides every other
    // vehicle.
    //
    // [verified, decompiled Sim.GetBroomOrMostExpensiveUsableVehicle] The method keeps only the brooms of the list when there is
    // any broom, and only then tests each candidate (bAllowBikes, which rejects brooms too; CanUseVehicleRightNow: age, owner lot,
    // PendingUse, InteractionsDisabled). When no broom passes (a child's training broom for an adult, a broom another Sim just
    // took, any broom on a no-bikes ask such as carrying a child or a group trip) the answer is null and the cars and bikes in the
    // same list are never looked at. Its callers (GetOwnedAndUsableVehicle for the inventory, GetMostExpensiveUsableParkedVehicle
    // for parking spaces, bike racks and broom stands) then fall back to a taxi.
    // Fix: when EA's answer is null and the list held a broom and something else, run EA's method again on the list without the
    // brooms. A usable broom still wins first, as EA meant; the second pass is EA's own pick (most expensive usable vehicle).
    // It applies to every Sim: it picks a vehicle the Sim owns instead of a taxi, never redirects an order or skips anything.
    //
    // Counters: [13330] second pass found a vehicle, [13331] second pass found none, [13332] errors, [14100] would: switch off
    // at runtime, EA answered null for a list with a broom and something else (the second pass would run; it is not run off:
    // EA's pick with bAddPending marks the vehicle PendingUse, so whether it would find one is not counted).
    // Check: BroomPickUsableChecks.cs.
    public static partial class Fixes
    {
        const int kBpuFound = 13330, kBpuNone = 13331, kBpuErrors = 13332, kBpuWould = 14100;

        static void ApplyBroomPickUsable()
        {
            if (!ShortcutOn("broompickusable")) return;
            bool ok = Patch(typeof(Sim), "GetBroomOrMostExpensiveUsableVehicle", null, typeof(BpuHook), "PickHook", "PickOrig");
            AppliedLog().Add("tuned: kBroomPickUsable on: Sim.GetBroomOrMostExpensiveUsableVehicle " + (ok ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): the list for the second pass, or null when there is none to run (no broom, or only
        // brooms). Order is kept, so EA's tie rule (first of equal value wins) is unchanged.
        internal static List<T> BpuWithoutBrooms<T>(List<T> vehicles, Predicate<T> isBroom)
        {
            if (vehicles == null) return null;
            List<T> rest = vehicles.FindAll(delegate(T v) { return !isBroom(v); });
            return rest.Count == 0 || rest.Count == vehicles.Count ? null : rest;
        }

        public class BpuHook
        {
            public IOwnableVehicle PickHook(List<IOwnableVehicle> vehicles, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO, bool bAllowBoats)
            {
                IOwnableVehicle r = PickOrig(vehicles, bAllowBikes, bAddPending, bIgnoreCanDrive, bAllowUFO, bAllowBoats);
                if (r != null || vehicles == null || vehicles.Count < 2) return r;
                List<IOwnableVehicle> rest;
                int[] c = PatchCounters();
                try { rest = BpuWithoutBrooms(vehicles, delegate(IOwnableVehicle v) { return v is MagicBroom; }); }
                catch (Exception) { c[kBpuErrors]++; return r; }
                if (rest == null) return r;
                if (!ShortcutOn("broompickusable")) { c[kBpuWould]++; return r; }
                r = PickOrig(rest, bAllowBikes, bAddPending, bIgnoreCanDrive, bAllowUFO, bAllowBoats);
                c[r != null ? kBpuFound : kBpuNone]++;
                return r;
            }
            public IOwnableVehicle PickOrig(List<IOwnableVehicle> vehicles, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO, bool bAllowBoats) { return null; } // the original
        }
    }
}

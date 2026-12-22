using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vehrespectowner / vehrespectownerhh (tuning kVehRespectOwner / kVehRespectOwnerHousehold, both ON by default;
    // docs/2664). A Sim does not take another household member's preferred car when a different one will do.
    //
    // [verified, decompiled Sim.GetOwnedAndUsableVehicle, Sim.GetBroomOrMostExpensiveUsableVehicle] After the reserved
    // vehicle, the career car, the Sim's own preferred vehicle and the trait picks, EA takes the most expensive usable
    // vehicle from the inventory, then the current lot, then the home lot. It never asks whether that vehicle is another
    // member's preferred one ("Set as preferred", shown when ownership matters). The teen leaves first in the parent's sports
    // car; the parent finds it in use and takes the old car or a taxi. The preference works only for whoever leaves first.
    // Rule added: in that most-expensive pick, vehicles no other household member prefers are tried first, through EA's own
    // method on the shorter list. If none of them is usable, EA's pick over the full list stands: a claimed car is still
    // used when it is the only usable one, never a taxi in its place.
    // Untouched: the vehicle of the current interaction (a car the player picked), the reserved vehicle, the Sim's own
    // preferred vehicle, career and trait picks: they are decided before this method. No EA tuning value changes. The hook
    // goes in only when a switch is on at load.
    // vehrespectowner: Sims the player does not control. vehrespectownerhh: household and selected Sims.
    //
    // Counters: [29560] another vehicle picked (not player Sims), [29561] vehrespectowner would, [29562] another vehicle
    // picked (household), [29563] vehrespectownerhh would, [29564] errors, [29565] claimed vehicle used (the only usable one).
    // Check: VehRespectOwnerChecks.cs.
    public static partial class Fixes
    {
        const int kVroFixed = 29560, kVroWould = 29561, kVroFixedHh = 29562, kVroWouldHh = 29563, kVroErrors = 29564, kVroOnly = 29565;
        static bool sVroHooked;

        static void ApplyVehRespectOwner()
        {
            if (!ShortcutOn("vehrespectowner") && !ShortcutOn("vehrespectownerhh")) return;
            sVroHooked = Patch(typeof(Sim), "GetBroomOrMostExpensiveUsableVehicle", new Type[] { typeof(List<IOwnableVehicle>), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) },
                typeof(VroHook), "PickHook", "PickOrig");
            AppliedLog().Add("tuned: kVehRespectOwner / kVehRespectOwnerHousehold on: Sim.GetBroomOrMostExpensiveUsableVehicle " + (sVroHooked ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): which pick stands. 0 = EA's pick over the full list, 1 = the pick over the vehicles
        // nobody else prefers, 2 = EA's pick, counted as "claimed vehicle used" (nothing else usable).
        internal static int VroChoice(bool anyClaimedByOther, bool eaPickIsClaimed, bool unclaimedPickExists)
        {
            if (!anyClaimedByOther || !eaPickIsClaimed) return 0;
            return unclaimedPickExists ? 1 : 2;
        }

        // The vehicles of the list that no other member of s's household prefers; null when no vehicle of the list is claimed.
        static List<IOwnableVehicle> VroUnclaimed(Sim s, List<IOwnableVehicle> vehicles, out List<IOwnableVehicle> claimed)
        {
            claimed = null;
            if (s == null || vehicles == null || vehicles.Count < 2 || s.Household == null || s.SimDescription == null) return null;
            foreach (SimDescription d in s.Household.SimDescriptions)
            {
                if (d == null || d == s.SimDescription) continue;
                // the preferred car, bike or broom, and the preferred boat (the boat pass uses the same EA method)
                foreach (IOwnableVehicle p in new IOwnableVehicle[] { d.GetPreferredVehicle(), d.GetPreferredBoat() })
                {
                    if (p == null || !vehicles.Contains(p)) continue;
                    if (claimed == null) claimed = new List<IOwnableVehicle>();
                    if (!claimed.Contains(p)) claimed.Add(p);
                }
            }
            if (claimed == null) return null;
            List<IOwnableVehicle> free = new List<IOwnableVehicle>();
            foreach (IOwnableVehicle v in vehicles) if (v != null && !claimed.Contains(v)) free.Add(v);
            return free;
        }

        public class VroHook
        {
            public IOwnableVehicle PickHook(List<IOwnableVehicle> vehicles, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO, bool bAllowBoats)
            {
                Sim s = (Sim)(object)this;
                List<IOwnableVehicle> free = null, claimed = null;
                int[] c = PatchCounters();
                try { free = VroUnclaimed(s, vehicles, out claimed); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVroErrors]++; free = null; }
                if (free == null) return PickOrig(vehicles, bAllowBikes, bAddPending, bIgnoreCanDrive, bAllowUFO, bAllowBoats);
                // EA's pick over the full list and over the unclaimed vehicles, both without the pending flag
                IOwnableVehicle ea = PickOrig(vehicles, bAllowBikes, false, bIgnoreCanDrive, bAllowUFO, bAllowBoats);
                IOwnableVehicle other = free.Count > 0 ? PickOrig(free, bAllowBikes, false, bIgnoreCanDrive, bAllowUFO, bAllowBoats) : null;
                if (other == null)
                {
                    // EA looks at brooms only when the list has one: a free broom nobody can ride now would hide the free car next to it
                    List<IOwnableVehicle> noBrooms = free.FindAll(delegate(IOwnableVehicle v) { return !(v is MagicBroom); });
                    if (noBrooms.Count > 0 && noBrooms.Count < free.Count) other = PickOrig(noBrooms, bAllowBikes, false, bIgnoreCanDrive, bAllowUFO, bAllowBoats);
                }
                int choice = VroChoice(true, ea != null && claimed.Contains(ea), other != null);
                bool player = IsPlayerSim(s);
                IOwnableVehicle pick = ea;
                if (choice == 1)
                {
                    if (ShortcutOn(player ? "vehrespectownerhh" : "vehrespectowner")) { pick = other; c[player ? kVroFixedHh : kVroFixed]++; }
                    else c[player ? kVroWouldHh : kVroWould]++;
                }
                else if (choice == 2) c[kVroOnly]++;
                if (bAddPending && pick != null) pick.PendingUse = true;  // EA's last lines
                return pick;
            }
            public IOwnableVehicle PickOrig(List<IOwnableVehicle> vehicles, bool bAllowBikes, bool bAddPending, bool bIgnoreCanDrive, bool bAllowUFO, bool bAllowBoats) { return null; } // the original
        }
    }
}

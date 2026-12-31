using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spotwho (docs/12623), ON by default (our own bug). No tuning change, nothing new in a save, no game method hooked.
    // SpotVerdicts (Fixes.cs) remembers for a sim-day whether a Sim can walk away from a spot of a lot. The answer depends on who asks: a resident
    // walks through the house, a visitor finds the same doors locked. The memory was one per lot, so a roof terrace approved for a resident was
    // handed to a visitor as an arrival spot (ShortcutToLot), and the stuck watchdog believed the visitor could leave.
    // The answer also depends on where he stands: EA forbids every front door of a home to an uninvited visitor who stands outside on that lot
    // (SimRoutingComponent, before each plan), and a roof terrace is outside. Asked while he is still elsewhere, the plan goes through the doors.
    // Here: an uninvited visitor gets no raised outdoor spot (SwoTrap), and one memory per lot and kind of visitor. The active household's lot has one per Sim (the player locks doors per Sim), a lot with
    // apartments one per household.
    public static partial class Fixes
    {
        const int kSwoWould = 121040;  // asks that would read another visitor's answers (off) / kept apart (on) / errors
        const ulong kSwoHome = 1, kSwoGreeted = 2, kSwoStranger = 3, kSwoStaff = 4, kSwoPublic = 5, kSwoOnLot = 6;
        static readonly Dictionary<ulong, Dictionary<ulong, SpotVerdicts>> sSwo = new Dictionary<ulong, Dictionary<ulong, SpotVerdicts>>();  // who -> lot -> verdicts
        static readonly Dictionary<ulong, ulong> sSwoFirst = new Dictionary<ulong, ulong>();  // lot -> who asked first (counting only)

        static ulong SwoWho(Lot lot, Sim sim)
        {
            SimDescription d = sim.SimDescription;
            if (d == null) return kSwoStranger;
            if (lot == Household.ActiveHouseholdLot) return d.SimDescriptionId;
            if (lot.HasVirtualResidentialSlots) return sim.Household != null ? sim.Household.HouseholdId : kSwoStranger;
            if (lot.IsResidentialLot) return lot.CanSimTreatAsHome(sim) ? kSwoHome : sim.IsGreetedOnLot(lot) ? kSwoGreeted : sim.LotCurrent == lot ? kSwoOnLot : kSwoStranger;
            return d.AssignedRole != null || sim.Service != null ? kSwoStaff : kSwoPublic;
        }

        static Dictionary<ulong, SpotVerdicts> SwoMap(Lot lot, Sim sim)
        {
            if (sim == null || lot == null) return sSpotVerdicts;
            try
            {
                ulong who = SwoWho(lot, sim), first;
                bool on = ShortcutOn("spotwho");
                if (!sSwoFirst.TryGetValue(lot.LotId, out first)) sSwoFirst[lot.LotId] = who;
                else if (first != who) PatchCounters()[on ? kSwoWould + 1 : kSwoWould]++;
                if (!on) return sSpotVerdicts;
                Dictionary<ulong, SpotVerdicts> map;
                if (sSwo.TryGetValue(who, out map)) return map;
                if (sSwo.Count >= 256) sSwo.Clear();
                return sSwo[who] = new Dictionary<ulong, SpotVerdicts>();
            }
            catch (Exception) { PatchCounters()[kSwoWould + 2]++; return sSpotVerdicts; }
        }
        // an arrival spot an uninvited visitor could not leave: outdoors above the ground on somebody's home
        static bool sSwoNoTrap;  // the check only
        static bool SwoTrap(Lot lot, Sim sim, Vector3 pos)
        {
            try
            {
                if (sSwoNoTrap || !lot.IsResidentialLot || lot.CanSimTreatAsHome(sim) || sim.IsGreetedOnLot(lot)) return false;
                if (Sims3.Gameplay.GlobalFunctions.IsInside(pos.x, pos.y, pos.z, 0f) || pos.y - World.GetTerrainHeight(pos.x, pos.z) < 1.5f) return false;
                bool on = ShortcutOn("spotwho");
                PatchCounters()[on ? kSwoWould + 1 : kSwoWould]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kSwoWould + 2]++; return false; }
        }
        static void SwoClear() { sSwo.Clear(); sSwoFirst.Clear(); }

        static void ApplySpotWho()
        {
            AppliedLog().Add("spotwho: a spot a resident can leave is no longer taken for one a visitor can leave (docs/12623)");
        }
    }
}

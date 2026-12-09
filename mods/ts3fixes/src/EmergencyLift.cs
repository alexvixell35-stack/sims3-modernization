using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Elevator;

namespace Ts3Fixes
{
    // emergencylift / emergencylifthh (tunings kEmergencyLift, kEmergencyLiftHh, default off; docs/713).
    // Player report (2026-12-09, Bridgeport apartment fire): after putting out a large fire the firefighter cannot take the
    // lift up to the apartment, so the trapped Sims cannot be rescued and the emergency fails. Log: the lift is greyed out
    // (the player tried the lobby Callbox three times instead), the firefighter's Extinguish routes to the lobby fail
    // FailedBecauseDestinationPortalLocked, upper-floor ExtinguishWindow spots fail by the hundred.
    // [verified, decompiled] On a lot with virtual residential slots (apartment buildings) ElevatorDoors.IsAllowedThrough
    // (the route planner's portal check) and the four ride interactions' Tests ("Reserved for residents") ask
    // ElevatorDoors.CanTravelInElevator. It lets ride: residents, greeted Sims, a ghost hunter whose job is on this lot,
    // a private eye breaking in, NPC service Sims; any other non-NPC may only use a ground-level elevator. The active
    // firefighter is not on the list. EA relies on the greeting instead (RespondToEmegency.Run and FireFightingJob greet the
    // firefighter / active Sim on the job lot), but a household's greeting on a lot is dropped whenever one of its Sims
    // leaves that lot with no other member inside (Sim.InternalOnSetLotCurrent -> UpdateVisibleLotsForActiveHousehold; also
    // GoOutside's UngreetLotIfNoOneIsInside), e.g. a step onto the street during the job, and nothing greets again. NPC
    // coworker firefighters (FireFightingJob greets them, not service Sims) have the same gap.
    // EA's intent: the firefighter must reach every Sim of the job (BreakDownDoor even opens locked doors for an active
    // firefighter; CouldUseGhostRouting refuses ghost routing at the job lot; the ghost hunter has exactly this exemption).
    // Fix: CanTravelInElevator also answers yes for a Sim whose current job (Occupation.CurrentJob) is on the elevator's lot,
    // the ghost hunter rule widened to every active-career job. Not a player lock: apartment privacy only; hidden units
    // (neighbours' flats) and door locks are CommonDoor checks and stay EA's (the firefighter breaks locked doors down as EA
    // intends). No teleport, no route change: the elevator is ridden normally. emergencylift: NPC Sims (coworkers);
    // emergencylifthh: household / selected Sims (the player's firefighter). Installed when either switch is on at load.
    // Counters: [8210] NPC rides allowed, [8211] household rides allowed, [8212] would allow (switch off), [8213] errors,
    // [8214-8219] spare.
    public static partial class Fixes
    {
        const int kEml = 8210;
        static string sEmlMissing = "";

        static void ApplyEmergencyLift()
        {
            if (!Instantiator.kEmergencyLift && !Instantiator.kEmergencyLiftHh) return;
            sEmlMissing = NotPatchable(typeof(ElevatorDoors), "CanTravelInElevator", new Type[] { typeof(Sim) }) ?? "";
            if (sEmlMissing.Length > 0) { AppliedLog().Add("emergencylift: not patchable: " + sEmlMissing); return; }
            TunedLog("kEmergencyLift", Patch(typeof(ElevatorDoors), "CanTravelInElevator", new Type[] { typeof(Sim) }, typeof(EmlHook), "CanHook", "CanOrig"),
                "ElevatorDoors.CanTravelInElevator");
        }

        public class EmlHook
        {
            public bool CanHook(Sim s)
            {
                bool r = CanOrig(s);
                if (r || s == null) return r;
                try
                {
                    Lot lot = ((ElevatorDoors)(object)this).LotCurrent;
                    if (lot == null) return r;
                    bool player = IsPlayerSim(s);
                    int v = EmergencyLiftCore.Decide(false, lot.HasVirtualResidentialSlots, Occupation.SimIsWorkingAtJobOnLot(s, lot), player,
                        ShortcutOn("emergencylift"), ShortcutOn("emergencylifthh"));
                    if (v == EmergencyLiftCore.kRun) { PatchCounters()[player ? kEml + 1 : kEml]++; return true; }
                    if (v == EmergencyLiftCore.kWould) PatchCounters()[kEml + 2]++;
                }
                catch (Exception) { PatchCounters()[kEml + 3]++; }
                return r;
            }
            public bool CanOrig(Sim s) { return false; } // receives ElevatorDoors.CanTravelInElevator(Sim)'s original
        }
    }
}

using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Repro helper for residentspawnslot / residentspawnwalk and the docs/783 §1 probe lines (tools/harness/repros.json
    // npcspawn-resident-upper). Test set-up only, never called by gameplay.
    // pick: a resident not in the world, not of the active household, whose NPC door (Lot.GetAssociatedNPCDoor) is on an
    // upper level of a virtual-slot lot the selected Sim is not on (so EA's selected-Sim plan meets that lot's elevators
    // and doors without the resident's rights). spawn: EA's SimDescription.Instantiate(Lot) for it (Role.StartRole's
    // path); service: EA's Service.CreateSim (FakeMetaAutonomy's path, Repairman's instance). Both report where EA put the
    // Sim (door = within 1.5 m of a door slot, elevator = within 4 m of an elevator's routing slot, else other) and the
    // counter deltas. remove: the Sim made by the last spawn / service is destroyed.
    public static partial class Fixes
    {
        static SimDescription sNspDesc;
        static Sim sNspSim;

        public static object NpcSpawnProbeForce(string what)
        {
            try
            {
                switch (what)
                {
                    case "pick": return NspPick();
                    case "spawn": case "service": return NspSpawn(what == "service");
                    case "remove":
                        {
                            bool had = sNspSim != null && !sNspSim.HasBeenDestroyed;
                            if (had) sNspSim.Destroy();
                            sNspSim = null;
                            return "removed=" + had;
                        }
                }
                return "NpcSpawnProbeForce <pick|spawn|service|remove>";
            }
            catch (Exception e) { return "error: " + e.GetType().Name + " " + e.Message; }
        }

        static string NspPick()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null) return "error: no selected Sim";
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                if (d == null || d.CreatedSim != null || d.Household == Household.ActiveHousehold || !d.IsHuman || !d.TeenOrAbove) continue;
                Lot home = d.VirtualLotHome;
                if (home == null || home == sel.LotCurrent || !home.HasVirtualResidentialSlots) continue;
                Door door = home.GetAssociatedNPCDoor(d);
                if (door == null || door.Level < 1) continue;
                sNspDesc = d;
                return "picked " + d.FullName + " 0x" + d.SimDescriptionId.ToString("X") + ", home lot 0x" + home.LotId.ToString("X") + " door level " + door.Level
                    + ", elevators " + home.GetObjects<ElevatorDoors>().Length + ", selected " + sel.FullName + " off that lot";
            }
            return "error: no upper-level resident outside the world";
        }

        static string NspSpawn(bool service)
        {
            SimDescription d = sNspDesc;
            if (d == null) return "error: pick first";
            if (d.CreatedSim != null) return "error: " + d.FullName + " is in the world (remove first)";
            Lot home = d.VirtualLotHome;
            int[] c = PatchCounters();
            int p0 = c[3580], s0 = c[2882], w0 = c[2883], k0 = c[2884], a0 = c[3648], b0 = c[3649];
            Sim s = service ? (Repairman.Instance != null ? Repairman.Instance.CreateSim(home, d) : null) : d.Instantiate(home);
            if (s == null) return "error: EA made no Sim" + (service && Repairman.Instance == null ? " (no Repairman service)" : "");
            sNspSim = s;
            Vector3 p = s.Position;
            float door = float.MaxValue, elev = float.MaxValue;
            Door nd = home.GetAssociatedNPCDoor(d);
            if (nd != null)
                for (uint lane = 0; lane < nd.PortalComponent.GetNumLanes(); lane++)
                    foreach (Slot slot in nd.PortalComponent.GetSlotsForLaneIndex(lane))
                        door = Math.Min(door, (nd.GetPositionOfSlot(slot) - p).Length());
            foreach (ElevatorDoors e in home.GetObjects<ElevatorDoors>())
                elev = Math.Min(elev, (e.GetPositionOfSlot(Slot.RoutingSlot_0) - p).Length());
            string where = door <= 1.5f ? "door" : elev <= 4f ? "elevator" : "other";
            return (service ? "service" : "spawn") + ": placed " + where + " at " + V(p) + " level " + s.Level + " (door slot " + (door == float.MaxValue ? "-" : door.ToString("0.0")) + " m, elevator "
                + (elev == float.MaxValue ? "-" : elev.ToString("0.0")) + " m); probe plans tagged +" + (c[3580] - p0) + ", slot accepted +" + (c[2882] - s0) + " would +" + (c[2883] - w0)
                + " kept +" + (c[2884] - k0) + ", walk accepted +" + (c[3648] - a0) + " would +" + (c[3649] - b0)
                + "; switches residentspawnslot " + ShortcutOn("residentspawnslot") + " residentspawnwalk " + ShortcutOn("residentspawnwalk");
        }
    }
}
